using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Microsoft.Win32;
using System.Windows.Forms;

internal static partial class LeagueAutoStart {
    const string RemoveKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\LOLHextechAssistant";
    const string RemoveOwner="LOLHextechAssistant.Uninstall.v1";
    internal const string UninstallWorkerArg="--finish-uninstall";

    static bool OwnedRemoval(RegistryKey key) {
        return key!=null && Object.Equals(key.GetValue("Owner"),RemoveOwner)
            && Object.Equals(key.GetValue("DisplayName"),ShortcutName);
    }
    // Allow retry if the first write was interrupted before DisplayName.
    static bool CanRegisterRemoval(RegistryKey key) {
        return OwnedRemoval(key) || (key.SubKeyCount==0 && (key.ValueCount==0 ||
                (key.ValueCount==1 && Object.Equals(key.GetValue("Owner"),RemoveOwner))));
    }
    internal static bool VerifyRemovalEntry() {
        using (var key=Registry.CurrentUser.OpenSubKey(RemoveKey)) return CurrentRemoval(key);
    }
    static bool CurrentRemoval(RegistryKey key) {
        return OwnedRemoval(key) &&
            Object.Equals(key.GetValue("DisplayVersion"),Path.GetFileName(AppDir)) &&
            Object.Equals(key.GetValue("InstallLocation"),AppDir) &&
            Object.Equals(key.GetValue("DisplayIcon"),"\""+Installed+"\",0") &&
            Object.Equals(key.GetValue("UninstallString"),"\""+Installed+"\" --uninstall") &&
            Object.Equals(key.GetValue("Publisher"),"B 站 @百香里_") &&
            Object.Equals(key.GetValue("NoModify"),1) && Object.Equals(key.GetValue("NoRepair"),1);
    }

