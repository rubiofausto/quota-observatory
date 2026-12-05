using System;
using System.Collections.Generic;
using System.Reflection;

static class QuotaRefreshTests
{
    static Dictionary<string,object> Quota(object used) {
        return new Dictionary<string,object>{{"secondary",new Dictionary<string,object>{{"usedPercent",used}}}};
    }
    static void Main() {
        var method=typeof(PanelWindow).GetMethod("WeeklyQuotaIncreased",BindingFlags.Static|BindingFlags.NonPublic);
        if(method==null)throw new Exception("Weekly quota increase does not trigger a refresh");
        Check(method,Quota(100),Quota(5),true);
        Check(method,Quota(50),Quota(60),false);
        Check(method,Quota(50),Quota(50),false);
        Check(method,new Dictionary<string,object>(),Quota(5),false);
        Check(method,Quota(50),new Dictionary<string,object>(),false);
        CheckCodexWindows();
        Console.WriteLine("Quota refresh checks passed");
    }
    static void CheckCodexWindows() {
        var shortWindow=new Dictionary<string,object>{{"usedPercent",30},{"windowDurationMins",300}};
        var weekly=new Dictionary<string,object>{{"usedPercent",1},{"windowDurationMins",10080},{"resetsAt",1797086674}};
        foreach(bool weeklyInPrimary in new[]{true,false}) {
            var data=new Dictionary<string,object>();
            CodexQuota.SetWindows(data,weeklyInPrimary?weekly:null,weeklyInPrimary?null:weekly);
            var primary=(Dictionary<string,object>)data["primary"];
            if(!Object.Equals(primary["usedPercent"],0) || primary.ContainsKey("resetsAt") || !Object.Equals(data["secondary"],weekly))
                throw new Exception("Weekly-only Codex account must show a full dial and its actual weekly window");
        }
        var regular=new Dictionary<string,object>();
        CodexQuota.SetWindows(regular,shortWindow,weekly);
        if(!Object.Equals(regular["primary"],shortWindow) || !Object.Equals(regular["secondary"],weekly))
            throw new Exception("Codex account with two limits must retain both windows");
        var partial=new Dictionary<string,object>();
        CodexQuota.SetWindows(partial,null,weekly,false);
        if(partial.ContainsKey("primary") || !Object.Equals(partial["secondary"],weekly))
            throw new Exception("A partial Codex session with no primary field must not replace the dial");
    }
    static void Check(MethodInfo method,Dictionary<string,object> oldValue,Dictionary<string,object> newValue,bool expected) {
        if((bool)method.Invoke(null,new object[]{oldValue,newValue})!=expected)throw new Exception("Unexpected refresh decision");
    }
}
