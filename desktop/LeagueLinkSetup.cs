using System.Collections.Generic;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

internal static partial class LeagueAutoStart {
    const string LinkSource = "LOLHextechAssistant.LeagueLink.v2";
    const string LinkMutex = @"Local\LOLHextechAssistant.LeagueLink.v2";
    const string LinkStop = @"Local\LOLHextechAssistant.LeagueLink.Stop.v2";
    const string LinkTarget = "LinkExecutable", LinkImage = "LinkClientImage";
    const string MainFile = "海克斯符文助手.exe", LinkFile = "海克斯助手游戏联动.exe";
    static string LinkName { get { return "LOLHextechAssistant.LeagueLink." + UserSid; } }
    static string AppDir { get {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LOLHextechAssistant", "app", FileVersionInfo.GetVersionInfo(Executable).ProductVersion);
    } }
    static string Installed { get { return Path.Combine(AppDir,MainFile); } }
    static string Helper { get { return Path.Combine(AppDir,LinkFile); } }
    static Stream EmbeddedLink() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("Rune.league.link"); }
    static bool Packaged { get { using (var stream=EmbeddedLink()) return stream!=null; } }

    static string Hash(Stream stream) {
        using (var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(stream));
    }
    // Reuse an exact copy. A name or a version is not proof of ownership.
    static void CheckCopy(string path,string expected) {
        if (ManagedRetirement.CopyHash(path)!=expected)
            throw new InvalidDataException("安装目录中已有不同的 "+Path.GetFileName(path)+"，已保留原文件。");
    }
    static string InstallFile(Stream source,string path) {
        string hash=Hash(source);
        if (File.Exists(path)) {
            CheckCopy(path,hash);
            return hash;
        }
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool created=false;
        try {
            source.Position=0;
            using (var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                created=true;
                source.CopyTo(file);
            }
            if (ManagedRetirement.CopyHash(temp)!=hash) throw new IOException("本地副本校验失败。");
            // Never overwrite a destination that appeared while copying.
            File.Move(temp,path);
            created=false;
            return hash;
        } finally { if (created && File.Exists(temp)) File.Delete(temp); }
    }
    static void InstallFiles(bool manualCopy=false) {
        StandaloneBundle.VerifyForInstall();
        using (ManagedRetirement.PinInstallDirectory(AppDir,true)) {
            string desktopHash=null,linkHash;
            if (!SamePath(Executable,Installed)) {
                if (File.Exists(Helper)) using (var link=EmbeddedLink()) CheckCopy(Helper,Hash(link));
                using (var source=File.OpenRead(Executable)) desktopHash=InstallFile(source,Installed);
            }
            using (var stream=EmbeddedLink()) linkHash=InstallFile(stream,Helper);
            if (manualCopy && desktopHash!=null) ManagedRetirement.RecordCopy(AppDir,desktopHash,linkHash);
        }
    }
    const string ShortcutName = "海斗小抄";
    const string DesktopCreated = "DesktopShortcutCreated";
    const string LegacyDescription = "海克斯符文助手 · 随游戏启动设置";

    static bool OwnedShortcut(dynamic link,string description,string installed) {
        // A matching filename alone does not establish ownership. Leave customized
        // links, foreign targets and links to a newer installation untouched.
        string target=(string)link.TargetPath;
        if ((string)link.Description!=description || String.IsNullOrEmpty(target)
            || !String.IsNullOrEmpty((string)link.Arguments) || !String.IsNullOrEmpty((string)link.Hotkey)
            || (int)link.WindowStyle!=1) return false;
        string icon=(string)link.IconLocation;
        if (!String.IsNullOrEmpty(icon) && icon!=",0") return false;
        string dir=Path.GetDirectoryName(target), current=Path.GetDirectoryName(installed);
        Version prior,version;
        return SamePath(Path.GetFileName(target),MainFile)
            && SamePath(dir,(string)link.WorkingDirectory)
            && SamePath(Path.GetDirectoryName(dir),Path.GetDirectoryName(current))
            && Version.TryParse(Path.GetFileName(dir),out prior)
            && Version.TryParse(Path.GetFileName(current),out version) && prior<=version;
    }
    static void UpdateShortcut(string folder,string installed,bool desktop,bool create) {
        if (String.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        string path=Path.Combine(folder,ShortcutName+".lnk");
        bool exists=File.Exists(path);
        if (Directory.Exists(path) || (!exists && !create)) return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        if (!exists && !desktop) {
            string legacy=Path.Combine(folder,"海克斯符文助手.lnk");
            if (File.Exists(legacy) && (File.GetAttributes(legacy)&FileAttributes.ReparsePoint)==0
                && OwnedShortcut(shell.CreateShortcut(legacy),LegacyDescription,installed)) {
                File.Move(legacy,path);
                exists=true;
            }
        }
        if (exists && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return;
        string temp=exists ? null : Path.Combine(folder,Guid.NewGuid().ToString("N")+".lnk");
        try {
            dynamic link=shell.CreateShortcut(temp??path);
            if (exists) {
                if (!OwnedShortcut(link,ShortcutName,installed)
                    && (desktop || !OwnedShortcut(link,LegacyDescription,installed))) return;
                if (SamePath((string)link.TargetPath,installed) && (string)link.Description==ShortcutName) return;
            }
            link.TargetPath=installed;
            link.WorkingDirectory=Path.GetDirectoryName(installed);
            link.Description=ShortcutName;
            link.Save();
            // A file created by another program in the meantime wins the name.
            if (temp!=null) File.Move(temp,path);
        } finally { if (temp!=null && File.Exists(temp)) File.Delete(temp); }
    }
    static void UpdateShortcuts(bool manual) {
        // Both entries launch the installed copy directly, independently of the login task.
        string failed="";
        try { UpdateShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Installed,false,true); }
        catch (Exception) { failed="开始菜单"; }
        try {
            string folder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            using (var key=Registry.CurrentUser.CreateSubKey(PreferenceKey)) {
                // If the player removed the desktop icon, do not recreate it on updates.
                bool create=manual && key.GetValue(DesktopCreated)==null;
                UpdateShortcut(folder,Installed,true,create);
                if (create && !String.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder,ShortcutName+".lnk")))
                    key.SetValue(DesktopCreated,1,RegistryValueKind.DWord);
            }
        } catch (Exception) { failed+=(failed.Length==0 ? "" : "、")+"桌面"; }
        // Finish both attempts. A committed login task must stay successful.
        if (failed.Length!=0) {
            string detail=failed+"快捷方式状态未能确认，请从新版程序直接启动。";
            if (manual) throw new IOException(detail);
            Program.Log("shortcut update: "+detail);
        }
    }
    internal static bool OpenInstalled() {
        if (!Packaged) return false;
        using (var guard=new Mutex(false,SettingsMutex)) {
            if (!Enter(guard,10000)) throw new IOException("另一份助手正在更新。");
            try {
                // Returning false here starts this executable. Do not silently run an
                // old download or execute a target taken from a writable registry key.
                if (NewerInstalled()) throw new OlderPackageException();
                if (SamePath(Executable,Installed)) return false;
                InstallFiles(true);
            } finally { guard.ReleaseMutex(); }
        }
        using (var p=Process.Start(new ProcessStartInfo(Installed) { WorkingDirectory=AppDir, UseShellExecute=false }))
            return p!=null;
    }
    internal sealed class OlderPackageException : InvalidOperationException {
        internal OlderPackageException() : base("本机已有更新版本，请打开新版「海斗小抄」。") {}
    }
    internal static void RefreshManualShortcuts() {
        if (Packaged && SamePath(Executable,Installed) && !NewerInstalled()) UpdateShortcuts(true);
    }
    static string LinkPath() {
        using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey))
            return key==null ? null : key.GetValue(LinkTarget) as string;
    }
    internal static Version LinkedVersion() {
        string path=LinkPath();
        if (String.IsNullOrEmpty(path) || !Path.IsPathRooted(path)) return null;
        string app=Path.Combine(Path.GetDirectoryName(path),MainFile);
        Version linked;
        return File.Exists(app) && Version.TryParse(FileVersionInfo.GetVersionInfo(app).ProductVersion,out linked) ? linked : null;
    }
    // A disabled or removed login task can still point at an older version.
    // Its identity is part of listener validation and must not be advanced
    // merely because a newer, manually launched desktop was verified.
    const string VerifiedDesktop = "VerifiedDesktopVersion";
    static bool NewerInstalled() {
        Version linked=LinkedVersion(), current;
        if (!Version.TryParse(FileVersionInfo.GetVersionInfo(Executable).ProductVersion,out current)) return false;
        if (linked!=null && linked>current) return true;
        string label;
        using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey))
            label=key==null ? null : key.GetValue(VerifiedDesktop,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        Version verified;
        if (!Version.TryParse(label,out verified) || verified<=current || verified.ToString()!=label) return false;
        // Only a version number is persisted. Never start a path from this value.
        var directory=Path.Combine(Path.GetDirectoryName(AppDir),label);
        var desktop=Path.Combine(directory,MainFile);
        try {
            return File.Exists(desktop) && (File.GetAttributes(directory)&FileAttributes.ReparsePoint)==0
                && (File.GetAttributes(desktop)&FileAttributes.ReparsePoint)==0
                && FileVersionInfo.GetVersionInfo(desktop).ProductVersion==label;
        } catch (FileNotFoundException) { return false; }
          catch (DirectoryNotFoundException) { return false; }
    }
    // A first launch has already prepared its runtime. A duplicate with a
    // different owner never entered that path. Prepare before recording the
    // version or handing off, without holding the user's settings lock.
    static bool IsOldAssistantLink(string previous) {
        if (String.IsNullOrWhiteSpace(previous) || !Path.IsPathRooted(previous)) return false;
        string dir=Path.GetDirectoryName(previous);
        if (String.IsNullOrEmpty(dir)) return false;
        string label=Path.GetFileName(dir);
        Version was,now;
        if (!Version.TryParse(label,out was) || was.Build<0 || was.Revision>=0 || was.ToString()!=label
                || !Version.TryParse(Path.GetFileName(AppDir),out now) || was>=now) return false;
        return String.Equals(previous,Path.Combine(Path.GetDirectoryName(AppDir),label,LinkFile),StringComparison.OrdinalIgnoreCase);
    }
    // Keep the opt-out. A pointer to an old verified installation without a
    // corresponding task would otherwise block retirement AND uninstallation.
    static void ForgetDisabledLink(RegistryKey key) {
        string previous=key.GetValue(LinkTarget,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        if (!IsOldAssistantLink(previous)) return;
        if (LoginTask(Scheduler().GetFolder("\\"))==null && !MutexExists(LinkMutex))
            key.DeleteValue(LinkTarget,false);
    }
    internal static void ConfirmInstalled(bool duplicate=false) {
        if (!Packaged) return;
        if (!SamePath(Executable,Installed)) {
            if (duplicate) throw new IOException("新版未能从安装目录启动。请检查磁盘可用空间，再从新版程序重试。");
            return;
        }
        if (duplicate) StandaloneBundle.Ensure();
        using (var guard=new Mutex(false,SettingsMutex)) {
            if (!Enter(guard,10000)) throw new IOException("另一份助手正在更新。");
            try {
                if (NewerInstalled()) throw new OlderPackageException();
                var label=Path.GetFileName(AppDir);
                Version current;
                if (!Version.TryParse(label,out current) || current.ToString()!=label) return;
                if (duplicate) StandaloneBundle.VerifyForInstall();
                using (var key=Registry.CurrentUser.CreateSubKey(PreferenceKey)) {
                    if (!Object.Equals(key.GetValue(VerifiedDesktop),label)) key.SetValue(VerifiedDesktop,label);
                    if (ReadLaunchChoice()==LaunchChoice.Disabled) {
                        try { ForgetDisabledLink(key); }
                        catch(Exception e) { Program.Log("disabled link retained: "+e.Message); }
                    }
                }
            } finally { guard.ReleaseMutex(); }
        }
    }
    static dynamic LoginTask(dynamic folder) {
        try {
            dynamic task=folder.GetTask(LinkName);
            if ((string)task.Definition.RegistrationInfo.Source!=LinkSource)
                throw new InvalidOperationException("同名启动项属于其他程序，未替换。");
            return task;
        } catch (FileNotFoundException) { return null; }
          catch (COMException ex) { if (ex.HResult==unchecked((int)0x80070002)) return null; throw; }
    }
    static bool ActiveLogin(dynamic task) {
        if (task==null || !(bool)task.Enabled) return false;
        dynamic d=task.Definition;
        return (int)d.Triggers.Count==1 && (int)d.Triggers[1].Type==9 && (bool)d.Triggers[1].Enabled;
    }
    static bool ValidAction(dynamic task,string path) {
        dynamic d=task.Definition;
        return (int)d.Actions.Count==1 && (int)d.Actions[1].Type==0
            && SamePath((string)d.Actions[1].Path,path) && String.IsNullOrEmpty((string)d.Actions[1].Arguments)
            && (int)d.Principal.RunLevel==0 && (int)d.Principal.LogonType==3;
    }
    static void RegisterLogin(dynamic service,dynamic folder,bool replace) {
        dynamic d=service.NewTask(0);
        d.RegistrationInfo.Source=LinkSource;
        d.RegistrationInfo.Description="海斗小抄 · 登录后等待英雄联盟，可在助手「随游戏启动」中关闭。";
        d.Principal.UserId=UserSid;
        d.Principal.LogonType=3;
        d.Principal.RunLevel=0;
        d.Settings.MultipleInstances=2;
        d.Settings.DisallowStartIfOnBatteries=false;
        d.Settings.StopIfGoingOnBatteries=false;
        d.Settings.AllowDemandStart=true;
        d.Settings.ExecutionTimeLimit="PT0S";
        d.Settings.RestartInterval="PT1M";
        d.Settings.RestartCount=3;
        dynamic trigger=d.Triggers.Create(9);
        trigger.UserId=UserSid;
        dynamic action=d.Actions.Create(0);
        action.Path=Helper;
        action.WorkingDirectory=AppDir;
        folder.RegisterTaskDefinition(LinkName,d,replace?4:2,UserSid,null,3,null);
    }
    static void StopHelper() {
        try { using (var stop=EventWaitHandle.OpenExisting(LinkStop)) stop.Set(); }
        catch (WaitHandleCannotBeOpenedException) { }
        if (!SpinWait.SpinUntil(delegate {return !MutexExists(LinkMutex);},3000))
            throw new InvalidOperationException("联动程序仍在退出，请稍后重试。");
    }
    // The helper closes its mutex before Task Scheduler finishes retiring the
    // instance. With IgnoreNew, a Run in that gap can silently do nothing.
    static void WaitForLinkExit(object tasks,string oldPath) {
        Stopwatch elapsed=Stopwatch.StartNew();
        for (;;) {
            dynamic task=LoginTask(tasks);
            if (!ActiveLogin(task) || !ValidAction(task,oldPath))
                throw new InvalidOperationException("联动任务已变化，请重新检测。");
            int state=(int)task.State;
            if (state==3 && !MutexExists(LinkMutex)) return;
            if (elapsed.ElapsedMilliseconds>=3000)
                throw new InvalidOperationException("原联动任务仍在退出，请稍后重试。");
            Thread.Sleep(80);
        }
    }

    static void StartCheckedLink(object tasks,string expected,ref bool issued) {
        Stopwatch elapsed=Stopwatch.StartNew();
        long retryAt=0;
        int attempts=0, state=0;
        while (elapsed.ElapsedMilliseconds<5000) {
            if (MutexExists(LinkMutex)) return;
            dynamic task=LoginTask(tasks);
            if (task==null) throw new InvalidOperationException("未找到联动任务。");
            state=(int)task.State;
            // READY only. A queued/running instance must not be duplicated.
            if (state==3 && attempts<2 && elapsed.ElapsedMilliseconds>=retryAt) {
                if (!ActiveLogin(task) || !ValidAction(task,expected) ||
                    !SamePath(LinkPath(),expected) || ReadLaunchChoice()!=LaunchChoice.Enabled)
                    throw new InvalidOperationException("联动设置已变化，请重新检测。");
                if (MutexExists(LinkMutex)) return;
                issued=true;
                task.Run(null);
                attempts++;
                retryAt=elapsed.ElapsedMilliseconds+1000;
            }
            // Poll the local signal promptly, but avoid a tight COM query loop.
            for (int i=0;i<4;i++) {
                if (MutexExists(LinkMutex)) return;
                Thread.Sleep(25);
            }
        }
        if (!MutexExists(LinkMutex))
            throw new InvalidOperationException("联动程序未启动，请检查系统启动项。任务状态 "+state+"，尝试 "+attempts+" 次。");
    }
    static void RetireOldLink(dynamic folder, LegacyRegistration saved) {
        if (saved.Command==null && saved.Target==null) return;
        bool targetRemoved=false, runRemoved=false;
        try {
            // Do all reversible changes first. The task is the final destructive step.
            if (saved.Target!=null) {
                using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey,true)) {
                    if (key==null || !Object.Equals(key.GetValue(ClientTarget),saved.Target))
                        throw new InvalidOperationException("旧版联动路径已变化。");
                    key.DeleteValue(ClientTarget,true);
                    targetRemoved=true;
                }
            }
            if (saved.Command!=null) {
                using (var key=Registry.CurrentUser.OpenSubKey(RunKey,true)) {
                    if (key==null || !Object.Equals(key.GetValue(RunName),saved.Command))
                        throw new InvalidOperationException("旧启动项已变化。");
                    key.DeleteValue(RunName,true);
                    runRemoved=true;
                }
            }
            if (saved.Xml!=null) {
                dynamic current=ClientTask(folder);
                if (current==null || !Object.Equals((string)current.Xml,saved.Xml))
                    throw new InvalidOperationException("旧登录任务已变化。");
                folder.DeleteTask(ClientTaskName,0);
            }
        } catch (Exception error) {
            string failures="";
            if (targetRemoved) RestoreLinkStep(ref failures,"旧版联动路径",delegate {
                RestoreLegacyValue(PreferenceKey,ClientTarget,saved.Target);
            });
            if (runRemoved) RestoreLinkStep(ref failures,"旧启动项",delegate {
                RestoreLegacyValue(RunKey,RunName,saved.Command);
            });
            if (failures.Length!=0) throw new InvalidOperationException("未能恢复"+failures+"。请检查启动设置。",error);
            throw;
        }
        // The old watcher also reads its Run entry on its next polling cycle.
        if (runRemoved) {
            try { NotifyWatcher(); }
            catch (Exception error) { Program.Log("notify legacy watcher: "+error.Message); }
        }
    }
    static void RestoreLegacyValue(string path,string name,string value) {
        using (var key=Registry.CurrentUser.OpenSubKey(path,true)) {
            if (key==null || key.GetValue(name)!=null) throw new InvalidOperationException("旧启动设置已变化。");
            key.SetValue(name,value);
        }
    }
    sealed class LegacyRegistration {
        internal string Command,Target,Xml,Issue;
    }
    static LegacyRegistration InspectLegacy(dynamic folder,string image,bool automatic) {
        var prior=new LegacyRegistration { Command=ReadCommand(),Target=BoundTarget() };
        if (prior.Command!=null) {
            string file=RegisteredTarget(prior.Command);
            if (file==null || !String.Equals(Path.GetExtension(file),".exe",StringComparison.OrdinalIgnoreCase)
                || !String.Equals(file,Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase)
                || prior.Command!="\""+file+"\" "+WatchArgument || file.StartsWith(@"\\"))
                prior.Issue="旧启动项无法确认，已保留";
            else {
                bool missing=false;
                try {
                    if ((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                        prior.Issue="旧启动项无法确认，已保留";
                } catch (FileNotFoundException) { missing=true; }
                  catch (DirectoryNotFoundException) { missing=true; }
                  catch (UnauthorizedAccessException) { prior.Issue="无法读取旧启动项，已保留"; }
                  catch (IOException) { prior.Issue="无法读取旧启动项，已保留"; }
                if (missing) {
                    // Only the exact dedicated Run command represents a removed legacy package.
                    if (automatic && (ReadLaunchChoice()!=LaunchChoice.Enabled || DisabledByWindows()))
                        prior.Issue="请确认是否恢复旧启动项";
                } else if (prior.Issue==null) {
                    string product=FileVersionInfo.GetVersionInfo(file).ProductName;
                    if (product!="海斗小抄" && product!="海克斯符文助手") prior.Issue="旧启动项已变更，已保留";
                }
            }
        }
        if (prior.Target==null) return prior;
        dynamic task=ClientTask(folder);
        if (task==null) {
            if (automatic) prior.Issue="旧启动项已移除";
            return prior;
        }
        dynamic d=task.Definition;
        if (automatic && (!(bool)task.Enabled || ((int)d.Triggers.Count==1 && !(bool)d.Triggers[1].Enabled))) {
            prior.Issue="旧启动项已停用";
            return prior;
        }
        if (!Path.IsPathRooted(prior.Target) || String.IsNullOrEmpty(image) ||
            (int)d.Triggers.Count!=1 || (int)d.Triggers[1].Type!=0 ||
            (string)d.Triggers[1].Subscription!=ClientQuery(image) ||
            (int)d.Triggers[1].ValueQueries.Count!=1 ||
            (string)d.Triggers[1].ValueQueries[1].Name!="ClientPid" || (string)d.Triggers[1].ValueQueries[1].Value!=PidField ||
            (int)d.Actions.Count!=1 || (int)d.Actions[1].Type!=0 || (string)d.Actions[1].Arguments!=ClientArgs ||
            !SamePath((string)d.Actions[1].Path,prior.Target) ||
            !SamePath((string)d.Actions[1].WorkingDirectory,Path.GetDirectoryName(prior.Target)) ||
            (int)d.Principal.RunLevel!=0 || (int)d.Principal.LogonType!=3)
            prior.Issue="旧版联动任务已变更或无法核实，已保留";
        else {
            prior.Xml=(string)task.Xml;
            if (String.IsNullOrWhiteSpace(prior.Xml)) prior.Issue="旧版联动任务无法核实，已保留";
        }
        return prior;
    }
    internal static bool LinkedTarget() {
        if (!Packaged || !SamePath(Executable,Installed) || !SamePath(LinkPath(),Helper)
            || ReadLaunchChoice()!=LaunchChoice.Enabled) return false;
        dynamic task=LoginTask(Scheduler().GetFolder("\\"));
        return ActiveLogin(task) && ValidAction(task,Helper);
    }
    internal sealed class LinkState {
        internal bool Enabled, Repair;
        internal string Text;
        internal LinkState(string text,bool enabled=true,bool repair=false) { Text=text; Enabled=enabled; Repair=repair; }
    }
    internal static string PublishLink() {
        if (ReadLaunchChoice()==LaunchChoice.Disabled) return "已关闭";
        if (LinkPath()==null && !IsEnabled() && BoundTarget()==null) return "未登记";
        var state=SyncLink(null,ClientImage());
        return state.Text;
    }
    internal static LinkState SyncLink(bool? request,string image) {
        if (!Packaged) return new LinkState("仅正式单文件版支持联动",false);
        using (var guard=new Mutex(false,SettingsMutex)) {
            if (!Enter(guard,10000)) throw new IOException("启动设置正在更新。");
            try { return ChangeLink(request,image); }
            finally { guard.ReleaseMutex(); }
        }
    }
    static LinkState ChangeLink(bool? request,string image) {
        if (request!=false && NewerInstalled()) return new LinkState("请从开始菜单打开新版助手",false);
        if (request==null && ReadLaunchChoice()==LaunchChoice.Disabled) return new LinkState("已关闭",false);
        dynamic service=Scheduler(), folder=service.GetFolder("\\");
        dynamic old=LoginTask(folder);
        string previous=LinkPath();
        LegacyRegistration legacy=InspectLegacy(folder,image,request==null);
        if (request==false) {
            // Both the explicit switch and uninstallation come through here.
            // Check ownership before changing the preference or stopping anything.
            string before=CheckLinkRemoval(folder,old,previous,legacy);
            SaveLaunchChoice(LaunchChoice.Disabled);
            try {
                StopHelper();
                if (before!=CheckLinkRemoval(folder,LoginTask(folder),previous,legacy))
                    throw new InvalidOperationException("启动项已变化。");
                if (old!=null) folder.DeleteTask(LinkName,0);
                RetireOldLink(folder,legacy);
                return new LinkState("已关闭",false);
            } catch (Exception error) {
                throw new InvalidOperationException("联动开关已设为关闭，尚未完全解除联动。请重新检测。",error);
            }
        }
        if (legacy.Issue!=null) return new LinkState(legacy.Issue,true,true);
        // A previously registered task disappearing is different from a first install.
        // Only a positive click on 恢复联动 (or the switch) may undo that decision.
        if (request!=true) {
            if ((previous==null && DisabledByWindows()) || (old!=null && !ActiveLogin(old)))
                return new LinkState("启动项已被系统禁用",true,true);
            if (old==null && (previous!=null || (ReadLaunchChoice()==LaunchChoice.Enabled && !IsEnabled() && BoundTarget()==null)))
                return new LinkState("启动项已被移除",true,true);
            if (old!=null && !ValidAction(old,previous)) return new LinkState("启动项已变更",true,true);
        }
        bool change=old==null || !SamePath(previous,Helper) || request==true;
        if (change || !File.Exists(Helper)) InstallFiles();
        string xml=old==null ? null : (string)old.Xml;
        using (var key=Registry.CurrentUser.CreateSubKey(PreferenceKey)) {
            object launch=key.GetValue(LaunchPreference), priorImage=key.GetValue(LinkImage);
            // Snapshot this before RegisterLogin can change the live task object.
            bool restorePrior=previous!=null && !SamePath(previous,Helper) && ActiveLogin(old)
                && ValidAction(old,previous) && ReadLaunchChoice()==LaunchChoice.Enabled;
            bool registered=false, startedReplacement=false, stoppedPrior=false;
            try {
                if (!SamePath(previous,Helper)) {
                    stoppedPrior=restorePrior && MutexExists(LinkMutex);
                    StopHelper();
                    if (restorePrior) WaitForLinkExit((object)folder,previous);
                }
                if (change) {
                    RegisterLogin(service,folder,old!=null);
                    registered=true;
                }
                dynamic task=LoginTask(folder);
                if (!ActiveLogin(task) || !ValidAction(task,Helper))
                    throw new InvalidOperationException("登录任务校验失败。");
                key.SetValue(LinkTarget,Helper);
                if (!String.IsNullOrEmpty(image)) key.SetValue(LinkImage,image);
                SaveLaunchChoice(LaunchChoice.Enabled);
                if (!MutexExists(LinkMutex))
                    StartCheckedLink((object)folder,Helper,ref startedReplacement);
                RetireOldLink(folder,legacy);
            } catch (Exception cause) {
                // Each operation can fail independently. A denied registry write
                // must not skip the task restore or leave our new listener running.
                string failures="";
                RestoreLinkStep(ref failures,"程序路径",delegate { RestoreValue(key,LinkTarget,previous); });
                RestoreLinkStep(ref failures,"客户端路径",delegate { RestoreValue(key,LinkImage,priorImage); });
                RestoreLinkStep(ref failures,"开关",delegate { RestoreValue(key,LaunchPreference,launch); });
                if (registered) RestoreLinkStep(ref failures,"登录任务",delegate {
                    if (xml==null) folder.DeleteTask(LinkName,0);
                    else folder.RegisterTask(LinkName,xml,6,UserSid,null,3,null);
                });
                if (startedReplacement) RestoreLinkStep(ref failures,"停止新联动",StopHelper);
                // A saved COM object does not identify what will actually run.
                // Never start an unverified task, or restart a listener after
                // partial restoration of the previous user's settings.
                if (failures.Length==0 && stoppedPrior && xml!=null && previous!=null)
                    RestoreLinkStep(ref failures,"恢复原联动",delegate {
                        if (MutexExists(LinkMutex)) return;
                        dynamic restored=LoginTask(folder);
                        if (!ActiveLogin(restored) || !ValidAction(restored,previous) ||
                            !SamePath(LinkPath(),previous) || ReadLaunchChoice()!=LaunchChoice.Enabled)
                            throw new InvalidOperationException("原联动校验失败。");
                        // A restored task can reference a moved installation. Its listener also
                        // exits immediately when the sibling desktop executable is missing.
                        if (!File.Exists(previous) || !File.Exists(Path.Combine(Path.GetDirectoryName(previous),MainFile)))
                            throw new InvalidOperationException("原版本文件不可用。");
                        bool issued=false;
                        StartCheckedLink((object)folder,previous,ref issued);
                    });
                if (failures.Length!=0) throw new InvalidOperationException(
                    "联动设置失败，以下项目未能恢复（"+failures+"）。请从新版的「启动与诊断」检查联动。",cause);
                throw;
            }
        }
        if (change) UpdateShortcuts(false);
        return new LinkState(image==null ? "联动运行中，等待识别联盟" : "联动运行中");
    }
    static void RestoreLinkStep(ref string failures,string step,Action restore) {
        try { restore(); }
        catch (Exception) { failures+=(failures.Length==0 ? "" : "、")+step; }
    }
    static void CheckLinkValue(string path,string name,string expected) {
        using (var key=Registry.CurrentUser.OpenSubKey(path)) {
            object raw=key==null?null:key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (!Object.Equals(raw,expected)) throw new InvalidOperationException("启动登记已变化或无法核实，已保留。");
        }
    }
    static string CheckLinkRemoval(dynamic folder,dynamic task,string previous,LegacyRegistration legacy) {
        if (legacy.Issue!=null) throw new InvalidOperationException(legacy.Issue);
        CheckLinkValue(PreferenceKey,LinkTarget,previous);
        CheckLinkValue(PreferenceKey,ClientTarget,legacy.Target);
        CheckLinkValue(RunKey,RunName,legacy.Command);
        dynamic prior=ClientTask(folder);
        if (legacy.Target==null ? prior!=null :
                prior==null || String.IsNullOrWhiteSpace(legacy.Xml) || (string)prior.Xml!=legacy.Xml)
            throw new InvalidOperationException("旧版联动任务与登记不一致，已保留。");
        if (previous!=null && !SamePath(previous,Helper) && !IsOldAssistantLink(previous))
            throw new InvalidOperationException("启动联动指向其他位置，已保留。");
        if (task==null) {
            if (previous==null && MutexExists(LinkMutex))
                throw new InvalidOperationException("无法确认正在运行的联动程序，已保留。");
            return null;
        }
        // Older releases set WorkingDirectory to their own version folder.
        dynamic d=task.Definition;
        if (previous==null || !ValidAction(task,previous) ||
                !SamePath((string)d.Actions[1].WorkingDirectory,Path.GetDirectoryName(previous)) ||
                (int)d.Triggers.Count!=1 || (int)d.Triggers[1].Type!=9 || String.IsNullOrWhiteSpace((string)task.Xml))
            throw new InvalidOperationException("登录任务与登记不一致，已保留。");
        return (string)task.Xml;
    }

    // Only verified release files are promoted, under our managed per-user root.
    // No installer command line accepts a path, a URL, or a deletion target.
    internal static bool IsManagedDesktop {
        get { return Packaged && SamePath(Executable,Installed); }
    }
    static void CheckAppFolder(string path) {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
            throw new IOException("更新目录不能是链接。");
    }
    internal static string UpgradeRoot(Version expected) {
        Version current;
        if (!IsManagedDesktop || !Version.TryParse(Path.GetFileName(AppDir),out current)
            || expected==null || expected<=current || expected.Build<0 || expected.Revision>=0 || NewerInstalled())
            throw new InvalidOperationException("当前安装已变化，请重新检查更新。");
        string root=Path.GetDirectoryName(AppDir);
        CheckAppFolder(Path.GetDirectoryName(root));
        CheckAppFolder(root);
        CheckAppFolder(AppDir);
        return root;
    }
    // A scanner or indexer may briefly hold the just-downloaded file.
    // Reopen and revalidate on each attempt. Never retry after CreateProcess.
    internal static T WithFileRetry<T>(Func<T> attempt,CancellationToken token) {
        for(int i=0;;i++) {
            token.ThrowIfCancellationRequested();
            try { return attempt(); }
            catch(IOException error) {
                if(i>=3 || (error.HResult!=unchecked((int)0x80070020) &&
                    error.HResult!=unchecked((int)0x80070021)) || AssistantUpdate.Terminal(error)) throw;
                if(token.WaitHandle.WaitOne(150<<i)) token.ThrowIfCancellationRequested();
            }
        }
    }
    internal static Process LaunchVerified(string source, Version expected, string digest, string nonce,CancellationToken token) {
        return WithFileRetry(()=>LaunchAttempt(source,expected,digest,nonce,token),token);
    }
    static Process LaunchAttempt(string source, Version expected, string digest, string nonce,CancellationToken token) {
        string root=UpgradeRoot(expected);
        string destination=Path.Combine(root,expected.ToString());
        Directory.CreateDirectory(destination);
        CheckAppFolder(destination);
        string path=Path.Combine(destination,MainFile);
        if (!File.Exists(path)) {
            // A staged download may have changed between verification and activation.
            // Reject it before it can occupy the final version directory.
            CheckAppFolder(source);
            using (var staged=File.Open(source,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using (var sum=SHA256.Create()) {
                if (!String.Equals(BitConverter.ToString(sum.ComputeHash(staged)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase)
                    || FileVersionInfo.GetVersionInfo(source).ProductVersion!=expected.ToString())
                    throw new InvalidDataException("临时更新文件校验失败。");
                File.Move(source,path);
            }
        }
        CheckAppFolder(path);
        // Hold a read-only handle through CreateProcess. Do not trust a file
        // which appeared at the target between staging and activation.
        using (var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using (var sha=SHA256.Create()) {
            if (!String.Equals(BitConverter.ToString(sha.ComputeHash(file)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase)
                || FileVersionInfo.GetVersionInfo(path).ProductVersion!=expected.ToString())
                throw new InvalidDataException("本地更新文件校验失败。");
            token.ThrowIfCancellationRequested();
            return Process.Start(new ProcessStartInfo(path,UpgradeHandoff.Argument+" "+nonce) {
                WorkingDirectory=destination,UseShellExecute=false,CreateNoWindow=true
            });
        }
    }
    internal static void PrepareUpgrade() {
        if (!IsManagedDesktop) throw new InvalidOperationException();
        CheckAppFolder(AppDir);
        using (var guard=new Mutex(false,SettingsMutex)) {
            if (!Enter(guard,10000)) throw new IOException("启动设置正在更新。");
            try {
                if (NewerInstalled()) throw new OlderPackageException();
                if (File.Exists(Helper)) CheckAppFolder(Helper);
                StandaloneBundle.VerifyForInstall();
                using (ManagedRetirement.PinInstallDirectory(AppDir,false))
                using (var source=EmbeddedLink()) InstallFile(source,Helper);
            } finally { guard.ReleaseMutex(); }
        }
    }

    // Snapshot only our own .lnk files. Rollback must never overwrite a
    // shortcut customized or replaced by the player during the handoff.
    sealed class UpgradeShortcut {
        string path,original;
        byte[] previous;
        bool desktop;
        internal UpgradeShortcut(bool onDesktop) {
            desktop=onDesktop;
            string folder=Environment.GetFolderPath(desktop ? Environment.SpecialFolder.DesktopDirectory : Environment.SpecialFolder.Programs);
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            original=Path.Combine(folder,ShortcutName+".lnk");
            if (!desktop && !File.Exists(original)) {
                string old=Path.Combine(folder,"海克斯符文助手.lnk");
                if (File.Exists(old)) original=old;
            }
            if (File.Exists(original)) {
                CheckAppFolder(original);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                dynamic link=shell.CreateShortcut(original);
                if (!LeagueAutoStart.OwnedShortcut((object)link,ShortcutName,Installed) && (desktop || !LeagueAutoStart.OwnedShortcut((object)link,LegacyDescription,Installed))) return;
                previous=File.ReadAllBytes(original);
            } else if (desktop) return;
            path=Path.Combine(folder,ShortcutName+".lnk");
        }
        internal void Apply() {
            if (path==null) return;
            UpdateShortcut(Path.GetDirectoryName(path),Installed,desktop,!desktop);
            CheckAppFolder(path);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=shell.CreateShortcut(path);
            if (!LeagueAutoStart.OwnedShortcut((object)link,ShortcutName,Installed)
                || !SamePath((string)link.TargetPath,Installed))
                throw new IOException("快捷方式没有指向新版。");
        }
        internal void Restore() {
            if (path==null || !File.Exists(path)) return;
            CheckAppFolder(path);
            if (!SamePath(path,original) && !File.Exists(original) && previous!=null
                && System.Linq.Enumerable.SequenceEqual(previous,File.ReadAllBytes(path))) {
                File.Move(path,original);
                return;
            }
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=shell.CreateShortcut(path);
            if (!LeagueAutoStart.OwnedShortcut((object)link,ShortcutName,Installed) || !SamePath((string)link.TargetPath,Installed)) return;
            if (previous==null) { File.Delete(path); return; }
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    output.Write(previous,0,previous.Length);
                if (SamePath(path,original)) File.Replace(temp,path,null);
                else { File.Move(temp,original); File.Delete(path); }
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
    // The UI and the same four workers must already have delivered two healthy
    // samples. ChangeLink has its own task/listener rollback and runs last.
    internal static Tuple<LinkState,string> CommitUpgrade() {
        string image=ClientImage();
        using (var guard=new Mutex(false,SettingsMutex)) {
            if (!Enter(guard,10000)) throw new IOException("启动设置正在更新。");
            try {
                if (!IsManagedDesktop || NewerInstalled()) throw new OlderPackageException();
                var menu=new UpgradeShortcut(false);
                var desktop=new UpgradeShortcut(true);
                UpgradeHandoff.BeginCommit();
                using (var key=Registry.CurrentUser.CreateSubKey(PreferenceKey)) {
                    object before=key.GetValue(VerifiedDesktop);
                    string label=Path.GetFileName(AppDir);
                    try {
                        menu.Apply();
                        desktop.Apply();
                        key.SetValue(VerifiedDesktop,label);
                        LinkState link;
                        if (ReadLaunchChoice()==LaunchChoice.Disabled) {
                            ForgetDisabledLink(key);
                            link=new LinkState("已关闭",false);
                        } else {
                            link=ChangeLink(null,image);
                            if (link.Repair || !link.Enabled) throw new InvalidOperationException(link.Text);
                        }
                        return Tuple.Create(link,image);
                    } catch (Exception error) {
                        string failures="";
                        RestoreLinkStep(ref failures,"版本",delegate { RestoreValue(key,VerifiedDesktop,before); });
                        RestoreLinkStep(ref failures,"桌面",desktop.Restore);
                        RestoreLinkStep(ref failures,"开始菜单",menu.Restore);
                        if (failures.Length!=0) throw new IOException("未能恢复"+failures,error);
                        throw;
                    }
                }
            } finally { guard.ReleaseMutex(); }
        }
    }
}

// The running desktop is also the rollback coordinator. It releases its UI,
// workers and singleton before allowing the verified replacement to start.
internal sealed class UpgradeHandoff : IDisposable {
    internal const string Argument="--activate-upgrade";
    internal const string ApprovedArgument="--confirmed-upgrade";
    internal const string Busy=@"Local\LOLHextechAssistant.Upgrade.v1";
    internal static UpgradeHandoff Outgoing,Incoming;
    internal static bool Pending { get { return Incoming!=null; } }
    EventWaitHandle ready,go,stop,committing,committed,gate,hidden;
    internal void KeepInTray() {
        if (hidden==null) hidden=Signal(".tray",true);
        hidden.Set();
    }
    internal bool RequestedTray() {
        // Older coordinators do not carry the optional window state.
        try { using (var state=Signal(".tray",false)) return state.WaitOne(0); }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }
    Process child;
    readonly string prefix;
    internal static bool InProgress {
        get {
            try { using (var busy=EventWaitHandle.OpenExisting(Busy)) return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }
    }
    EventWaitHandle Signal(string suffix,bool create) {
        if (!create) return EventWaitHandle.OpenExisting(prefix+suffix);
        bool fresh;
        var signal=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+suffix,out fresh);
        if (fresh) return signal;
        signal.Dispose();
        throw new InvalidOperationException("已在更新。");
    }
    UpgradeHandoff(string nonce,bool create) {
        Guid id;
        if (!Guid.TryParseExact(nonce,"N",out id)) throw new InvalidDataException();
        prefix=Busy+"."+id.ToString("N");
        try {
            if (create) {
                bool fresh;
                gate=new EventWaitHandle(false,EventResetMode.ManualReset,Busy,out fresh);
                if (!fresh) throw new InvalidOperationException("已在更新。");
            }
            ready=Signal(".prepared",create);
            go=Signal(".activate",create);
            stop=Signal(".abort",create);
            committing=Signal(".committing",create);
            committed=Signal(".committed",create);
        } catch { Dispose(); throw; }
    }
    public void Dispose() {
        if (child!=null) child.Dispose();
        foreach (var ev in new[]{ready,go,stop,committing,committed,hidden,gate}) if (ev!=null) ev.Dispose();
    }
    internal void Abort() { stop.Set(); }
    internal bool Cancelled { get { return stop.WaitOne(0); } }
    internal static UpgradeHandoff Prepare(Version expected,Action<int> progress,CancellationToken token,AssistantUpdate.Result offer = null,Action<long> bytes=null) {
        string nonce=Guid.NewGuid().ToString("N");
        string dir=Path.Combine(LeagueAutoStart.UpgradeRoot(expected),".download-"+nonce);
        string file=null;
        var transaction=new UpgradeHandoff(nonce,true);
        try {
            Directory.CreateDirectory(dir);
            string digest;
            file=AssistantUpdate.StageUpgrade(expected,dir,progress,token,out digest,offer,Program.Log,bytes);
            token.ThrowIfCancellationRequested();
            ManagedRetirement.RecordCurrent();
            token.ThrowIfCancellationRequested();
            transaction.child=LeagueAutoStart.LaunchVerified(file,expected,digest,nonce,token);
            if (transaction.child==null || !transaction.Await(transaction.ready,150000,token)) {
                if(transaction.child!=null && transaction.child.HasExited &&
                    (transaction.child.ExitCode==225 || transaction.child.ExitCode==226 || transaction.child.ExitCode==1223))
                    throw new System.ComponentModel.Win32Exception(transaction.child.ExitCode);
                throw new IOException("新版预检失败。");
            }
            return transaction;
        } catch {
            transaction.Abort();
            transaction.Dispose();
            throw;
        } finally {
            try {
                if ((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0) {
                    if (file!=null && File.Exists(file)) File.Delete(file);
                    Directory.Delete(dir,false);
                }
            } catch (Exception e) { Program.Log("upgrade staging: "+e.Message); }
        }
    }
    bool Await(EventWaitHandle signal,int milliseconds,CancellationToken token) {
        var watch=Stopwatch.StartNew();
        while (milliseconds==Timeout.Infinite || watch.ElapsedMilliseconds<milliseconds) {
            token.ThrowIfCancellationRequested();
            if (signal.WaitOne(milliseconds==Timeout.Infinite ? 1000 : 100)) return true;
            if (child.HasExited) return signal.WaitOne(0);
        }
        return signal.WaitOne(0);
    }
    // Compatibility for a non-elevated old coordinator. Its child must remain
    // alive until commit, even while Windows asks the player for consent.
    internal static int RequestConsent(string nonce) {
        Guid id;
        if (!Guid.TryParseExact(nonce,"N",out id) || !InProgress || !LeagueAutoStart.IsManagedDesktop)
            return 2;
        using (var handoff=new UpgradeHandoff(nonce,false)) {
            if (handoff.Cancelled || handoff.ready.WaitOne(0) || handoff.go.WaitOne(0)) return 2;
            string path=LeagueAutoStart.CheckedDesktopPath();
            using (var image=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                var cmd=new ProcessStartInfo(path,ApprovedArgument+" "+id.ToString("N")) {
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(path)
                };
                try { handoff.child=Process.Start(cmd); }
                catch (System.ComponentModel.Win32Exception error) {
                    Program.Log("upgrade consent: "+error.NativeErrorCode);
                    return error.NativeErrorCode==225 || error.NativeErrorCode==226 || error.NativeErrorCode==1223 ? error.NativeErrorCode : 2;
                }
            }
            if (handoff.child==null) return 2;
            while (!handoff.Cancelled) {
                if (handoff.committed.WaitOne(250)) return 0;
                if (handoff.child.HasExited) {
                    if(handoff.committed.WaitOne(0)) return 0;
                    int code=handoff.child.ExitCode;
                    return code==225 || code==226 ? code : 2;
                }
            }
            return 2;
        }
    }
    internal static int Activate(string nonce,Func<int> run) {
        using (var next=new UpgradeHandoff(nonce,false)) {
            Incoming=next;
            try {
                LeagueAutoStart.PrepareUpgrade();
                Program.Bundle=StandaloneBundle.Ensure();
                if (next.Cancelled) return 2;
                next.ready.Set();
                if (WaitHandle.WaitAny(new WaitHandle[]{next.stop,next.go},45000)!=1 || next.Cancelled) return 2;
                return run();
            } finally { Incoming=null; }
        }
    }
    internal static void BeginCommit() {
        var tx=Incoming;
        if (tx==null) throw new InvalidOperationException("更新会话不存在。");
        // Publish before checking abort. A timeout racing this edge must
        // either prevent the first write or wait for the entire transaction.
        tx.committing.Set();
        if (tx.Cancelled) throw new OperationCanceledException();
    }
    internal void Accept() {
        committed.Set();
        Incoming=null;
    }
    internal static int Finish(int status) {
        var tx=Outgoing;
        if (tx==null) return status;
        Outgoing=null;
        using (tx) {
            tx.go.Set();
            if (tx.Await(tx.committed,150000,CancellationToken.None)) return 0;
            if (!tx.committing.WaitOne(0)) tx.Abort();
            // Re-read after publishing abort. Never abandon or roll back a
            // live writer just because a shell or Task Scheduler call is slow.
            if (tx.committing.WaitOne(0)) {
                if (tx.Await(tx.committed,Timeout.Infinite,CancellationToken.None)) return 0;
            } else if (!tx.child.WaitForExit(20000)) return 2;
            if (tx.committed.WaitOne(0)) return 0;
        }
        // Only run the same known old image. No command or path from a
        // downloaded manifest, registry entry or command line is executed.
        Program.Log("upgrade not confirmed; restoring old desktop");
        using (var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--upgrade-rolled-back") {
            WorkingDirectory=Program.Root,UseShellExecute=false,CreateNoWindow=true
        })) return p==null ? 2 : 1;
    }
}

internal static partial class LeagueAutoStart {
    // An elevated playbook helper can deny MainModule queries to the
    // standard desktop. Inspect the image path only, never process memory.
    internal static string RetirementImage(int pid) {
        IntPtr h=OpenProcess(0x1000,false,(uint)pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h==IntPtr.Zero) return null;
        try {
            var path=new StringBuilder(32768);
            uint size=(uint)path.Capacity;
            return QueryFullProcessImageNameW(h,0,path,ref size) ? path.ToString() : null;
        } finally { CloseHandle(h); }
    }
    // Share the existing settings lock with manual setup and auto-launch.
    internal static void RetireIfCommitted(Action commit) {
        using (var guard = new Mutex(false, SettingsMutex)) {
            if (!Enter(guard, 0)) return;
            try {
                if (!Packaged || !SamePath(Executable, Installed) || NewerInstalled()
                    || ReadCommand()!=null || BoundTarget()!=null) return;
                using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey)) {
                    if (key==null || !Object.Equals(key.GetValue(VerifiedDesktop),Path.GetFileName(AppDir))) return;
                }
                dynamic folder=Scheduler().GetFolder("\\");
                if (ClientTask(folder)!=null || !VerifyRemovalEntry()) return;
                dynamic login=LoginTask(folder);
                if (ReadLaunchChoice()==LaunchChoice.Disabled) {
                    if (login!=null || (LinkPath()!=null && !SamePath(LinkPath(),Helper)) || MutexExists(LinkMutex)) return;
                } else if (ReadLaunchChoice()!=LaunchChoice.Enabled || !SamePath(LinkPath(),Helper)
                        || !ActiveLogin(login) || !ValidAction(login,Helper) || !MutexExists(LinkMutex)) return;
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                foreach (var special in new[]{Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory}) {
                    string dir=Environment.GetFolderPath(special);
                    if (String.IsNullOrWhiteSpace(dir)) return;
                    foreach (string title in new[]{ShortcutName,"海克斯符文助手"}) {
                        string shortcut=Path.Combine(dir,title+".lnk");
                        try {
                            if ((File.GetAttributes(shortcut)&FileAttributes.ReparsePoint)!=0 ||
                                !SamePath((string)shell.CreateShortcut(shortcut).TargetPath,Installed)) return;
                        } catch(FileNotFoundException) {
                            if (special==Environment.SpecialFolder.Programs && title==ShortcutName) return;
                        }
                    }
                }
                commit();
            } finally { guard.ReleaseMutex(); }
        }
    }
}

internal static partial class ManagedRetirement {
    const string Main="海克斯符文助手.exe", Helper="海克斯助手游戏联动.exe", Receipt=".managed-install-v1";
    const string KnownHelper="47da4c6b6dac0e83996e8df989a226f63ab0485c7e9087caed40e3337bd9dab9";
    static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Home=Path.Combine(Local,"LOLHextechAssistant","app");
    static int busy;
    static readonly object receiptGuard=new object();

    sealed class Stamp {
        internal string Label,Exe,Link,Id,Manifest;
        internal string Encode() { return String.Join("\n","managed-r6-v1",Label,Exe,Link,Id,Manifest); }
        internal string Cache { get { return "r6-"+Id.Substring(0,20); } }
    }
    [DataContract] sealed class Manifest {
        [DataMember] internal string version;
        [DataMember] internal string name;
        [DataMember] internal Entry[] files;
    }
    [DataContract] sealed class Entry {
        [DataMember] internal string path;
        [DataMember] internal long bytes;
        [DataMember] internal string sha256;
    }
    static void Require(bool ok) { if (!ok) throw new InvalidDataException("unverified retirement target"); }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-","").ToLowerInvariant(); }
    static string Digest(Stream f) { using (var h=SHA256.Create()) return Hex(h.ComputeHash(f)); }
    static string Digest(byte[] value) { using (var s=new MemoryStream(value)) return Digest(s); }
    static bool IsHash(string id) {
        return id!=null && id.Length==64 && id.Trim("0123456789abcdef".ToCharArray()).Length==0;
    }
    static Version Label(string s) {
        Version v;
        Require(Version.TryParse(s,out v) && v.Build>=0 && v.Revision<0 && v.ToString()==s);
        return v;
    }
    // Pin the parent before creating each single component. Opening an existing
    // component with Plan.Pin rejects links without following them to a child.
    internal static IDisposable PinInstallDirectory(string dir,bool create) {
        var pin=new Plan();
        try {
            Label(Path.GetFileName(dir));
            Require(Names.Equals(Path.GetDirectoryName(dir),Home));
            if (create) {
                pin.Pin(Local,false);
                foreach (string folder in new[]{Path.GetDirectoryName(Home),Home,dir}) {
                    Directory.CreateDirectory(folder);
                    pin.Pin(folder,false);
                }
            } else pin.Pin(dir,false);
            return pin;
        } catch (InvalidDataException error) {
            pin.Dispose();
            throw new InvalidDataException("安装目录无法安全核验，请检查目录或链接。",error);
        } catch { pin.Dispose(); throw; }
    }
    internal static string CopyHash(string path) {
        try {
            using (var h=Lock(path,false,false))
            using (var file=new FileStream(h,FileAccess.Read))
            using (var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(file));
        } catch (InvalidDataException error) {
            throw new InvalidDataException("无法核验安装文件，已停止复制。",error);
        }
    }
    static bool Under(string p,string root) {
        return Names.Equals(p,root) || p.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    static void Protect(string folder) {
        foreach (string value in new[]{Program.Profile,Program.Bundle,Program.Root,
                                     Environment.GetEnvironmentVariable("LOL_PROBE")}) {
            if (String.IsNullOrEmpty(value)) continue;
            string path=Path.GetFullPath(value);
            Require(!Under(path,folder) && !Under(folder,path));
        }
    }
    // Exact project build fingerprints, including the embedded helper, full
    // payload id and original manifest. Never infer ownership from a version.
    static Stamp Historical(string label) {
        if (label=="0.1.86") return new Stamp { Label=label, Link="5cebfa46f12ce43884adf8ac81787f7d07136646a76c6be297e0a038412e1f68",
            Exe="41322a54674a8db9cfb8e5bdee212fe8d104f03a66e0f73168b31d0281c74c97",
            Id="4258157cd40c87501c8beef2a4173cf680f7b519928ba7fc9d7069048a48363a",
            Manifest="c93941078fe1ecfae536a16f64da3ab624ac1dabea51d824f25843abef48efa8" };
        // No retained helper fingerprint for 0.1.87. Keep any helper present.
        if (label=="0.1.87") return new Stamp { Label=label, Link=null,
            Exe="ad2b7b8ceda924bd3d526203284675482cfc3b10f3078d4569256948abb11923",
            Id="30f8a498ded5b302c2d1adc971c5997d5410bfaab4e5beed89e82783d8abd447",
            Manifest="c264ceab33858c4aa470109ae69a67628c96c635932a03206a2e9f6204c1d7b3" };
        if (label=="0.1.88") return new Stamp { Label=label, Link="3e06846585af3ed68aae45a41d5d91108620221b51faa63285fdec3f649df727",
            Exe="cd00ea57600204ac3dfaa2a50b406eee1196c3dede0e0c398c89cdb48e047611",
            Id="c446c6882ab7c07dbd0fab4d8a7cb86540b4f6e0d7875cb02ac71681c24e789c",
            Manifest="f92a3424dcece44ac97a1aef1b65b9d5cb2ae53f498c57044000c3061dcd3580" };
        if (label=="0.1.89") return new Stamp { Label=label, Link=KnownHelper,
            Exe="c29f003cb1c69aaad42af43e128768df5280fd1127e2972381661b0c570d5358",
            Id="15bd5b66d9941b4fa264fa37ef9e86f6408bcb1c180f3f958c6f76803de6333d",
            Manifest="e4e26a9a0b9ea30ac81f2ca5ad6adf56e07cd56b567e7ff4c2ee888e303395f3" };
        if (label=="0.1.90") return new Stamp { Label=label, Link=KnownHelper,
            Exe="4cb8ba7d99942f0b852b0f60515c0a15111e6b91f28968dcd1172cc98a10d783",
            Id="9de8cb0995d73011eddb7445ac8ba9a7d239784b28e39fe48b0381d61be716ae",
            Manifest="aae27e4674a4bc641daf52f18c69f803710926081a4e12e05794420dc1957a65" };
        if (label=="0.1.91") return new Stamp { Label=label, Link=KnownHelper,
            Exe="eeadd5d7fa606f9852d5a8231176489935ff8f9888fdb20b410c8f0e0379ca9a",
            Id="c4a4171a7df2e45501871abace0b96b1cfc7c42d18e5f9b193a54d560dd633bc",
            Manifest="a991b6383ddb997d835596209e7a1efaf390bfabb455a368a479f835bae5dea4" };
        if (label=="0.1.92") return new Stamp { Label=label, Link=KnownHelper,
            Exe="5a6c044911ef2a0eb23c8f23c9a3387e614bfc23ecb6c75f51ceaad38e6ca6ad",
            Id="86f2423afa714bda11a84d482c352b268d4deed30b99da05633f6f5090f62491",
            Manifest="150ec67993547c066e2a082603357375c4b3e31c847e32c65eb26b3e86d1c88e" };
        if (label=="0.1.93") return new Stamp { Label=label, Link=KnownHelper,
            Exe="7f8ac925de33c0003ad2d6c9ec2dcd186440d6fcab9c482447f6c3631d057863",
            Id="b89bdf066b1b2b617d01b2580fa6cfcc9b1e7e3da0f773b3a7568f77c184e317",
            Manifest="e630ce98c6478d14d36682a04d921816ac7fb3f9c933dd0a8e1ac9b68fe20e72" };
        if (label=="0.1.94") return new Stamp { Label=label, Link=KnownHelper,
            Exe="9853194e0d577d08ccf443d370fae521acf9eb84c29fab805204eaa655dda9d7",
            Id="c3bbb2431da99ac8955f54fe7777b51c6c1128eef44a28a3692cc0e65929875e",
            Manifest="bc34c493a3fb65c77e90f55c8589e8f798be90b34dd0a5c223dfa9a56e8cbf3f" };
        if (label=="0.1.95") return new Stamp { Label=label, Link=KnownHelper,
            Exe="1b8ba01a26b047cbe561600e184d1b1e286c98395bef4d732a46973f9c45dbeb",
            Id="74f44fb9a0705d42b61cea395417422279c4756782f961583f256eb51d03302b",
            Manifest="5e0d36b00613a716b57fdcf4e989c79de83ab98b53cd5fc83012bad7c6236702" };
        if (label=="0.1.96") return new Stamp { Label=label, Link=KnownHelper,
            Exe="ba43659c1f88f519e3571155a3a086b1dcc3329311e1b753470eefe140837bd2",
            Id="bf4e6795d9150b00a05f6d32dedba528cf1e4cab22a76d2761750bb9c1d8ca01",
            Manifest="74f6b62d67b7375e4269f5dd1ec95afdf59e877151217cdfd3cd06855eb9bd42" };
        if (label=="0.1.97") return new Stamp { Label=label, Link=KnownHelper,
            Exe="62f75148018f2817c99f2987a950e28f2d852ce4ce1733fefed5c0f18828bffd",
            Id="dadce13c5adc4db477c6a1de8e0653264d7338805adf95ceb2937aa7375e1c25",
            Manifest="288508f479c18aa80ef85df390971099c213a6065712c84193ed234fba2090a0" };
        if (label=="0.1.98") return new Stamp { Label=label, Link=KnownHelper,
            Exe="d144d984e615d3bc580e474dd3debc159dcb626e424dca88c71411730cd33a5f",
            Id="10ec869caddbf7630e68c67828f83ecd59b69a11ebd4e6043392d01b04cbf60c",
            Manifest="81170a26fb9741556ab1902c4881e9e645e6f59e37c910a0d86b3a2f428a0094" };
        if (label=="0.1.99") return new Stamp { Label=label, Link=KnownHelper,
            Exe="dbe8c5ec7a0cae63ef9f91e08c7935914d2800d249e536b7b43e7ea55c80f006",
            Id="a3862c5b2720b71b1f09a1abb2feabac5e929bc696c6be0b5ca6292a468fe547",
            Manifest="ada58ab5bf3f22a2bff387a5d6c38eed0e3d41cd9713c7979ea0873bd27a145b" };
        if (label=="0.2.0") return new Stamp { Label=label, Link=KnownHelper,
            Exe="ab7394a1e1018cbca0400e45b99f729d8611b87b61d54bd25d7a73f954806119",
            Id="e225aba3e98cb41a176d3c6685189ef2490fe363bd64d4d4f5475ee4256095e6",
            Manifest="0542bf8730a788ad39d23504a032a3c595d63efc8357bd6bc15a0bbfd7505eaa" };
        if (label=="0.2.1") return new Stamp { Label=label, Link=KnownHelper,
            Exe="3b4abe24eefba1d9e198735f55d5a01e9c8c1c228ca2da90c0bd28284ba2e535",
            Id="d18294282968ccf0984cf11b0f8d1f614fac90f2ecac85bb8c416ecbcf61ca79",
            Manifest="d3891380db766ba0ea17ee9a41557f434d5a23469f0c4c4e456a818e54584405" };
        if (label=="0.2.2") return new Stamp { Label=label, Link=KnownHelper,
            Exe="83018968d995115cf62adb67e13b1e014ae60c05f5cde0863e86793ce589f13d",
            Id="2f710363b47e76619f5e4fa0a67ba2113fc51977cba78c17c36cbc50671092a6",
            Manifest="2b5201a6f8b249847889c16faf5e8f479ba9cd1cc5ce691c3ae5ef114a8ce48f" };
        if (label=="0.2.3") return new Stamp { Label=label, Link=KnownHelper,
            Exe="360eba510965415e29a57690f7d5ae7cefec0d0fcb4779b5546557db12d047c0",
            Id="15478f8ae4a93ec13095eba96bc2d4a91c9f5332da5464d66248765c02cd5174",
            Manifest="ab5db5826c25d4e9a7d50bb1f943b5092ddb500ed5fdeaba9b1cc993c2d449c6" };
        if (label=="0.2.4") return new Stamp { Label=label, Link=KnownHelper,
            Exe="8f023ce0f6344dd8cc5ff0fa317451b254ecebb6c4f25d7352333d97ae801d92",
            Id="15e39c099c2fa46684ee5ad015f7ed3c15a20098c329ce083f6dbb1d17f93a65",
            Manifest="256591eb570605255d4c2207240faeaa9e87376a131e8e31dabb012c7b388e16" };
        if (label=="0.2.5") return new Stamp { Label=label, Link=KnownHelper,
            Exe="01ba5648aaca2e87cc8eeda0c4a481dafdc4874a06207b46436f6829d392ae25",
            Id="5ea136fc8b5371618d59a6722016b25a2a854bfbca023829e04e8e18cc8a6104",
            Manifest="256591eb570605255d4c2207240faeaa9e87376a131e8e31dabb012c7b388e16" };
        if (label=="0.2.6") return new Stamp { Label=label, Link=KnownHelper,
            Exe="dfa83b1bfc98b525eb7872854078f7246bdf6e2363ae62d14005850576c29fee",
            Id="78811e1b0c8bf3ff9a2631c02f686adfce0a1e46997444f4d39b2e86640ddf09",
            Manifest="19c9335fad995bf1a97b15059e0d2c838cca1585986752630f7236f6ec206143" };
        if (label=="0.2.7") return new Stamp { Label=label, Link=KnownHelper,
            Exe="9c1cde250eb46f93a38d08b6ff919aed24f1441d2c23bb954c62e1a4d6169402",
            Id="466b60ba902124957f42d1b70fc766756f9f70d7f078e6e56826c3b8a6ab5b44",
            Manifest="7695fd5ed3dc66d0601f61318070e20e36aa286e48d5ff3c4d53c972616e40b1" };
        if (label=="0.2.8") return new Stamp { Label=label, Link=KnownHelper,
            Exe="a8abeff218afa40497d16a390f08c41cc7cfeda60f1ad09104a7640062663388",
            Id="ded83102a0380fc1c824cce069e7c3538a3ce1d8bef090c3ce3d749aae87a336",
            Manifest="59b26635a0426e6ddfc0cd70effea6c4639374664f667171849c40ce6fd1e3dd" };
        if (label=="0.2.9") return new Stamp { Label=label, Link=KnownHelper,
            Exe="674e19005c79100206089edb3c4d93dacedd623e97d3809f51408231dd4207de",
            Id="e656ea5c83ae1ffe766c069b8550aa491c7a25dead1d96979bfdeebb190d0ea0",
            Manifest="292b532d3d66b4d308b72e9755348f70dc5d251508edcfa6931b08201cb82073" };
        if (label=="0.2.10") return new Stamp { Label=label, Link=KnownHelper,
            Exe="df27fab7af7f1a62f2cdd5d3226fe3eaffb6f4295ca3c9c1b40e4c6b3c1dbadf",
            Id="15adaacd52d21e2db21e39de32da27aa38034ac1e82863fb5265f5d20e1afaf2",
            Manifest="292b532d3d66b4d308b72e9755348f70dc5d251508edcfa6931b08201cb82073" };
        if (label=="0.2.11") return new Stamp { Label=label, Link=KnownHelper,
            Exe="a30959202c1a650499ee43065274c394bd0af1261636740cfb91456adcbb223b",
            Id="6a059229aa243b322d49149c6bd349a2af1a711111bd10ac16dae21de34c1646",
            Manifest="071980b875d2b79bcfa26fd90c00d1f7e28f689776513b418491f2af5f98777f" };
        if (label=="0.2.12") return new Stamp { Label=label, Link=KnownHelper,
            Exe="001e041e4d790c669214ab775881acf2f55d678557ca6fc906d4c1015af8d776",
            Id="4fb95296a4ee6f6f77c562b51b4e2f68957c1e6b511539d1fc44ddbbc9d7ff66",
            Manifest="f94971254ae86a3940c394570df5941591f9549d9185b1856dc6f89ff0aa10ca" };
        if (label=="0.2.13") return new Stamp { Label=label, Link=KnownHelper,
            Exe="301750401c3ba0cabb194c70c7b89f74cc4ef1c549ccd5f168d29da8ce5389e6",
            Id="cc6d3765bc0a6ee638352c3168db91f0ff2d2dba6b236031640919e369f68b77",
            Manifest="e79231ecd008d8a61f7b2adb4ba3b34ae92a8f5a91c6b2754943d547ea0d4d7c" };
        if (label=="0.2.14") return new Stamp { Label=label, Link=KnownHelper,
            Exe="37767f2476edb228a8e4cec80860d17da4c08c6fc50c07b73cf9e42fd54dc468",
            Id="a3c143d46017277897d5cbbbbbc744bf3de12bd87a3d4420c14f6d0f0fe1b0fb",
            Manifest="2d92b3a928c778bdc4c30cd7ae6b8f14174051beb7f306382f826025fa431a96" };
        if (label=="0.2.15") return new Stamp { Label=label, Link=KnownHelper,
            Exe="78e30868fe99e337dda9c0cde82004e90e1affcaf27eb341e890d52e484fe2f2",
            Id="689089fd77b9501ca9a0bb641a5cfd4d7c707d03f6e9fb9966cf0ce89f8c074a",
            Manifest="e5e3c964d02c4e02c51cef24098187f28876097fa8717fca4cb5b90da640d825" };
        if (label=="0.2.16") return new Stamp { Label=label, Link="44768e034813343fce8089574aea5334943ba3c2bb4faa061be26625fa053e54",
            Exe="9ba202360ea895150cefdd1d0e67044daffadd46345f74cf2ce5e7dda90093ee",
            Id="6e5dc5c479c95b9d5251707517e0305928e60fc336dc0518c637aa2d8cd9c4a4",
            Manifest="366c57776677e5397ffb679067ab57a5e6350a4153167d10291fb720d9b386b7" };
        if (label=="0.2.17") return new Stamp { Label=label, Link="44768e034813343fce8089574aea5334943ba3c2bb4faa061be26625fa053e54",
            Exe="3d2d85bebb663a431c7e3d22395a02680d05eaf6161028a108fb83c4ca42bf5e",
            Id="5578178ea9dfb5e8c8f3d43b203c45e0ba55ad5921602082bd9607015136f60e",
            Manifest="8866e2993fecc7ed281b20b3e4fab778c6b0d17d31eb7c4633c922ff36b9d14f" };
        if (label=="0.2.18") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="ae188577038ce889793456d89c16d9dad73bafd5ff4a7fec7f84abdefd578491",
            Id="f1455759026e2607e53a7fbfe2f2e76209ebbb8f68deb1cf5b6afa502210d8ff",
            Manifest="8866e2993fecc7ed281b20b3e4fab778c6b0d17d31eb7c4633c922ff36b9d14f" };
        if (label=="0.2.19") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="0c481dae234694e2738bbb1180a5c1ed3afc57a3a335f7f334964865d5497143",
            Id="d777a8c9474939fb8880b81719d3dffa0e76746f1df6c67928f3edd43572119b",
            Manifest="8866e2993fecc7ed281b20b3e4fab778c6b0d17d31eb7c4633c922ff36b9d14f" };
        if (label=="0.2.20") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="544786873bb67677aef9deee1ecdf443269bb26fc5b214878c06d5a0bfeef1f0",
            Id="4b2ddff5ee0bb50d6d0876961b68a0893107b5b110072df0feeb69fe116f02bc",
            Manifest="8866e2993fecc7ed281b20b3e4fab778c6b0d17d31eb7c4633c922ff36b9d14f" };
        if (label=="0.2.21") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="8f9ffe248770d43a0482152760833568733cf430914bbcbf5ba729f3ce7802d0",
            Id="cab0cd4fde6883f225c4ca74f0acaa7290367e219785732ec16bb1832cd6d1b3",
            Manifest="8866e2993fecc7ed281b20b3e4fab778c6b0d17d31eb7c4633c922ff36b9d14f" };
        if (label=="0.2.22") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="e6b80129b2b5094391b14e7d4d4d7eb86244e312d0da6ab8a46aa89411c00524",
            Id="9e6587a80db5e2a51c9e496adba78b69c615a54e6043b8c5138df90c2176077e",
            Manifest="1ecf1c459741be8457e4cf4a7eea5b455ebf0a33b81df75bc26e40f88b259577" };
        if (label=="0.2.23") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="5edc1fe9d8048dbf9fc7ea33f13aa3e3ee674cf47a76ac54a53ec62492f3aa43",
            Id="c3c0fc5cce3d0618dbe965a97d7019a7d4a6a077e600895a4f70bf53cd26e97c",
            Manifest="e9d42729b961cef0aff7ee9aa8fbc22d1df2195dd7842fb3836973fb5fb251c8" };
        if (label=="0.2.24") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="7484f6ab1671d044c3503916d949acd7c48630b0a8993bdd747fcfbdd6ea0e19",
            Id="905fce86ec7265bf61bf7074e74d3c91d7d6a60b194323892219dd2998310ef2",
            Manifest="b2306abbbd37ab07ef791d9be6ad343cfd63261d3e3e5d17393d78a3b235f6f0" };
        if (label=="0.2.46") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="9c3d9ae42e6b6a36c17f61086ac096ba3324e151a4f4349408d11aaeba2d89b7",
            Id="3722904a1fbf7c130a1016c2ab1384762922b0d398e2e6b7c963cfc7bd33b4ac",
            Manifest="a3978eb49adfe8c85a248dd0c865a9bce39e48c010d4807b3009aad33840ffd6" };
        if (label=="0.2.43") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="2de0a470a7a9cb177dfe519d0002c0b8017ecd93d3db76186a9049dbe20e89f9",
            Id="52a804b98dc0676533a41c5bc8ee7f902a06ced14edbf345c057773a70e76ae5",
            Manifest="b7ed58bdba10b68ee880f559033a4978706b3b772924417870c5c76e3062519b" };
        if (label=="0.2.40") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="18615733b1eccc27755e725134b050da5f6e424a61561c07bbd23bf7f1aa3cd9",
            Id="88d396c97b495c2500c0fef4283756be521afcceae6aac9ec849bcb918d9b7af",
            Manifest="b46e1d16876535b4f8830139428ec7511d8744d0b4ab74ea54146bd0ccb401ad" };
        if (label=="0.2.38") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="0776614c011ba667acd5ba055d0c05ca6631cfa9bb6eb8b2e953e7c0a6a3a2a3",
            Id="5679388d01a7b0a8a8f3743ee706f6e9e42c47c82aa781a2955355cd8ed2c93a",
            Manifest="08839d832d309586e68900eb698a547414943ff7550c3fc4062c3e9d5fc3522f" };
        if (label=="0.2.28") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="1045a6f71d91260e171ff85460936a95ea5523a4782e9f4ea8b6e04523260609",
            Id="0ba5c1b6112ba8b94a576e5de8c56a6faadb73c3d9dc9d93e97f8e61b191fe92",
            Manifest="ec39d722488ff5e2497039273b3644b4aa64b04e364cd5f3f78d339c5bd977c5" };
        if (label=="0.2.27") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="c424b3ff9025b18bec67cc6fe91b7c1a3f6dc7e98f8d8291a82fc2cbe5799d7f",
            Id="28f57a4db37094e142f4dea986e42797c324d32ee78296fd95739c8f2dc82142",
            Manifest="ec39d722488ff5e2497039273b3644b4aa64b04e364cd5f3f78d339c5bd977c5" };
        if (label=="0.2.26") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="8764761567d54ece93c8c266776594336bee418336ae96fd7965407df4c2f160",
            Id="0c8215649ca9ee3e1b3a819abf7728b0f8f35e8a750470f252a72f51021f2484",
            Manifest="1577f5af7b1dd0e9463e9af25e9aeeec26e5a4478767cce45e087892cc7dc949" };
        if (label=="0.2.25") return new Stamp { Label=label, Link="a4ca8498d70d80d986e8af256ccd3bfc6add9b7c53f7ffec31bffc7ee72a3613",
            Exe="42910b010c009d5697df227b5467ccbdc61bc60af5a964410ab04a120d243a21",
            Id="c7085cdbfa6bbb067779af47296c3171d78d5914eb11939ae976340b93a2906f",
            Manifest="46ad359cf51720fcac6ea6ad725097e8be82abfb9e2d08624c6ac95e32621602" };
        return null;
    }
    static Stamp Lookup(string dir,string label) {
        string path=Path.Combine(dir,Receipt);
        Stamp known=Historical(label);
        if (!Present(path)) { Require(known!=null); return known; }
        string raw=Utf8.GetString(Read(path,512));
        string[] f=raw.Split('\n');
        Require(f.Length==6 && f[0]=="managed-r6-v1" && f[1]==label &&
            IsHash(f[2]) && IsHash(f[3]) && IsHash(f[4]) && IsHash(f[5]));
        Require(known==null || raw==known.Encode());
        return new Stamp {Label=f[1],Exe=f[2],Link=f[3],Id=f[4],Manifest=f[5]};
    }

    // A running desktop cannot be opened with DELETE access. Verify its
    // exact installed image while pinning its ancestry, without writing a
    // receipt, loading code from the target, or touching the user's settings.
    internal static bool IsVerifiedOlderDesktop(string path) {
        try {
            if (String.IsNullOrWhiteSpace(path) || !Names.Equals(path,Path.GetFullPath(path))) return false;
            string dir=Path.GetDirectoryName(path);
            string label=Path.GetFileName(dir);
            if (!Names.Equals(path,Path.Combine(Home,label,Main))) return false;
            var here=FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location);
            if (Label(label)>=Label(here.ProductVersion)) return false;
            using (var pin=new Plan()) {
                pin.Pin(dir,false);
                CheckStreams(dir);
                var stamp=Lookup(dir,label);
                string receipt=Path.Combine(dir,Receipt);
                if (Present(receipt)) CheckStreams(receipt);
                using (var h=Lock(path,false,false))
                using (var stream=new FileStream(h,FileAccess.Read)) {
                    CheckStreams(path);
                    var info=FileVersionInfo.GetVersionInfo(path);
                    return info.ProductName=="海斗小抄" && info.ProductVersion==label && Digest(stream)==stamp.Exe;
                }
            }
        } catch(Exception) { return false; }
    }

    // Lock path components in order. Never follow a junction, symbolic link,
    // cloud placeholder or secondary hard link. Delete by checked handle only.
    const uint Attributes=128, Remove=0x10000, ReadData=0x80000000;
    const uint OpenFlags=0x02200000; // BACKUP_SEMANTICS | OPEN_REPARSE_POINT
    [StructLayout(LayoutKind.Sequential)] struct Info {
        internal uint attrs,ctlo,cthi,atlo,athi,wtlo,wthi,volume,hi,lo,links,indexHi,indexLo;
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct StreamInfo {
        internal long size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=296)] internal string name;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string p,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h,int kind,ref int data,uint size);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr FindFirstStreamW(string p,int level,out StreamInfo info,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool FindNextStreamW(IntPtr h,out StreamInfo info);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);

    static void CheckStreams(string path) {
        StreamInfo st;
        IntPtr h=FindFirstStreamW(path,0,out st,0);
        if (h==new IntPtr(-1)) { Require(Marshal.GetLastWin32Error()==38); return; }
        try { Require(st.name=="::$DATA" && !FindNextStreamW(h,out st) && Marshal.GetLastWin32Error()==38); }
        finally { FindClose(h); }
    }
    static void Ordinary(SafeFileHandle h,bool dir) {
        Info info;
        Require(GetFileInformationByHandle(h,out info) && (info.attrs&0x441400)==0 &&
            ((info.attrs&16)!=0)==dir && (dir || info.links==1));
    }
    static SafeFileHandle Lock(string path,bool dir,bool remove) {
        SafeFileHandle h=CreateFile(path,(dir?Attributes:ReadData)|(remove?Remove:0),
            dir?3u:(remove?0u:1u),IntPtr.Zero,3,OpenFlags,IntPtr.Zero);
        try {
            if (h.IsInvalid) throw new InvalidDataException("unverified retirement target",
                new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            Ordinary(h,dir);
            if (remove) CheckStreams(path);
            return h;
        } catch { h.Dispose(); throw; }
    }
    static bool Present(string path) {
        try { File.GetAttributes(path); return true; }
        catch(FileNotFoundException) {return false;}
        catch(DirectoryNotFoundException) {return false;}
    }
    static byte[] Read(string path,int limit) {
        using (var h=Lock(path,false,false))
        using (var stream=new FileStream(h,FileAccess.Read))
        using (var reader=new BinaryReader(stream)) {
            Require(stream.Length>0 && stream.Length<=limit);
            byte[] value=reader.ReadBytes((int)stream.Length);
            Require(value.Length==stream.Length);
            return value;
        }
    }
    static string Hash(string path) {
        using (var h=Lock(path,false,false))
        using (var stream=new FileStream(h,FileAccess.Read)) return Digest(stream);
    }
    sealed class Plan : IDisposable {
        readonly List<SafeFileHandle> anchors=new List<SafeFileHandle>();
        readonly List<SafeFileHandle> dirs=new List<SafeFileHandle>();
        readonly List<FileStream> files=new List<FileStream>();
        internal void Pin(string path,bool remove) {
            string full=Path.GetFullPath(path);
            Require(Names.Equals(path,full) && !full.StartsWith(@"\\") && full.Length>3
                    && new DriveInfo(Path.GetPathRoot(full)).DriveType==DriveType.Fixed);
            var chain=new Stack<string>();
            for (var d=new DirectoryInfo(full);d.Parent!=null;d=d.Parent) chain.Push(d.FullName);
            while (chain.Count>0) {
                bool last=remove && chain.Count==1;
                (last?dirs:anchors).Add(Lock(chain.Pop(),true,last));
            }
        }
        internal void DirectoryEntry(string path) { dirs.Add(Lock(path,true,true)); }
        internal void FileEntry(string path,long size,string hash) {
            var handle=Lock(path,false,true);
            FileStream stream;
            try {stream=new FileStream(handle,FileAccess.Read);}
            catch { handle.Dispose();throw; }
            files.Add(stream);
            Require((size<0 || stream.Length==size) && Digest(stream)==hash);
        }
        static void Discard(SafeFileHandle h,bool dir) {
            Ordinary(h,dir);
            int yes=1;
            Require(SetFileInformationByHandle(h,4,ref yes,4)); // FileDispositionInfo
        }
        internal void Commit() {
            foreach (var stream in files) {Discard(stream.SafeFileHandle,false);stream.Dispose();}
            for(int i=dirs.Count-1;i>=0;i--){Discard(dirs[i],true);dirs[i].Dispose();}
        }
        public void Dispose() {
            foreach(var stream in files)stream.Dispose();
            foreach(var h in dirs)h.Dispose();
            foreach(var h in anchors)h.Dispose();
        }
    }

    static Dictionary<string,Entry> Entries(byte[] doc,bool allowPriorTitle=false) {
        Manifest m;
        using (var s=new MemoryStream(doc))
            m=(Manifest)new DataContractJsonSerializer(typeof(Manifest)).ReadObject(s);
        Require(m!=null && m.version=="r6" && (m.name=="海斗小抄" || (allowPriorTitle && m.name=="海克斯符文助手")) && m.files!=null
            && m.files.Length>0 && m.files.Length<=20000);
        var index=new Dictionary<string,Entry>(StringComparer.Ordinal);
        foreach (Entry e in m.files) {
            Require(e!=null && e.bytes>=0 && IsHash(e.sha256) && e.path!=null);
            string p=e.path;
            Require(p.StartsWith("dist/") || p.StartsWith("mvp/") || p.StartsWith("licenses/")
                    || p.StartsWith("resources/") || p.StartsWith("runtime/"));
            foreach(string part in p.Split('/'))
                Require(part.Length>0 && !part.EndsWith(".") && !part.EndsWith(" ") &&
                        part.IndexOfAny(Path.GetInvalidFileNameChars())<0);
            index.Add(p,e);
        }
        foreach(string required in new[]{"runtime/python/pythonw.exe","runtime/node/node.exe","mvp/vision/start.py"})
            Require(index.ContainsKey(required) && index[required].bytes>0);
        return index;
    }
    // Two 64-character player-library keys already bring a normal installation
    // to MAX_PATH. Only extend the path after pinning the fixed application root.
    // Enumerate bare names with Win32 and keep every ancestor open against moves.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct DataEntry {
        public uint attributes, createdLow, createdHigh, accessedLow, accessedHigh,
                    writtenLow, writtenHigh, high, low, reserved1, reserved2;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=14)] public string shortName;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr FindFirstFileW(string search,out DataEntry entry);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool FindNextFileW(IntPtr handle,out DataEntry entry);
    static List<string> DataNames(string directory) {
        var names=new List<string>();
        DataEntry entry;
        IntPtr search=FindFirstFileW(directory+@"\*",out entry);
        if (search==new IntPtr(-1)) {
            Require(Marshal.GetLastWin32Error()==2);
            return names;
        }
        try {
            do {
                if(entry.name!="." && entry.name!="..") names.Add(entry.name);
            } while(FindNextFileW(search,out entry));
            Require(Marshal.GetLastWin32Error()==18);
        } finally { FindClose(search); }
        return names;
    }
    static void DirectoryContents(Plan plan,string path,string rel,Dictionary<string,Entry> allowed,
                                  HashSet<string> subdirs) {
        foreach(string leaf in DataNames(path)) {
            string file=path+@"\"+leaf;
            string child=rel+leaf;
            if (subdirs.Remove(child)) {
                plan.DirectoryEntry(file);
                DirectoryContents(plan,file,child+"/",allowed,subdirs);
            } else {
                Entry e;
                Require(allowed.TryGetValue(child,out e));
                plan.FileEntry(file,e.bytes,e.sha256);
                allowed.Remove(child);
            }
        }
    }
    static void Cache(Plan plan,string folder,Stamp s,bool allowPriorTitle=false) {
        Protect(folder);
        plan.Pin(folder,true);
        byte[] doc=Read(Path.Combine(folder,"manifest.json"),8*1024*1024);
        Require(Digest(doc)==s.Manifest);
        var entries=Entries(doc,allowPriorTitle);
        var subdirs=new HashSet<string>(StringComparer.Ordinal);
        foreach (string item in entries.Keys)
            for (int n=item.IndexOf('/');n>=0;n=item.IndexOf('/',n+1))
                subdirs.Add(item.Substring(0,n));
        entries.Add("manifest.json",new Entry {bytes=doc.Length,sha256=s.Manifest});
        entries.Add(".complete",new Entry {bytes=64,sha256=Digest(Utf8.GetBytes(s.Id))});
        DirectoryContents(plan,@"\\?\"+folder,"",entries,subdirs);
        Require(entries.Count==0 && subdirs.Count==0);
    }
    static void App(Plan plan,string dir,Stamp s) {
        Protect(dir);
        string exe=Path.Combine(dir,Main);
        var version=FileVersionInfo.GetVersionInfo(exe);
        Require(version.ProductVersion==s.Label && version.ProductName=="海斗小抄");
        var files=new Dictionary<string,string>{{Main,s.Exe}};
        // Upgrade staging can leave the exact historical desktop alone if
        // interrupted before the helper is installed. Never infer this for
        // an unknown build or for an altered helper.
        bool helper=Present(Path.Combine(dir,Helper));
        if (helper) { Require(IsHash(s.Link)); files.Add(Helper,s.Link); }
        else Require(Historical(s.Label)!=null);
        if (Present(Path.Combine(dir,Receipt))) files.Add(Receipt,Digest(Utf8.GetBytes(s.Encode())));
        foreach (string child in Directory.EnumerateFileSystemEntries(dir))
            Require(files.Remove(Path.GetFileName(child)));
        Require(files.Count==0);
        if (helper) plan.FileEntry(Path.Combine(dir,Helper),-1,s.Link);
        plan.FileEntry(exe,-1,s.Exe);
        if (Present(Path.Combine(dir,Receipt))) plan.FileEntry(Path.Combine(dir,Receipt),-1,Digest(Utf8.GetBytes(s.Encode())));
    }
    static void WriteReceipt(string path,Stamp s) {
        byte[] b=Utf8.GetBytes(s.Encode());
        using (var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            file.Write(b,0,b.Length);
            file.Flush(true);
        }
    }

    // Manual external launch only. InstallFile has already hashed both files.
    // This receipt records ownership, not a successful launch or a binding.
    internal static void RecordCopy(string dir,string desktopHash,string linkHash) {
        try {
            var a=Assembly.GetExecutingAssembly();
            string label=FileVersionInfo.GetVersionInfo(a.Location).ProductVersion;
            Label(label);
            Require(Names.Equals(dir,Path.Combine(Home,label)));
            using (var pin=new Plan()) {
                pin.Pin(dir,false);
                string path=Path.Combine(dir,Receipt);
                if (Present(path)) return;
                using (var exe=Lock(Path.Combine(dir,Main),false,false))
                using (var link=Lock(Path.Combine(dir,Helper),false,false)) {
                    var s=new Stamp {Label=label,Exe=Hex(Convert.FromBase64String(desktopHash)),
                        Link=Hex(Convert.FromBase64String(linkHash))};
                    using (var reader=new StreamReader(a.GetManifestResourceStream("Rune.payload.id"))) s.Id=reader.ReadToEnd().Trim();
                    Require(IsHash(s.Id) && IsHash(s.Exe) && IsHash(s.Link));
                    using (var resource=a.GetManifestResourceStream("Rune.payload.zip"))
                    using (var archive=new ZipArchive(resource,ZipArchiveMode.Read)) {
                        var doc=archive.GetEntry("manifest.json");
                        Require(doc!=null && doc.Length>0 && doc.Length<=8*1024*1024);
                        using (var content=doc.Open()) s.Manifest=Digest(content);
                    }
                    WriteReceipt(path,s);
                }
            }
        } catch (Exception e) { Program.Log("manual copy record unavailable: "+e.GetType().Name); }
    }
    static Stamp Current() {
        Assembly assembly=Assembly.GetExecutingAssembly();
        string exe=assembly.Location;
        string label=FileVersionInfo.GetVersionInfo(exe).ProductVersion;
        Label(label);
        string dir=Path.Combine(Home,label);
        Require(Names.Equals(exe,Path.Combine(dir,Main)) && !String.IsNullOrEmpty(Program.Bundle));
        using (var pin=new Plan()) {
            pin.Pin(dir,false);
            pin.Pin(Program.Bundle,false);
            var s=new Stamp { Label=label,Exe=Hash(exe) };
            using (var reader=new StreamReader(assembly.GetManifestResourceStream("Rune.payload.id"))) s.Id=reader.ReadToEnd().Trim();
            Require(IsHash(s.Id) && Names.Equals(Path.GetFileName(Program.Bundle),s.Cache) &&
                Utf8.GetString(Read(Path.Combine(Program.Bundle,".complete"),64))==s.Id);
            using (var helper=assembly.GetManifestResourceStream("Rune.league.link")) s.Link=Digest(helper);
            Require(s.Link==Hash(Path.Combine(dir,Helper)));
            byte[] doc=Read(Path.Combine(Program.Bundle,"manifest.json"),8*1024*1024);
            s.Manifest=Digest(doc);
            // The bundled manifest is DEFLATE so .NET can verify it without
            // inflating the remaining Zstandard payload or trusting local hashes.
            var files=Entries(doc);
            using (var stream=assembly.GetManifestResourceStream("Rune.payload.zip"))
            using (var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                Require(archive.Entries.Count==files.Count+1);
                var original=archive.GetEntry("manifest.json");
                Require(original!=null && original.Length==doc.Length);
                using (var bundled=original.Open()) Require(Digest(bundled)==s.Manifest);
                foreach (var item in archive.Entries)
                    if (item.FullName!="manifest.json")
                        Require(files[item.FullName].bytes==item.Length && files.Remove(item.FullName));
                Require(files.Count==0);
            }
            string path=Path.Combine(dir,Receipt);
            if (Present(path)) Require(Utf8.GetString(Read(path,512))==s.Encode());
            else WriteReceipt(path,s);
            return s;
        }
    }

    static bool InUse(string current,string old,HashSet<string> caches) {
        foreach (string n in new[]{
                Path.GetFileNameWithoutExtension(Main),Path.GetFileNameWithoutExtension(Helper),"python","pythonw","node"}) {
            var processes=Process.GetProcessesByName(n);
            try {
                foreach(var p in processes) {
                    string path=LeagueAutoStart.RetirementImage(p.Id);
                    if (String.IsNullOrWhiteSpace(path) || Under(path,old)) return true;
                    if ((n==Path.GetFileNameWithoutExtension(Main)||n==Path.GetFileNameWithoutExtension(Helper))
                        && !Under(path,current)) return true;
                    foreach(string cache in caches) if (Under(path,cache)) return true;
                }
            } finally { foreach(var p in processes)p.Dispose(); }
        }
        return false;
    }
    static string[] Catalog() {
        using (var pin=new Plan()) {
            pin.Pin(Home,false);
            return Directory.GetDirectories(Home);
        }
    }
    static bool SameCatalog(string[] dirs) {
        var now=new HashSet<string>(Catalog(),Names);
        return now.Count==dirs.Length && now.SetEquals(dirs);
    }
    // PackageDownload stages at most one versioned executable. A stale
    // staging folder never owns a cache and is never itself a retirement target.
    static bool IsStaging(string dir) {
        const string prefix=".download-", product="HextechAssistant-", suffix=".exe";
        string name=Path.GetFileName(dir);
        Guid nonce;
        if (!name.StartsWith(prefix,StringComparison.Ordinal) ||
            !Guid.TryParseExact(name.Substring(prefix.Length),"N",out nonce) ||
            name!=prefix+nonce.ToString("N")) return false;
        CheckStreams(dir);
        bool found=false;
        foreach (string path in Directory.EnumerateFileSystemEntries(dir)) {
            string file=Path.GetFileName(path);
            if (found || !file.StartsWith(product,StringComparison.Ordinal) ||
                !file.EndsWith(suffix,StringComparison.Ordinal)) return false;
            Label(file.Substring(product.Length,file.Length-product.Length-suffix.Length));
            using (var entry=Lock(path,false,false)) CheckStreams(path);
            found=true;
        }
        return true;
    }
    // Never remove the directory. An empty version folder is not a cache
    // consumer, but only while its ancestry, streams and contents are clean.
    static bool IsEmptyVersion(string dir) {
        Label(Path.GetFileName(dir));
        CheckStreams(dir);
        foreach (string entry in Directory.EnumerateFileSystemEntries(dir)) return false;
        return true;
    }
    static IEnumerable<string> CacheRoots() {
        foreach(var parent in new[]{Local,Path.GetTempPath()})
            foreach(var relative in new[]{@"HextechRuneAssistant\bundles","Hextech"})
                yield return Path.Combine(parent,relative);
    }
    // Earlier releases could retire the managed image while retaining a
    // possibly shared bundle. Only the embedded history may identify one
    // without an installation. Neither a local receipt nor a name suffices.
    static List<Stamp> DetachedCaches(string[] dirs) {
        var found=new List<Stamp>();
        string active=Path.GetFileName(Program.Root);
        if (!Names.Equals(Program.Root,Path.Combine(Home,active))) return found;
        Version limit=Label(active);
        var keys=new HashSet<string>(Names);
        foreach (string root in CacheRoots()) {
            if (!Directory.Exists(root)) continue;
            using (var pin=new Plan()) {
                pin.Pin(root,false);
                foreach(string folder in Directory.EnumerateDirectories(root,"r6-*"))
                    keys.Add(Path.GetFileName(folder));
            }
        }
        if (keys.Count==0) return found;
        var installed=new HashSet<string>(dirs,Names);
        // Project build numbers carry at 100. The exact record, including
        // its original payload and manifest digests, is still required.
        if (limit==null || limit.Major!=0) return found;
        for (int build=186;build<=9999 && build<(long)limit.Minor*100+limit.Build;build++) {
            string label=new Version(0,build/100,build%100).ToString();
            Stamp stamp=Historical(label);
            if (stamp==null || !keys.Contains(stamp.Cache) || Label(label)>=limit) continue;
            string dir=Path.Combine(Home,label);
            if (installed.Contains(dir)) {
                using (var pin=new Plan()) {
                    pin.Pin(dir,false);
                    if (!IsEmptyVersion(dir)) continue;
                }
            }
            found.Add(stamp);
        }
        return found;
    }
    static bool TryOld(Stamp current,string old,string[] dirs,Func<bool> stillIdle=null,Stamp detached=null) {
        string active=Path.Combine(Home,current.Label);
        string label=Path.GetFileName(old);
        if (Label(label)>=Label(current.Label)) return false;
        using (var plan=new Plan()) {
            if (detached==null) {
                plan.Pin(old,true);
                if (!File.Exists(Path.Combine(old,Main))) return false;
            }
            Stamp item=detached??Lookup(old,label);
            var caches=new HashSet<string>(Names);
            bool shared=Names.Equals(current.Cache,item.Cache);
            var transient=new List<string>();
            foreach (string dir in dirs) {
                if ((detached==null && Names.Equals(dir,old))||Names.Equals(dir,active)) continue;
                try {
                    using(var p=new Plan()) {
                        p.Pin(dir,false);
                        if (IsStaging(dir) || IsEmptyVersion(dir)) { transient.Add(dir); continue; }
                        string peer=Path.GetFileName(dir);
                        if (Names.Equals(dir,old) || !Present(Path.Combine(dir,Main)) ||
                            Names.Equals(Lookup(dir,peer).Cache,item.Cache)) shared=true;
                    }
                } catch { shared=true; }
            }
            if (!shared) {
                foreach(var root in CacheRoots()) {
                    string path=Path.Combine(root,item.Cache);
                    if (Present(path)) caches.Add(path);
                }
            }
            if (detached!=null && caches.Count==0) return true;
            if (InUse(active,old,caches)) return false;
            foreach (string path in caches) {
                if (stillIdle!=null && !stillIdle()) return false;
                Cache(plan,path,item);
            }
            if (stillIdle!=null && !stillIdle()) return false;
            if (detached==null) App(plan,old,item);
            bool done=false;
            LeagueAutoStart.RetireIfCommitted(delegate {
                if (!SameCatalog(dirs)||InUse(active,old,caches)) return;
                if (caches.Count!=0) foreach (string dir in transient) {
                    plan.Pin(dir,false);
                    if (!IsStaging(dir) && !IsEmptyVersion(dir)) return;
                }
                // Recheck the shutdown budget and the current League session
                // under the settings lock. Never interrupt an accepted commit.
                if (stillIdle!=null && !stillIdle()) return;
                plan.Commit();
                done=true;
            });
            return done;
        }
    }
    // A normal start with only the current version checks directory names.
    // No archive, executable hashing, process list, registry or task lookup.
    static bool HasCandidate(string[] dirs) {
        string label=Path.GetFileName(Program.Root);
        if (!Names.Equals(Program.Root,Path.Combine(Home,label))) return false;
        Version active=Label(label);
        foreach (string dir in dirs) {
            if (Names.Equals(dir,Program.Root)) continue;
            try {
                string old=Path.GetFileName(dir);
                if (Label(old)>=active) continue;
                using (var pin=new Plan()) {
                    pin.Pin(dir,false);
                    if (!Present(Path.Combine(dir,Main))) continue;
                    Lookup(dir,old);
                    if (Present(Path.Combine(dir,Helper)) || Historical(old)!=null) return true;
                }
            } catch (Exception error) {
                Version prior;
                if (Version.TryParse(Path.GetFileName(dir),out prior))
                    Program.Log("retirement skipped "+prior+" during candidate check: "+error.GetType().Name);
            }
        }
        return false;
    }
    internal static void RecordCurrent() {
        try { lock(receiptGuard) Current(); }
        catch(Exception e) { Program.Log("retirement record unavailable: "+e.GetType().Name); }
    }
    internal static void Sweep() { SweepOnce(null); }
    internal static void Sweep(Func<bool> stillIdle) { SweepOnce(stillIdle); }
    // False permits a bounded retry by the caller. Never spin here or start
    // a worker that can outlive the current desktop.
    internal static bool SweepOnce(Func<bool> stillIdle) { return SweepWithReport(stillIdle,null); }
    internal static bool SweepWithReport(Func<bool> stillIdle,List<string> removed) {
        if (Interlocked.Exchange(ref busy,1)!=0) return false;
        try {
            if (stillIdle!=null && !stillIdle()) return false;
            string[] dirs=Catalog();
            var detached=DetachedCaches(dirs);
            if (detached.Count==0 && !HasCandidate(dirs)) return true;
            bool committed=false;
            LeagueAutoStart.RetireIfCommitted(delegate { committed=true; });
            if (!committed || (stillIdle!=null && !stillIdle())) return false;
            Stamp current;
            lock(receiptGuard) current=Current();
            foreach (string old in dirs) {
                if (Names.Equals(old,Path.Combine(Home,current.Label))) continue;
                if (stillIdle!=null && !stillIdle()) return false;
                try {
                    Version version;
                    if (!Version.TryParse(Path.GetFileName(old),out version)) continue;
                    if (TryOld(current,old,dirs,stillIdle)) {
                        // Only a committed program removal counts. Detached caches never do.
                        if (removed!=null) removed.Add(Path.GetFileName(old));
                        Program.Log("retired managed version "+Path.GetFileName(old));
                        dirs=Catalog();
                    }
                } catch(Exception e) { Program.Log("retirement skipped: "+e.GetType().Name); }
            }
            bool pending=false;
            foreach (var item in detached) {
                if (stillIdle!=null && !stillIdle()) return false;
                try {
                    if (!TryOld(current,Path.Combine(Home,item.Label),dirs,stillIdle,item)) pending=true;
                } catch(Exception e) {
                    pending=true;
                    Program.Log("detached cache skipped: "+e.GetType().Name);
                }
            }
            return !pending && !HasCandidate(Catalog());
        } catch(Exception e) {
            Program.Log("retirement unavailable: "+e.GetType().Name);
            return false;
        } finally { Interlocked.Exchange(ref busy,0); }
    }
}
