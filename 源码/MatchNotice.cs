using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

sealed class MatchNotice : Form {
    internal static readonly Dictionary<string,string> EnglishNames=new Dictionary<string,string> {
        {"巴塞罗那","Barcelona"},{"皇家马德里","Real Madrid"},{"曼城","Man City"},{"英超","Premier League"},
        {"西甲","La Liga"},{"欧冠","Champions League"},{"国王杯","Copa del Rey"},{"西班牙超级杯","Spanish Super Cup"},
        {"英联杯","League Cup"},{"足总杯","FA Cup"},{"中场休息","Half-time"},{"单局进行中","In game"}
    };
    static MatchNotice() {
        foreach(var entry in MatchCatalog.English)
            if(!EnglishNames.ContainsKey(entry.Key))EnglishNames.Add(entry.Key,entry.Value);
    }
    internal static string NameForDisplay(string value) {
        string name;
        if(!Program.English || String.IsNullOrEmpty(value))return value;
        return EnglishNames.TryGetValue(value,out name)?name:value.Replace(" · 单局击杀"," · Kills");
    }

    internal const int DisplayMilliseconds=6500;
    readonly Form panel;
    readonly Timer animation=new Timer {Interval=20};
    readonly Stopwatch elapsed=new Stopwatch();
    readonly Label title=new Label {AutoSize=true};
    readonly FlowLayoutPanel teams=new FlowLayoutPanel {AutoSize=true,WrapContents=true,Margin=new Padding(0)};
    readonly Panel stripe=new Panel {Width=3,Dock=DockStyle.Left};
    readonly Button close=new Button {Text="×",Size=new Size(26,26),FlatStyle=FlatStyle.Flat,TabStop=false};

    internal MatchNotice(Form panel) {
        this.panel=panel;
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;
        Font=SystemFonts.MessageBoxFont;
        ClientSize=new Size(344,100);
        AccessibleName=Program.Tr("比赛提醒","Match alert");
        var content=new FlowLayoutPanel {FlowDirection=FlowDirection.TopDown,WrapContents=false,
            AutoSize=true,MaximumSize=new Size(300,0),Location=new Point(12,9)};
        title.Margin=new Padding(0,0,0,4);
        teams.MaximumSize=new Size(298,0);
        content.Controls.Add(title);
        content.Controls.Add(teams);
        close.AccessibleName=Program.Tr("关闭比赛提醒","Dismiss match alert");
        close.FlatAppearance.BorderSize=0;
        close.Location=new Point(ClientSize.Width-close.Width-5,5);
        close.Click+=(sender,args)=>Dismiss();
        Controls.Add(content);
        Controls.Add(stripe);
        Controls.Add(close);
        animation.Tick+=(sender,args)=>MoveOrDismiss();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var settings=base.CreateParams; settings.ExStyle|=0x08000000; return settings; }
    }

    internal static string Heading(ScheduledMatch match,bool started) {
        if(match.IsDota)return started?Program.Tr("已开赛","Live"):Program.Tr("约30分钟后开赛","In ~30 min");
        if(!started)return Program.Tr("30分钟后开赛","In 30 min");
        return match.Live?Program.Tr("已开赛","Live"):Program.Tr("开赛时间到","Kickoff time");
    }

    internal static string TeamName(string team) {
        if(!Program.English && team=="巴塞罗那")return "巴萨";
        if(!Program.English && team=="皇家马德里")return "皇马";
        return NameForDisplay(team);
    }

    internal static string Teams(ScheduledMatch match,string middle) {
        return TeamName(match.First)+" "+middle+" "+TeamName(match.Second);
    }

    internal void Present(ScheduledMatch match,bool started,bool light) {
        BackColor=light?Color.FromArgb(244,252,255):Color.FromArgb(9,21,27);
        ForeColor=light?Color.FromArgb(24,47,61):Color.FromArgb(244,249,247);
        var accent=started?(light?Color.FromArgb(22,113,78):Color.PaleGreen):
            (light?Color.FromArgb(8,107,131):Color.FromArgb(126,234,255));
        title.Text=Heading(match,started);
        title.ForeColor=accent;
        stripe.BackColor=accent;
        close.ForeColor=ForeColor;
        while(teams.Controls.Count>0)teams.Controls[0].Dispose();
        bool dota=match.IsDota;
        AddTeam(match.First,match.FirstMarked,dota);
        teams.Controls.Add(new Label {Text="vs",AutoSize=true,Margin=new Padding(5,1,5,0)});
        AddTeam(match.Second,match.SecondMarked,dota);
        ClientSize=new Size(ClientSize.Width,Math.Max(60,teams.Parent.PreferredSize.Height+20));
        elapsed.Restart();
        MoveOrDismiss();
        if(!Visible)Show(panel);
        animation.Start();
    }

    void AddTeam(string team,bool marked,bool dota) {
        var line=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=new Padding(0,0,0,2)};
        line.Controls.Add(new Label {Text=TeamName(team),AutoSize=true,MaximumSize=new Size(237,0),Margin=new Padding(0,1,0,0)});
        if(marked)line.Controls.Add(new Label {Text=dota && Array.IndexOf(MatchCatalog.Dota["中国赛区"],team)>=0?"CN":"★",AutoSize=true,
            BackColor=dota?Color.FromArgb(165,39,51):Color.FromArgb(8,107,131),ForeColor=Color.White,
            Margin=new Padding(4,0,0,0),Padding=new Padding(3,1,3,1)});
        teams.Controls.Add(line);
    }

    void MoveOrDismiss() {
        if(!panel.Visible || panel.WindowState==FormWindowState.Minimized || elapsed.ElapsedMilliseconds>=DisplayMilliseconds) {
            Dismiss();
            return;
        }
        var corner=panel.PointToScreen(new Point(panel.ClientSize.Width,0));
        int shift=Math.Max(0,12-(int)(12*elapsed.ElapsedMilliseconds/200));
        Location=new Point(corner.X-Width-24+shift,corner.Y+111);
    }

    internal void Dismiss() {
        animation.Stop();
        Hide();
    }

    protected override void Dispose(bool disposing) {
        if(disposing)animation.Dispose();
        base.Dispose(disposing);
    }
}
