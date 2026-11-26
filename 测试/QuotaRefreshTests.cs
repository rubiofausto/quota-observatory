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
        Console.WriteLine("Quota refresh checks passed");
    }
    static void Check(MethodInfo method,Dictionary<string,object> oldValue,Dictionary<string,object> newValue,bool expected) {
        if((bool)method.Invoke(null,new object[]{oldValue,newValue})!=expected)throw new Exception("Unexpected refresh decision");
    }
}
