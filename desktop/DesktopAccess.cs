using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

// Only an interactive, already installed desktop can initiate a Windows consent
// request. The login watcher stays at normal integrity. Never change UAC policy.
internal static class DesktopAccess {
    internal const string Confirmed = "--authorized-desktop";
    internal enum Consent { None, Cancelled, Failed }
    internal static bool TrayHint { get; private set; }
    internal static int FailureCode { get; private set; }
    internal static Consent Outcome { get; private set; }
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetTokenInformation(IntPtr token,int kind,out int value,int size,out int used);
    internal static bool IsAdministrator(WindowsIdentity me) {
        return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
    }
    internal static bool Elevated() {
        using (var identity=WindowsIdentity.GetCurrent()) return IsAdministrator(identity);
    }
    internal static bool Accept(string[] args) {
        if (args.Length!=1 && (args.Length!=3 || args[1]!=LeagueAutoStart.ClientArgument)) return false;
        using (var me=WindowsIdentity.GetCurrent())
            return args[0]==Confirmed && IsAdministrator(me) && LeagueAutoStart.IsManagedDesktop;
    }
    internal static bool ShouldRequest(bool managed,bool probe,bool rollback,bool high,bool tokenRead,int kind) {
        return managed && !probe && !rollback && !high && tokenRead && kind==3;
    }
    internal static ProcessStartInfo Command(string installed, int clientPid) {
        if (clientPid<0) throw new ArgumentOutOfRangeException("clientPid");
        string arg=Confirmed;
        if (clientPid>0) arg+=" "+LeagueAutoStart.ClientArgument+" "+clientPid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new ProcessStartInfo(installed,arg) {
            WorkingDirectory=Path.GetDirectoryName(installed),UseShellExecute=true,Verb="runas"
        };
    }
    internal static bool CanEnter() {
        if (Elevated()) return true;
        Program.Log("desktop access denied: no elevated token, no recommendation workers started");
        return false;
    }
    internal static bool Request(LeagueAutoStart.ClientLifetime client,string showName) {
        TrayHint=false;
        if (Outcome!=Consent.None) return false;
        try {
            bool probe=!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOL_PROBE"));
            using (var me=WindowsIdentity.GetCurrent()) {
                bool high=IsAdministrator(me);
                int kind,used;
                bool read=GetTokenInformation(me.Token,18,out kind,4,out used);
                if (!ShouldRequest(LeagueAutoStart.IsManagedDesktop,probe,Program.RolledBack,high,read && used==4,kind))
                    return false;
            }
            if (client!=null && showName!=null) {
                try {
                    using (EventWaitHandle.OpenExisting(showName+".linked."+client.Pid,
                        System.Security.AccessControl.EventWaitHandleRights.Synchronize)) return true;
                } catch (WaitHandleCannotBeOpenedException) {}
                  catch (UnauthorizedAccessException) { return true; }
            }
            if (client==null && showName!=null) {
                try { using (var existing=EventWaitHandle.OpenExisting(showName)) if(existing.Set()) return true; }
                catch (WaitHandleCannotBeOpenedException) {}
                catch (UnauthorizedAccessException) {
                    // No need for another UAC prompt when the resident window owns the session.
                    TrayHint=true;
                    Program.Log("desktop already open: activate from the tray");
                    return true;
                }
            }
            bool first;
            using (var gate=new Mutex(false,@"Local\HaiDou.DesktopConsent.v1",out first)) {
                if (!first || UpgradeHandoff.InProgress || (client!=null && client.WaitOne(0))) return true;
                // Only launch our installed image, never a file or command from
                // preferences, incoming flags, a game process or an update URL.
                string path=LeagueAutoStart.CheckedDesktopPath();
                using (var image=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using (var launched=Process.Start(Command(path,client==null?0:client.Pid))) {
                    if (launched==null) throw new IOException("Windows 未返回助手进程");
                    Program.Log("desktop consent: launched pid="+launched.Id);
                    return true;
                }
            }
        } catch (Exception e) {
            var win=e as Win32Exception;
            FailureCode=win!=null ? win.NativeErrorCode : (e.HResult & 0xffff0000L)==0x80070000L ? e.HResult&65535 : 0;
            Outcome=win!=null && win.NativeErrorCode==1223 ? Consent.Cancelled : Consent.Failed;
            Program.Log("desktop consent: "+Outcome+" "+(win==null?e.GetType().Name:win.NativeErrorCode.ToString()));
            return false;
        }
    }
}

internal static partial class LeagueAutoStart {
    internal static string CheckedDesktopPath() {
        if (!IsManagedDesktop || NewerInstalled()) throw new InvalidOperationException();
        CheckAppFolder(Path.GetDirectoryName(Path.GetDirectoryName(AppDir)));
        CheckAppFolder(Path.GetDirectoryName(AppDir));
        CheckAppFolder(AppDir);
        CheckAppFolder(Installed);
        return Installed;
    }
}