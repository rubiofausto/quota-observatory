using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class IppureScores
{
    const string PurityScript=@"(() => {
        try {
            const info=JSON.parse(document.body.innerText);
            return typeof info.ip==='string' ? {ip:info.ip,score:info.fraudScore} : null;
        } catch { return null; }
    })()";
    const string EnvironmentScript=@"(() => {
        const gauge=document.querySelector('#score-gauge[data-band]:not([data-scanning])');
        if(!gauge || !/^(low|medium|high)$/.test(gauge.dataset.band))return null;
        const value=gauge.querySelector('#score-value')?.textContent.trim();
        return /^\d{1,3}$/.test(value) ? {score:Number(value)} : null;
    })()";

    internal static Task<Dictionary<string,object>[]> Read(Control host, CoreWebView2Environment environment) {
        return Task.WhenAll(
            PublicPageProbe.Read(host,environment,"https://my.ippure.com/v1/info",PurityScript),
            ReadEnvironment(host,environment.UserDataFolder+"-IppureEnvironment"));
    }

    static async Task<Dictionary<string,object>> ReadEnvironment(Control host, string profile) {
        try {
            // The environment score depends on the browser language, so this probe has its own profile.
            var options=new CoreWebView2EnvironmentOptions {Language="en-US"};
            var environment=await CoreWebView2Environment.CreateAsync(null,profile,options);
            if(host.IsDisposed || host.Disposing)return null;
            return await PublicPageProbe.Read(host,environment,"https://ippure.com/claude",EnvironmentScript);
        } catch(Exception) { return null; }
    }

    static IPAddress Address(Dictionary<string,object> data) {
        object value;
        IPAddress address;
        return data!=null && data.TryGetValue("ip",out value) && IPAddress.TryParse(value as string,out address) ? address : null;
    }

    static int? Score(Dictionary<string,object> data) {
        object value;
        if(data==null || !data.TryGetValue("score",out value) || !(value is int))return null;
        int score=(int)value;
        return score>=0 && score<=100 ? (int?)score : null;
    }

    internal static object Message(Dictionary<string,object> exit, Dictionary<string,object>[] scores) {
        var exitIp=Address(exit);
        var purityIp=Address(scores[0]);
        bool comparable=exitIp!=null && purityIp!=null;
        bool sameExit=comparable && exitIp.Equals(purityIp);
        return new {type="networkScores", purity=sameExit?Score(scores[0]):null,
            purityState=exitIp==null?"noExit":comparable && !sameExit?"differentExit":null,
            environment=Score(scores[1])};
    }
}
