using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// 找出前台 AI 软件的输入框位置，供小球吸附。只读位置和大小，不读输入的文字。
sealed class InputDock : IDisposable
{
    // Box 是聊天框（文本框加左侧“+”按钮）在没变高时的范围，小球对它上下居中。
    internal sealed class Target
    {
        internal readonly string App;
        internal readonly Rectangle Box;
        internal Target(string app,Rectangle box) { App=app; Box=box; }
        public override bool Equals(object other) {
            var target=other as Target;
            return target!=null && target.App==App && target.Box==Box;
        }
        public override int GetHashCode() { return Box.GetHashCode(); }
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int processId);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Frame frame);
    struct Frame { public int Left,Top,Right,Bottom; }

    static readonly Condition Inputs=new OrCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));
    static readonly Condition Buttons=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);

    readonly Action<Target> changed;
    readonly int self=Process.GetCurrentProcess().Id;
    readonly Timer timer;
    IntPtr window, agentWindow;
    int agentProcess;
    string agentName;
    AutomationElement input, row;
    int searched, busy, resting;
    Target last;

    internal InputDock(Action<Target> changed) {
        this.changed=changed;
        timer=new Timer(Tick,null,0,150);
    }

    void Tick(object state) {
        if(Interlocked.Exchange(ref busy,1)==1)return;
        try {
            int process;
            var foreground=GetForegroundWindow();
            if(foreground==IntPtr.Zero || GetWindowThreadProcessId(foreground,out process)==0 || process==self)return;
            var app=IsIconic(foreground)?null:Agent(foreground,process);
            var target=app==null?null:Locate(foreground,app);
            if(Equals(target,last))return;
            last=target;
            changed(target);
        } catch(Exception) {
        } finally { busy=0; }
    }

    // 只记当前前台窗口的结果；进程编号会被系统重用，不能长期记住。
    string Agent(IntPtr foreground,int id) {
        if(foreground==agentWindow && id==agentProcess)return agentName;
        string known=null;
        try {
            using(var process=Process.GetProcessById(id)) {
                switch(process.ProcessName.ToLowerInvariant()) {
                    case "chatgpt":
                        if(process.MainModule.FileName.IndexOf("\\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0)known="codex";
                        break;
                    case "codex": known="codex"; break;
                    case "claude": known="claude"; break;
                    case "antigravity": known="antigravity"; break;
                    case "grok bot": case "grokbot": known="grok"; break;
                }
            }
        } catch(Exception) { return null; }
        agentWindow=foreground;
        agentProcess=id;
        return agentName=known;
    }

    Target Locate(IntPtr foreground,string app) {
        Frame value;
        if(!GetWindowRect(foreground,out value))return null;
        var frame=Rectangle.FromLTRB(value.Left,value.Top,value.Right,value.Bottom);
        var due=unchecked(Environment.TickCount-searched)>1500;
        if(foreground!=window) { window=foreground; input=null; resting=0; due=true; }
        // 没有输入框的页面也按间隔重找，不每次都扫整个窗口。
        if(input==null && !due)return null;
        Rectangle box=Rectangle.Empty, plus=Rectangle.Empty;
        if(input!=null) {
            box=Bounds(input);
            if(row!=null)plus=Bounds(row);
        }
        if(input==null || !Fits(box,frame) || row!=null && plus.IsEmpty || due) {
            searched=Environment.TickCount;
            var root=AutomationElement.FromHandle(foreground);
            var previous=input;
            input=Search(root,frame,out box);
            row=input==null?null:FindRow(root,box,out plus);
            if(input==null || previous==null || !input.Equals(previous))resting=0;
        }
        if(input==null)return null;
        // 聊天框打字变高时往上长、底边不动；记住它最矮时的高度，小球按这个高度居中，就不会跟着跳。
        var union=plus.IsEmpty?box:Rectangle.Union(box,plus);
        if(resting==0 || union.Height<resting)resting=union.Height;
        return new Target(app,Rectangle.FromLTRB(union.Left,union.Bottom-resting,union.Right,union.Bottom));
    }

    // 通用规则：窗口下半部分、可输入、最靠下的那个文本框。
    static AutomationElement Search(AutomationElement root,Rectangle frame,out Rectangle best) {
        best=Rectangle.Empty;
        AutomationElement found=null;
        try {
            foreach(AutomationElement element in root.FindAll(TreeScope.Descendants,Inputs)) {
                try {
                    if(!element.Current.IsKeyboardFocusable || element.Current.IsOffscreen)continue;
                    var box=Bounds(element);
                    if(!Fits(box,frame))continue;
                    if(found==null || box.Bottom>best.Bottom || box.Bottom==best.Bottom && box.Width>best.Width) {
                        found=element;
                        best=box;
                    }
                } catch(ElementNotAvailableException) {}
            }
        } catch(ElementNotAvailableException) {
        } catch(InvalidOperationException) {}
        return found;
    }

    // 输入框左边缘附近、同一行或紧挨下方、最靠上的按钮（Claude/Codex/agy 的“+”）。
    // 它在聊天框变高时不动，小球对齐它就不会跟着跳，也不会盖住它。
    static AutomationElement FindRow(AutomationElement root,Rectangle input,out Rectangle best) {
        best=Rectangle.Empty;
        AutomationElement found=null;
        try {
            foreach(AutomationElement element in root.FindAll(TreeScope.Descendants,Buttons)) {
                try {
                    var box=Bounds(element);
                    if(box.Width<16 || box.Height<16 || box.Width>3*box.Height)continue;
                    if(Math.Abs(box.Left-input.Left)>2*Math.Max(box.Width,box.Height))continue;
                    var y=box.Top+box.Height/2;
                    if(y<input.Top || y>input.Bottom+2*box.Height)continue;
                    if(!element.Current.IsKeyboardFocusable || element.Current.IsOffscreen)continue;
                    if(found==null || box.Top<best.Top) { found=element; best=box; }
                } catch(ElementNotAvailableException) {}
            }
        } catch(ElementNotAvailableException) {
        } catch(InvalidOperationException) {}
        return found;
    }

    static Rectangle Bounds(AutomationElement element) {
        try {
            var rect=element.Current.BoundingRectangle;
            if(rect.IsEmpty || Double.IsInfinity(rect.Width))return Rectangle.Empty;
            return new Rectangle((int)rect.X,(int)rect.Y,(int)rect.Width,(int)rect.Height);
        } catch(ElementNotAvailableException) { return Rectangle.Empty; }
    }

    static bool Fits(Rectangle box,Rectangle frame) {
        if(box.Width<200 || box.Height<16)return false;
        var x=box.Left+box.Width/2;
        var y=box.Top+box.Height/2;
        return x>frame.Left && x<frame.Right && y>frame.Top+frame.Height*2/5 && y<frame.Bottom;
    }

    public void Dispose() { timer.Dispose(); }
}
