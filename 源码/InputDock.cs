using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// 找出前台 AI 软件的输入框位置，供小球吸附。只读位置和大小，不读输入的文字。
sealed class InputDock : IDisposable
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int processId);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Frame frame);
    struct Frame { public int Left,Top,Right,Bottom; }

    static readonly Condition Inputs=new OrCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));

    readonly Action<Rectangle?> changed;
    readonly int self=Process.GetCurrentProcess().Id;
    readonly Dictionary<int,bool> agents=new Dictionary<int,bool>();
    readonly Timer timer;
    IntPtr window;
    AutomationElement input;
    int searched, busy;
    Rectangle? last;

    internal InputDock(Action<Rectangle?> changed) {
        this.changed=changed;
        timer=new Timer(Tick,null,0,150);
    }

    void Tick(object state) {
        if(Interlocked.Exchange(ref busy,1)==1)return;
        try {
            int process;
            var foreground=GetForegroundWindow();
            if(foreground==IntPtr.Zero || GetWindowThreadProcessId(foreground,out process)==0 || process==self)return;
            var box=!IsIconic(foreground) && IsAgent(process)?Locate(foreground):null;
            if(box==last)return;
            last=box;
            changed(box);
        } catch(Exception) {
        } finally { busy=0; }
    }

    bool IsAgent(int id) {
        bool known;
        if(agents.TryGetValue(id,out known))return known;
        try {
            using(var process=Process.GetProcessById(id)) {
                switch(process.ProcessName.ToLowerInvariant()) {
                    case "chatgpt": known=process.MainModule.FileName.IndexOf("\\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0; break;
                    case "codex": case "claude": case "antigravity": case "grok bot": case "grokbot": known=true; break;
                }
            }
        } catch(Exception) {}
        if(agents.Count>64)agents.Clear();
        return agents[id]=known;
    }

    Rectangle? Locate(IntPtr foreground) {
        Frame value;
        if(!GetWindowRect(foreground,out value))return null;
        var frame=Rectangle.FromLTRB(value.Left,value.Top,value.Right,value.Bottom);
        if(foreground!=window) { window=foreground; input=null; }
        var box=Rectangle.Empty;
        if(input!=null)box=Bounds(input);
        if(input==null || !Fits(box,frame) || unchecked(Environment.TickCount-searched)>1500) {
            searched=Environment.TickCount;
            input=Search(foreground,frame,out box);
        }
        return input==null?(Rectangle?)null:box;
    }

    // 通用规则：窗口下半部分、可输入、最靠下的那个文本框。
    static AutomationElement Search(IntPtr foreground,Rectangle frame,out Rectangle best) {
        best=Rectangle.Empty;
        AutomationElement found=null;
        try {
            foreach(AutomationElement element in AutomationElement.FromHandle(foreground).FindAll(TreeScope.Descendants,Inputs)) {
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
