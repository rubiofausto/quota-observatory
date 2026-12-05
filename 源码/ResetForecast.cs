using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class ResetForecast
{
    const string Url="https://www.usagereset.com/zh";
    const string ReadScript=@"(() => {
        const text=(document.body?.innerText || '').replace(/\s+/g,' ');
        const agents={'Codex':'codex','Claude Code':'claude','Grok Build':'grok','Antigravity':'antigravity'};
        const forecasts={};
        const conflicts=new Set();
        for(const match of text.matchAll(/\b(Codex|Claude Code|Grok Build|Antigravity)\s*(\d{1,3})\s*%/g)){
            const agent=agents[match[1]], value=Number(match[2]);
            if(value>100 || (agent in forecasts && forecasts[agent]!==value))conflicts.add(agent);
            forecasts[agent]=value;
        }
        if(Object.keys(forecasts).length<2)return null;
        for(const agent of conflicts)delete forecasts[agent];
        return Object.keys(forecasts).length ? forecasts : null;
    })()";

    internal static async Task<Dictionary<string,int>> Read(Control host, CoreWebView2Environment environment) {
        var data=await PublicPageProbe.Read(host,environment,Url,ReadScript);
        var probabilities=new Dictionary<string,int>();
        if(data!=null)foreach(var pair in data) {
            if(pair.Value is int && (int)pair.Value>=0 && (int)pair.Value<=100)
                probabilities[pair.Key]=(int)pair.Value;
        }
        return probabilities;
    }
}
