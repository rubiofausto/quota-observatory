using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class FloatingQuotaWindow : Form
{
    sealed class Palette
    {
        internal readonly string Name;
        internal readonly Color Start, Middle, End, Body, Rim;
        internal Bitmap Glass;

        internal Palette(string name,int start,int middle,int end,int body,int rim) {
            Name=name; Start=Rgb(start); Middle=Rgb(middle); End=Rgb(end);
            Body=Rgb(body); Rim=Rgb(rim);
        }
        static Color Rgb(int value) { return Color.FromArgb(unchecked((int)0xff000000)|value); }
    }

    const int LogicalSize=72;
    const int WmDpiChanged=0x02e0;
    const int WmDisplayChange=0x007e;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr handle);

    readonly Dictionary<string,Palette> palettes = new Dictionary<string,Palette>{
        {"codex",new Palette("Codex",0x7eeaff,0x69bbff,0xb4a6ff,0x0b1328,0xceefff)},
        {"claude",new Palette("Claude",0xffbc94,0xffc9a6,0xef8e72,0x211217,0xffe1cc)},
        {"antigravity",new Palette("Gemini",0xfbbc05,0xffe38c,0xe2ac35,0x1b1609,0xffefb8)},
        {"grok",new Palette("Grok",0xe4edf2,0xbccbd9,0xa8b5c8,0x141921,0xe4edf2)}
    };
    readonly string positionFile;
    readonly Action openPanel;
    readonly OrbNetwork network = new OrbNetwork();
    readonly Timer paintTimer = new Timer {Interval=40};
    readonly Timer screenDelay = new Timer {Interval=500};
    readonly Stopwatch rotation = new Stopwatch();
    readonly Stopwatch glow = new Stopwatch();
    Bitmap foreground;
    QuotaHint hint;
    string agent;
    IDictionary<string,object> quota;
    double? remaining, weekly;
    bool pressed, dragging;
    Point pressPoint, origin, lastClickPoint, home;
    InputDock dock;
    InputDock.Target docked;
    readonly HashSet<string> released=new HashSet<string>();
    long lastClick;

    internal FloatingQuotaWindow(Screen screen,string positionFile,Action openPanel) {
        this.positionFile=positionFile;
        this.openPanel=openPanel;
        Text=Program.OrbTitle;
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false;
        TopMost=true;
        DoubleBuffered=true;
        paintTimer.Tick+=(sender,e)=>{
            if(glow.ElapsedMilliseconds>=560)glow.Reset();
            Invalidate();
        };
        screenDelay.Tick+=(sender,e)=>{
            screenDelay.Stop();
            if(Visible)SnapTo(docked);
        };
        ClientSize=new Size(LogicalSize,LogicalSize);
        var area=screen.WorkingArea;
        // home 保留用户原来放的位置；屏幕暂时少一块时只是临时挪进来，接回后还能回去。
        home=ReadPosition(new Point(area.Right-LogicalSize-28,area.Bottom-LogicalSize-28));
        Location=ClampPosition(home);
        ResizeForDpi(GetDpiForWindow(Handle));
        Location=ClampPosition(home);
        try { if(File.Exists(ReleasedFile))released.UnionWith(File.ReadAllText(ReleasedFile).Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)); }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        SetQuota("codex",null);
    }

    // 前台是 AI 软件时贴到聊天框左外侧、上下居中；没有输入框或用户已拖开时回到用户放的位置。
    void SnapTo(InputDock.Target target) {
        docked=target;
        if(pressed)return;
        HideHint();
        Location=ClampPosition(target==null || released.Contains(target.App)?home:DockPoint(target));
    }

    Point DockPoint(InputDock.Target target) {
        var box=target.Box;
        var gap=(int)Math.Round(28*Width/(float)LogicalSize);
        var area=Screen.FromRectangle(box).WorkingArea;
        var x=box.Left-gap-Width;
        // 左边放不下时先贴紧，再不行放到右边，不跑到隔壁屏幕，也不盖住聊天框。
        if(x<area.Left)x=box.Left-Width>=area.Left?area.Left:box.Right+gap;
        return new Point(Math.Max(area.Left,Math.Min(x,area.Right-Width)),
            Math.Max(area.Top,Math.Min(box.Top+(box.Height-Height)/2,area.Bottom-Height)));
    }

    void StopDock() {
        if(dock!=null) { dock.Dispose(); dock=null; }
        if(docked!=null) { docked=null; Location=ClampPosition(home); }
    }

    // 在 AI 软件里拖开：这个软件不再自动吸附，小球留在用户放的地方；拖回输入框旁边则重新吸附。
    void EndDrag() {
        if(docked!=null) {
            var near=Nearby(Location,DockPoint(docked),new Size(Width*2,Height*2));
            if(near)released.Remove(docked.App);
            else released.Add(docked.App);
            try { Directory.CreateDirectory(Path.GetDirectoryName(ReleasedFile)); File.WriteAllText(ReleasedFile,String.Join(",",released)); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            if(near) { SnapTo(docked); return; }
        }
        SavePosition();
    }

    string ReleasedFile { get { return Path.Combine(Path.GetDirectoryName(positionFile),"orb-free.txt"); } }

    void InputMoved(InputDock.Target box) {
        try { if(IsHandleCreated && !IsDisposed)BeginInvoke((Action)(()=>{ if(Visible)SnapTo(box); })); }
        catch(InvalidOperationException) {}
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    // 点小球不抢键盘焦点，也不进 Alt+Tab，免得 Alt+F4 误关小球。
    protected override CreateParams CreateParams {
        get {
            var parameters=base.CreateParams;
            parameters.ExStyle|=0x08000080;
            return parameters;
        }
    }

    protected override void WndProc(ref Message message) {
        if(message.Msg==WmDisplayChange) {
            // 等系统更新完屏幕信息再归位。
            screenDelay.Stop();
            screenDelay.Start();
        }
        if(message.Msg==WmDpiChanged) {
            ResizeForDpi((uint)(message.WParam.ToInt64()&0xffff));
            if(docked!=null)SnapTo(docked);
            else if(!pressed)Location=ClampPosition(Location);
            return;
        }
        base.WndProc(ref message);
    }

    void ResizeForDpi(uint dpi) {
        var size=dpi==0?LogicalSize:(int)Math.Round(LogicalSize*dpi/96.0);
        ClientSize=new Size(size,size);
        using(var outline=new GraphicsPath()) {
            outline.AddEllipse(new Rectangle(Point.Empty,ClientSize));
            Region=new Region(outline);
        }
        ClearForeground();
        Invalidate();
    }

    internal void SetQuota(string id,IDictionary<string,object> data) {
        Palette palette;
        if(id==null || !palettes.TryGetValue(id,out palette))return;
        var now=DateTimeOffset.UtcNow;
        var value=ReadRemaining(data,now);
        var week=ReadWeekly(data,now);
        quota=data;
        if(hint!=null && hint.Visible)ShowHint();
        if(agent==id && remaining==value && weekly==week)return;
        agent=id;
        remaining=value;
        weekly=week;
        ClearForeground();
        BackColor=palette.Body;
        AccessibleName=palette.Name+(value.HasValue?Program.Tr("，5 小时剩余 ",", 5h left: ")+DisplayValue(value.Value)+"%":
            Program.Tr("，5 小时额度暂无数据",", 5h quota unavailable"))+
            (week.HasValue?Program.Tr("，本周剩余 ",", week left: ")+DisplayValue(week.Value)+"%":"");
        if(palette.Glass==null) {
            var path=Path.Combine(Application.StartupPath,"界面","orbs",id+"-glass.png");
            try { using(var image=Image.FromFile(path))palette.Glass=new Bitmap(image); }
            catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
        }
        if(paintTimer.Enabled)glow.Restart();
        Invalidate();
    }

    void ClearForeground() {
        if(foreground==null)return;
        foreground.Dispose();
        foreground=null;
    }

    protected override void OnVisibleChanged(EventArgs e) {
        base.OnVisibleChanged(e);
        if(Visible) {
            Location=ClampPosition(Location);
            if(dock==null)dock=new InputDock(InputMoved);
            if(SystemInformation.IsMenuAnimationEnabled) {
                rotation.Start();
                paintTimer.Start();
            }
        } else {
            HideHint();
            StopDock();
            paintTimer.Stop();
            rotation.Stop();
            glow.Reset();
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        if(agent==null)return;
        var palette=palettes[agent];
        var graphics=e.Graphics;
        var state=graphics.Save();
        graphics.ScaleTransform(ClientSize.Width/(float)LogicalSize,ClientSize.Height/(float)LogicalSize);
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        if(palette.Glass!=null) {
            if(glow.IsRunning) {
                float gain=1+(float)(.32*Math.Sin(Math.PI*Math.Min(1,glow.ElapsedMilliseconds/560.0)));
                using(var light=new ImageAttributes()) {
                    light.SetColorMatrix(new ColorMatrix {Matrix00=gain,Matrix11=gain,Matrix22=gain});
                    graphics.DrawImage(palette.Glass,new Rectangle(0,0,LogicalSize,LogicalSize),
                        0,0,palette.Glass.Width,palette.Glass.Height,GraphicsUnit.Pixel,light);
                }
            } else graphics.DrawImage(palette.Glass,0,0,LogicalSize,LogicalSize);
        }
        network.Draw(graphics,(rotation.Elapsed.TotalSeconds%13)*2*Math.PI/13,palette.Start,palette.End);
        graphics.Restore(state);
        if(foreground==null) {
            foreground=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
            using(var overlay=Graphics.FromImage(foreground)) {
                overlay.ScaleTransform(ClientSize.Width/(float)LogicalSize,ClientSize.Height/(float)LogicalSize);
                overlay.SmoothingMode=SmoothingMode.AntiAlias;
                overlay.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                DrawForeground(overlay,palette);
            }
        }
        graphics.DrawImageUnscaled(foreground,0,0);
    }

    void DrawForeground(Graphics graphics,Palette palette) {
        using(var rim=new Pen(Color.FromArgb(56,palette.Rim),.65f))
            graphics.DrawEllipse(rim,1.6f,1.6f,68.8f,68.8f);
        var ring=new RectangleF(4,4,64,64);
        var ringValue=weekly??remaining;
        using(var arc=new Pen(Color.FromArgb(157,70,88,120),4.2f)) {
            graphics.DrawEllipse(arc,ring);
            if(ringValue.HasValue) {
                var sweep=(float)(3.6*ringValue.Value);
                for(float angle=0;sweep>=1 && angle<sweep;angle+=3) {
                    var length=sweep-angle<4?sweep-angle:3.4f;
                    var progress=angle/Math.Max(1,sweep);
                    arc.Color=progress<.44f?Mix(palette.Start,palette.Middle,progress/.44f)
                        :Mix(palette.Middle,palette.End,(progress-.44f)/.56f);
                    graphics.DrawArc(arc,ring,-90+angle,length);
                    if(sweep-angle<4)break;
                }
            }
        }
        var percent=remaining.HasValue?"%":"";
        var number=remaining.HasValue?DisplayValue(remaining.Value):"—";
        var threeDigits=number.Length==3;
        using(var numberFont=new Font("Segoe UI",threeDigits?26.5f:29,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var percentFont=new Font("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()) {
            var numberWidth=graphics.MeasureString(number,numberFont,200,format).Width;
            var percentWidth=graphics.MeasureString(percent,percentFont,200,format).Width;
            float left=(LogicalSize-numberWidth-percentWidth)/2;
            graphics.DrawString(number,numberFont,Brushes.White,new PointF(left,threeDigits?17:15),format);
            graphics.DrawString(percent,percentFont,Brushes.White,new PointF(left+numberWidth,26),format);
        }
    }

    static string DisplayValue(double value) {
        return Math.Round(value,MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
    }

    static Color Mix(Color from,Color to,float amount) {
        return Color.FromArgb((int)(from.R+(to.R-from.R)*amount),(int)(from.G+(to.G-from.G)*amount),
            (int)(from.B+(to.B-from.B)*amount));
    }

    protected override void OnMouseEnter(EventArgs e) {
        base.OnMouseEnter(e);
        if(!pressed)ShowHint();
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        HideHint();
    }

    void ShowHint() {
        if(!Visible || pressed || agent==null)return;
        if(hint==null)hint=new QuotaHint();
        var scale=ClientSize.Width/(float)LogicalSize;
        hint.Set(Describe(quota,DateTimeOffset.UtcNow),palettes[agent],scale);
        var area=Screen.FromControl(this).WorkingArea;
        var gap=(int)Math.Round(6*scale);
        var x=Left+Width/2>area.Left+area.Width/2?Left-gap-hint.Width:Right+gap;
        var y=Top+(Height-hint.Height)/2;
        hint.Location=new Point(Math.Max(area.Left,Math.Min(x,area.Right-hint.Width)),
            Math.Max(area.Top,Math.Min(y,area.Bottom-hint.Height)));
        if(!hint.Visible)hint.Show();
        hint.Invalidate();
    }

    void HideHint() {
        if(hint!=null && hint.Visible)hint.Hide();
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        HideHint();
        if(e.Button!=MouseButtons.Left)return;
        origin=Location;
        pressPoint=PointToScreen(e.Location);
        pressed=true;
        dragging=false;
        Capture=true;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if(!pressed)return;
        var cursor=PointToScreen(e.Location);
        if(!dragging && Nearby(cursor,pressPoint,SystemInformation.DragSize))return;
        dragging=true;
        lastClick=0;
        Location=new Point(origin.X+cursor.X-pressPoint.X,origin.Y+cursor.Y-pressPoint.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left || !pressed)return;
        var cursor=PointToScreen(e.Location);
        pressed=false;
        Capture=false;
        if(dragging) {
            EndDrag();
            return;
        }
        SnapTo(docked);
        if(!Region.IsVisible(e.Location)){lastClick=0;return;}
        var now=Stopwatch.GetTimestamp();
        if(lastClick!=0 && (now-lastClick)*1000.0/Stopwatch.Frequency<=SystemInformation.DoubleClickTime &&
            Nearby(lastClickPoint,cursor,SystemInformation.DoubleClickSize)) {
            lastClick=0;
            openPanel();
            return;
        }
        lastClick=now;
        lastClickPoint=cursor;
    }

    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if(!pressed || Capture)return;
        pressed=false;
        lastClick=0;
        if(dragging)EndDrag();
        else SnapTo(docked);
    }

    static bool Nearby(Point a,Point b,Size distance) {
        return Math.Abs((long)a.X-b.X)<=distance.Width/2 && Math.Abs((long)a.Y-b.Y)<=distance.Height/2;
    }

    Point ClampPosition(Point point) {
        var area=Screen.FromRectangle(new Rectangle(point,Size)).WorkingArea;
        return new Point(Math.Max(area.Left,Math.Min(point.X,area.Right-Width)),
            Math.Max(area.Top,Math.Min(point.Y,area.Bottom-Height)));
    }

    Point ReadPosition(Point fallback) {
        try {
            if(!File.Exists(positionFile))return fallback;
            var values=File.ReadAllText(positionFile).Split(',');
            int x,y;
            if(values.Length==2 && Int32.TryParse(values[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out x) &&
                Int32.TryParse(values[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out y))
                return new Point(x,y);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return fallback;
    }

    void SavePosition() {
        Location=ClampPosition(Location);
        home=Location;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(positionFile));
            File.WriteAllText(positionFile,String.Format(CultureInfo.InvariantCulture,"{0},{1}",Left,Top));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    protected override void Dispose(bool disposing) {
        if(disposing) {
            if(dock!=null)dock.Dispose();
            paintTimer.Dispose();
            screenDelay.Dispose();
            if(hint!=null)hint.Dispose();
            ClearForeground();
            foreach(var palette in palettes.Values)if(palette.Glass!=null)palette.Glass.Dispose();
        }
        base.Dispose(disposing);
    }

    internal static double? ReadRemaining(IDictionary<string,object> data,DateTimeOffset now) {
        if(data==null)return null;
        var primary=Field(data,"primary") as IDictionary<string,object>;
        var secondary=Field(data,"secondary") as IDictionary<string,object>;
        bool cached=Equals(Field(data,"cached"),true);
        if(Number(Field(primary,"windowDurationMins"))==300)return Available(primary,now,cached,true);
        if(Number(Field(secondary,"windowDurationMins"))==300)return Available(secondary,now,cached,true);
        if(Equals(Field(data,"weeklyOnly"),true) && Number(Field(secondary,"windowDurationMins"))==10080)
            return Available(secondary,now,cached);
        return null;
    }

    internal static double? ReadWeekly(IDictionary<string,object> data,DateTimeOffset now) {
        var week=Window(data,10080);
        return week==null?null:Available(week,now,Equals(Field(data,"cached"),true));
    }

    static IDictionary<string,object> Window(IDictionary<string,object> data,int minutes) {
        foreach(var key in new[]{"primary","secondary"}) {
            var window=Field(data,key) as IDictionary<string,object>;
            if(Number(Field(window,"windowDurationMins"))==minutes)return window;
        }
        return null;
    }

    internal static string Describe(IDictionary<string,object> data,DateTimeOffset now) {
        // 每行：类型（5=5 小时，w=本周）\t剩余百分比\t重置时间。上行 5 小时，下行本周。
        var lines=new List<string>();
        var five=Window(data,300);
        AddRow(lines,"5",five==null?null:Available(five,now,Equals(Field(data,"cached"),true),true),
            ResetText(Reset(five),now,false));
        AddRow(lines,"w",ReadWeekly(data,now),ResetText(Reset(Window(data,10080)),now,true));
        if(lines.Count==0)lines.Add(Program.Tr("暂无数据","No data"));
        return String.Join("\n",lines);
    }

    static void AddRow(List<string> lines,string kind,double? left,string reset) {
        if(!left.HasValue && reset==null)return;
        lines.Add(kind+"\t"+(left.HasValue?DisplayValue(left.Value)+"%":"—")+"\t"+(reset??""));
    }

    static double? Reset(IDictionary<string,object> window) {
        var reset=Number(Field(window,"resetsAt"));
        return reset>0?reset:Number(Field(window,"estimatedResetsAt"));
    }

    static string ResetText(double? reset,DateTimeOffset now,bool week) {
        if(!(reset>now.ToUnixTimeSeconds()))return null;
        var minutes=(long)Math.Ceiling((reset.Value-now.ToUnixTimeSeconds())/60);
        if(minutes<60)return Program.Tr(minutes+" 分钟后","in "+minutes+" min");
        long days=minutes/1440,hours=week?minutes%1440/60:(long)Math.Round(minutes/60.0,MidpointRounding.AwayFromZero);
        if(!week || days==0)return Program.Tr(hours+" 小时后","in "+hours+" h");
        return Program.Tr(days+" 天"+(hours>0?" "+hours+" 小时":"")+"后","in "+days+" d"+(hours>0?" "+hours+" h":""));
    }

    sealed class QuotaHint : Form
    {
        static readonly Color WeekColor=Color.FromArgb(185,196,214);
        string[][] rows=new string[0][];
        Color[] rowColors=new Color[0];
        Palette palette;
        Font font;
        int labelWidth, rowHeight;
        float unit;

        internal QuotaHint() {
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            TopMost=true;
            DoubleBuffered=true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams {
            get {
                var parameters=base.CreateParams;
                parameters.ExStyle|=0x08000080;
                return parameters;
            }
        }

        internal void Set(string text,Palette colors,float scale) {
            unit=scale*=1.4f;
            palette=colors;
            if(font!=null)font.Dispose();
            font=new Font("Microsoft YaHei UI",12*scale,GraphicsUnit.Pixel);
            var lines=(text??"").Split('\n');
            rows=new string[lines.Length][];
            int valueWidth=0;
            labelWidth=0;
            rowHeight=0;
            rowColors=new Color[lines.Length];
            for(var i=0;i<lines.Length;i++) {
                var parts=lines[i].Split('\t');
                rowColors[i]=parts.Length<3?Color.White:parts[0]=="5"?palette.Middle:WeekColor;
                rows[i]=parts.Length<3?parts:new[]{parts[1],parts[2]};
                var label=Measure(rows[i][0]);
                labelWidth=Math.Max(labelWidth,label.Width);
                rowHeight=Math.Max(rowHeight,label.Height);
                if(rows[i].Length>1)valueWidth=Math.Max(valueWidth,Measure(rows[i][1]).Width);
            }
            var gap=valueWidth>0?(int)Math.Round(18*scale):0;
            var pad=(int)Math.Round(11*scale);
            ClientSize=new Size(pad*2+labelWidth+gap+valueWidth,
                (int)Math.Round(14*scale)+rows.Length*rowHeight+(rows.Length-1)*(int)Math.Round(5*scale));
            BackColor=palette.Body;
            using(var outline=Rounded(new RectangleF(0,0,Width,Height),16*scale))Region=new Region(outline);
        }

        Size Measure(string text) {
            return TextRenderer.MeasureText(text,font,Size.Empty,TextFormatFlags.NoPadding);
        }

        static GraphicsPath Rounded(RectangleF box,float diameter) {
            var path=new GraphicsPath();
            path.AddArc(box.Left,box.Top,diameter,diameter,180,90);
            path.AddArc(box.Right-diameter,box.Top,diameter,diameter,270,90);
            path.AddArc(box.Right-diameter,box.Bottom-diameter,diameter,diameter,0,90);
            path.AddArc(box.Left,box.Bottom-diameter,diameter,diameter,90,90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e) {
            if(palette==null)return;
            var scale=unit;
            var pad=(int)Math.Round(11*scale);
            var y=(int)Math.Round(7*scale);
            for(var i=0;i<rows.Length;i++) {
                var row=rows[i];
                TextRenderer.DrawText(e.Graphics,row[0],font,new Point(pad,y),rowColors[i],TextFormatFlags.NoPadding);
                if(row.Length>1)
                    TextRenderer.DrawText(e.Graphics,row[1],font,new Rectangle(pad,y,Width-2*pad,rowHeight),rowColors[i],
                        TextFormatFlags.NoPadding|TextFormatFlags.Right);
                y+=rowHeight+(int)Math.Round(5*scale);
            }
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            var inset=Math.Max(1,scale)/2;
            using(var border=new Pen(Color.FromArgb(110,palette.Rim),Math.Max(1,scale)))
            using(var outline=Rounded(new RectangleF(inset,inset,Width-2*inset-1,Height-2*inset-1),16*scale-2*inset))
                e.Graphics.DrawPath(border,outline);
        }

        protected override void Dispose(bool disposing) {
            if(disposing && font!=null)font.Dispose();
            base.Dispose(disposing);
        }
    }

    static double? Available(IDictionary<string,object> window,DateTimeOffset now,bool cached,bool fiveHour=false) {
        var reset=Number(Field(window,"resetsAt"));
        if(fiveHour && !(reset>0))reset=Number(Field(window,"estimatedResetsAt"));
        if(reset.HasValue && reset.Value>0 && reset.Value<=now.ToUnixTimeSeconds()) {
            if(fiveHour)return 100;
            if(!cached)return null;
        }
        var used=Number(Field(window,"usedPercent"));
        return used.HasValue?Math.Max(0,Math.Min(100,100-used.Value)):(double?)null;
    }

    static object Field(IDictionary<string,object> data,string key) {
        object value;
        return data!=null && data.TryGetValue(key,out value)?value:null;
    }

    static double? Number(object value) {
        if(!(value is int || value is long || value is double || value is decimal || value is float))return null;
        var number=Convert.ToDouble(value,CultureInfo.InvariantCulture);
        return Double.IsNaN(number) || Double.IsInfinity(number)?(double?)null:number;
    }
}
