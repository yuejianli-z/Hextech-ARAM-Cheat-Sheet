"""Run with python -m tests.check_b5 on Windows. No live assistant or changes to process permissions."""
from pathlib import Path
import subprocess as sp, tempfile
src=Path("desktop/RuneDesktop.cs").read_text("utf-8-sig")
league=Path("desktop/LeagueAutoStart.cs").read_text("utf-8-sig")
skin=Path("desktop/RuneSkin.cs").read_text("utf-8-sig")
def block(source,left,right):
    begin=source.index(left)
    return source[begin:source.index(right,begin)]
body=block(src,"    static bool StillRunning(","    async Task StartAssistant(")
status=block(skin,"    static readonly string[] AccessStages","    static string Context(")
code=r"""
using System;
using System.Text;
using System.IO;
using System.Threading;
using System.ComponentModel;
using System.Runtime.InteropServices;
class Probe {
    static int calls,closed;
    static string mode;
    static DateTime written = DateTime.UtcNow;
    static class File {
        public static bool Exists(string path) {
            if(path.EndsWith("STOP"))return mode=="stop";
            return mode!="absent";
        }
        public static DateTime GetLastWriteTimeUtc(string path) {return written;}
        public static string ReadAllText(string path) {
            if(mode=="read" || (mode=="transient" && calls++==0))throw new UnauthorizedAccessException();
            return mode=="changed" && calls>0 ? "234":"123";
        }
    }
    static class LeagueAutoStart {
        struct ProcessEntry {public uint size,pid;public string image;}
        static IntPtr CreateToolhelp32Snapshot(uint flags,uint pid){return new IntPtr(2);}
        static bool CloseHandle(IntPtr h){return true;}
        static bool Process32FirstW(IntPtr h,ref ProcessEntry e){
            e.pid=321;e.image="other.exe";return true;
        }
        static bool Process32NextW(IntPtr h,ref ProcessEntry e){
            if(e.pid==123 || mode=="denied")return false;
            e.pid=123;
            e.image=mode=="deniedForeign"?"System":mode=="time"?"PYTHONW.EXE":mode=="stop"?"python.exe":null;
            return true;
        }
""" + block(league,"    internal static bool SnapshotExcludesSupervisor","    internal static bool ReadLeagueProcesses") + r"""
    }
    static class Native {public static void CloseHandle(IntPtr h){closed++;}}
    static IntPtr OpenProcess(uint rights,bool inherit,int pid) {
        if(rights!=0x1000 || inherit || pid!=123)throw new Exception("rights");
        calls++;
        if(mode=="stop" || mode.StartsWith("denied")) throw new Win32Exception(5);
        return new IntPtr(1);
    }
    static bool GetExitCodeProcess(IntPtr h,out uint code) {
        code=mode=="exited"?0u:259u;return true;
    }
    static bool GetProcessTimes(IntPtr h,out long c,out long e,out long k,out long u) {
        if(mode=="time")throw new Win32Exception(5);
        e=k=u=0;c=written.ToFileTimeUtc()+(mode=="reused"?1:-1);return true;
    }
    static bool QueryFullProcessImageNameW(IntPtr h,uint f,StringBuilder path,ref uint len) {
        path.Append(mode=="foreign"?@"C:\other.exe":@"C:\test\runtime\python\python.exe");return true;
    }
    static int WindowsCode(Exception ex){return ex is Win32Exception?((Win32Exception)ex).NativeErrorCode:ex.HResult&65535;}
    public static void Main() {
        foreach(string test in new[]{"absent","exited","reused","changed","foreign","read","denied","deniedForeign","deniedUnknown","time","stop","valid","transient"}){
            mode=test;calls=closed=0;
            int old;
            string result;
            try {result=PreviousForStart(@"C:\test\assistant.pid",out old)?"old":"none";}
            catch(Exception e){if(WindowsCode(e)!=5) throw;result="blocked";}
            string expected=(mode=="valid" || mode=="transient")?"old":
                (mode=="denied" || mode=="deniedUnknown" || mode=="time" || mode=="read" || mode=="stop")?"blocked":"none";
            if(result!=expected || (mode=="stop" && calls!=1) || (mode=="denied" && calls!=4) ||
              (mode=="time" && closed!=4))throw new Exception(mode);
            Console.WriteLine(test+" "+result);
        }
        foreach(string stage in AccessStages)
            if(!IssueName("B"+AccessCode(stage)).Contains(stage))throw new Exception(stage);
        if(IssueName("B5Z")!=null || IssueName("B5")==null)throw new Exception("history");
        Console.WriteLine("8 stages and history passed");
    }
"""
with tempfile.TemporaryDirectory(dir="tests") as folder:
    p=Path(folder)
    (p/"test.cs").write_text(code+body+status+"}",encoding="utf-8")
    sp.run([r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe","/nologo","/codepage:65001","/out:"+str(p/"test.exe"),str(p/"test.cs")],check=True)
    sp.run([str(p/"test.exe")],check=True)

    import ctypes, os, sys
    from unittest.mock import patch
    sys.path.insert(0,str(Path('src').resolve()))
    import launch
    assert launch._snapshot_image(os.getpid()).lower()==Path(sys.executable).name.lower()
    lock=p/"assistant.pid"
    lock.write_text("123")
    for image in ("System","OTHER.exe","python.exe","PYTHONW.EXE","python",None,""," "*3,"x"*259):
        with patch.object(launch,"_process_identity",side_effect=ctypes.WinError(5)), patch.object(launch,"_snapshot_image",return_value=image):
            try:
                assert launch.running_assistant(lock) is None
                assert image in ("System","OTHER.exe")
            except OSError as error:
                assert error.winerror==5 and image not in ("System","OTHER.exe")
            assert lock.read_text()=="123"
    with patch.object(launch,"_process_identity",side_effect=ctypes.WinError(32)), patch.object(launch,"_snapshot_image") as snap:
        try:
            launch.running_assistant(lock)
            raise AssertionError("sharing violation swallowed")
        except OSError as error:
            assert error.winerror==32 and not snap.called
    print("Python live snapshot and access-denied checks passed")
