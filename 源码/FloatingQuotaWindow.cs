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
    readonly Stopwatch rotation = new Stopwatch();
    readonly Stopwatch glow = new Stopwatch();
    Bitmap foreground;
    string agent;
    double? remaining;
    bool pressed, dragging;
    Point pressPoint, origin, lastClickPoint;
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
        Cursor=Cursors.SizeAll;
        DoubleBuffered=true;
        paintTimer.Tick+=(sender,e)=>{
            if(glow.ElapsedMilliseconds>=560)glow.Reset();
            Invalidate();
        };
        ClientSize=new Size(LogicalSize,LogicalSize);
        var area=screen.WorkingArea;
        Location=ClampPosition(ReadPosition(new Point(area.Right-LogicalSize-28,area.Bottom-LogicalSize-28)));
        ResizeForDpi(GetDpiForWindow(Handle));
        Location=ClampPosition(Location);
        SetQuota("codex",null);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void WndProc(ref Message message) {
        if(message.Msg==WmDpiChanged) {
            ResizeForDpi((uint)(message.WParam.ToInt64()&0xffff));
            if(!pressed)Location=ClampPosition(Location);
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

    internal void SetQuota(string id,double? value) {
        Palette palette;
        if(id==null || !palettes.TryGetValue(id,out palette))return;
        if(agent==id && remaining==value)return;
        agent=id;
        remaining=value;
        ClearForeground();
        BackColor=palette.Body;
        AccessibleName=palette.Name+(value.HasValue?Program.Tr("，5 小时剩余 ",", 5h left: ")+DisplayValue(value.Value)+"%":
            Program.Tr("，5 小时额度暂无数据",", 5h quota unavailable"));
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
            if(SystemInformation.IsMenuAnimationEnabled) {
                rotation.Start();
                paintTimer.Start();
            }
        } else {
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
        var ring=new RectangleF(3.55f,3.55f,64.9f,64.9f);
        using(var arc=new Pen(Color.FromArgb(157,70,88,120),1.35f)) {
            graphics.DrawEllipse(arc,ring);
            if(remaining.HasValue) {
                var sweep=(float)(3.6*remaining.Value);
                for(float angle=0;angle<sweep;angle+=3) {
                    var progress=angle/Math.Max(1,sweep);
                    arc.Color=progress<.44f?Mix(palette.Start,palette.Middle,progress/.44f)
                        :Mix(palette.Middle,palette.End,(progress-.44f)/.56f);
                    graphics.DrawArc(arc,ring,-90+angle,Math.Min(3.4f,sweep-angle));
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

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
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
            SavePosition();
            return;
        }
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
        if(dragging)SavePosition();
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
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(positionFile));
            File.WriteAllText(positionFile,String.Format(CultureInfo.InvariantCulture,"{0},{1}",Left,Top));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    protected override void Dispose(bool disposing) {
        if(disposing) {
            paintTimer.Dispose();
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
