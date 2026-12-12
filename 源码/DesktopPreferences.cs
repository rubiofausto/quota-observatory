using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed class DesktopPreferences
{
    public bool lan {get;set;}
    public bool matches {get;set;}
    public bool network {get;set;}
    public string monitor {get;set;}
    public bool mainlandWarning {get;set;}

    static readonly string FileName=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaPanel","preferences.json");

    internal static DesktopPreferences Load() {
        try {
            if(File.Exists(FileName))
                return new JavaScriptSerializer().Deserialize<DesktopPreferences>(File.ReadAllText(FileName)) ?? new DesktopPreferences();
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
          catch(ArgumentException) {} catch(InvalidOperationException) {}
        return new DesktopPreferences();
    }

    internal string Script(LanPreview preview) {
        object aliases=null;
        try {
            var file=Path.Combine(Path.GetDirectoryName(FileName),"account-aliases.json");
            if(File.Exists(file))aliases=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
          catch(ArgumentException) {} catch(InvalidOperationException) {}
        var options=new {lan,matches,network,mainlandWarning,aliases,matchNames=MatchNotice.EnglishNames,version=PortableUpdate.Current,url=preview==null?null:preview.Url};
        return "window.quotaOptions="+new JavaScriptSerializer().Serialize(options)+";\n";
    }

    internal bool Save(string json,IWin32Window owner) {
        var serializer=new JavaScriptSerializer();
        var next=serializer.Deserialize<DesktopPreferences>(json);
        if(next==null)return false;
        if(next.lan && !lan && MessageBox.Show(owner,
            Program.Tr("同一子网中的其他设备无需密码就能查看主副账号显示名、额度、设备电量和网络检测结果。仅在可信的家庭网络中开启。确定开启吗？",
                "Devices on this subnet can see account names, quotas, battery levels and network results without a password. Only use this on a trusted home network. Enable access?"),
            Program.Tr("开启 iPhone / iPad 看板","Enable iPhone / iPad dashboard"),MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
            return false;
        next.monitor=monitor;
        next.mainlandWarning=mainlandWarning;
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        string temp=FileName+".tmp";
        File.WriteAllText(temp,serializer.Serialize(next),Encoding.UTF8);
        if(File.Exists(FileName))File.Replace(temp,FileName,null);
        else File.Move(temp,FileName);
        return true;
    }
}