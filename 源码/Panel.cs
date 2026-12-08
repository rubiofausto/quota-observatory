using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program
{
    public const string Title = "余量观测台";
    public const string ProfileName = "QuotaPanel";
    const string InstanceName = @"Local\RubioQuotaPanel.1";
    public const string OrbTitle = Title+" · 悬浮球";
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [STAThread] static void Main()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        bool first;
        using (var mutex = new Mutex(true, InstanceName, out first)) {
            if (!first) {
                var orb=FindWindow(null,OrbTitle);
                SetForegroundWindow(IsWindowVisible(orb)?orb:FindWindow(null,Title));
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Screen target = MonitorTarget.Find();
            if (target == null) target = Screen.PrimaryScreen;
            Application.Run(new PanelWindow(target, !target.Primary));
        }
    }
}

static class MonitorTarget
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Device {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,int index,ref Device device,int flags);
    public static Screen Find() {
        foreach (var screen in Screen.AllScreens) {
            var device=new Device(); device.cb=Marshal.SizeOf(device);
            if (EnumDisplayDevices(screen.DeviceName,0,ref device,1) &&
                device.id.IndexOf("#IPS2021#",StringComparison.OrdinalIgnoreCase)>=0) return screen;
        }
        return null;
    }
}

sealed class PanelWindow : Form
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int processId);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder title,int capacity);

    readonly WebView2 browser = new WebView2();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer agentTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer deviceBatteryTimer = new System.Windows.Forms.Timer();
    bool deviceBatteryOpen,readingDeviceBattery;
    string lastAgent;
    string orbPreferredAgent = "codex";
    FloatingQuotaWindow floatingQuota;
    readonly System.Windows.Forms.Timer accountDelay = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer sessionDelay = new System.Windows.Forms.Timer();
    readonly HashSet<string> changedSessions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    FileSystemWatcher sessionWatcher;
    SessionQuotaReader sessionReader;
    bool readingSessions;
    bool refreshAfterFetch;
    Dictionary<string,object> currentQuota;
    DateTime lastQuotaAt;
    FileSystemWatcher accountWatcher;
    int accountRevision;
    readonly System.Windows.Forms.Timer networkTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer claudeTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer claudeDelay = new System.Windows.Forms.Timer();
    readonly ClaudeDesktopQuota claudeReader = new ClaudeDesktopQuota();
    FileSystemWatcher claudeProfile,claudeCache,claudeSessions;
    Dictionary<string,object> claudeQuota;
    string claudeAccount,claudeJson;
    DateTime claudeLastRead,claudeLastCheck;
    int claudeRevision;
    bool readingClaude,claudePending,checkingClaudeCache;
    readonly System.Windows.Forms.Timer antigravityTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer antigravityDelay=new System.Windows.Forms.Timer();
    FileSystemWatcher antigravitySessions,antigravityHub;
    bool readingAntigravity,antigravityPending;
    int antigravityRevision;
    DateTime antigravityLastRequest;
    Dictionary<string,object> antigravityQuota;
    readonly System.Windows.Forms.Timer grokTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer grokDelay=new System.Windows.Forms.Timer();
    FileSystemWatcher grokPersistence;
    bool readingGrok,grokPending;
    Dictionary<string,object> grokQuota;
    LanPreview preview;
    CoreWebView2Environment networkEnvironment;
    bool readingResetForecast;
    readonly Dictionary<string,Tuple<int,DateTime>> resetForecasts=new Dictionary<string,Tuple<int,DateTime>>();
    bool checkingNetwork;
    int networkCheckRevision;
    Dictionary<string,object> mobileQuota;
    string mobileSnapshotKey;
    object mobileSnapshot;
    string[] mobileAgentOrder;
    Dictionary<string,object> mobileNetwork;
    string mobileNetworkState;
    int fetchingRevision = -1;
    public PanelWindow(Screen screen, bool fullscreen) {
        Text=Program.Title; StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        if (fullscreen) {
            FormBorderStyle=FormBorderStyle.None; Bounds=screen.Bounds;
        } else {
            var area=screen.WorkingArea;
            int width=Math.Min(1050,area.Width), height=Math.Min(830,area.Height);
            Bounds=new Rectangle(area.X+(area.Width-width)/2,area.Y+(area.Height-height)/2,width,height);
        }
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Color.FromArgb(12,16,21); browser.DefaultBackgroundColor=BackColor;
        browser.Dock=DockStyle.Fill; Controls.Add(browser);
        timer.Interval=5*60*1000; timer.Tick+=async (s,e)=>await Task.WhenAll(UpdateQuota(),ReadResetForecast());
        agentTimer.Interval=1000; agentTimer.Tick+=async (s,e)=>{ReadAgentActivity();RefreshFloatingQuota();await CheckClaudeCache();};
        sessionDelay.Interval=100;
        sessionDelay.Tick+=async (s,e)=>{sessionDelay.Stop();await ReadSessions();};
        accountDelay.Interval=250;
        accountDelay.Tick+=async (s,e)=>{accountDelay.Stop();await UpdateQuota();};
        networkTimer.Interval=10*60*1000;
        networkTimer.Tick+=async (s,e)=>await CheckNetwork();
        claudeTimer.Interval=5*60*1000;
        claudeTimer.Tick+=async (s,e)=>await ReadClaudeQuota();
        claudeDelay.Tick+=async (s,e)=>{claudeDelay.Stop();await ReadClaudeQuota();};
        antigravityDelay.Interval=100;
        antigravityDelay.Tick+=async (s,e)=>{antigravityDelay.Stop();await ReadAntigravityQuota();};
        antigravityTimer.Interval=5*60*1000;
        antigravityTimer.Tick+=async (s,e)=>await ReadAntigravityQuota();
        grokDelay.Interval=100;
        grokDelay.Tick+=async (s,e)=>{grokDelay.Stop();await ReadGrokQuota();};
        grokTimer.Interval=5*60*1000;
        grokTimer.Tick+=async (s,e)=>await ReadGrokQuota();
        deviceBatteryTimer.Interval=30000;
        deviceBatteryTimer.Tick+=async (s,e)=>await ReadDeviceBatteries();
        VisibleChanged+=async (s,e)=>await SetDeviceBatteryPolling();
        Shown+=async (s,e)=> {
            try {
                var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Program.ProfileName,"WebView");
                var env=await CoreWebView2Environment.CreateAsync(null,profile,null);
                networkEnvironment=env;
                await browser.EnsureCoreWebView2Async(env);
                var core=browser.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled=false; core.Settings.IsZoomControlEnabled=false;
                core.SetVirtualHostNameToFolderMapping("quota-panel.local",Path.Combine(Application.StartupPath,"界面"),CoreWebView2HostResourceAccessKind.DenyCors);
                core.NavigationStarting+=(sender,args)=> {args.Cancel=args.Uri!="https://quota-panel.local/index.html";};
                var deviceScript=Path.Combine(Application.StartupPath,"界面","device-battery.js");
                if(File.Exists(deviceScript))await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(deviceScript,Encoding.UTF8));
                core.WebMessageReceived+=async (sender,args)=> {
                    var command=args.TryGetWebMessageAsString();
                    if(command=="deviceBatteryOpen" || command=="deviceBatteryClose") {
                        deviceBatteryOpen=command=="deviceBatteryOpen";
                        await SetDeviceBatteryPolling();
                        return;
                    }
                    if(command.StartsWith("phoneAlias:",StringComparison.Ordinal)) {
                        var fields=command.Split(new[]{':'},4);
                        object key;
                        if(fields.Length==4 && mobileQuota!=null && mobileQuota.TryGetValue("accountKey",out key) && Object.Equals(key,fields[1])) {
                            mobileQuota["displayName"]=fields[2];
                            mobileSnapshotKey=fields[1];
                            mobileSnapshot=new JavaScriptSerializer().DeserializeObject(fields[3]);
                            UpdateMobileData();
                        }
                        return;
                    }
                    if(command.StartsWith("agentOrder:",StringComparison.Ordinal)) {
                        SetMobileAgentOrder(command.Substring("agentOrder:".Length));
                        return;
                    }
                    if(command=="close"){Close();return;}
                    if(command.StartsWith("showOrb:",StringComparison.Ordinal)) {
                        ShowFloatingQuota(command.Substring("showOrb:".Length));
                        return;
                    }
                    if(command=="exitChanged"){await CheckNetwork();return;}
                    if(command=="ready"){
                        WatchAccount();
                        timer.Start(); networkTimer.Start();
                        agentTimer.Start();
                        ReadAgentActivity();
                        preview=LanPreview.TryStart();
                        UpdateMobileData();
                        claudeTimer.Start(); antigravityTimer.Start(); grokTimer.Start();
                        await Task.WhenAll(UpdateQuota(), CheckNetwork(), ReadClaudeQuota(), ReadAntigravityQuota(), ReadGrokQuota(), ReadResetForecast());
                    }
                };
                core.Navigate("https://quota-panel.local/index.html");
            } catch(Exception e2) {MessageBox.Show("看板启动失败："+e2.Message,Text);Close();}
        };
        FormClosed+=(s,e)=>{if(accountWatcher!=null)accountWatcher.Dispose();if(sessionWatcher!=null)sessionWatcher.Dispose();sessionDelay.Dispose();accountDelay.Dispose();timer.Dispose();networkTimer.Dispose();claudeTimer.Dispose();claudeDelay.Dispose();if(claudeProfile!=null)claudeProfile.Dispose();if(claudeCache!=null)claudeCache.Dispose();antigravityTimer.Dispose();antigravityDelay.Dispose();if(antigravitySessions!=null)antigravitySessions.Dispose();if(antigravityHub!=null)antigravityHub.Dispose();grokTimer.Dispose();grokDelay.Dispose();if(grokPersistence!=null)grokPersistence.Dispose();if(preview!=null)preview.Dispose();};
        FormClosed+=(s,e)=>{deviceBatteryOpen=false;deviceBatteryTimer.Dispose();agentTimer.Dispose();if(claudeSessions!=null)claudeSessions.Dispose();if(floatingQuota!=null)floatingQuota.Dispose();};
    }
    async Task SetDeviceBatteryPolling() {
        if(IsDisposed || Disposing)return;
        if(!deviceBatteryOpen || !Visible) {deviceBatteryTimer.Stop();return;}
        deviceBatteryTimer.Start();
        await ReadDeviceBatteries();
    }
    async Task ReadDeviceBatteries() {
        if(readingDeviceBattery || !deviceBatteryOpen || !Visible)return;
        readingDeviceBattery=true;
        try {
            List<DeviceBatteryRow> devices=null;
            try {devices=await DeviceBattery.Read();}
            catch(Exception error) {Debug.WriteLine(error);}
            if(IsDisposed || Disposing || !deviceBatteryOpen || !Visible)return;
            var payload=new JavaScriptSerializer().Serialize(new {devices,failed=devices==null});
            await browser.CoreWebView2.ExecuteScriptAsync("window.showDeviceBatteries("+payload+")");
        } catch(InvalidOperationException) {
            if(!IsDisposed && !Disposing)throw;
        } finally {readingDeviceBattery=false;}
    }
    void ShowFloatingQuota(string preferredAgent) {
        if(preferredAgent=="codex" || preferredAgent=="claude" || preferredAgent=="antigravity" || preferredAgent=="grok")
            orbPreferredAgent=preferredAgent;
        if(floatingQuota==null) {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Program.ProfileName,"orb-position.txt");
            floatingQuota=new FloatingQuotaWindow(Screen.FromControl(this),path,RestorePanel);
            floatingQuota.FormClosing+=(sender,args)=>{
                if(args.CloseReason!=CloseReason.UserClosing && args.CloseReason!=CloseReason.TaskManagerClosing)return;
                args.Cancel=true;
                BeginInvoke(new Action(Close));
            };
        }
        UpdateFloatingQuota();
        floatingQuota.Show();
        Hide();
    }
    void RestorePanel() {
        Show();
        Activate();
        floatingQuota.Hide();
    }
    void RefreshFloatingQuota() {
        if(floatingQuota!=null && floatingQuota.Visible)UpdateFloatingQuota();
    }
    void UpdateFloatingQuota() {
        var agent=lastAgent??orbPreferredAgent;
        var quota=agent=="claude"?claudeQuota:agent=="antigravity"?antigravityQuota:agent=="grok"?grokQuota:agent=="codex"?mobileQuota:null;
        floatingQuota.SetQuota(agent,FloatingQuotaWindow.ReadRemaining(quota,DateTimeOffset.UtcNow));
    }
    void ReadAgentActivity() {
        var window=GetForegroundWindow();
        int processId;
        if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out processId)==0)return;
        string agent=null;
        try {
            using(var process=Process.GetProcessById(processId)) {
                switch(process.ProcessName.ToLowerInvariant()) {
                    case "chatgpt":
                        if(process.MainModule.FileName.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0)agent="codex";
                        break;
                    case "codex": agent="codex"; break;
                    case "claude":
                    case "claude-code": agent="claude"; break;
                    case "antigravity": agent="antigravity"; break;
                    case "grok bot":
                    case "grokbot": agent="grok"; break;
                    case "windowsterminal":
                    case "conhost": {
                        var title=new StringBuilder(256);
                        GetWindowText(window,title,title.Capacity);
                        var text=title.ToString();
                        if(text.IndexOf("Claude Code",StringComparison.OrdinalIgnoreCase)>=0)agent="claude";
                        else if(text.Equals("Codex",StringComparison.OrdinalIgnoreCase) || text.StartsWith("Codex ",StringComparison.OrdinalIgnoreCase))agent="codex";
                        break;
                    }
                }
            }
        } catch(ArgumentException) {return;} catch(InvalidOperationException) {return;}
        catch(System.ComponentModel.Win32Exception) {return;}
        if(agent==null || agent==lastAgent)return;
        lastAgent=agent;
        browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new {type="agentActivity",agent}));
        if(agent=="claude" && claudeQuota!=null && !Equals(claudeQuota["state"],"ready"))QueueClaude(false);
        if(agent=="grok" && grokQuota!=null && !Equals(grokQuota["state"],"ready"))QueueGrok();
    }
    FileSystemWatcher WatchClaude(string folder,string pattern,bool profile,bool recursive=false) {
        if(!Directory.Exists(folder))return null;
        var watcher=new FileSystemWatcher(folder,pattern);
        try {
            watcher.IncludeSubdirectories=recursive;
            watcher.SynchronizingObject=this;
            watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
            FileSystemEventHandler change=(s,e)=>QueueClaude(profile);
            watcher.Changed+=change;watcher.Created+=change;watcher.Deleted+=change;
            watcher.Renamed+=(s,e)=>QueueClaude(profile);
            watcher.Error+=(s,e)=>QueueClaude(profile);
            watcher.EnableRaisingEvents=true;
            return watcher;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        watcher.Dispose();return null;
    }
    void QueueClaude(bool profile) {
        if(IsDisposed || Disposing)return;
        if(profile) {
            var account=claudeReader.Account();
            if(account!=claudeAccount) {
                claudeAccount=account;
                claudeRevision++;
                PublishClaude(ClaudeDesktopQuota.State("syncing"));
            }
        }
        claudePending=true;
        if(claudeDelay.Enabled && !profile)return;
        claudeDelay.Stop();
        claudeDelay.Interval=profile?250:(int)Math.Max(100,2000-(DateTime.UtcNow-claudeLastRead).TotalMilliseconds);
        claudeDelay.Start();
    }
    void PublishClaude(Dictionary<string,object> data) {
        var json=new JavaScriptSerializer().Serialize(data);
        if(claudeJson==json)return;
        claudeQuota=data;claudeJson=json;
        RefreshFloatingQuota();
        browser.CoreWebView2.PostWebMessageAsJson(json);
        UpdateMobileData();
    }
    async Task CheckClaudeCache() {
        if(IsDisposed || Disposing || readingClaude || checkingClaudeCache || claudeDelay.Enabled ||
            claudeQuota==null || (DateTime.UtcNow-claudeLastCheck).TotalSeconds<2)return;
        var state=claudeQuota["state"];
        if(!claudeQuota.ContainsKey("at") && !Equals(state,"openUsage"))return;
        if(Equals(state,"openUsage") && (DateTime.UtcNow-claudeLastRead).TotalSeconds<5)return;
        checkingClaudeCache=true;
        claudeLastCheck=DateTime.UtcNow;
        try {
            if(await Task.Run(()=>claudeReader.CacheChanged()))QueueClaude(false);
        } finally {checkingClaudeCache=false;}
    }
    async Task ReadClaudeQuota() {
        if(IsDisposed || Disposing)return;
        if(readingClaude){claudePending=true;return;}
        readingClaude=true;claudePending=false;
        claudeLastRead=DateTime.UtcNow;
        try {
            if(claudeProfile==null) {
                claudeAccount=claudeReader.Account();
                claudeProfile=WatchClaude(ClaudeDesktopQuota.Folder(),"config.json",true);
            }
            var cacheFolder=ClaudeDesktopQuota.CacheFolder();
            var cacheFilter=ClaudeDesktopQuota.CacheFilter(cacheFolder);
            if(claudeCache==null)claudeCache=WatchClaude(cacheFolder,cacheFilter,false);
            else if(claudeCache.Filter!=cacheFilter)claudeCache.Filter=cacheFilter;
            if(claudeSessions==null)claudeSessions=WatchClaude(Path.Combine(ClaudeDesktopQuota.Folder(),"claude-code-sessions"),"local_*.json",false,true);
            int revision=claudeRevision;
            var data=await Task.Run(()=>claudeReader.Read(revision));
            if(IsDisposed || Disposing || revision!=claudeRevision)return;
            object previousAt,nextAt;
            if(claudeQuota!=null && claudeQuota.TryGetValue("at",out previousAt) && data.TryGetValue("at",out nextAt) &&
                String.CompareOrdinal((string)nextAt,(string)previousAt)<0)return;
            if(claudeQuota!=null && WeeklyQuotaIncreased(claudeQuota,data))QueueClaude(false);
            PublishClaude(data);
            claudeTimer.Stop();claudeTimer.Start();
        } finally {
            readingClaude=false;
            if(claudePending && !claudeDelay.Enabled)QueueClaude(false);
        }
    }
    FileSystemWatcher WatchAntigravity(string folder,string pattern,bool hub) {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".gemini","antigravity",folder);
        if(!Directory.Exists(root))return null;
        var watcher=new FileSystemWatcher(root,pattern);
        try {
            watcher.SynchronizingObject=this;
            watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite;
            FileSystemEventHandler changed=(s,e)=>QueueAntigravity(hub);
            watcher.Created+=changed;watcher.Changed+=changed;watcher.Deleted+=changed;
            watcher.Renamed+=(s,e)=>QueueAntigravity(hub);
            watcher.Error+=(s,e)=>QueueAntigravity(hub);
            watcher.EnableRaisingEvents=true;
            return watcher;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        watcher.Dispose();return null;
    }
    void QueueAntigravity(bool hubChanged) {
        if(IsDisposed || Disposing)return;
        if(hubChanged) {
            antigravityRevision++;
            PublishAntigravity(new Dictionary<string,object>{{"type","antigravity"},{"state","syncing"}});
        }
        antigravityPending=true;
        if(antigravityDelay.Enabled && !hubChanged)return;
        // Database writes can occur per streamed chunk. These trigger a service request,
        // unlike Codex JSONL events which already contain the percentages.
        double wait=5000-(DateTime.UtcNow-antigravityLastRequest).TotalMilliseconds;
        antigravityDelay.Interval=hubChanged?250:(int)Math.Max(100,Math.Min(5000,wait));
        antigravityDelay.Stop();antigravityDelay.Start();
    }
    void PublishAntigravity(Dictionary<string,object> data) {
        antigravityQuota=data;
        RefreshFloatingQuota();
        browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(data));
        UpdateMobileData();
    }
    async Task ReadAntigravityQuota() {
        if(IsDisposed || Disposing)return;
        if(readingAntigravity){antigravityPending=true;return;}
        readingAntigravity=true;antigravityPending=false;
        var revision=antigravityRevision;
        antigravityLastRequest=DateTime.UtcNow;
        try {
            if(antigravitySessions==null)antigravitySessions=WatchAntigravity("conversations","*.db*",false);
            if(antigravityHub==null)antigravityHub=WatchAntigravity("daemon","hub_*.json",true);
            var data=await Task.Run(()=>AntigravityQuota.Read());
            if(IsDisposed || Disposing || revision!=antigravityRevision)return;
            PublishAntigravity(data);
            if(Equals(data["state"],"syncing"))QueueAntigravity(false);
            antigravityTimer.Stop();antigravityTimer.Start();
        } finally {
            readingAntigravity=false;
            if(antigravityPending && !antigravityDelay.Enabled)QueueAntigravity(false);
        }
    }
    FileSystemWatcher WatchGrok(string folder) {
        if(!Directory.Exists(folder))return null;
        var watcher=new FileSystemWatcher(folder,"*.blob");
        try {
            watcher.SynchronizingObject=this;
            watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
            FileSystemEventHandler changed=(s,e)=>QueueGrok();
            watcher.Changed+=changed;watcher.Created+=changed;watcher.Deleted+=changed;
            watcher.Renamed+=(s,e)=>QueueGrok();
            watcher.Error+=(s,e)=>QueueGrok();
            watcher.EnableRaisingEvents=true;
            return watcher;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        watcher.Dispose();return null;
    }
    void QueueGrok() {
        if(IsDisposed || Disposing)return;
        grokPending=true;
        if(grokDelay.Enabled)return;
        grokDelay.Interval=250;
        grokDelay.Stop();grokDelay.Start();
    }
    void PublishGrok(Dictionary<string,object> data) {
        data.Remove("cacheScope");
        grokQuota=data;
        RefreshFloatingQuota();
        browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(data));
        UpdateMobileData();
    }
    async Task ReadGrokQuota() {
        if(IsDisposed || Disposing)return;
        if(readingGrok){grokPending=true;return;}
        readingGrok=true;grokPending=false;
        try {
            if(grokPersistence==null)grokPersistence=WatchGrok(GrokDesktopQuota.PersistenceFolder());
            var data=await Task.Run(()=>GrokDesktopQuota.Read());
            if(IsDisposed || Disposing)return;
            PublishGrok(data);
            grokTimer.Stop();grokTimer.Start();
        } finally {
            readingGrok=false;
            if(grokPending && !grokDelay.Enabled)QueueGrok();
        }
    }
    string CodexHome() {
        var home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        return home;
    }
    void WatchAccount() {
        if(accountWatcher!=null)return;
        var home=CodexHome();
        if(!Directory.Exists(home))return;
        accountWatcher=new FileSystemWatcher(home,"auth.json");
        accountWatcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
        accountWatcher.SynchronizingObject=this;
        accountWatcher.Created+=(s,e)=>AccountChanged();
        accountWatcher.Changed+=(s,e)=>AccountChanged();
        accountWatcher.Deleted+=(s,e)=>AccountChanged();
        accountWatcher.Renamed+=(s,e)=>AccountChanged();
        accountWatcher.Error+=(s,e)=>AccountChanged();
        accountWatcher.EnableRaisingEvents=true;
    }
    void AccountChanged() {
        if(IsDisposed || Disposing)return;
        accountRevision++;
        refreshAfterFetch=false;
        currentQuota=null;
        if(!accountDelay.Enabled)SendQuota(new Dictionary<string,object>{{"state","syncing"}});
        accountDelay.Stop();accountDelay.Start();
    }
    void WatchSessions() {
        var root=Path.Combine(CodexHome(),"sessions");
        if(sessionWatcher!=null || !Directory.Exists(root))return;
        sessionReader=new SessionQuotaReader(root);
        sessionWatcher=new FileSystemWatcher(root,"*.jsonl");
        sessionWatcher.IncludeSubdirectories=true;
        sessionWatcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
        sessionWatcher.SynchronizingObject=this;
        sessionWatcher.Created+=SessionChanged;
        sessionWatcher.Changed+=SessionChanged;
        sessionWatcher.Renamed+=(s,e)=>SessionChanged(s,e);
        sessionWatcher.Error+=async (s,e)=>await UpdateQuota();
        sessionWatcher.EnableRaisingEvents=true;
    }
    void SessionChanged(object sender,FileSystemEventArgs e) {
        if(IsDisposed || Disposing)return;
        changedSessions.Add(e.FullPath);
        ScheduleSessionRead();
    }
    void ScheduleSessionRead() {
        if(currentQuota!=null && currentQuota.ContainsKey("accountKey") && !readingSessions && changedSessions.Count>0)
            sessionDelay.Start();
    }
    static bool WeeklyQuotaIncreased(Dictionary<string,object> previous,Dictionary<string,object> next) {
        object oldWindow,newWindow,oldUsed,newUsed;
        if(!previous.TryGetValue("secondary",out oldWindow) || !next.TryGetValue("secondary",out newWindow))return false;
        var oldValues=oldWindow as Dictionary<string,object>;
        var newValues=newWindow as Dictionary<string,object>;
        if(oldValues==null || newValues==null || !oldValues.TryGetValue("usedPercent",out oldUsed) ||
            !newValues.TryGetValue("usedPercent",out newUsed) || oldUsed==null || newUsed==null)return false;
        return Convert.ToDouble(newUsed)<Convert.ToDouble(oldUsed);
    }
    async Task ReadSessions() {
        if(readingSessions || currentQuota==null || !currentQuota.ContainsKey("accountKey"))return;
        int revision=accountRevision;
        var key=(string)currentQuota["accountKey"];
        var paths=new List<string>(changedSessions).ToArray();
        changedSessions.Clear(); readingSessions=true;
        var after=lastQuotaAt;
        try {
            var delta=await Task.Run(()=>sessionReader.ReadLatest(paths,key,after));
            if(delta==null || revision!=accountRevision || IsDisposed || currentQuota==null ||
                !Object.Equals(key,currentQuota.ContainsKey("accountKey")?currentQuota["accountKey"]:null))return;
            var at=DateTime.Parse((string)delta["at"],null,System.Globalization.DateTimeStyles.RoundtripKind);
            if(at<=lastQuotaAt)return;
            bool refresh=WeeklyQuotaIncreased(currentQuota,delta);
            foreach(var item in delta)currentQuota[item.Key]=item.Value;
            lastQuotaAt=at;
            SendQuota(currentQuota);
            if(refresh) {
                if(fetchingRevision==revision)refreshAfterFetch=true;
                else await UpdateQuota();
            }
        } finally {
            readingSessions=false;
            if(!IsDisposed)ScheduleSessionRead();
        }
    }
    void SendNetwork(string state, Dictionary<string,object> result) {
        if(IsDisposed || Disposing || browser.CoreWebView2==null)return;
        mobileNetwork=result;
        mobileNetworkState=state;
        UpdateMobileData();
        var message=new {type="network",state=state,result=result,at=DateTime.UtcNow.ToString("o")};
        browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(message));
    }
    async Task CheckNetwork() {
        if(checkingNetwork || IsDisposed)return;
        checkingNetwork=true;
        var revision=++networkCheckRevision;
        const string url="https://ip.net.coffee/claude/";
        Dictionary<string,object> result=null;
        Task<Dictionary<string,object>[]> scoreRead=null;
        try {
            SendNetwork("checking",null);
            scoreRead=IppureScores.Read(this,networkEnvironment);
            var script=File.ReadAllText(Path.Combine(Application.StartupPath,"界面","net-read.js"));
            using(var probe=new WebView2 {Dock=DockStyle.Fill,TabStop=false}) {
                Controls.Add(probe); probe.SendToBack();
                await probe.EnsureCoreWebView2Async(networkEnvironment);
                if(IsDisposed)return;
                var core=probe.CoreWebView2;
                core.Settings.IsWebMessageEnabled=false;
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                core.NavigationStarting+=(s,e)=>e.Cancel=e.Uri!=url;
                var loaded=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                core.NavigationCompleted+=(s,e)=>loaded.TrySetResult(e.IsSuccess);
                core.Navigate(url);
                if(await Task.WhenAny(loaded.Task,Task.Delay(30000))!=loaded.Task || !await loaded.Task)
                    throw new IOException("Net.Coffee navigation failed");
                var elapsed=Stopwatch.StartNew();
                var json=new JavaScriptSerializer();
                while(elapsed.ElapsedMilliseconds<40000 && !IsDisposed){
                    var raw=await core.ExecuteScriptAsync(script);
                    var current=json.Deserialize<Dictionary<string,object>>(raw);
                    if(current!=null){
                        result=current;
                        var dns=(Dictionary<string,object>)current["dns"];
                        var udp=(Dictionary<string,object>)current["udp"];
                        if((string)current["ip"]!="" && (string)current["geo"]!="" &&
                            (string)dns["state"]!="" && (string)udp["state"]!="")break;
                    }
                    await Task.Delay(750);
                }
            }
        } catch(Exception) { /* A partial result still identifies the fields the site completed. */ }
        finally {checkingNetwork=false;SendNetwork("done",result);}
        if(scoreRead==null)return;
        var scores=await scoreRead;
        if(revision!=networkCheckRevision || IsDisposed || Disposing || browser.CoreWebView2==null)return;
        browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(IppureScores.Message(result,scores)));
    }
    async Task ReadResetForecast() {
        if(readingResetForecast || IsDisposed || Disposing)return;
        readingResetForecast=true;
        try {
            var fresh=await ResetForecast.Read(this,networkEnvironment);
            var at=DateTime.UtcNow;
            foreach(var pair in fresh)resetForecasts[pair.Key]=Tuple.Create(pair.Value,at);
            if(IsDisposed || Disposing || browser.CoreWebView2==null)return;
            var forecasts=new Dictionary<string,object>();
            foreach(var pair in resetForecasts)
                forecasts[pair.Key]=new {probability=pair.Value.Item1,at=pair.Value.Item2.ToString("o"),stale=!fresh.ContainsKey(pair.Key)};
            var message=new {type="resetForecast",forecasts=forecasts};
            browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(message));
        } finally {readingResetForecast=false;}
    }
    async Task UpdateQuota() {
        int revision=accountRevision;
        if(fetchingRevision==revision || accountDelay.Enabled || IsDisposed)return;
        fetchingRevision=revision;
        var requestedAt=DateTime.UtcNow;
        Dictionary<string,object> data;
        try {WatchSessions();} catch(IOException) {} catch(UnauthorizedAccessException) {}
        try {
            data=await Task.Run(()=>CodexQuota.Read());
        } catch {data=new Dictionary<string,object>{{"state","error"}};}
        if(revision!=accountRevision || IsDisposed)return;
        fetchingRevision=-1;
        if(data.ContainsKey("ok")) {
            if(currentQuota!=null && lastQuotaAt>requestedAt && data.ContainsKey("accountKey") &&
                Object.Equals(data["accountKey"],currentQuota["accountKey"])) {
                foreach(var key in new[]{"at","primary","secondary"})
                    if(currentQuota.ContainsKey(key))data[key]=currentQuota[key];
            } else lastQuotaAt=requestedAt;
            currentQuota=data;
            ScheduleSessionRead();
        } else if(data.ContainsKey("state") && (string)data["state"]=="signedOut")currentQuota=null;
        else if(currentQuota!=null && lastQuotaAt>requestedAt)data=null;
        if(data!=null)SendQuota(data);
        timer.Stop();timer.Start();
        if(refreshAfterFetch) {
            refreshAfterFetch=false;
            await UpdateQuota();
        }
    }
    void SendQuota(Dictionary<string,object> data) {
        if(!IsDisposed && !Disposing && browser.CoreWebView2!=null) {
            mobileQuota=data;
            RefreshFloatingQuota();
            UpdateMobileData();
            browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(data));
        }
    }
    void SetMobileAgentOrder(string value) {
        if(mobileAgentOrder!=null && string.Join(",",mobileAgentOrder)==value)return;
        var order=value.Split(',');
        if(order.Length!=4 || !new HashSet<string>(order).SetEquals(new[]{"codex","claude","antigravity","grok"}))return;
        mobileAgentOrder=order;
        UpdateMobileData();
    }

    void UpdateMobileData() {
        if(preview==null)return;
        object primary=null,secondary=null,state=null,at=null,dns=null,udp=null,ip=null;
        object displayName=null,planType=null,resetCardCount=null,accountKey=null;
        object country=null,geo=null,regionCode=null,ok=null;
        if(mobileQuota!=null) {
            mobileQuota.TryGetValue("primary",out primary); mobileQuota.TryGetValue("secondary",out secondary);
            mobileQuota.TryGetValue("state",out state); mobileQuota.TryGetValue("at",out at);
            mobileQuota.TryGetValue("displayName",out displayName); mobileQuota.TryGetValue("planType",out planType);
            mobileQuota.TryGetValue("resetCardCount",out resetCardCount);
            mobileQuota.TryGetValue("accountKey",out accountKey);
            mobileQuota.TryGetValue("ok",out ok);
        }
        if(mobileNetwork!=null) {
            mobileNetwork.TryGetValue("dns",out dns); mobileNetwork.TryGetValue("udp",out udp); mobileNetwork.TryGetValue("ip",out ip);
            mobileNetwork.TryGetValue("country",out country); mobileNetwork.TryGetValue("geo",out geo);
            mobileNetwork.TryGetValue("regionCode",out regionCode);
        }
        var snapshot=Object.Equals(accountKey,mobileSnapshotKey)?mobileSnapshot:null;
        var data=new {primary,secondary,state,at,ok,displayName,planType,resetCardCount,claude=claudeQuota,antigravity=antigravityQuota,grok=grokQuota,
            snapshot,agentOrder=mobileAgentOrder,dns,udp,ip,country,geo,regionCode,hasExit=ip!=null && Convert.ToString(ip)!="",networkState=mobileNetworkState};
        preview.MobileData=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
    }
}