    internal static bool EnsureRemovalEntry() {
        try {
            using (var guard=new Mutex(false,SettingsMutex)) {
                if (!Enter(guard,1000)) return false;
                try {
                    if (!IsManagedDesktop || NewerInstalled()) return false;
                    using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey))
                        if (key==null || !Object.Equals(key.GetValue(VerifiedDesktop),Path.GetFileName(AppDir))) return false;
                    RegisterUninstall();
                    if (VerifyRemovalEntry()) return true;
                    Program.Log("uninstall entry mismatch, retaining previous version");
                } finally { guard.ReleaseMutex(); }
            }
        } catch(Exception error) { Program.Log("uninstall readback: "+error.Message); }
        return false;
    }

    // Never publish the download location or an uncommitted staging copy.
    internal static void RegisterUninstall() {
        try {
            if (!IsManagedDesktop || NewerInstalled()) return;
            string label=Path.GetFileName(AppDir);
            using (var key=Registry.CurrentUser.OpenSubKey(PreferenceKey)) {
                if (key==null || !Object.Equals(key.GetValue(VerifiedDesktop),label)) return;
            }
            string command="\""+Installed+"\" --uninstall";
            string icon="\""+Installed+"\",0";
            const string publisher="B 站 @百香里_";
            using(var old=Registry.CurrentUser.OpenSubKey(RemoveKey)) {
                if (old!=null && (!CanRegisterRemoval(old) || CurrentRemoval(old))) return;
            }
            using(var key=Registry.CurrentUser.CreateSubKey(RemoveKey)) {
                if (!CanRegisterRemoval(key)) return;
                key.SetValue("Owner",RemoveOwner);
                key.SetValue("DisplayName",ShortcutName);
                key.SetValue("Publisher",publisher);
                key.SetValue("InstallLocation",AppDir);
                key.SetValue("DisplayIcon",icon);
                key.SetValue("UninstallString",command);
                key.SetValue("NoModify",1,RegistryValueKind.DWord);
                key.SetValue("NoRepair",1,RegistryValueKind.DWord);
                key.SetValue("DisplayVersion",label);
            }
        } catch(Exception error) { Program.Log("uninstall registration: "+error.Message); }
    }

    static void CheckRemoval(bool? keepPersonal=null) {
        if (!IsManagedDesktop || NewerInstalled())
            throw new InvalidOperationException("请从开始菜单打开当前安装的海斗小抄再卸载。");
        // A fallback or custom profile does not authorize clearing another
        // profile. Check in both the requesting desktop and the removal worker.
        if (keepPersonal==false && !SamePath(Program.Profile,
                Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(AppDir)),"run")))
            throw new InvalidOperationException("当前资料目录与默认目录不一致。请勾选「保留个人设置和自建套路」后重试。");
        using(var key=Registry.CurrentUser.OpenSubKey(PreferenceKey)) {
            if (key==null || !Object.Equals(key.GetValue(VerifiedDesktop),Path.GetFileName(AppDir)))
                throw new InvalidOperationException("程序版本已变化，请重新打开助手。");
        }
        using(var key=Registry.CurrentUser.OpenSubKey(RemoveKey)) {
            if (OwnedRemoval(key) && !SamePath((string)key.GetValue("InstallLocation"),AppDir))
                throw new InvalidOperationException("已安装的版本发生变化，请从开始菜单重新打开。");
        }
    }

    static void RemoveIntegration() {
        string linked=LinkPath();
        dynamic folder=Scheduler().GetFolder("\\");
        dynamic registered=LoginTask(folder);
        // An explicitly disabled manual upgrade may leave its old path.
        // A dormant preference alone authorizes no file deletion or launch.
        bool dormant=registered==null && ReadLaunchChoice()==LaunchChoice.Disabled &&
            ManagedRetirement.DormantInstallPath(linked,Helper);
        if ((linked!=null && !SamePath(linked,Helper) && !dormant) ||
                (registered!=null && !ValidAction(registered,Helper)))
            throw new InvalidOperationException("启动联动指向其他位置，请检查安装版本。");
        var legacy=InspectLegacy(folder,ClientImage(),false);
        if (legacy.Issue!=null) throw new InvalidOperationException(legacy.Issue);
        var state=ChangeLink(false,ClientImage());
        if (state.Text!="已关闭" || LoginTask(folder)!=null || ClientTask(folder)!=null ||
            ReadCommand()!=null || BoundTarget()!=null)
            throw new InvalidOperationException("启动联动尚未完全解除，请关闭游戏联动后重试。");
    }

    static void RemovePreferences(bool keep,bool keepDisabled) {
        using(var key=Registry.CurrentUser.OpenSubKey(PreferenceKey,true)) {
            if (key!=null) {
                foreach(string name in new[]{LinkImage,LinkTarget,VerifiedDesktop,DesktopCreated})
                    key.DeleteValue(name,false);
                // ChangeLink(false) writes Disabled. Only preserve a deliberate
                // opt-out made before removal, never a stale target or task.
                if(keep && keepDisabled) key.SetValue(LaunchPreference,(int)LaunchChoice.Disabled,RegistryValueKind.DWord);
                else key.DeleteValue(LaunchPreference,false);
                if(!keep) key.DeleteValue(ExitPreference,false);
            }
        }
        RemoveEmptyKey(PreferenceKey);
        RemoveEmptyKey(@"Software\LOLHextechAssistant");
        using(var key=Registry.CurrentUser.OpenSubKey(RemoveKey,true)) {
            if (!OwnedRemoval(key) || !SamePath(key.GetValue("InstallLocation") as string,AppDir)) return;
            foreach(string name in new[]{"DisplayVersion","Publisher","DisplayIcon","UninstallString",
                         "NoModify","NoRepair","InstallLocation","DisplayName","Owner"})
                key.DeleteValue(name,false);
        }
        RemoveEmptyKey(RemoveKey);
    }

    static void RemoveEmptyKey(string name) {
        using(var key=Registry.CurrentUser.OpenSubKey(name)) {
            if(key==null || key.SubKeyCount!=0 || key.ValueCount!=0) return;
        }
        Registry.CurrentUser.DeleteSubKey(name,false);
    }

    static bool RemoveShortcuts() {
        bool remaining=false;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        foreach(var special in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.DesktopDirectory}) {
            string directory=Environment.GetFolderPath(special);
            if (String.IsNullOrWhiteSpace(directory)) continue;
            foreach(string title in new[]{ShortcutName,"海克斯符文助手"}) {
                string file=Path.Combine(directory,title+".lnk");
                if (!File.Exists(file)) continue;
                try {
                    if(!ManagedRetirement.RemoveShortcut(file,delegate {
                        dynamic shortcut=shell.CreateShortcut(file);
                        return OwnedShortcut(shortcut,title==ShortcutName?ShortcutName:LegacyDescription,Installed);
                    })) remaining=true;
                } catch(Exception) { remaining=true; }
            }
        }
        return remaining;
    }

    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int kind);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(IntPtr handle,out uint pid);

    static ProcessStartInfo QuietWorker(string image,string arguments) {
        return new ProcessStartInfo(image,arguments) {
            UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true, RedirectStandardOutput=true,
            WorkingDirectory=Environment.SystemDirectory
        };
    }

    static void RequireReady(Process p) {
        var reply=p.StandardOutput.ReadLineAsync();
        if (!reply.Wait(15000) || reply.Result!="READY")
            throw new InvalidOperationException("卸载组件未能启动，请检查程序完整性和系统权限后重试。");
    }

    // --uninstall (the system entry) displays the same confirmation page as
    // the UI. This private child additionally requires a direct, authenticated
    // pipe from this exact installed process, never a command-line file path.
    internal static void BeginUninstall(bool keepPersonal) {
        CheckRemoval(keepPersonal);
        if (UpgradeHandoff.InProgress) throw new InvalidOperationException("正在更新，请稍后再卸载。");
        using (var worker=Process.Start(QuietWorker(Installed,UninstallWorkerArg))) {
            using(var input=worker.StandardInput) {
                RequireReady(worker);
                input.WriteLine(keepPersonal?"KEEP":"CLEAR");
                input.Flush();
            }
        }
    }

    internal static int RunUninstallWorker(string[] args) {
        uint pid;
        if (args.Length!=1 || !IsManagedDesktop ||
            !GetNamedPipeServerProcessId(GetStdHandle(-10),out pid) ||
            !SamePath(RetirementImage((int)pid),Installed)) return 2;
        bool start=false;
        try {
            bool fresh;
            using(var desktop=Process.GetProcessById((int)pid))
            using(var gate=new EventWaitHandle(false,EventResetMode.ManualReset,UpgradeHandoff.Busy,out fresh)) {
                if (!fresh || desktop.HasExited || desktop.SessionId!=Process.GetCurrentProcess().SessionId) return 2;
                CheckRemoval();
                Console.Out.WriteLine("READY");
                Console.Out.Flush();
                string choice=Console.ReadLine();
                if (choice!="KEEP" && choice!="CLEAR") return 2;
                start=true;
                if (!desktop.WaitForExit(40000)) throw new IOException("助手仍在退出，请稍后再试。");
                using(var guard=new Mutex(false,SettingsMutex)) {
                    if (!Enter(guard,10000)) throw new IOException("启动设置正在更新。");
                    try {
                        if (MutexExists(DesktopMutex)) throw new IOException("另一个助手仍在运行。");
                        CheckRemoval(choice=="KEEP");
                        string digest=ManagedRetirement.VerifyUninstall();
                        using(var cleanup=StartFinalizer(digest))
                        using(var input=cleanup.StandardInput) {
                            RequireReady(cleanup);
                            bool keepDisabled=choice=="KEEP" && ReadLaunchChoice()==LaunchChoice.Disabled;
                            RemoveIntegration();
                            bool remaining=ManagedRetirement.RemoveVerified(choice=="KEEP");
                            if(RemoveShortcuts()) remaining=true;
                            RemovePreferences(choice=="KEEP",keepDisabled);
                            input.WriteLine(remaining?"PARTIAL":(choice=="KEEP"?"KEPT":"DONE"));
                            input.Flush();
                        }
                    } finally { guard.ReleaseMutex(); }
                }
            }
            return 0;
        } catch(Exception error) {
            string reason=error is InvalidDataException ? "程序目录中有更改过的文件或链接，已停止清理。"
                :error is System.Runtime.InteropServices.COMException ? "无法清除 Windows 启动任务或快捷方式，请先在游戏联动中关闭自动启动。"
                :error.Message;
            if (start) MessageBox.Show("卸载尚未完成。"+Environment.NewLine+reason+
                Environment.NewLine+"请从安装目录重新打开助手后重试。","海斗小抄",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 2;
        }
    }

    // Windows keeps the worker image mapped until it returns. The last step
    // is a fixed, non-interactive script. No paths or script fragments are
    // interpolated into the command and no script files are written to disk.
    // Validate the live process, derive its fixed install path independently,
    // then verify it again after exit. Directory.Delete is nonrecursive.
    const string FinishCommand=@"-NoLogo -NoProfile -NonInteractive -STA -Command ""
$ErrorActionPreference='Stop'
$proc=[Diagnostics.Process]::GetProcessById([int]$env:HAIDOU_WORKER_PID)
$target=$proc.MainModule.FileName
$version=[Diagnostics.FileVersionInfo]::GetVersionInfo($target).ProductVersion
$root=[IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'),'LOLHextechAssistant')
$app=[IO.Path]::Combine($root,'app')
$folder=[IO.Path]::Combine($app,([Version]$version).ToString())
if($target -ne [IO.Path]::Combine($folder,'海克斯符文助手.exe')){exit 2}
$gate=[Threading.EventWaitHandle]::OpenExisting('Local\LOLHextechAssistant.Upgrade.v1')
function Check-AssistantPath {
  $part=$target
  while($part -and $part.Length -gt 3){
    if(([int][IO.File]::GetAttributes($part) -band 0x441400) -ne 0){throw 'invalid path'}
    $part=[IO.Path]::GetDirectoryName($part)
  }
}
Check-AssistantPath
Add-Type -AssemblyName System.Windows.Forms
# This last process outlives the removed executable. Never wait for a
# confirmation click or create files under the user's removed profile.
function New-RemovalNotice([string]$heading,[string]$detail,[bool]$warning){
  $area=[Windows.SystemParameters]::WorkArea
  $win=New-Object Windows.Window
  $win.Title=$heading
  $win.WindowStyle='None'
  $win.ResizeMode='NoResize'
  $win.ShowInTaskbar=$false
  $win.ShowActivated=$false
  $win.Topmost=$true
  $win.WindowStartupLocation='Manual'
  $win.Background='#020C15'
  $win.Width=[Math]::Min(414.0,$area.Width-24)
  $win.SizeToContent='Height'
  $win.FontFamily='Microsoft YaHei UI'
  $frame=New-Object Windows.Controls.Border
  $frame.Background=$win.Background
  $frame.BorderBrush='#AB8F56'
  $frame.BorderThickness='1'
  $frame.Padding='18,16,14,16'
  $dock=New-Object Windows.Controls.DockPanel
  $mark=New-Object Windows.Controls.TextBlock
  $mark.Text=if($warning){'!'}else{[char]0x2713}
  $mark.FontFamily='Segoe UI Symbol'
  $mark.FontSize=25
  $mark.Foreground='#EACC87'
  $mark.HorizontalAlignment='Center'
  $mark.VerticalAlignment='Center'
  $ring=New-Object Windows.Controls.Border
  $ring.Width=42
  $ring.Height=42
  $ring.BorderThickness='1'
  $ring.BorderBrush='#A8894F'
  $ring.CornerRadius='21'
  $ring.Margin='0,0,16,0'
  $ring.VerticalAlignment='Center'
  $ring.Child=$mark
  [void]$dock.Children.Add($ring)
  $close=New-Object Windows.Controls.TextBlock
  $close.Text=[char]0xd7
  $close.FontSize=18
  $close.Foreground='#CDC2A9'
  $close.Margin='12,-5,0,0'
  $close.VerticalAlignment='Top'
  [Windows.Controls.DockPanel]::SetDock($close,'Right')
  [void]$dock.Children.Add($close)
  $copy=New-Object Windows.Controls.StackPanel
  $title=New-Object Windows.Controls.TextBlock
  $title.Text=$heading
  $title.FontSize=16
  $title.FontWeight='Bold'
  $title.Foreground='#F0E6D2'
  $title.TextWrapping='Wrap'
  [void]$copy.Children.Add($title)
  $body=New-Object Windows.Controls.TextBlock
  $body.Margin='0,7,0,0'
  $body.Text=$detail
  $body.FontSize=14
  $body.LineHeight=21
  $body.Foreground='#CDC2A9'
  $body.TextWrapping='Wrap'
  [void]$copy.Children.Add($body)
  [void]$dock.Children.Add($copy)
  $frame.Child=$dock
  $win.Content=$frame
  $frame.Measure([Windows.Size]::new($win.Width,[double]::PositiveInfinity))
  $win.Left=$area.Right-$win.Width-12
  $win.Top=[Math]::Max($area.Top,$area.Bottom-$frame.DesiredSize.Height-12)
  return $win
}
function Show-RemovalNotice([string]$heading,[string]$detail,[bool]$warning){
  try{
    Add-Type -AssemblyName PresentationFramework
    $win=New-RemovalNotice $heading $detail $warning
    $loop=New-Object Windows.Threading.DispatcherFrame
    $timer=New-Object Windows.Threading.DispatcherTimer
    $timer.Interval=[TimeSpan]::FromSeconds($(if($warning){15}else{5}))
    $timer.Add_Tick({$timer.Stop();$loop.Continue=$false;$win.Close()})
    $win.Add_MouseLeftButtonDown({$win.Close()})
    $win.Add_Closed({$timer.Stop();$loop.Continue=$false})
    $win.Show()
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($loop)
  }catch{
    if($warning){[void][Windows.Forms.MessageBox]::Show($detail,$heading)}
  }
}
[Console]::WriteLine('READY')
$state=[Console]::ReadLine()
if($state -ne 'DONE' -and $state -ne 'KEPT' -and $state -ne 'PARTIAL'){exit 2}
try{
  if(-not $proc.WaitForExit(20000)){throw 'busy'}
  Check-AssistantPath
  $stream=[IO.File]::OpenRead($target)
  try{$sha=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($stream)).Replace('-','')}
  finally{$stream.Dispose()}
  if($sha -ne $env:HAIDOU_WORKER_SHA){throw 'changed'}
  Check-AssistantPath
  [IO.File]::Delete($target)
  foreach($d in @($folder,$app,$root)){
    try{[IO.Directory]::Delete($d,$false)}catch{break}
  }
  $gate.Dispose()
  if($state -eq 'PARTIAL'){
    Show-RemovalNotice ('海斗小抄 '+$version+' · 主程序已移除') '部分内容未能清理或核验。请检查助手安装和资料目录、快捷方式、桌面及下载目录。' $true
  }else{
    $detail=if($state -eq 'KEPT'){'已解除启动联动，个人设置和自建套路已保留。'}else{'已解除启动联动，并清除默认目录中的个人设置和自建套路。'}
    Show-RemovalNotice ('海斗小抄 '+$version+' 已卸载') $detail $false
  }
}catch{
  $gate.Dispose()
  Show-RemovalNotice ('海斗小抄 '+$version+' · 卸载未完成') ('请退出助手后检查以下文件。'+[Environment]::NewLine+$target) $true
  exit 2
}""";
    static Process StartFinalizer(string digest) {
        var info=QuietWorker(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),FinishCommand);
        info.EnvironmentVariables["HAIDOU_WORKER_PID"]=Process.GetCurrentProcess().Id.ToString();
        info.EnvironmentVariables["HAIDOU_WORKER_SHA"]=digest;
        return Process.Start(info);
    }
}

internal static partial class ManagedRetirement {
    // Only uninstallation is allowed to operate on the current package. No
    // arbitrary installation directory, payload id or digest comes from argv.
    internal static bool DormantInstallPath(string prior,string current) {
        if (String.IsNullOrEmpty(prior)) return false;
        try {
            var was=Path.GetFileName(Path.GetDirectoryName(prior));
            var now=Path.GetFileName(Path.GetDirectoryName(current));
            return Label(was)<Label(now) && Names.Equals(prior,Path.Combine(Home,was,Helper))
                && Names.Equals(current,Path.Combine(Home,now,Helper));
        } catch(Exception) {return false;}
    }
    static Stamp RemovalStamp() {
        var a=Assembly.GetExecutingAssembly();
        var label=FileVersionInfo.GetVersionInfo(a.Location).ProductVersion;
        Label(label);
        var dir=Path.Combine(Home,label);
        Require(Names.Equals(a.Location,Path.Combine(dir,Main)));
        using(var pin=new Plan()) {
            pin.Pin(dir,false);
            var s=new Stamp {Label=label,Exe=Hash(a.Location)};
            VerifyPackageStreams(a.Location);
            using(var reader=new StreamReader(a.GetManifestResourceStream("Rune.payload.id")))
                s.Id=reader.ReadToEnd().Trim();
            Require(IsHash(s.Id));
            using(var helper=a.GetManifestResourceStream("Rune.league.link")) s.Link=Digest(helper);
            using(var stream=a.GetManifestResourceStream("Rune.payload.zip"))
            using(var archive=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Read))
            using(var doc=archive.GetEntry("manifest.json").Open()) s.Manifest=Digest(doc);
            var receipt=Path.Combine(dir,Receipt);
            if(Present(receipt)) Require(Utf8.GetString(Read(receipt,512))==s.Encode());
            var helperPath=Path.Combine(dir,Helper);
            if(Present(helperPath)) Require(Hash(helperPath)==s.Link);
            return s;
        }
    }
    static Stamp verified;
    internal static string VerifyUninstall() {
        verified=RemovalStamp();
        return verified.Exe;
    }
    internal static bool RemoveShortcut(string file,Func<bool> matches) {
        using(var pin=new Plan()) {
            pin.Pin(Path.GetDirectoryName(file),false);
            string hash=Hash(file);
            if(!matches()) return false;
            pin.FileEntry(file,-1,hash);
            pin.Commit();
            return true;
        }
    }
    // The allow-list is rooted in this product's fixed per-user locations,
    // never a custom LOL_PROBE, working directory, game or downloads folder.
    const string IdPattern="[0-9a-f]{64}";
    const string PersonalPattern=@"run/(personal-playbooks\.json\.bak|(settings\.json|personal-playbooks\.json|card-layout(-v2)?\.txt)(\.[0-9a-f]{32}\.tmp)?)";
    const string PerformancePattern=@"performance/((latest|error)\.json(\.tmp)?|(samples|stages)(\.[1-3])?\.jsonl)";
    const string RuntimePattern=@"run/out/(desktop-check-[0-9a-f]{32}\.(json|tmp)|overlay-mode\.txt|(检测|面板|推荐|状态)-err\.log|(assistant|desktop(\.previous)?|overlay|state-overlay)\.log|assistant-health\.json(\.alt)?(\.tmp)?|advisor-issue\.json(\.tmp)?|assistant\.pid(\.guard|\.tmp|\.stale-[0-9]+-[0-9]+)?|(advice|states|slot-log|performance-(advisor|detection|overlay|state)(\.previous)?)\.jsonl|(scan-)?miss-[0-9]+\.(json|png))";
    const string VersionJson=@"(descriptor|hero-overview|source-manifest|source-meta|winrate)\.json";
    const string StatsPattern=@"run/data-updates(-v2)?/((active|history|previous|status)\.json|update\.lock|versions/"+IdPattern+"/("+VersionJson+@"|assets/(aug|champ|item)/[0-9]+\.png))|run/data-updates-v2/pending\.json";
    const string LibraryFiles=@"(manifest\.json|report\.html|reviewed-playbooks\.json|upstream-latest\.json|patches/[0-9]+\.[0-9]+/normal/(bands/(casual|high|mid|top)/)?(augments|core_builds|equipment_heroes|equipment_recommendation_heroes|hero_augment_items|hero_augments|hero_item_holdings|hero_item_recommendations|hero_items_raw|hero_items|hero_spells|heroes|item_metadata|meta)\.json)";
    const string LibraryPattern=@"player-library/(current\.json|"+IdPattern+@"/(latest\.json|public-index\.json|releases/"+IdPattern+"/"+LibraryFiles+"))";
    static readonly Regex PersonalFiles=new Regex(@"\A"+PersonalPattern+@"\z",RegexOptions.CultureInvariant);
    static readonly Regex GeneratedFiles=new Regex(@"\A("+RuntimePattern+"|"+StatsPattern+"|"+LibraryPattern+"|"+PerformancePattern+@")\z",RegexOptions.CultureInvariant);
    static readonly Regex GeneratedDirs=new Regex(@"\A(run(/(out|data-updates(-v2)?(/versions(/"+IdPattern+@"(/assets(/(aug|champ|item))?)?)?)?))?|performance|player-library(/"+IdPattern+@"(/releases(/"+IdPattern+@"(/patches(/[0-9]+\.[0-9]+(/normal(/bands(/(casual|high|mid|top))?)?)?)?)?)?)?)?)\z",RegexOptions.CultureInvariant);

    // data_update.atomic_bytes writes only v2 targets with a decimal process ID suffix.
    static readonly Regex StatsParts=new Regex(@"\Arun/data-updates-v2/((active|history|pending|previous|status)\.json|versions/"+IdPattern+"/("+VersionJson+@"|assets/(aug|champ|item)/[1-9][0-9]{0,8}\.png))\.(?<pid>[1-9][0-9]{0,9})\.part\z",RegexOptions.CultureInvariant);
    static bool IsStatsPart(string name) {
        if(!name.EndsWith(".part",StringComparison.Ordinal)) return false;
        var match=StatsParts.Match(name);
        uint pid;
        return match.Success && UInt32.TryParse(match.Groups["pid"].Value,out pid);
    }

    static void RemoveData(string root,string relative,bool keep,ref bool remaining) {
        string folder=root+@"\"+relative.Replace('/','\\');
        using(var parent=Lock(folder,true,false)) {
            foreach(string child in DataNames(folder)) {
                string name=relative+"/"+child;
                string item=folder+@"\"+child;
                try {
                    if(GeneratedDirs.IsMatch(name)) {
                        RemoveData(root,name,keep,ref remaining);
                    } else if(name=="run/out/STOP" || name=="run/settings.json.write.lock" || name=="run/personal-playbooks.json.write.lock") {
                        using(var marker=new Plan()) {
                            marker.FileEntry(item,0,Digest(new byte[0]));
                            marker.Commit();
                        }
                    } else if(GeneratedFiles.IsMatch(name) || IsStatsPart(name) || (!keep && PersonalFiles.IsMatch(name))) {
                        using(var h=Lock(item,false,true)) {
                            int yes=1;
                            Ordinary(h,false);
                            Require(SetFileInformationByHandle(h,4,ref yes,4));
                        }
                    } else if(!keep || !PersonalFiles.IsMatch(name)) {
                        remaining=true;
                    }
                } catch(Exception) { remaining=true; }
            }
        }
        // This operation is non-recursive. If any file appeared, retain the directory.
        using(var directory=Lock(folder,true,true)) {
            if (DataNames(folder).Count==0) {
                int yes=1;
                Require(SetFileInformationByHandle(directory,4,ref yes,4));
            } else if(!keep || relative!="run") remaining=true;
        }
    }
    static void TryRemoveEmpty(string folder) {
        try {
            if (!Directory.Exists(folder)) return;
            using(var p=new Plan()) {
                p.Pin(folder,true);
                if (Directory.GetFileSystemEntries(folder).Length==0) p.Commit();
            }
        } catch(Exception) { /* never replace nonempty-directory handling with recursion */ }
    }


    static bool HistoricalFile(Plan plan,string dir,string name,string hash) {
        string file=Path.Combine(dir,name);
        if (!Present(file)) return false;
        Require(IsHash(hash));
        plan.FileEntry(file,-1,hash);
        return true;
    }

    // A prior release may already have lost its main executable. The signed-off
    // build catalogue still identifies its helper and receipt independently.
    // Never derive deletion authority from a writable receipt alone.
    static bool RetireInstallation(string dir,Stamp current,List<Stamp> caches,
                                   HashSet<string> skip,ref bool remaining) {
        string label=Path.GetFileName(dir);
        using(var pin=new Plan()) {
            pin.Pin(dir,false);
            if(IsStaging(dir)) {
                // Never treat a partially downloaded file as the leased runtime.
                if(Directory.GetFileSystemEntries(dir).Length!=0) remaining=true;
            } else {
                Version v;
                if(!Version.TryParse(label,out v) || v.ToString()!=label || v.Revision>=0 ||
                    v.Build<0 || v>=Label(current.Label)) {
                    remaining=true;
                    return Present(Path.Combine(dir,Main));
                }
                var old=UninstallHistory(label);
                if(old==null && !IsEmptyVersion(dir)) {
                    remaining=true;
                    return Present(Path.Combine(dir,Main));
                }
                if(old!=null) {
                    try {
                        using(var plan=new Plan()) {
                            // Hold a verified handle to each file through commit.
                            HistoricalFile(plan,dir,Main,old.Exe);
                            if(IsHash(old.Link)) {
                                HistoricalFile(plan,dir,Helper,old.Link);
                                HistoricalFile(plan,dir,Receipt,Digest(Utf8.GetBytes(old.Encode())));
                            }
                            plan.Commit();
                        }
                        if (IsHash(old.Id) && IsHash(old.Manifest)) caches.Add(old);
                    } catch(Exception) {
                        if (IsHash(old.Id)) skip.Add(old.Cache);
                        remaining=true;
                    }
                }
            }
            if(Directory.GetFileSystemEntries(dir).Length!=0) remaining=true;
        }
        TryRemoveEmpty(dir);
        return false;
    }

    internal static bool RemoveVerified(bool keep) {
        Stamp s=verified;
        Require(s!=null && Hash(Path.Combine(Home,s.Label,Main))==s.Exe);
        bool remaining=false;
        var caches=new List<Stamp>{s};
        var skip=new HashSet<string>(Names);
        bool unknown=false;
        // Only managed installs are inspected here. A release source tree,
        // project archive or custom profile is never an uninstall root.
        foreach(string dir in Catalog()) {
            if(Names.Equals(dir,Path.Combine(Home,s.Label))) continue;
            try { unknown|=RetireInstallation(dir,s,caches,skip,ref remaining); }
            catch(Exception) {unknown=true;remaining=true;}
        }
        if(!unknown) {
            try { caches.AddRange(DetachedCaches(Catalog())); } catch(Exception) {remaining=true;}
            foreach (var legacy in EarlyReleaseStamps()) {
                if (IsHash(legacy.Id) && IsHash(legacy.Manifest)) caches.Add(legacy);
            }
            var visited=new HashSet<string>(Names);
            foreach(var stamp in caches) {
                if(skip.Contains(stamp.Cache)||!visited.Add(stamp.Cache)) continue;
                foreach(var root in CacheRoots()) {
                    string path=Path.Combine(root,stamp.Cache);
                    if(!Directory.Exists(path)) continue;
                    try {
                        using(var plan=new Plan()) {
                            Cache(plan,path,stamp,true);
                            plan.Commit();
                        }
                    } catch(Exception) { remaining=true; }
                }
            }
            string container=Path.Combine(Local,"HextechRuneAssistant");
            TryRemoveEmpty(Path.Combine(container,"bundles"));
            TryRemoveEmpty(container);
        }
        string baseDir=Path.GetDirectoryName(Home);
        using(var pin=new Plan()) {
            pin.Pin(baseDir,false);
            foreach (string folder in new[]{"run","performance","player-library"}) {
                try {
                    if(Present(Path.Combine(baseDir,folder)))
                        RemoveData(@"\\?\"+baseDir,folder,keep,ref remaining);
                } catch(Exception) { remaining=true; }
            }
        }
        string app=Path.Combine(Home,s.Label);
        using(var plan=new Plan()) {
            plan.Pin(app,false);
            if(Present(Path.Combine(app,Helper))) plan.FileEntry(Path.Combine(app,Helper),-1,s.Link);
            if(Present(Path.Combine(app,Receipt))) plan.FileEntry(Path.Combine(app,Receipt),-1,Digest(Utf8.GetBytes(s.Encode())));
            plan.Commit();
        }
        // Report unsupported leftovers without broad recursive removal.
        // statistics-feed belongs to the publisher, not a player installation.
        try {
            using(var pin=new Plan()) {
                pin.Pin(app,false);
                foreach(string item in Directory.GetFileSystemEntries(app))
                    if(!Names.Equals(item,Path.Combine(app,Main))) remaining=true;
                foreach(string item in Directory.GetFileSystemEntries(Home))
                    if(!Names.Equals(item,app)) remaining=true;
                foreach(string item in Directory.GetFileSystemEntries(baseDir)) {
                    string part=Path.GetFileName(item);
                    if(part!="app" && part!="statistics-feed" && !(keep && part=="run")) remaining=true;
                }
            }
            string container=Path.Combine(Local,"HextechRuneAssistant","bundles");
            if(Present(container)) remaining=true;
        } catch(Exception) {remaining=true;}
        if(!RemoveDownloadedPackages(s)) remaining=true;
        return remaining;
    }
}

