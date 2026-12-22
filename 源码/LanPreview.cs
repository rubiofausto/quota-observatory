using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class LanPreview : IDisposable
{
    const int Port = 18080;
    readonly TcpListener listener;
    volatile bool stopped;
    readonly byte[] address;
    readonly byte[] mask;
    readonly string host;
    internal string Url { get { return "http://"+host; } }
    readonly byte[] tabletPage;
    readonly byte[] enhancedTabletPage;
    readonly Dictionary<string,Tuple<string,byte[]>> tabletAssets;
    readonly TabletReading batteryData;
    readonly Action requestMatchRefresh;
    public volatile byte[] TabletData;
    public volatile byte[] MatchData;
    readonly byte[] mobilePage;
    readonly string mobileRevision;
    readonly string tabletRevision;
    readonly byte[] appIcon;
    readonly byte[] panelCss, panelScript, quotaDisplayScript, matchCss, matchScript, lanCss, lanScript;
    public volatile byte[] MobileData;

    LanPreview(IPAddress local,IPAddress subnetMask,Action requestMatchRefresh,DesktopPreferences preferences) {
        address=local.GetAddressBytes();
        mask=subnetMask.GetAddressBytes();
        host=local+":"+Port;
        this.requestMatchRefresh=requestMatchRefresh;
        var ui=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"界面");
        var mobileHtml=File.ReadAllText(Path.Combine(ui,"mobile.html"),Encoding.UTF8);
        var quotaDisplay=File.ReadAllText(Path.Combine(ui,"quota-display.js"),Encoding.UTF8);
        quotaDisplayScript=Encoding.UTF8.GetBytes(quotaDisplay);
        using(var sha=SHA256.Create()) {
            var digest=sha.ComputeHash(Encoding.UTF8.GetBytes(mobileHtml+quotaDisplay));
            mobileRevision=BitConverter.ToString(digest,0,8).Replace("-","").ToLowerInvariant();
        }
        mobilePage=Encoding.UTF8.GetBytes(mobileHtml.Replace("data-mobile-revision=\"\"",
            "data-mobile-revision=\""+mobileRevision+"\""));
        appIcon=File.ReadAllBytes(Path.Combine(ui,"app-icon.png"));
        panelCss=File.ReadAllBytes(Path.Combine(ui,"panel.css"));
        panelScript=File.ReadAllBytes(Path.Combine(ui,"panel.js"));
        matchCss=File.ReadAllBytes(Path.Combine(ui,"match-schedule.css"));
        matchScript=File.ReadAllBytes(Path.Combine(ui,"match-schedule.js"));
        lanCss=File.ReadAllBytes(Path.Combine(ui,"lan-panel.css"));
        lanScript=File.ReadAllBytes(Path.Combine(ui,"lan-panel.js"));
        tabletAssets=new Dictionary<string,Tuple<string,byte[]>> {
            {"/tablet/language.js",Tuple.Create("text/javascript; charset=utf-8",File.ReadAllBytes(Path.Combine(ui,"language.js")))},
            {"/tablet/device-battery.js",Asset("TabletBattery.js","text/javascript; charset=utf-8")},
            {"/tablet/device-battery.css",Asset("TabletBattery.css","text/css; charset=utf-8")},
            {"/tablet/devices/deathadder-v2-x.png",Asset("TabletBattery.mouse.png","image/png")},
            {"/tablet/devices/logitech-pro-x-superlight-2.png",Asset("TabletBattery.logitech.png","image/png")},
            {"/tablet/devices/mchose-k99-v2.png",Asset("TabletBattery.keyboard.png","image/png")}
        };
        var html=File.ReadAllText(Path.Combine(ui,"index.html"),Encoding.UTF8);
        var flags=new {matches=preferences.matches,network=preferences.network,mainlandWarning=preferences.mainlandWarning,matchNames=MatchNotice.EnglishNames};
        html=html.Replace("</head>","<script>window.quotaOptions="+new JavaScriptSerializer().Serialize(flags)+";</script></head>");
        using(var sha=SHA256.Create()) {
            using(var ms=new MemoryStream()) {
                var parts=new[]{
                    Encoding.UTF8.GetBytes(html), panelCss, panelScript, quotaDisplayScript,
                    matchCss, matchScript, lanCss, lanScript,
                    tabletAssets["/tablet/language.js"].Item2,
                    tabletAssets["/tablet/device-battery.js"].Item2,
                    tabletAssets["/tablet/device-battery.css"].Item2
                };
                foreach(var part in parts) ms.Write(part,0,part.Length);
                var digest=sha.ComputeHash(ms.ToArray());
                tabletRevision=BitConverter.ToString(digest,0,8).Replace("-","").ToLowerInvariant();
            }
        }
        var v="?v="+tabletRevision;
        var tabletHtml=html.Replace("<script defer src=\"desktop-exit.js\"></script>","")
            .Replace("<script defer src=\"language.js\"></script>","");
        tabletHtml=Regex.Replace(tabletHtml,
            @"(?<attr>\b(?:href|src)="")(?<path>(?!https?:|data:|//)[^""?]+\.(?:css|js))(?:\?[^""]*)?(?<end>"")",
            "${attr}${path}"+v+"${end}",
            RegexOptions.IgnoreCase);
        tabletHtml=tabletHtml
            .Replace("</head>",
                "<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">"+
                "<meta name=\"apple-mobile-web-app-status-bar-style\" content=\"black\">"+
                "<link rel=\"apple-touch-icon\" href=\"/app-icon.png\">"+
                "<link rel=\"stylesheet\" href=\"lan-panel.css"+v+"\"><script defer src=\"lan-panel.js"+v+"\"></script></head>")
            .Replace("<body>","<body class=\"lan-panel\">");
        tabletPage=Encoding.UTF8.GetBytes(tabletHtml);
        enhancedTabletPage=Encoding.UTF8.GetBytes(tabletHtml
            .Replace("<body class=\"lan-panel\">","<body class=\"lan-panel tablet-tabs\" data-tablet-revision=\""+tabletRevision+"\">")
            // Bind translated labels after the tablet navigation has been created.
            .Replace("</head>","<script defer src=\"/tablet/device-battery.js"+v+"\"></script>"+
                "<script defer src=\"/tablet/language.js"+v+"\"></script></head>"));
        listener=new TcpListener(local,Port);
        listener.ExclusiveAddressUse=true;
        listener.Start(8);
        batteryData=new TabletReading(TimeSpan.FromSeconds(25),ReadBattery);
        Task.Run((Action)Serve);
    }

    // 可供手机访问的本机局域网地址和子网掩码。
    static List<Tuple<IPAddress,IPAddress>> LocalAddresses() {
        var result=new List<Tuple<IPAddress,IPAddress>>();
        foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
            if(adapter.OperationalStatus!=OperationalStatus.Up)continue;
            var properties=adapter.GetIPProperties();
            foreach(var gateway in properties.GatewayAddresses) {
                if(gateway.Address.AddressFamily!=AddressFamily.InterNetwork || gateway.Address.Equals(IPAddress.Any))continue;
                foreach(var local in properties.UnicastAddresses) {
                    if(local.Address.AddressFamily!=AddressFamily.InterNetwork)continue;
                    var ip=local.Address.GetAddressBytes();
                    if(ip[0]==10 || (ip[0]==172 && ip[1]>=16 && ip[1]<=31) || (ip[0]==192 && ip[1]==168))
                        result.Add(Tuple.Create(local.Address,local.IPv4Mask));
                }
            }
        }
        return result;
    }

    public static LanPreview TryStart(Action requestMatchRefresh,DesktopPreferences preferences) {
        try {
            foreach(var local in LocalAddresses())
                return new LanPreview(local.Item1,local.Item2,requestMatchRefresh,preferences);
        } catch(IOException) {} catch(SocketException) {} catch(NetworkInformationException) {}
        return null;
    }

    // 地址还在、端口还能连上才算可用；断网、换 IP 后由主窗口重新启动。
    internal bool Reachable() {
        try {
            var local=new IPAddress(address);
            if(!LocalAddresses().Exists(item=>item.Item1.Equals(local)))return false;
            using(var client=new TcpClient())
                return client.ConnectAsync(local,Port).Wait(1000);
        } catch(AggregateException) {} catch(SocketException) {} catch(NetworkInformationException) {}
        return false;
    }

    void Serve() {
        while(!stopped) {
            try { AcceptClient(listener.AcceptTcpClient()); }
            catch(SocketException) { if(!stopped)Thread.Sleep(200); }
            catch(InvalidOperationException) { return; }
        }
    }

    async void AcceptClient(TcpClient client) {
        using(client) {
            try {await ServeClient(client);}
            catch(IOException) {} catch(SocketException) {} catch(InvalidOperationException) {}
        }
    }

    async Task ServeClient(TcpClient client) {
        var remote=((IPEndPoint)client.Client.RemoteEndPoint).Address.GetAddressBytes();
        for(int i=0;i<address.Length;i++) {
            if((remote[i]&mask[i])!=(address[i]&mask[i]))return;
        }
        client.ReceiveTimeout=1500;
        client.SendTimeout=1500;
        var stream=client.GetStream();
        var buffer=new byte[8192];
        var elapsed=Stopwatch.StartNew();
        int count=0;
        string headers=null;
        while(count<buffer.Length && elapsed.ElapsedMilliseconds<1500) {
            var read=stream.Read(buffer,count,buffer.Length-count);
            if(read==0)return;
            count+=read;
            var received=Encoding.ASCII.GetString(buffer,0,count);
            int end=received.IndexOf("\r\n\r\n",StringComparison.Ordinal);
            if(end>=0){headers=received.Substring(0,end);break;}
        }
        if(headers==null)return;
        var lines=headers.Split(new[]{"\r\n"},StringSplitOptions.None);
        bool validHost=false;
        bool isPhone=false, otherPhone=false;
        for(int i=1;i<lines.Length;i++) {
            if(lines[i].StartsWith("Host:",StringComparison.OrdinalIgnoreCase))
                validHost=lines[i].Substring(5).Trim()==host;
            if(lines[i].StartsWith("User-Agent:",StringComparison.OrdinalIgnoreCase)) {
                var agent=lines[i];
                isPhone=ContainsAgent(agent,"iPhone");
                otherPhone=ContainsAgent(agent,"iPod") || ContainsAgent(agent,"Windows Phone") ||
                    ContainsAgent(agent,"Android") && ContainsAgent(agent,"Mobile");
            }
        }
        var request=lines[0].Split(' ');
        if(!validHost || request.Length!=3) {
            Send(stream,"400 Bad Request","text/plain",null);
            return;
        }
        if(request[0]!="GET") {Send(stream,"400 Bad Request","text/plain",null);return;}
        string path=request[1].Split('?')[0];
        bool tabletEnabled=!isPhone && !otherPhone;
        if(tabletEnabled && path.StartsWith("/tablet/",StringComparison.Ordinal)) {
            await ServeTablet(stream,path);
            return;
        }
        switch(path) {
            case "/": Send(stream,"200 OK","text/html; charset=utf-8",isPhone?mobilePage:tabletEnabled?enhancedTabletPage:tabletPage); break;
            case "/app-icon.png": Send(stream,"200 OK","image/png",appIcon); break;
            case "/panel.css": Send(stream,"200 OK","text/css; charset=utf-8",panelCss); break;
            case "/panel.js": Send(stream,"200 OK","text/javascript; charset=utf-8",panelScript); break;
            case "/quota-display.js": Send(stream,"200 OK","text/javascript; charset=utf-8",quotaDisplayScript); break;
            case "/match-schedule.css": Send(stream,"200 OK","text/css; charset=utf-8",matchCss); break;
            case "/match-schedule.js": Send(stream,"200 OK","text/javascript; charset=utf-8",matchScript); break;
            case "/lan-panel.css": Send(stream,"200 OK","text/css; charset=utf-8",lanCss); break;
            case "/lan-panel.js": Send(stream,"200 OK","text/javascript; charset=utf-8",lanScript); break;
            case "/mobile-data":
                var data=MobileData;
                Send(stream,data==null?"503 Service Unavailable":"200 OK","application/json; charset=utf-8",data,mobileRevision);
                break;
            default: Send(stream,"404 Not Found","text/plain",null); break;
        }
    }

    static bool ContainsAgent(string agent,string text) {
        return agent.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
    }

    async Task ServeTablet(NetworkStream stream,string path) {
        Tuple<string,byte[]> asset;
        if(tabletAssets.TryGetValue(path,out asset)) {
            Send(stream,"200 OK",asset.Item1,asset.Item2);
            return;
        }
        byte[] data;
        string extra="";
        switch(path) {
            case "/tablet/data":
                data=TabletData;
                extra="X-Quota-Tablet-Revision: "+tabletRevision+"\r\n";
                break;
            case "/tablet/battery": data=await batteryData.Read(); break;
            case "/tablet/matches":
                if(requestMatchRefresh==null) { Send(stream,"404 Not Found","text/plain",null); return; }
                requestMatchRefresh();
                data=MatchData;
                break;
            default: Send(stream,"404 Not Found","text/plain",null); return;
        }
        Send(stream,data==null?"503 Service Unavailable":"200 OK","application/json; charset=utf-8",data,null,extra);
    }

    static Tuple<string,byte[]> Asset(string resource,string contentType) {
        using(var source=typeof(LanPreview).Assembly.GetManifestResourceStream(resource))
        using(var buffer=new MemoryStream()) {
            source.CopyTo(buffer);
            return Tuple.Create(contentType,buffer.ToArray());
        }
    }

    static async Task<byte[]> ReadBattery() {
        List<DeviceBatteryRow> devices=null;
        try { devices=await DeviceBattery.Read(); }
        catch(Exception error) { Debug.WriteLine(error); }
        return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new {devices,failed=devices==null}));
    }

    sealed class TabletReading
    {
        readonly TimeSpan interval;
        readonly Func<Task<byte[]>> fetch;
        Task<byte[]> reading;
        DateTime started;

        internal TabletReading(TimeSpan interval,Func<Task<byte[]>> fetch) {
            this.interval=interval;
            this.fetch=fetch;
        }

        internal Task<byte[]> Read() {
            var now=DateTime.UtcNow;
            if(reading==null || reading.IsCompleted && now-started>=interval) {
                started=now;
                reading=Task.Run(fetch);
            }
            return reading;
        }
    }

    static void Send(NetworkStream stream,string status,string type,byte[] body,string mobileRevision=null,string extraHeaders="") {
        var headers=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+type+
            "\r\nContent-Length: "+(body==null?0:body.Length)+"\r\nCache-Control: no-store, no-cache, must-revalidate\r\nPragma: no-cache\r\nExpires: 0\r\n"+
            (mobileRevision==null?"":"X-Quota-Mobile-Revision: "+mobileRevision+"\r\n")+extraHeaders+"Connection: close\r\n\r\n");
        stream.Write(headers,0,headers.Length);
        if(body!=null)stream.Write(body,0,body.Length);
    }

    public void Dispose() {stopped=true;listener.Stop();}
}
