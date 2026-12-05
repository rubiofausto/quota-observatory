using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

sealed class LanPreview : IDisposable
{
    const int Port = 18080;
    readonly TcpListener listener;
    readonly byte[] address;
    readonly byte[] mask;
    readonly string host;
    readonly byte[] tabletPage;
    readonly byte[] mobilePage;
    readonly string mobileRevision;
    readonly byte[] appIcon;
    readonly byte[] panelCss, panelScript, lanCss, lanScript;
    public volatile byte[] MobileData;

    LanPreview(UnicastIPAddressInformation local) {
        address=local.Address.GetAddressBytes();
        mask=local.IPv4Mask.GetAddressBytes();
        host=local.Address+":"+Port;
        var ui=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"界面");
        var mobileHtml=File.ReadAllText(Path.Combine(ui,"mobile.html"),Encoding.UTF8);
        using(var sha=SHA256.Create()) {
            var digest=sha.ComputeHash(Encoding.UTF8.GetBytes(mobileHtml));
            mobileRevision=BitConverter.ToString(digest,0,8).Replace("-","").ToLowerInvariant();
        }
        mobilePage=Encoding.UTF8.GetBytes(mobileHtml.Replace("data-mobile-revision=\"\"",
            "data-mobile-revision=\""+mobileRevision+"\""));
        var html=File.ReadAllText(Path.Combine(ui,"index.html"),Encoding.UTF8);
        tabletPage=Encoding.UTF8.GetBytes(html.Replace("<script defer src=\"desktop-exit.js\"></script>","").Replace("</head>",
            "<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">"+
            "<meta name=\"apple-mobile-web-app-status-bar-style\" content=\"black\">"+
            "<link rel=\"apple-touch-icon\" href=\"/app-icon.png\">"+
            "<link rel=\"stylesheet\" href=\"lan-panel.css\"><script defer src=\"lan-panel.js\"></script></head>")
            .Replace("<body>","<body class=\"lan-panel\">"));
        appIcon=File.ReadAllBytes(Path.Combine(ui,"app-icon.png"));
        panelCss=File.ReadAllBytes(Path.Combine(ui,"panel.css"));
        panelScript=File.ReadAllBytes(Path.Combine(ui,"panel.js"));
        lanCss=File.ReadAllBytes(Path.Combine(ui,"lan-panel.css"));
        lanScript=File.ReadAllBytes(Path.Combine(ui,"lan-panel.js"));
        listener=new TcpListener(local.Address,Port);
        listener.ExclusiveAddressUse=true;
        listener.Start(8);
        Task.Run((Action)Serve);
    }

    public static LanPreview TryStart() {
        try {
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                if(adapter.OperationalStatus!=OperationalStatus.Up)continue;
                var properties=adapter.GetIPProperties();
                foreach(var gateway in properties.GatewayAddresses) {
                    if(gateway.Address.AddressFamily!=AddressFamily.InterNetwork || gateway.Address.Equals(IPAddress.Any))continue;
                    foreach(var local in properties.UnicastAddresses) {
                        if(local.Address.AddressFamily!=AddressFamily.InterNetwork)continue;
                        var ip=local.Address.GetAddressBytes();
                        if(ip[0]==10 || (ip[0]==172 && ip[1]>=16 && ip[1]<=31) || (ip[0]==192 && ip[1]==168))
                            return new LanPreview(local);
                    }
                }
            }
        } catch(IOException) {} catch(SocketException) {} catch(NetworkInformationException) {}
        return null;
    }

    void Serve() {
        try {
            while(true) {
                using(var client=listener.AcceptTcpClient()) {
                    try {ServeClient(client);}
                    catch(IOException) {} catch(SocketException) {}
                }
            }
        } catch(SocketException) {} catch(InvalidOperationException) {}
    }

    void ServeClient(TcpClient client) {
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
        bool isPhone=false;
        for(int i=1;i<lines.Length;i++) {
            if(lines[i].StartsWith("Host:",StringComparison.OrdinalIgnoreCase))
                validHost=lines[i].Substring(5).Trim()==host;
            if(lines[i].StartsWith("User-Agent:",StringComparison.OrdinalIgnoreCase) && lines[i].IndexOf("iPhone",StringComparison.OrdinalIgnoreCase)>=0)
                isPhone=true;
        }
        var request=lines[0].Split(' ');
        if(!validHost || request.Length!=3) {
            Send(stream,"400 Bad Request","text/plain",null);
            return;
        }
        if(request[0]!="GET") {Send(stream,"400 Bad Request","text/plain",null);return;}
        switch(request[1].Split('?')[0]) {
            case "/": Send(stream,"200 OK","text/html; charset=utf-8",isPhone?mobilePage:tabletPage); break;
            case "/app-icon.png": Send(stream,"200 OK","image/png",appIcon); break;
            case "/panel.css": Send(stream,"200 OK","text/css; charset=utf-8",panelCss); break;
            case "/panel.js": Send(stream,"200 OK","text/javascript; charset=utf-8",panelScript); break;
            case "/lan-panel.css": Send(stream,"200 OK","text/css; charset=utf-8",lanCss); break;
            case "/lan-panel.js": Send(stream,"200 OK","text/javascript; charset=utf-8",lanScript); break;
            case "/mobile-data":
                var data=MobileData;
                Send(stream,data==null?"503 Service Unavailable":"200 OK","application/json; charset=utf-8",data,mobileRevision);
                break;
            default: Send(stream,"404 Not Found","text/plain",null); break;
        }
    }

    static void Send(NetworkStream stream,string status,string type,byte[] body,string mobileRevision=null) {
        var headers=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+type+
            "\r\nContent-Length: "+(body==null?0:body.Length)+"\r\nCache-Control: no-store\r\n"+
            (mobileRevision==null?"":"X-Quota-Mobile-Revision: "+mobileRevision+"\r\n")+"Connection: close\r\n\r\n");
        stream.Write(headers,0,headers.Length);
        if(body!=null)stream.Write(body,0,body.Length);
    }

    public void Dispose() {listener.Stop();}
}
