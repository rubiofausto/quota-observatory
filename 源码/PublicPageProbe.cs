using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class PublicPageProbe
{
    internal static async Task<Dictionary<string,object>> Read(Control host, CoreWebView2Environment environment, string url, string script) {
        try {
            using(var probe=new WebView2 {Dock=DockStyle.Fill,TabStop=false}) {
                host.Controls.Add(probe); probe.SendToBack();
                await probe.EnsureCoreWebView2Async(environment);
                if(host.IsDisposed || host.Disposing)return null;
                var core=probe.CoreWebView2;
                core.Settings.IsWebMessageEnabled=false;
                core.Settings.AreDefaultScriptDialogsEnabled=false;
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                core.NavigationStarting+=(s,e)=>e.Cancel=e.Uri!=url;
                var loaded=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                core.NavigationCompleted+=(s,e)=>loaded.TrySetResult(e.IsSuccess);
                var timeout=Task.Delay(20000);
                core.NavigateWithWebResourceRequest(environment.CreateWebResourceRequest(url,"GET",null,"Cache-Control: no-cache\r\n"));
                if(await Task.WhenAny(loaded.Task,timeout)!=loaded.Task || !await loaded.Task)return null;
                var json=new JavaScriptSerializer();
                while(!timeout.IsCompleted && !host.IsDisposed && !host.Disposing) {
                    var read=core.ExecuteScriptAsync(script);
                    if(await Task.WhenAny(read,timeout)!=read)return null;
                    var result=json.Deserialize<Dictionary<string,object>>(await read);
                    if(result!=null)return result;
                    await Task.Delay(400);
                }
            }
        } catch(Exception) { /* A failed public page read leaves the result unavailable. */ }
        return null;
    }
}
