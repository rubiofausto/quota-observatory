using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class PortableUpdate
{
    internal const string Current="0.5.2";
    const string Repo="rubiofausto/quota-observatory";
    const string Package="quota-observatory-win-x64.zip";
    const string ProgramFile="余量观测台.exe";
    const int Limit=32*1024*1024;

    sealed class Release {
        public string tag_name {get;set;}
        public bool draft {get;set;}
        public Asset[] assets {get;set;}
    }
    internal sealed class Asset {
        public string name {get;set;}
        public string digest {get;set;}
        public string browser_download_url {get;set;}
        internal Version version;
    }

    // Include published test builds. GitHub's "latest" endpoint excludes them.
    internal static Asset Find(string json) {
        var best=new Version(Current);
        Asset result=null;
        foreach(var release in new JavaScriptSerializer().Deserialize<Release[]>(json)) {
            Version version;
            if(release.draft || release.assets==null || !Regex.IsMatch(release.tag_name??"",@"^v\d+\.\d+\.\d+$") ||
               !Version.TryParse(release.tag_name.Substring(1),out version) || version<=best)continue;
            var url="https://github.com/"+Repo+"/releases/download/"+release.tag_name+"/"+Package;
            var asset=release.assets.FirstOrDefault(a=>a.name==Package && a.browser_download_url==url);
            if(asset==null || !Regex.IsMatch(asset.digest??"",@"^sha256:[a-fA-F0-9]{64}$"))
                throw new InvalidDataException();
            asset.version=best=version;
            result=asset;
        }
        return result;
    }

    static HttpClient NewClient() {
        var client=new HttpClient(new HttpClientHandler {UseCookies=false,SslProtocols=System.Security.Authentication.SslProtocols.Tls12});
        client.Timeout=TimeSpan.FromSeconds(45);
        client.MaxResponseContentBufferSize=Limit;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Quota-Observatory/"+Current);
        return client;
    }

    static Task<string> Releases(HttpClient client) {
        return client.GetStringAsync("https://api.github.com/repos/"+Repo+"/releases?per_page=30");
    }

    // 只查有没有新版，不下载。没有新版返回 null，查询失败抛异常。
    internal static async Task<string> NewerVersion() {
        using(var client=NewClient()) {
            var asset=Find(await Releases(client));
            return asset==null?null:asset.version.ToString();
        }
    }

    internal static async Task Check(Form owner,Action<string,bool> status) {
        try {
            using(var client=NewClient()) {
                var json=await Releases(client);
                if(owner.IsDisposed)return;
                var asset=Find(json);
                if(asset==null) {status("已是最新版本",false);return;}
                status("发现新版本 v"+asset.version,false);
                if(MessageBox.Show(owner,Program.Tr("从 GitHub 下载 v"+asset.version+" 并重启？可能包含测试版。会先备份原文件，保留本机设置。",
                    "Download v"+asset.version+" from GitHub and restart? This may be a beta. Current files will be backed up and local settings kept."),
                    Program.Tr("余量观测台更新","Quota Observatory update"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                status("正在下载并校验…",true);
                var data=await client.GetByteArrayAsync(asset.browser_download_url);
                if(owner.IsDisposed)return;
                Apply(data,asset.digest,Application.StartupPath,Restart);
            }
        } catch(HttpRequestException) { status("无法访问公开发布页，请稍后再试。",false); }
          catch(TaskCanceledException) { status("连接超时，请稍后再试。",false); }
          catch(InvalidDataException) { status("更新包校验失败，已取消。",false); }
          catch(Exception) { status("更新失败，请检查目录权限或手动下载。",false); }
    }

    internal static void Restart() {
        var start=new ProcessStartInfo(Application.ExecutablePath,"--wait "+Process.GetCurrentProcess().Id) {
            UseShellExecute=false,WorkingDirectory=Application.StartupPath
        };
        using(var child=Process.Start(start)) {
            if(child==null)throw new IOException();
        }
        Application.Exit();
    }

    static readonly string[] Required={ProgramFile,"WebView2Loader.dll","Microsoft.Web.WebView2.Core.dll",
        "Microsoft.Web.WebView2.WinForms.dll","libzstd.dll","界面/index.html","界面/panel.js","界面/panel.css",
        "界面/language.js","界面/desktop-options.js","界面/device-battery.js","界面/mobile.html","界面/quota-display.js","LICENSE"};

    internal static void Apply(byte[] data,string digest,string root,Action restart) {
        using(var sha=SHA256.Create()) {
            var hash="sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
            if(!hash.Equals(digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        }
        using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)) {
            var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            long total=0;
            foreach(var entry in zip.Entries) {
                string name=entry.FullName;
                if(!Required.Contains(name) && name!="README.md" && name!="WebView2-LICENSE.txt" && name!="Zstandard-LICENSE.txt" &&
                   !Regex.IsMatch(name,@"\A界面/(?:devices/|orbs/)?[a-zA-Z0-9_-]+\.(?:js|css|html|png|webp)\z"))
                    throw new InvalidDataException();
                if(files.ContainsKey(name) || entry.Length<=0 || entry.Length>Limit || (total+=entry.Length)>Limit)
                    throw new InvalidDataException();
                var dir=root;
                var parts=name.Split('/');
                foreach(string part in parts.Take(parts.Length-1)) {
                    dir=Path.Combine(dir,part);
                    if(Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                        throw new InvalidDataException();
                }
                files.Add(name,entry);
            }
            if(!Required.All(files.ContainsKey))throw new InvalidDataException();
            var backup=Path.Combine(root,"备份-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            var changed=new Stack<string>();
            try {
                foreach(var item in files.OrderBy(pair=>pair.Key==ProgramFile)) {
                    var target=Path.Combine(root,item.Key);
                    var previous=Path.Combine(backup,item.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if(File.Exists(target)) {
                        if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                        using(var sha=SHA256.Create())
                        using(var existing=File.OpenRead(target))
                        using(var incoming=item.Value.Open())
                            if(sha.ComputeHash(existing).SequenceEqual(sha.ComputeHash(incoming)))continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(previous));
                        File.Move(target,previous);
                    }
                    changed.Push(item.Key);
                    using(var input=item.Value.Open())
                    using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                }
                restart();
            } catch {
                foreach(var name in changed) {
                    var target=Path.Combine(root,name);
                    var previous=Path.Combine(backup,name);
                    if(File.Exists(target))File.Delete(target);
                    if(File.Exists(previous))File.Move(previous,target);
                }
                throw;
            }
        }
    }
}