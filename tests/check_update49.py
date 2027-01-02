"""Windows offline checks for launch timing, security blocks and rollback reports."""
from tests.check_registration47 import CS, DESKTOP, csc, refs
from pathlib import Path
import tempfile, subprocess
code=r"""
using System;
using System.IO;
using System.Threading;
using System.ComponentModel;
internal sealed partial class LeagueSkin {
    static void Check(bool ok) {if(!ok) throw new Exception("check failed");}
    static string Line(string code,int minutes) {
        return new string('0',19)+" diagnostics "+code+" v1 "+DateTimeOffset.Now.AddMinutes(minutes).ToString("o")+" 0.2.49 10.0.26200.0 x64 A -";
    }
    [STAThread] static void Main() {
        foreach(int n in new[]{32,33,5,225,226}) {
            int calls=0;
            try {
                int count=LeagueAutoStart.WithFileRetry<int>(delegate{
                    if(++calls==1)throw new IOException("test",unchecked((int)0x80070000)|n);
                    return calls;
                },CancellationToken.None);
                Check(count==2 && (n==32 || n==33));
            } catch(IOException) {Check(calls==1 && n!=32 && n!=33);}
        }
        var cancel=new CancellationTokenSource();
        cancel.Cancel();
        try {LeagueAutoStart.WithFileRetry<int>(()=>0,cancel.Token); Check(false);} catch(OperationCanceledException){}
        foreach(int n in new[]{225,226}) {
            Check(AssistantWindow.UpgradeFailureText(new Win32Exception(n)).Contains("拦截"));
            foreach(string prefix in new[]{"S","B"})Check(IssueName(prefix+n).Contains("安全软件"));
        }
        Check(AssistantWindow.UpgradeFailureText(new Win32Exception(1223)).Contains("取消"));
        Check(AssistantWindow.UpgradeFailureText(new IOException("新版预检失败。")).Contains("预检"));
        foreach(string f in new[]{"exit-22","exit-23","start-32","start-33"})Check(AssistantWindow.RetryUpgradeStart(f));
        foreach(string f in new[]{"exit-21","start-5A","start-225","exit-226",null})Check(!AssistantWindow.RetryUpgradeStart(f));
        File.WriteAllLines("desktop.log",new[]{Line("B5A",-1),Line("U06",0)});
        Check(LastReport(".",true).Code=="B5A");
        Check(LastReport(".").Code=="U06");
        File.WriteAllLines("desktop.log",new[]{Line("S225",-9),Line("U06",0)});
        Check(LastReport(".",true)==null);
        Console.WriteLine("file sharing, cancellation, protection, startup and rollback passed");
    }
}
"""
with tempfile.TemporaryDirectory(dir="tests") as t:
    p=Path(t).resolve()
    (p/"test.cs").write_text(code,encoding="utf-8")
    subprocess.run(csc+["/main:LeagueSkin","/out:"+str(p/"test.exe")]+["/r:"+x for x in refs]+[str(DESKTOP/(x+".cs")) for x in CS]+[str(p/"test.cs")],check=True)
    subprocess.run([str(p/"test.exe")],cwd=p,check=True,timeout=12)