static class CodexQuota
{
    static bool IsWeekly(Dictionary<string,object> window) {
        object duration;
        return window!=null && window.TryGetValue("windowDurationMins",out duration) && Object.Equals(duration,10080);
    }
    internal static void SetWindows(Dictionary<string,object> data,Dictionary<string,object> primary,Dictionary<string,object> secondary,bool primaryKnown=true) {
        if(secondary==null && IsWeekly(primary)) {
            secondary=primary;
            primary=null;
        }
        // A weekly-only account shows a full dial without a five-hour reset time.
        if(primaryKnown && primary==null && IsWeekly(secondary))primary=new Dictionary<string,object>{{"usedPercent",0}};
        if(primary!=null)data["primary"]=primary;
        if(secondary!=null)data["secondary"]=secondary;
    }
    public static string AccountKey(string id) {
        using(var hash=System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(id)));
    }
    static Dictionary<string,object> Response(Process p,int id,JavaScriptSerializer json) {
        string line;
        while((line=p.StandardOutput.ReadLine())!=null){
            var m=json.Deserialize<Dictionary<string,object>>(line);
            object value;
            if(m.TryGetValue("id",out value)&&Convert.ToInt32(value)==id) {
                if(!m.TryGetValue("result",out value))throw new InvalidDataException();
                return (Dictionary<string,object>)value;
            }
        }
        throw new EndOfStreamException();
    }
    public static Dictionary<string,object> Read() {
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\OpenAI\Codex\bin\codex.exe");
        var start=new ProcessStartInfo(File.Exists(exe)?exe:"codex.exe","app-server --listen stdio://"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8
        };
        using(var p=Process.Start(start))
        using(var timeout=new System.Threading.Timer(_=>{try{p.Kill();}catch{}},null,20000,Timeout.Infinite)){
            try{
                p.BeginErrorReadLine();var json=new JavaScriptSerializer();
                p.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"quota-panel\",\"version\":\"1.0\"},\"capabilities\":{}}}");
                Response(p,1,json);p.StandardInput.WriteLine("{\"method\":\"initialized\",\"params\":{}}");
                p.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}");
                var account=Response(p,2,json);object identity;
                if(!account.TryGetValue("account",out identity) || identity==null)
                    return new Dictionary<string,object>{{"state","signedOut"}};
                p.StandardInput.WriteLine("{\"id\":3,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                var r=Response(p,3,json);object limits=null,buckets;
                if(r.TryGetValue("rateLimitsByLimitId",out buckets) && buckets is Dictionary<string,object>)
                    ((Dictionary<string,object>)buckets).TryGetValue("codex",out limits);
                if(limits==null)r.TryGetValue("rateLimits",out limits);
                var v=limits as Dictionary<string,object>;
                if(v==null || (v.ContainsKey("limitId")&&v["limitId"]!=null&&Convert.ToString(v["limitId"])!="codex"))throw new InvalidDataException();
                var data=new Dictionary<string,object>{{"ok",true},{"at",DateTime.UtcNow.ToString("o")}};
                object id;
                if(r.TryGetValue("accountId",out id) && !String.IsNullOrWhiteSpace(id as string)){
                    data["accountKey"]=AccountKey((string)id);
                }
                object credits, count;
                if(r.TryGetValue("rateLimitResetCredits",out credits) && credits is Dictionary<string,object> &&
                    ((Dictionary<string,object>)credits).TryGetValue("availableCount",out count))
                    data["resetCardCount"]=count;
                object primary,secondary,plan;
                v.TryGetValue("primary",out primary);
                v.TryGetValue("secondary",out secondary);
                SetWindows(data,primary as Dictionary<string,object>,secondary as Dictionary<string,object>);
                if(v.TryGetValue("planType",out plan))data["planType"]=plan;
                return data;
            } finally {p.StandardInput.Close();if(!p.WaitForExit(700))p.Kill();}
        }
    }
}
