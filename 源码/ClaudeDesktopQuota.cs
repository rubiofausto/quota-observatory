using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

static class ClaudeDesktopQuota
{
    static bool IsName(string value, string names) {
        return Regex.IsMatch(value, "^(?:" + names + ")$", RegexOptions.IgnoreCase);
    }

    static Dictionary<string,object> ReadWindow(List<string> lines, string heading, DateTime now) {
        int start=lines.FindIndex(line=>IsName(line,heading));
        if(start<0)return null;
        double? used=null;
        string resetLabel=null;
        for(int i=start+1;i<lines.Count;i++) {
            string line=lines[i];
            if(IsName(line,"Current session|当前会话|目前的工作階段|Weekly limits?|每周限[制额]|每週限[制額]|All models|所有模型|全部模型|(?:Fable|Opus|Sonnet).*|.*(?:only|专用|專用)|Usage credits|Extra usage|额外用量|額外用量"))break;
            var pct=Regex.Match(line,@"^(?:已(?:使用|用)\s*)?(\d+(?:\.\d+)?)\s*[%％](?:\s*(?:used|已使用|已用))?$",RegexOptions.IgnoreCase);
            if(pct.Success && !used.HasValue)used=Double.Parse(pct.Groups[1].Value,CultureInfo.InvariantCulture);
            if(resetLabel==null && Regex.IsMatch(line,"reset|重置|重設",RegexOptions.IgnoreCase))resetLabel=line;
        }
        if(!used.HasValue || used>100)return null;
        var result=new Dictionary<string,object>{{"usedPercent",used.Value}};
        if(resetLabel!=null) {
            result["resetLabel"]=resetLabel;
            var relative=Regex.Match(resetLabel,@"(?:resets? in\s*|(?:将于|将在|還有|还剩|剩余|剩餘|^))((?:\d+\s*(?:days?|hours?|hrs?|minutes?|mins?|[dhm]|天|小时|小時|分钟|分鐘|分)\s*[,，]?\s*)+)(?:后|後|内|內|$)",RegexOptions.IgnoreCase);
            if(relative.Success) {
                double minutes=0;
                foreach(Match part in Regex.Matches(relative.Groups[1].Value,@"(\d+)\s*(\D+?)(?=\s*[,，]?\s*\d|$)")) {
                    string unit=part.Groups[2].Value.Trim().ToLowerInvariant();
                    double count;
                    if(!Double.TryParse(part.Groups[1].Value,out count) || count>10080)return result;
                    minutes+=count*(unit.StartsWith("d") || unit=="天"?1440:unit.StartsWith("h") || unit.StartsWith("小")?60:1);
                }
                result["resetsAt"]=new DateTimeOffset(now).ToUnixTimeSeconds()+(long)(minutes*60);
            } else {
                var weekly=Regex.Match(resetLabel,@"\b(sun|mon|tue|wed|thu|fri|sat)[a-z]*\b[\s,]*(?:at\s*)?(\d{1,2}:\d{2}\s*(?:am|pm)?)",RegexOptions.IgnoreCase);
                DateTime clock;
                if(weekly.Success && DateTime.TryParse(weekly.Groups[2].Value,CultureInfo.InvariantCulture,DateTimeStyles.NoCurrentDateDefault,out clock)) {
                    int day=Array.IndexOf(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames,
                        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(weekly.Groups[1].Value.ToLowerInvariant()));
                    var local=now.ToLocalTime();
                    var next=local.Date.AddDays((day-(int)local.DayOfWeek+7)%7).Add(clock.TimeOfDay);
                    if(next<=local)next=next.AddDays(7);
                    result["resetsAt"]=new DateTimeOffset(next).ToUnixTimeSeconds();
                }
            }
        }
        return result;
    }

    static Dictionary<string,object> FromUsagePage(AutomationElement window) {
        var headings=new[]{"Plan usage limits","套餐使用限额","套餐用量限制","套餐使用限制","套餐用量限额","计划用量限制","计划使用限额","方案用量限制","方案使用限制","方案使用上限"};
        var names=Array.ConvertAll(headings,h=>(Condition)new PropertyCondition(AutomationElement.NameProperty,h,PropertyConditionFlags.IgnoreCase));
        if(window.FindFirst(TreeScope.Descendants,new OrCondition(names))==null)return null;
        var controls=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.HeaderItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ProgressBar));
        var lines=new List<string>();
        foreach(AutomationElement item in window.FindAll(TreeScope.Descendants,controls)) {
            string name=(item.Current.Name ?? "").Trim();
            if(name.Length>0 && name.Length<180)lines.Add(name);
            object pattern;
            if(item.Current.ControlType==ControlType.ProgressBar && item.TryGetCurrentPattern(RangeValuePattern.Pattern,out pattern)) {
                var range=((RangeValuePattern)pattern).Current;
                if(range.Minimum==0 && range.Maximum==100)lines.Add(range.Value.ToString(CultureInfo.InvariantCulture)+"%");
            }
        }
        int section=lines.FindIndex(line=>Array.Exists(headings,h=>String.Equals(h,line,StringComparison.OrdinalIgnoreCase)));
        if(section>=0)lines.RemoveRange(0,section+1);
        var now=DateTime.UtcNow;
        var primary=ReadWindow(lines,"Current session|当前会话|目前的工作階段",now);
        var secondary=ReadWindow(lines,"All models|所有模型|全部模型",now) ??
            ReadWindow(lines,"Weekly limits?|每周限[制额]|每週限[制額]",now);
        if(primary==null && secondary==null)return null;
        return new Dictionary<string,object>{{"type","claude"},{"state","ready"},{"at",now.ToString("o")},{"primary",primary},{"secondary",secondary}};
    }

    public static Dictionary<string,object> Read() {
        bool hasWindow=false;
        foreach(var process in Process.GetProcessesByName("Claude"))using(process) {
            try {
                var handle=process.MainWindowHandle;
                if(handle==IntPtr.Zero)continue;
                hasWindow=true;
                var data=FromUsagePage(AutomationElement.FromHandle(handle));
                if(data!=null)return data;
            } catch(ElementNotAvailableException) {} catch(InvalidOperationException) {} catch(COMException) {}
              catch(System.ComponentModel.Win32Exception) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
        }
        return new Dictionary<string,object>{{"type","claude"},{"state",hasWindow?"openUsage":"waiting"}};
    }
}
