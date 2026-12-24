using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program {
    internal static readonly string Root = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    internal static string Bundle;
    internal static readonly string Profile = ChooseProfile();
    internal static readonly string Output = Path.Combine(Profile, "out");
    internal static string Python { get { return Path.Combine(Bundle, @"runtime\python\pythonw.exe"); } }
    internal static EventWaitHandle ShowRequest;
    static string ChooseProfile() {
        string requested = Environment.GetEnvironmentVariable("LOL_PROBE");
        string[] candidates = new string[] { requested,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"LOLHextechAssistant\run"),
            Path.Combine(Path.GetTempPath(), "LOLHextechAssistant"), Path.Combine(Root, "user-data") };
        foreach (string candidate in candidates) {
            if (String.IsNullOrWhiteSpace(candidate)) continue;
            try {
                string output = Path.Combine(candidate, "out"); Directory.CreateDirectory(output);
                string probe = Path.Combine(output, ".write-" + Guid.NewGuid().ToString("N"));
                using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose)) file.WriteByte(1);
                return candidate;
            } catch (Exception) { }
        }
        return requested ?? Path.Combine(Root, "user-data");
    }

    [STAThread] static int Main(string[] args) {
        if (args.Length > 0 && args[0] == LeagueAutoStart.ClientArgument) {
            if (args.Length != 2) return 2;
            try {
                using (var client = LeagueAutoStart.OpenClient(args[1])) {
                    if (client == null || !LeagueAutoStart.LinkedTarget()) return 0;
                    return RunDesktop(client);
                }
            } catch (Exception error) { Log("league client launch: " + error.Message); return 2; }
        }
        if (args.Length > 0 && args[0] == LeagueAutoStart.SetupArgument) return 0;
        // Stale login entries must never turn into a desktop or a background worker.
        if (args.Length > 0 && (args[0] == LeagueAutoStart.WatchArgument || args[0] == LeagueAutoStart.StartArgument)) return 0;
        if (args.Length==0) {
            try { if (LeagueAutoStart.OpenInstalled()) return 0; }
            catch (LeagueAutoStart.OlderPackageException error) {
                MessageBox.Show(error.Message, "海斗小抄", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            catch (InvalidDataException error) {
                Log("league package: "+error.Message);
                MessageBox.Show(error.Message, "海斗小抄", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
            catch (Exception error) { Log("league local copy: "+error.Message); }
        }
        return RunDesktop(null);
    }
    static int RunDesktop(LeagueAutoStart.ClientLifetime client) {
        bool automatic = client != null;
        ConfigureDpi();
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var mutex = new Mutex(true, @"Local\LOLHextechAssistant.Desktop.v1", out first)) {
            if (!first && automatic) {
                if (!LeagueAutoStart.TakeOverClosingDesktop(mutex, client)) return 0;
                first = true;
            }
            if (!first) {
                if (automatic) return 0;
                try {
                    Version before=LeagueAutoStart.LinkedVersion();
                    var link=LeagueAutoStart.SyncLink(null,LeagueAutoStart.ClientImage());
                    Version after=LeagueAutoStart.LinkedVersion();
                    LeagueAutoStart.RefreshManualShortcuts();
                    if (link.Repair || (link.Enabled && before!=null && after!=null && after>before)) {
                        string message=link.Repair ? link.Text+"，请在「启动与诊断」中检查联动。" :
                            "已绑定 "+after+"。已有窗口仍在运行，请从托盘退出后重新打开，或等下次启动联盟。";
                        Log("league link update: "+message);
                        MessageBox.Show(message, "海斗小抄", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return 0;
                    }
                } catch (Exception ex) {
                    Log("league link update: "+ex.Message);
                    MessageBox.Show("联动更新未完成。"+ex.Message, "海斗小抄", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 2;
                }
                try { using (var request = EventWaitHandle.OpenExisting(@"Local\LOLHextechAssistant.Show.v1")) request.Set(); }
                catch (WaitHandleCannotBeOpenedException) { }
                return 0;
            }
            // Expose ownership before extracting the runtime. A second launch
            // during first-run extraction must be able to wait for this one.
            using (var managed = automatic ? new Mutex(false, LeagueAutoStart.ManagedInstanceMutex) : null)
            using (ShowRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LOLHextechAssistant.Show.v1"))
                {
                    try {
                        Bundle = StandaloneBundle.Ensure();
                        if (!automatic) {
                            try { LeagueAutoStart.RefreshManualShortcuts(); }
                            catch (Exception ex) { Log("shortcut update: "+ex.Message); }
                        }
                        if (automatic && client.WaitOne(0)) return 0;
                        Log("desktop launch: " + (automatic ? "league-client pid=" + client.Pid : "manual") + " | " + Root);
                        using (var window = new AssistantWindow(false, automatic)) {
                            if (automatic) {
                                using (var context = new ApplicationContext()) {
                                    window.FormClosed += delegate { context.ExitThread(); };
                                    window.BeginBackgroundLaunch();
                                    using (client.WhenExited(window.OnClientExited)) Application.Run(context);
                                }
                            } else Application.Run(window);
                        }
                    } catch (Exception error) {
                        Log("startup: " + error);
                        string log = Path.Combine(Output, "desktop.log");
                        string details = File.Exists(log) ? "\r\n\r\n启动日志\r\n" + log : "";
                        if (!automatic)
                            MessageBox.Show(error.Message + details, "海斗小抄", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return 2;
                    }
                }
        }
        return 0;
    }
    internal static void ConfigureDpi() {
        // .NET Framework otherwise keeps legacy system-DPI behavior for
        // ElementHost, even when the EXE manifest already says PerMonitorV2.
        AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
        AppContext.SetSwitch("Switch.System.Windows.DoNotUsePresentationDpiCapabilityTier2OrGreater",false);
        try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch(EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
    }
    internal static string Quote(string value) { return "\"" + value.Replace("\"", "\\\"") + "\""; }
    internal static ProcessStartInfo PythonCommand(string script, string arguments) {
        var info = new ProcessStartInfo(Python, Quote(Path.Combine(Bundle, @"mvp\vision", script)) + " " + arguments);
        info.WorkingDirectory = Bundle; info.UseShellExecute = false; info.CreateNoWindow = true;
        info.EnvironmentVariables["LOL_PROBE"] = Profile;
        info.EnvironmentVariables["LOL_NODE"] = Path.Combine(Bundle, @"runtime\node\node.exe");
        info.EnvironmentVariables["PYTHONUTF8"] = "1";
        info.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1";
        // These small image operations do not need a full BLAS thread pool.
        // Keep this local to our child processes; never change system settings.
        foreach (string key in new string[] { "OPENBLAS_NUM_THREADS", "OMP_NUM_THREADS", "MKL_NUM_THREADS", "NUMEXPR_NUM_THREADS" })
            info.EnvironmentVariables[key] = "1";
        return info;
    }
    internal static T ReadJson<T>(string path) {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
    }
    internal static bool Alive(int pid) {
        try { using (var process = Process.GetProcessById(pid)) return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }
    internal static void Log(string message) {
        try { Directory.CreateDirectory(Output); File.AppendAllText(Path.Combine(Output, "desktop.log"), DateTime.Now.ToString("s") + " " + message + Environment.NewLine, Encoding.UTF8); }
        catch (Exception) { /* Diagnostic logging must never crash the app. */ }
    }
}
[DataContract] internal sealed class CheckResult {
    [DataMember] public string state;
    [DataMember] public bool ready;
    [DataMember] public string error;
    [DataMember] public CheckTimings timingsMs;
}
[DataContract] internal sealed class CheckTimings {
    [DataMember] public double imports, recommendation, render, ocr, probe, total;
    public override string ToString() {
        return String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "total={0:F1} imports={1:F1} recommendation={2:F1} render={3:F1} ocr={4:F1} probe={5:F1}",
            total, imports, recommendation, render, ocr, probe);
    }
}
[DataContract] internal sealed class Worker {
    [DataMember] public string name;
    [DataMember] public int pid;
    [DataMember] public bool alive;
}
[DataContract] internal sealed class Health {
    [DataMember] public int pid;
    [DataMember] public double wall;
    [DataMember] public string state;
    [DataMember] public Worker[] workers;
}
[DataContract] internal sealed class GameState {
    [DataMember] public string state;
    [DataMember] public double wall;
    [DataMember] public bool lobbyConfirmed;
    [DataMember] public string hero;
}
[DataContract] internal sealed class DataUpdateStatus {
    [DataMember] public string state;
    [DataMember] public string checkedAt;
    [DataMember] public string snapshotAt;
    [DataMember] public string error;
    [DataMember] public double nextCheck;
    [DataMember] public DataWindow window;
    [DataMember] public DataMeta installed;
    [DataMember] public int? sourceSeq;
    [DataMember] public HeadlinerReview headlinerRules;
    [DataMember] public StatisticsCoverage statisticsCoverage;
    [DataMember] public RegionalStatisticsWindow regionalWindow;
}
[DataContract] internal sealed class RegionalStatisticsWindow {
    [DataMember] public string title, start, endExclusive, sampleScope;
    [DataMember] public bool active, sampleGap;
}
[DataContract] internal sealed class StatisticsCoverage {
    [DataMember] public string gameBuild;
    [DataMember] public string status;
    [DataMember] public string[] sampleBuilds;
}
[DataContract] internal sealed class HeadlinerReview {
    [DataMember] public string gameBuild;
    [DataMember] public string status;
    [DataMember] public int headlinerCount;
}
[DataContract] internal sealed class DataMetaRoot {
    [DataMember] public DataMeta meta;
}
[DataContract] internal sealed class CardLayoutIndex {
    [DataMember] public string defaultId { get; set; }
    [DataMember] public CardLayoutOption[] layouts { get; set; }
}
[DataContract] internal sealed class CardLayoutOption {
    [DataMember] public string id { get; set; }
    [DataMember] public string name { get; set; }
}
[DataContract] internal sealed class DataMeta {
    [DataMember] public string patch;
    [DataMember] public int? sourceSeq;
    [DataMember] public string snapshotAt;
    [DataMember] public string balanceScope;
    [DataMember] public DataWindow window;
}
[DataContract] internal sealed class DataWindow {
    [DataMember] public string start;
    [DataMember] public string end_exclusive;
}

internal sealed class AssistantWindow : Form {
    internal static readonly Color Paper = ColorTranslator.FromHtml("#0A151E");
    internal static readonly Color Ink = ColorTranslator.FromHtml("#F0E6D2");
    internal static readonly Color Muted = ColorTranslator.FromHtml("#A09B8C");
    internal static readonly Color Line = ColorTranslator.FromHtml("#39342A");
    internal static readonly Color Accent = ColorTranslator.FromHtml("#C8AA6E");
    internal static readonly Color Green = ColorTranslator.FromHtml("#A4D6B2");
    readonly bool preview;
    string currentTitle;
    AssistantUpdate.Result lastVersion;
    Exception lastDataError;
    bool matchConfirmed, dataUpdateBlocked;
    LeagueSkin skin;
    LeagueTrayMenu trayMenu;
    bool paused;
    bool leagueAutoLaunch, autoLaunchBusy, linkRepair;
    bool autoLaunchEnabled = true, autoExitEnabled = true;
    bool clientSeen, clientExitRequested;
    int absentSamples;
    bool loadingChoiceSettings;
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer pulse;
    readonly OwnedJob job = new OwnedJob();
    readonly OwnedJob perfJob = new OwnedJob();
    readonly System.Windows.Forms.Timer perfTimer = new System.Windows.Forms.Timer { Interval = 5000 };
    Process perfWorker;
    DateTime nextPerfStart = DateTime.MinValue;
    double displayedPerfWall = -1;
    readonly object helperGate = new object();
    Process supervisor;
    bool closing, allowClose, busy, running, exitRequested;
    string screen = "checking", lastSignature;
    double lastHealth;
    int stable;
    DateTime startedAt, faultSince;
    CheckResult environment;
    bool updatingData;
    bool checkingVersion, manualVersionCheck;
    Version pendingRelease;
    DateTime nextDataCheck=DateTime.MinValue;
    DateTime nextWindowModeCheck, nextConfigLookup;
    bool checkingWindowMode;
    string gameConfig;
    readonly Size fixedFrame;
    internal const int DesignWidth = 1120, DesignHeight = 640;
    // Use the original standalone layout, independent of League client visibility.
    const double DesktopScale = 9.0 / 8.0;

    internal AssistantWindow(bool visualPreview) : this(visualPreview, false) { }
    internal AssistantWindow(bool visualPreview, bool deferWindow) {
        preview = visualPreview;
        Text = "海斗小抄";
        BackColor = Paper;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        HandleCreated += delegate {
            try { int rounded = 2; Native.DwmSetWindowAttribute(Handle,33,ref rounded,4); }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        };
        Screen target = Screen.FromHandle(Native.GetForegroundWindow());
        fixedFrame = WindowSize(target.WorkingArea, MonitorScale(target));
        ClientSize = fixedFrame;
        MinimumSize = MaximumSize = fixedFrame;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(target.WorkingArea.Left + (target.WorkingArea.Width - ClientSize.Width) / 2,
                             target.WorkingArea.Top + (target.WorkingArea.Height - ClientSize.Height) / 2);
        MaximizeBox = false; DoubleBuffered = true;
        Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        tray = new NotifyIcon { Icon = Icon, Text = "海斗小抄 · 正在准备", Visible = !preview };
        // This bridge never paints: it forwards native tray mouse/keyboard
        // menu activation after the canceled WinForms opening has unwound.
        var trayBridge=new ContextMenuStrip();
        trayBridge.Items.Add(new ToolStripMenuItem("海斗小抄"));
        trayBridge.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
            e.Cancel=true;
            var anchor=TrayPopupAnchor.Capture(tray);
            if(!closing)BeginInvoke((Action)delegate {if(!closing){EnsureTrayMenu();trayMenu.OpenFromTray(anchor);}});
        };
        tray.ContextMenuStrip=trayBridge;
        tray.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) RestoreWindow(); };
        pulse = new System.Windows.Forms.Timer { Interval = 600 };
        pulse.Tick += delegate {
            if (!closing) RefreshProcessPresence((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
            if (Program.ShowRequest != null && Program.ShowRequest.WaitOne(0)) RestoreWindow();
            if (!closing && running) RefreshHealth();
            else if (!closing) UpdateGameState((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
            if (!closing && !exitRequested) RefreshReleaseNotice();
            if (!closing && Visible && WindowState == FormWindowState.Normal && skin.CurrentPage=="status")
                RefreshWindowMode();
            if(!preview&&!closing&&(running||paused)&&!busy) MaybeUpdateData();
        };
        if (!preview) pulse.Start();
        Resize += delegate { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        FormClosing += OnClosing;
        VisibleChanged += delegate {
            UpdatePerfSubscription();
            if (Visible && !closing && !preview && skin!=null) skin.PrepareLibrary();
        };
        perfTimer.Tick += delegate { RefreshPerformance(); };
        Shown += async delegate {
            if (preview) return;
            if (leagueAutoLaunch) await UpdateAutoLaunch(null);
            else {
                StartupNotification.Notify(this, false, false);
                CheckVersion(false);
                await Task.WhenAll(CheckAndStart(false), UpdateAutoLaunch(null, null, true));
            }
        };
        SetScreen("checking");
        if (!deferWindow) EnsureSurface();
    }
    // A client launch may remain in the tray for several games. Build the two
    // WPF trees independently on the UI thread only when each is requested.
    void EnsureTrayMenu() {
        if (trayMenu != null) return;
        trayMenu=new LeagueTrayMenu(delegate { RestoreWindow(); },TogglePause,
            delegate { exitRequested=true;Close(); });
        trayMenu.SetState(currentTitle,paused,!busy&&(running||paused),screen=="ready");
    }
    void EnsureSurface() {
        if (skin != null) return;
        skin = new LeagueSkin(Icon);
        var host = new System.Windows.Forms.Integration.ElementHost { Dock = DockStyle.Fill };
        // This host only ever has a solid backdrop. The interop translators
        // otherwise rasterize window-size background images on every resize.
        host.PropertyMap.Remove("BackColor");
        host.PropertyMap.Remove("BackgroundImage");
        host.PropertyMap.Remove("BackgroundImageLayout");
        host.BackColor = Paper;
        var surface = skin.ScaledSurface();
        var background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(Paper.A, Paper.R, Paper.G, Paper.B));
        background.Freeze();
        surface.Background = background;
        host.Child = surface;
        Controls.Add(host);
        skin.Primary.View.Click += delegate { PrimaryAction(); };
        skin.Settings.View.Click += delegate {
            try { Process.Start(new ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true }); }
            catch (Exception error) { Program.Log("settings: " + error.Message); SetScreen("error"); }
        };
        skin.Minimize.Click += delegate { HideToTray(); };
        skin.Close.Click += delegate { HideToTray(); };
        skin.CheckAppUpdate.Click += delegate { CheckVersion(true); };
        skin.NavStatus.Click += delegate { nextConfigLookup = nextWindowModeCheck = DateTime.MinValue; };
        Activated += delegate {
            nextWindowModeCheck = DateTime.MinValue;
            if (String.IsNullOrEmpty(gameConfig)) nextConfigLookup = DateTime.MinValue;
        };
        skin.Caption.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs click) {
            if (click.ClickCount != 1) return;
            Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        };
        skin.NavSettings.Click += delegate {
            ShowChoiceSettings(ReadShortcutSettings());
        };
        skin.ChangePreference = SavePreference;
        skin.NavChoiceLight.Click += delegate { ShowChoiceSettings(ReadShortcutSettings()); };
        skin.NavGameBadge.Click += delegate { ShowChoiceSettings(ReadShortcutSettings()); };
        foreach(var option in new [] {skin.PortraitOnCards,skin.HoverBlueEdge,skin.RecommendationSound,skin.DraftRankFrame}) {
            option.Checked += SaveChoiceSettings;
            option.Unchecked += SaveChoiceSettings;
        }
        skin.DraftRankFrameWidth.ValueChanged += SaveChoiceSettings;
        skin.NavAutoLaunch.Click += async delegate {
           
            skin.ShowPage("autolaunch");
            await UpdateAutoLaunch(null);
        };
        skin.AutoLaunchToggle.Click += async delegate { await UpdateAutoLaunch(skin.AutoLaunchToggle.IsChecked == true); };
        skin.AutoLaunchDetect.Click += async delegate {
            await Task.WhenAll(UpdateAutoLaunch(linkRepair ? (bool?)true : null), CheckAndStart(false, true));
        };
        skin.AutoExitToggle.Click += async delegate { await UpdateAutoLaunch(null, skin.AutoExitToggle.IsChecked == true); };
        skin.Pause.Click += async delegate { await TogglePause(); };
        skin.OcrAction.Click += async delegate {
           
            bool install = screen == "missing" || screen == "cancelled" || screen == "denied" || screen == "download" || screen == "failed";
            await CheckAndStart(install, true);
        };
        SetUpCardLayouts();
        skin.NavPerformance.Click += delegate { UpdatePerfSubscription(); };
        ((System.Windows.FrameworkElement)skin.View.FindName("PerformanceView")).IsVisibleChanged += delegate { UpdatePerfSubscription(); };
        skin.PerfContinue.Click += delegate { UpdatePerfSubscription(); };
        ApplyScreen(screen);
        if (running && screen=="ready") UpdateGameState((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
        if (lastVersion!=null) skin.ShowVersionResult(lastVersion, false);
        RefreshDataView(null,lastDataError);
    }
    internal void BeginBackgroundLaunch() {
        leagueAutoLaunch = true;
        clientSeen = true;
        ShowInTaskbar = false;
        if (!IsHandleCreated) CreateHandle();
        BeginInvoke((MethodInvoker)(async delegate {
            if (closing || IsDisposed) return;
            StartupNotification.Notify(this, false, true);
            CheckVersion(false);
            await CheckAndStart(false);
        }));
    }
    // Both startup paths run on the UI thread. A manual click while the startup
    // request is pending asks for its result without starting a second request.
    async void CheckVersion(bool manual) {
        if (closing || exitRequested || IsDisposed) return;
        if (manual) {
            manualVersionCheck = true;
            skin.BeginVersionCheck();
        }
        if (checkingVersion) return;
        checkingVersion = true;
        var release = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
            Assembly.GetExecutingAssembly(), typeof(AssemblyInformationalVersionAttribute));
        string label = release == null ? null : release.InformationalVersion;
        var attempts = new List<string>();
        AssistantUpdate.Result result;
        try {
            result = await Task.Run(() => AssistantUpdate.InspectWithLog(label, attempts.Add));
        } catch (Exception error) {
            attempts.Add(error.GetType().Name);
            result = new AssistantUpdate.Result(AssistantUpdate.Failure(error), null, true);
        } finally { checkingVersion = false; }
        if (closing || exitRequested || IsDisposed) return;
        Program.Log("assistant update " + (manualVersionCheck ? "manual" : "startup") + " " + label + " | " +
            result.Message.Replace('\n',' ') + " | " + String.Join(" ",attempts));
        ApplyVersionResult(result, manualVersionCheck);
        manualVersionCheck = false;
    }
    void ApplyVersionResult(AssistantUpdate.Result result, bool manual) {
        if (!result.Failed) {
            lastVersion = result;
            pendingRelease = manual ? null : result.Available;
        }
        if (skin != null) skin.ShowVersionResult(result, manual);
    }
    void RefreshReleaseNotice() {
        if (gamePresent || dataUpdateBlocked || (clientPresent && (busy || (running && screen != "ready")))) {
            StartupNotification.HideRelease();
            return;
        }
        if (pendingRelease == null || StartupNotification.IsShowing) return;
        StartupNotification.NotifyRelease(this, pendingRelease, delegate {
            if (skin != null) skin.VisitRelease();
            else if (!LeagueSkin.OpenRelease()) Program.Log("release: browser unavailable");
        });
        pendingRelease = null;
    }
    internal void OnClientExited() {
        try {
            BeginInvoke((MethodInvoker)delegate {
                if (closing || IsDisposed || !leagueAutoLaunch) return;
                // Give a restarting client or a still-running game time to take over.
                nextPresenceCheck = 0;
                RefreshProcessPresence((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
            });
        } catch (Exception error) {
            Program.Log("league auto-exit check: " + error.Message);
        }
    }
    void ReadLinkPreferences() {
        // Keep the last known choices when Windows cannot report the task state.
        try { autoLaunchEnabled = LeagueAutoStart.WantsClient(); }
        catch (Exception error) { Program.Log("launch preference: " + error.Message); }
        try { autoExitEnabled = LeagueAutoStart.IsExitWithLeagueEnabled(); }
        catch (Exception error) { Program.Log("exit preference: " + error.Message); }
    }
    async Task UpdateAutoLaunch(bool? request, bool? exitRequest = null, bool showIssue = false) {
        if (preview || closing || autoLaunchBusy) return;
        autoLaunchBusy = true;
        skin.AutoLaunchToggle.IsEnabled = false;
        skin.AutoLaunchDetect.IsEnabled = false;
        skin.AutoExitToggle.IsEnabled = false;
        ReadLinkPreferences();
        skin.AutoExitStatus(exitRequest ?? autoExitEnabled);
        skin.AutoLaunchStatus(request ?? autoLaunchEnabled, "正在定位 LeagueClient.exe…", false, "正在核验");
        string image = null;
        try {
            var status = await Task.Run(delegate {
                if (exitRequest.HasValue) LeagueAutoStart.SetExitWithLeague(exitRequest.Value);
                image = LeagueAutoStart.ClientImage();
                var link = LeagueAutoStart.SyncLink(request, image);
                return Tuple.Create(link, LeagueAutoStart.IsExitWithLeagueEnabled());
            });
            autoLaunchEnabled = status.Item1.Enabled;
            autoExitEnabled = status.Item2;
            if (!closing && !IsDisposed) {
                linkRepair = status.Item1.Repair;
                skin.AutoLaunchDetect.Content = linkRepair ? "恢复联动" : "重新检测";
                System.Windows.Automation.AutomationProperties.SetName(skin.AutoLaunchDetect,(string)skin.AutoLaunchDetect.Content);
                skin.AutoLaunchStatus(autoLaunchEnabled, image, linkRepair, status.Item1.Text);
                skin.AutoExitStatus(autoExitEnabled);
                if (showIssue && linkRepair) { skin.ShowPage("autolaunch"); }
            }
        } catch (Exception error) {
            Program.Log("league autostart: " + error.Message);
            if (!closing && !IsDisposed) {
                ReadLinkPreferences();
                linkRepair = autoLaunchEnabled;
                if (showIssue) { skin.ShowPage("autolaunch"); }
                skin.AutoLaunchStatus(autoLaunchEnabled, image, true,
                    error is InvalidOperationException ? error.Message : "绑定未核实，请重新检测");
                skin.AutoExitStatus(autoExitEnabled);
            }
        } finally {
            autoLaunchBusy = false;
            if (!closing && !IsDisposed) {
                skin.AutoLaunchToggle.IsEnabled = true;
                skin.AutoLaunchDetect.IsEnabled = true;
                skin.AutoExitToggle.IsEnabled = true;
            }
        }
    }
    internal static double ContentScale(double logicalWidth, double logicalHeight) {
        return Math.Min(logicalWidth / DesignWidth, logicalHeight / DesignHeight);
    }
    internal static Size WindowSize(Rectangle work, double dpiScale) {
        // Choose physical pixels once. On a small display fit the whole window at startup.
        double width = DesignWidth * dpiScale * DesktopScale;
        double height = DesignHeight * dpiScale * DesktopScale;
        int margin = (int)Math.Round(48 * dpiScale);
        int roomX = Math.Max(1, work.Width - margin), roomY = Math.Max(1, work.Height - margin);
        double fit = Math.Min(1.0, Math.Min(roomX / width, roomY / height));
        return new Size(Math.Max(1, (int)Math.Round(width * fit)), Math.Max(1, (int)Math.Round(height * fit)));
    }
    static double MonitorScale(Screen screen) {
        try {
            var point=new TrayNative.Point {x=screen.Bounds.Left+screen.Bounds.Width/2,y=screen.Bounds.Top+screen.Bounds.Height/2};
            uint x,y;
            if(Native.GetDpiForMonitor(TrayNative.MonitorFromPoint(point,2),0,out x,out y)==0&&x>=72)return x/96.0;
        } catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        return TrayNative.SystemScale();
    }
    protected override void SetClientSizeCore(int width, int height) {
        // WinForms caches the requested client size even when the outer bounds are locked.
        if (!fixedFrame.IsEmpty) { width = fixedFrame.Width; height = fixedFrame.Height; }
        base.SetClientSizeCore(width, height);
    }
    protected override void WndProc(ref Message message) {
        const int WM_SYSCOMMAND = 0x0112, WM_NCLBUTTONDBLCLK = 0x00A3, WM_DPICHANGED = 0x02E0;
        const int SC_SIZE = 0xF000, SC_MAXIMIZE = 0xF030, HTCAPTION = 2;
        int command = (int)(message.WParam.ToInt64() & 0xFFF0);
        if ((message.Msg == WM_SYSCOMMAND && (command == SC_SIZE || command == SC_MAXIMIZE)) ||
            (message.Msg == WM_NCLBUTTONDBLCLK && message.WParam.ToInt64() == HTCAPTION)) {
            message.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref message);
        // Let the embedded WPF view refresh its DPI without adopting a new frame size.
        if (message.Msg == WM_DPICHANGED && !fixedFrame.IsEmpty) {
            MinimumSize = MaximumSize = fixedFrame;
            if (Size != fixedFrame) Size = fixedFrame;
        }
    }

    internal void SetScreen(string value) {
        screen = value;
        if (!preview && !closing) RefreshProcessPresence((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds);
        if (value!="ready") matchConfirmed=false;
        ApplyScreen(screen);
    }
    void ApplyScreen(string value) {
        string detail, action;
        bool showSettings = false;
        switch (value) {
            case "ready":
                currentTitle = ConnectionLabel(null,false,!preview && clientPresent,!preview && gamePresent); detail = "";
                action = "收起到托盘"; break;
            case "paused":
                currentTitle = "助手已暂停"; detail = "继续运行后会自动识别选人和对局。";
                action = "继续运行"; break;
            case "missing": case "cancelled": case "denied": case "download": case "failed":
                currentTitle = value == "missing" ? "需要安装中文识别" : value == "download" ? "下载未完成" : value == "cancelled" ? "安装已取消" : "识别尚未就绪";
                detail = value == "missing" ? "由 Windows 下载简体中文识别组件。" : "确认网络和系统权限后可以重试。";
                action = "安装中文识别"; showSettings = true; break;
            case "policy": case "restart":
                currentTitle = value == "restart" ? "等待系统重启" : "下载受到限制";
                detail = value == "restart" ? "重启后重新打开助手即可。" : "请在 Windows 设置中检查语言组件。";
                action = "重新检测"; showSettings = true; break;
            case "installing":
                currentTitle = "正在安装中文识别"; detail = "请确认 Windows 权限提示，安装后自动继续。";
                action = "收起到托盘"; break;
            case "starting": case "recovering":
                currentTitle = value == "starting" ? "正在启动助手" : "正在恢复运行";
                detail = "正在准备识别与游戏内面板。";
                action = "收起到托盘"; break;
            case "stopping":
                currentTitle = "正在退出"; detail = "正在关闭识别与游戏内面板。";
                action = "正在停止…"; break;
            case "runtime-error":
                currentTitle = "推荐服务未能运行";
                detail = "请重新启动推荐服务。";
                action = "重新启动推荐"; break;
            case "error":
                currentTitle = "启动检查未完成";
                detail = "暂时无法确认运行环境，可重新检查。";
                action = "重新检测"; break;
            default:
                currentTitle = "正在检测环境"; detail = "检测完成后将自动开始运行。";
                action = "收起到托盘"; break;
        }
        if (skin != null) {
            skin.Status(value, environment != null && environment.ready);
            skin.CanPause(!busy && (running || paused));
            skin.Primary.Enabled = value!="stopping";
            skin.Primary.Text = action;
            skin.Description.Text = detail;
            skin.Settings.Visible = showSettings;
            if (value!="ready") skin.SetHero(null);
        }
        UpdateCaption();
    }
    void UpdateCaption() {
        if (skin!=null) skin.Title.Text=currentTitle;
        tray.Text = "海斗小抄 · " + currentTitle;
        if (trayMenu!=null) trayMenu.SetState(currentTitle,paused,!busy&&(running||paused),screen=="ready");
    }
    async void PrimaryAction() {
        if (closing) return;
        if (screen == "paused") { await TogglePause(); return; }
        if (screen == "ready" || screen == "recovering" || screen == "checking" || screen == "starting" || screen == "installing") { HideToTray(); return; }
        if (busy) return;
        if (screen == "runtime-error" && environment != null && environment.ready) { await StartAssistant(); return; }
        bool install = screen == "missing" || screen == "cancelled" || screen == "denied" || screen == "download" || screen == "failed";
        await CheckAndStart(install);
    }
    async Task CheckAndStart(bool install, bool keepPaused = false) {
        if (busy || closing) return;
        busy = true; SetScreen(install ? "installing" : "checking");
        CheckResult result = null;
        string report = Path.Combine(Program.Output, "desktop-check-" + Guid.NewGuid().ToString("N") + ".json");
        long owner = Handle.ToInt64();
        try {
            if (!File.Exists(Program.Python) || !File.Exists(Path.Combine(Program.Bundle, @"mvp\vision\desktop_backend.py")))
                throw new IOException("请先完整解压压缩包，再打开海斗小抄。");
            Directory.CreateDirectory(Program.Output);
            result = await Task.Run(delegate {
                if (closing) return new CheckResult { state = "cancelled" };
                string args = "--report " + Program.Quote(report) + (install ? " --install --owner " + owner.ToString() : "");
                // Servicing is outside the helper Job. Closing our app must not
                // interrupt Windows installing a language capability.
                using (var process = install ? Process.Start(Program.PythonCommand("desktop_backend.py", args)) : job.Start(Program.PythonCommand("desktop_backend.py", args))) {
                    if (install) process.WaitForExit();
                    else if (!process.WaitForExit(65000)) { process.Kill(); throw new TimeoutException("环境检查超时"); }
                    var check = Program.ReadJson<CheckResult>(report);
                    if (check != null && check.timingsMs != null)
                        Program.Log("environment check ms: " + check.timingsMs);
                    return check;
                }
            });
        } catch (Exception error) { Program.Log("check: " + error.Message); result = new CheckResult { state = "error" }; }
        finally { try { File.Delete(report); } catch (Exception) { } }
        if (closing || IsDisposed) return;
        busy = false; environment = result;
        if (result != null && result.ready && keepPaused && paused) SetScreen("paused");
        else if (result != null && result.ready && running && supervisor != null && !supervisor.HasExited) SetScreen("ready");
        else if (result != null && result.ready) await StartAssistant();
        else SetScreen(result == null ? "error" : result.state ?? "error");
    }
    // A PID can refer to a new process after a crash or reboot. Never signal
    // an older portable assistant until its original process has been identified.
    internal static bool PreviousSupervisor(string pidPath, int pid) {
        if (pid <= 0 || !File.Exists(pidPath)) return false;
        try {
            DateTime written = File.GetLastWriteTimeUtc(pidPath);
            using (var process = Process.GetProcessById(pid)) {
                if (process.HasExited || process.StartTime.ToUniversalTime() > written) return false;
                string executable = process.MainModule.FileName;
                string name = Path.GetFileNameWithoutExtension(executable);
                if (!String.Equals(name,"python",StringComparison.OrdinalIgnoreCase)
                    && !String.Equals(name,"pythonw",StringComparison.OrdinalIgnoreCase)) return false;
                var folder = new DirectoryInfo(Path.GetDirectoryName(executable));
                if (folder.Parent == null || folder.Parent.Parent == null ||
                    !folder.Name.Equals("python",StringComparison.OrdinalIgnoreCase) ||
                    !folder.Parent.Name.Equals("runtime",StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(Path.Combine(folder.Parent.Parent.FullName,@"mvp\vision\start.py"))) return false;
                return !process.HasExited && File.GetLastWriteTimeUtc(pidPath)==written &&
                       File.ReadAllText(pidPath).Trim()==pid.ToString();
            }
        } catch (ArgumentException) { return false; }
          catch (InvalidOperationException) { return false; }
          catch (FileNotFoundException) { return false; }
    }
    async Task StartAssistant() {
        if (closing || busy) return;
        paused = false; busy = true; SetScreen("starting");
        try {
            // Cooperate with an older portable run through its own STOP contract.
            // Never kill an arbitrary PID that might have been reused.
            await Task.Run(delegate {
                string pidPath = Path.Combine(Program.Output, "assistant.pid");
                int old;
                if (File.Exists(pidPath) && Int32.TryParse(File.ReadAllText(pidPath).Trim(), out old) && PreviousSupervisor(pidPath, old)) {
                    File.WriteAllText(Path.Combine(Program.Output, "STOP"), "");
                    var until = DateTime.UtcNow.AddSeconds(8);
                    while (PreviousSupervisor(pidPath, old) && DateTime.UtcNow < until) Thread.Sleep(100);
                    if (PreviousSupervisor(pidPath, old)) throw new IOException("上一个助手尚未退出，请稍后重试。");
                }
            });
            if (closing) return;
            Directory.CreateDirectory(Program.Output);
            supervisor = job.Start(Program.PythonCommand("start.py", ""));
            startedAt = faultSince = DateTime.UtcNow;
            lastSignature = null; lastHealth = 0; stable = 0; running = true;
            Program.Log("supervisor started: " + supervisor.Id);
        } catch (Exception error) { Program.Log("start: " + error.Message); running = false; SetScreen("runtime-error"); }
        finally { busy = false; }
    }
    void RefreshHealth() {
        try {
            if (supervisor == null || supervisor.HasExited) { FailRuntime(); return; }
            var health = Program.ReadJson<Health>(Path.Combine(Program.Output, "assistant-health.json"));
            double now = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            bool good = health.pid == supervisor.Id && health.state == "running" && now - health.wall < 7 && health.workers != null && health.workers.Length == 4;
            var signature = new StringBuilder();
            if (health.workers != null) foreach (var worker in health.workers) {
                good = good && worker.alive && Program.Alive(worker.pid); signature.Append(worker.pid).Append(':');
            }
            if (!good) {
                stable = 0;
                if (screen == "ready") { faultSince = DateTime.UtcNow; SetScreen("recovering"); }
            } else if (health.wall != lastHealth) {
                stable = signature.ToString() == lastSignature ? stable + 1 : 1;
                lastSignature = signature.ToString(); lastHealth = health.wall;
                if (stable >= 2 && screen != "ready") { SetScreen("ready"); }
            }
            if (stable >= 2 && good) { faultSince = DateTime.UtcNow; UpdateGameState(now); }
            if (screen != "ready" && (DateTime.UtcNow - faultSince).TotalSeconds > 35) FailRuntime();
        } catch (IOException) { if ((DateTime.UtcNow - faultSince).TotalSeconds > 35) FailRuntime(); }
          catch (UnauthorizedAccessException) { FailRuntime(); }
          catch (SerializationException) { if ((DateTime.UtcNow - faultSince).TotalSeconds > 35) FailRuntime(); }
          catch (ArgumentException) { FailRuntime(); }
    }
    async void FailRuntime() {
        if (closing || busy) return;
        busy = true; running = false; SetScreen("stopping");
        await Task.Run(delegate { StopOwnedHelpers(); });
        if (closing || IsDisposed) return;
        busy = false; SetScreen("runtime-error");
    }
    double nextPresenceCheck;
    bool clientPresent, gamePresent;
    int gamePid;
    static readonly int desktopSessionId = CurrentSessionId();
    static int CurrentSessionId() {
        using (var process = Process.GetCurrentProcess()) return process.SessionId;
    }
    static int SessionProcessId(string name) {
        Process[] processes = Process.GetProcessesByName(name);
        try {
            foreach (var process in processes) {
                try { if (process.SessionId == desktopSessionId) return process.Id; }
                catch (InvalidOperationException) { }
            }
        } finally { foreach (var process in processes) process.Dispose(); }
        return 0;
    }
    internal static bool ConfirmClientExit(ref bool seen, ref int misses, bool client, bool game) {
        if (client || game) { seen = true; misses = 0; return false; }
        if (!seen || ++misses < 2) return false;
        seen = false;
        misses = 0;
        return true;
    }
    void RefreshProcessPresence(double now) {
        if (now < nextPresenceCheck) return;
        nextPresenceCheck = now + 2;
        try {
            bool client = SessionProcessId("LeagueClientUx")!=0 || SessionProcessId("LeagueClient")!=0;
            int pid = SessionProcessId("League of Legends");
            if (pid!=gamePid) matchConfirmed=false;
            if (client!=clientPresent || pid!=gamePid)
                nextConfigLookup = nextWindowModeCheck = DateTime.MinValue;
            clientPresent=client;
            gamePid=pid;
            gamePresent=pid!=0;
            if (!preview && !closing && !exitRequested &&
                ConfirmClientExit(ref clientSeen, ref absentSamples, clientPresent, gamePresent)) {
                if (!LeagueAutoStart.IsExitWithLeagueEnabled()) return;
                Program.Log("desktop exit: League client and game closed");
                clientExitRequested = exitRequested = true;
                Close();
            }
        } catch (System.ComponentModel.Win32Exception) { }
    }
    // Read the saved preference, never guess from the lobby window's dimensions.
    internal static int? ReadWindowMode(string path) {
        if (String.IsNullOrWhiteSpace(path)) return null;
        try {
            using (var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using (var reader=new StreamReader(file)) {
                if (file.Length>1024*1024) return null;
                int? mode=null;
                string line;
                while ((line=reader.ReadLine())!=null) {
                    int eq=line.IndexOf('=');
                    if (eq<0 || !String.Equals(line.Substring(0,eq).Trim(),"WindowMode",StringComparison.OrdinalIgnoreCase)) continue;
                    string value=line.Substring(eq+1).Split(';','#')[0].Trim();
                    if (mode.HasValue || value.Length!=1 || value[0]<'0' || value[0]>'2') return null;
                    mode=value[0]-'0';
                }
                return mode;
            }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return null;
    }
    async void RefreshWindowMode() {
        var now=DateTime.UtcNow;
        if (checkingWindowMode || now<nextWindowModeCheck) return;
        checkingWindowMode=true;
        nextWindowModeCheck=now.AddSeconds(3);
        bool locate=now>=nextConfigLookup;
        if (locate) nextConfigLookup=now.AddSeconds(60);
        string path=gameConfig;
        int? mode=null;
        try {
            mode=await Task.Run(delegate {
                if (locate) path=LeagueAutoStart.DisplayConfig();
                return ReadWindowMode(path);
            });
            gameConfig=path;
        } catch (Exception) { gameConfig=null; }
        finally { checkingWindowMode=false; }
        if (!closing && !IsDisposed) skin.WindowModeStatus(mode);
    }
    internal static string ConnectionLabel(string state, bool fresh, bool client, bool game) {
        if (game) return fresh && (state=="in_game" || state=="death") ? "对局中" : "加载中";
        if (!client) return "英雄联盟客户端未打开";
        if (fresh && state=="champ_select") return "英雄选择中";
        // GameStart can arrive before Windows exposes a game process.
        if (fresh && (state=="loading" || state=="waiting")) return "加载中";
        return "客户端已打开，未进入对局";
    }
    internal static bool BlocksDataUpdate(string state, bool fresh, bool game) {
        return game || (fresh && (state=="champ_select" || state=="loading" || state=="waiting"
                                  || state=="in_game" || state=="death"));
    }
    System.Collections.Generic.Dictionary<string,string> heroLabels;
    string HeroLabel(string raw) {
        if(String.IsNullOrWhiteSpace(raw))return null;
        if(heroLabels==null) {
            heroLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            try {
                var file=Path.Combine(Program.Bundle,@"mvp\data\champion-names.json");
                foreach(var pair in new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,HeroName>>(File.ReadAllText(file,Encoding.UTF8))){
                    heroLabels[pair.Key]=pair.Value.zh;
                    heroLabels[pair.Value.id.ToString()]=pair.Value.zh;
                }
            }catch(Exception error){Program.Log("hero labels: "+error.Message);}
        }
        string zh;return heroLabels.TryGetValue(raw,out zh)?zh:raw;
    }
    sealed class HeroName { public string zh {get;set;} public int id {get;set;} }
    // Called from the UI timer. Only the last JSON line matters, and several
    // ticks can see the same heartbeat. Avoid decoding the whole tail to UTF-16.
    readonly byte[] stateTail=new byte[16384];
    readonly byte[] lastStateLine=new byte[16384];
    readonly DataContractJsonSerializer stateReader=new DataContractJsonSerializer(typeof(GameState));
    int lastStateLength;
    GameState lastState;
    internal GameState ReadLatestState(string path) {
        int end=0;
        using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1)) {
            long length=stream.Length;
            int count=(int)Math.Min(length,stateTail.Length);
            stream.Position=length-count;
            while(end<count) {
                int n=stream.Read(stateTail,end,count-end);
                if(n==0) return null; // File rotated or truncated during this tick.
                end+=n;
            }
        }
        while(end>0 && (stateTail[end-1]==10 || stateTail[end-1]==13 || stateTail[end-1]==32 || stateTail[end-1]==9)) --end;
        if(end==0 || stateTail[end-1]!='}') return null;
        int start=end;
        while(start>0 && stateTail[start-1]!=10) --start;
        if(end-start>=3 && stateTail[start]==0xef && stateTail[start+1]==0xbb && stateTail[start+2]==0xbf) start+=3;
        int size=end-start;
        if(lastState!=null && size==lastStateLength) {
            int i=0;
            while(i<size && stateTail[start+i]==lastStateLine[i]) ++i;
            if(i==size) return lastState;
        }
        using(var memory=new MemoryStream(stateTail,start,size,false)) {
            var state=(GameState)stateReader.ReadObject(memory);
            Buffer.BlockCopy(stateTail,start,lastStateLine,0,size);
            lastStateLength=size;
            lastState=state;
            return state;
        }
    }
    void UpdateGameState(double now) {
        RefreshProcessPresence(now);
        if (!running || screen!="ready") return;
        GameState state=null;
        try { state=ReadLatestState(Path.Combine(Program.Output,"states.jsonl")); }
        catch(IOException) { } catch(UnauthorizedAccessException) { } catch(SerializationException) { } catch(XmlException) { }
        // The event file is append-only across restarts. Exclude the previous run.
        bool fresh=state!=null && now>=state.wall && now-state.wall<15
            && state.wall>=(startedAt-new DateTime(1970,1,1)).TotalSeconds;
        string raw=fresh ? state.state : null;
        dataUpdateBlocked=BlocksDataUpdate(raw,fresh,gamePresent);
        bool lobby=fresh && state.lobbyConfirmed && raw=="offline";
        bool live=raw=="in_game" || raw=="death";
        bool loading=raw=="loading" || raw=="waiting";
        // A brief loss of data is not a second loading screen in the same match.
        if (!gamePresent || lobby || raw=="loading") matchConfirmed=false;
        else if (live) matchConfirmed=true;
        currentTitle=ConnectionLabel(matchConfirmed ? "in_game" : raw, fresh || matchConfirmed,
                                   clientPresent, gamePresent && !lobby);
        bool showHero=!lobby && ((live && gamePresent) || (loading && (clientPresent || gamePresent))
                                || (raw=="champ_select" && clientPresent && !gamePresent));
        if (skin!=null) skin.SetHero(showHero ? HeroLabel(state.hero) : null);
        UpdateCaption();
    }
    static int WaitForDataUpdate(Process process) {
        // OwnedJob returns a process found by PID. Keep its handle open before it exits
        // so .NET Framework can still obtain the exit code after WaitForExit.
        if (process.Handle==IntPtr.Zero) throw new Win32Exception();
        if (!process.WaitForExit(100000)) {
            try { process.Kill(); } catch(InvalidOperationException) { }
            throw new TimeoutException("数据检查超时");
        }
        return process.ExitCode;
    }
    internal static DataUpdateStatus ReadSyncStatus(int exitCode, Func<DataUpdateStatus> read) {
        // A second instance owns the lock. Its last success is not our result.
        if (exitCode == 75) return null;
        if (exitCode == 0 || exitCode == 1) {
            var status = read();
            if (status != null && (exitCode == 0 || status.state == "kept-previous")) return status;
        }
        throw new IOException("未取得本次数据检查结果");
    }
    async void MaybeUpdateData() {
        if(updatingData||DateTime.UtcNow<nextDataCheck)return;
        nextDataCheck=DateTime.UtcNow.AddMinutes(1);
        if(gamePresent || (running && (screen!="ready" || dataUpdateBlocked)))return;
        updatingData=true;
        bool received=false;
        try {
            var result=await Task.Run(delegate {
                using(var process=job.Start(Program.PythonCommand("data_update.py",""))) {
                    int exitCode=WaitForDataUpdate(process);
                    return ReadSyncStatus(exitCode, () => Program.ReadJson<DataUpdateStatus>(
                        Path.Combine(Program.Profile,@"data-updates-v2\status.json")));
                }
            });
            if(closing||IsDisposed)return;
            if(result==null) {
                nextDataCheck=DateTime.UtcNow.AddMinutes(1);
                Program.Log("data update: sync already running");
                return;
            }
            double now=(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds;
            nextDataCheck=DateTime.UtcNow.AddSeconds(result.state=="pending-idle"||result.state=="deferred-game"?60:Math.Max(60,Math.Min(900,result.nextCheck-now)));
            RefreshDataLabel(result);
            received=true;
            if (skin!=null) skin.RefreshBook();
            if(result.error!=null)Program.Log("data update kept previous: "+result.error);
        } catch(Exception error) {
            Program.Log("data update: "+error.Message);
            nextDataCheck=DateTime.UtcNow.AddMinutes(15);
            if(!received && !closing && !IsDisposed) RefreshDataView(null,error);
        } finally {updatingData=false;}
    }
    static string DataTime(string raw, string format = "yyyy-MM-dd HH:mm") {
        DateTimeOffset stamp;
        var invariant=System.Globalization.CultureInfo.InvariantCulture;
        return DateTimeOffset.TryParse(raw,invariant,System.Globalization.DateTimeStyles.None,out stamp)
            ? stamp.ToOffset(TimeSpan.FromHours(8)).ToString(format,invariant) : "待确认";
    }
    void RefreshDataLabel(DataUpdateStatus status) {
        RefreshDataView(status,null);
    }
    void RefreshDataView(DataUpdateStatus status,Exception checkError) {
        lastDataError=checkError;
        if (skin==null) return;
        try {
            var meta=Program.ReadJson<DataMetaRoot>(Path.Combine(Program.Bundle,@"mvp\data\winrate.json")).meta;
            if(status==null) {
                try {status=Program.ReadJson<DataUpdateStatus>(Path.Combine(Program.Profile,@"data-updates-v2\status.json"));}
                catch(Exception){}
            }
            DateTimeOffset installed,downloaded,checkedSnapshot;
            if(status!=null && status.installed!=null && DateTimeOffset.TryParse(status.installed.snapshotAt,out downloaded) &&
               (!DateTimeOffset.TryParse(meta.snapshotAt,out installed) || downloaded>=installed)) {
                // Update checks can refer to a staged release. Only borrow its sequence for the active snapshot.
                var active=status.installed;
                if(!active.sourceSeq.HasValue && downloaded==installed && active.patch==meta.patch)
                    active.sourceSeq=meta.sourceSeq;
                if(!active.sourceSeq.HasValue && DateTimeOffset.TryParse(status.snapshotAt,out checkedSnapshot) && checkedSnapshot==downloaded)
                    active.sourceSeq=status.sourceSeq;
                meta=active;
            } else status=null; // A status belonging to an older snapshot cannot describe this one.
            string state=status==null?"":status.state;
            bool failed=checkError!=null || state=="kept-previous";
            bool pending=!failed && state=="pending-idle";
            bool deferred=!failed && state=="deferred-game";
            var coverage=status==null?null:status.statisticsCoverage;
            bool waiting=coverage!=null && coverage.status=="waiting-for-build";
            var window=status==null?null:status.regionalWindow;
            bool eventGap=window!=null && window.sampleGap;
            bool hasVersion=!String.IsNullOrWhiteSpace(meta.patch);
            string version=hasVersion?"国服 "+meta.patch:null;
            string batch=meta.sourceSeq>0?"第 "+meta.sourceSeq+" 期":"";
            // The active data can remain usable even if a later update check fails.
            string caption=hasVersion?"已载入":"待确认";
            string result=state=="current"?"未发现新版":state=="updated"?"已更新":
                pending?"已下载":deferred?"已暂缓":"尚未检查";
            var warnings=new List<string>();
            if(failed) {
                string error=(checkError==null && status!=null ? status.error : null)??"";
                bool timeout=checkError is TimeoutException || error.IndexOf("timed out",StringComparison.OrdinalIgnoreCase)>=0;
                result=timeout?"检查超时":"检查失败";
                string reason=timeout?"未在规定时间内收到结果。":
                    error.StartsWith("network: TLS",StringComparison.Ordinal)?"未能建立安全连接。":
                    error.StartsWith("network: API cooldown",StringComparison.Ordinal)?"GitHub 备用接口仍在限流。":
                    error.StartsWith("network: HTTP 429",StringComparison.Ordinal)?"GitHub 请求次数已达上限。":
                    error.StartsWith("network: HTTP 403",StringComparison.Ordinal)?"GitHub 暂时拒绝了数据请求。":
                    error.StartsWith("network:",StringComparison.Ordinal)?"未能从 GitHub 读取数据。":
                    error.Contains("latest.json") && error.Contains("No such file")?"未找到更新目录中的数据清单。":
                    error.Contains("older")?"更新源的数据早于当前数据。":
                    error.Contains("hash mismatch")?"新版数据未通过完整性检查。":"未能确认是否有新版。";
                warnings.Add(reason+(hasVersion?"当前数据仍可使用。":""));
            }
            if(pending) {
                string incoming=status.sourceSeq>0 && status.sourceSeq!=meta.sourceSeq?"第 "+status.sourceSeq+" 期":"新版数据";
                warnings.Add(incoming+"已下载，空闲时自动启用。");
            }
            if(deferred) warnings.Add("对局中暂停检查，空闲后自动继续。");
            if(waiting) warnings.Add("当前统计尚未收录本机游戏版本的对局。");
            if(eventGap) warnings.Add(window.active?"统计范围与当前活动时段不一致。":"样本尚未完全覆盖活动后的对局。");
            string schedule=failed?"每 15 分钟重试":pending?"空闲时启用":deferred?"空闲后检查":
                waiting||eventGap?"每 15 分钟":status==null?"空闲时检查":"每小时";
            string checkedTime=status==null||String.IsNullOrWhiteSpace(status.checkedAt)?"暂无记录":DataTime(status.checkedAt);
            if(checkError!=null)checkedTime=DataTime(DateTimeOffset.UtcNow.ToString("o"));
            string snapshot=DataTime(meta.snapshotAt);
            skin.DataStatus(version,caption,"数据截止 "+snapshot+"（北京时间）", DataTime(meta.snapshotAt, "yyMMdd"));
            skin.DataOverview(batch,snapshot,checkedTime,result,schedule,String.Join(" ",warnings));

            if(meta.window!=null)
                skin.DataDetail("样本区间",DataTime(meta.window.start)+" 至 "+DataTime(meta.window.end_exclusive)+"（不含截止时刻）");
            skin.DataDetail("持有胜率","统计该英雄在结算时持有这枚符文的对局。高胜率组合按单枚符文排序，整套玩法没有单独统计胜率。");
            skin.DataDetail("选卡提示","卡名确认后，标出命中的套路核心。至少两张有可比数据时，还会标出显示胜率唯一最高的卡。并列时只提示核心。");
            if(meta.balanceScope=="version-cumulative-mixed-builds")
                skin.DataDetail("统计范围","合并了同一版本多次更新后的对局。");
            var rules=status==null?null:status.headlinerRules;
            skin.DataDetail("本机版本",rules!=null?rules.gameBuild:coverage!=null?coverage.gameBuild:null);
            if(rules!=null)
                skin.DataDetail("赛季之星",rules.status=="reviewed"?rules.headlinerCount+" 种规则已核对":"规则待核对");
            skin.DataDetail("样本版本",coverage==null||coverage.sampleBuilds==null||coverage.sampleBuilds.Length==0?
                "待确认":String.Join("、",coverage.sampleBuilds));
            if(window!=null) {
                string sample=window.sampleScope=="before"?"活动前样本":window.sampleScope=="mixed"?"跨活动时段的样本":
                    window.sampleScope=="during"?"活动时间内样本":window.sampleScope=="after"?"活动结束后样本":"活动覆盖待核";
                skin.DataDetail("国服活动",window.title+" · "+sample+"\n"+DataTime(window.start)+" 至 "+DataTime(window.endExclusive)+"（不含截止时刻）");
            }
        } catch(Exception error) {
            skin.DataStatus(null,"读取失败","无法读取胜率数据，请检查数据文件。");
            skin.DataOverview("","—","—","—","—","无法读取胜率数据，请检查数据文件。");
            Program.Log("data label: "+error.Message);
        }
    }
    void StopOwnedHelpers() {
        lock (helperGate) {
        try {
            if (supervisor != null && !supervisor.HasExited) {
                File.WriteAllText(Path.Combine(Program.Output, "STOP"), ""); supervisor.WaitForExit(5000);
            }
        } catch (Exception error) { Program.Log("stop: " + error.Message); }
        finally {
            // Covers a supervisor crash leaving descendants alive, too.
            job.Terminate();
            if (supervisor != null) { supervisor.Dispose(); supervisor = null; }
        }
        }
    }
    void HideToTray() {
        if (closing || preview) return;
        Hide(); ShowInTaskbar = false; tray.Text = "海斗小抄 · " + currentTitle;
    }
    internal void RestoreWindow() {
        if (closing) return;
        
        EnsureSurface();
        ShowInTaskbar = true; Show(); WindowState = FormWindowState.Normal;
        // A disconnected monitor may leave the title bar out of reach.
        Rectangle work = Screen.FromRectangle(Bounds).WorkingArea;
        if (!work.IntersectsWith(new Rectangle(Left, Top, Width, 32)))
            Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2),
                                 work.Top + Math.Max(0, (work.Height - Height) / 2));
        Native.ShowWindow(Handle, 9); Native.SetForegroundWindow(Handle); Activate();
    }
    async Task TogglePause() {
        if (busy || closing || (!running && !paused)) return;
        if (paused) { await CheckAndStart(false); return; }
        busy = true;  running = false;
        SetScreen("stopping");
        await Task.Run(delegate { StopOwnedHelpers(); });
        if (closing || IsDisposed) return;
        busy = false; paused = true; SetScreen("paused");
    }
    void ShowChoiceSettings(ShortcutSettings settings, bool error=false) {
        loadingChoiceSettings=true;
        try {
            skin.ChoiceLightStatus(settings,error);
        }
        finally { loadingChoiceSettings=false; }
    }
    void SaveChoiceSettings(object sender, System.Windows.RoutedEventArgs args) {
        if(loadingChoiceSettings) return;
        SavePreference(delegate(ShortcutSettings updated) {
            if(sender==skin.DraftRankFrame) updated.draftRankFrame=skin.DraftRankFrame.IsChecked==true;
            else if(sender==skin.DraftRankFrameWidth) updated.draftRankFrameWidth=(int)Math.Round(skin.DraftRankFrameWidth.Value);
            else if(sender==skin.PortraitOnCards) updated.portraitOnCards=skin.PortraitOnCards.IsChecked==true;
            else if(sender==skin.HoverBlueEdge) updated.hoverBlueEdge=skin.HoverBlueEdge.IsChecked==true;
            else if(sender==skin.RecommendationSound) updated.recommendationSound=skin.RecommendationSound.IsChecked==true;
        });
    }
    void SavePreference(Action<ShortcutSettings> change) {
        if(loadingChoiceSettings) return;
        string path=Path.Combine(Program.Profile,"settings.json");
        try {
            var updated=ShortcutSettings.Load(path);
            change(updated);
            updated.Save(path);
            ShowChoiceSettings(updated);
        } catch(Exception error) {
            Program.Log("choice settings: "+error.Message);
            ShowChoiceSettings(ReadShortcutSettings(),true);
        }
    }
    static ShortcutSettings ReadShortcutSettings() {
        try {
            return ShortcutSettings.Load(Path.Combine(Program.Profile, "settings.json"));
        } catch (Exception err) { Program.Log("settings read: " + err.Message); return new ShortcutSettings(); }
    }
    void SetUpCardLayouts() {
        try {
            var index=Program.ReadJson<CardLayoutIndex>(Path.Combine(Program.Bundle,@"mvp\data\card-presets.json"));
            string cardLayoutKey=index.defaultId;
            string saved=Path.Combine(Program.Profile,"card-layout-v2.txt");
            bool legacy=!File.Exists(saved);
            if(legacy)saved=Path.Combine(Program.Profile,"card-layout.txt");
            if(File.Exists(saved) && new FileInfo(saved).Length<=80) {
                string value=File.ReadAllText(saved).Trim();
                if(!(legacy && value=="original") && Array.Exists(index.layouts,item=>item.id==value))cardLayoutKey=value;
            }
            skin.CardLayouts.Configure(index,cardLayoutKey);
            skin.NavCardLayouts.Click+=delegate {
                skin.CardLayouts.Open();
            };
            skin.CardLayouts.Save.Click+=delegate { SaveCardLayout(); };
        } catch(Exception error) {
            Program.Log("card layouts: "+error.Message);
            skin.NavCardLayouts.IsEnabled=false;
        }
    }
    void SaveCardLayout() {
        var key=skin.CardLayouts.SelectedKey;
        if(key==null)return;
        string path=Path.Combine(Program.Profile,"card-layout-v2.txt"), temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temporary,key,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temporary,path,null); else File.Move(temporary,path);
            skin.CardLayouts.MarkSaved(key);
            skin.RefreshLayoutExample();
        } catch(Exception error) {
            Program.Log("card layout settings: "+error.Message);
            skin.CardLayouts.Message("保存失败，请重试。",true);
        } finally {
            try { File.Delete(temporary); } catch(IOException) {}
        }
    }
    async void OnClosing(object sender, FormClosingEventArgs e) {
        if (allowClose || preview) return;
        if (!exitRequested && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); return; }
        e.Cancel = true;
        if (closing) return;
        closing = true; running = false; pulse.Stop(); SetScreen("stopping");
        StartupNotification.HideRelease();
        if (clientExitRequested) {
            Hide();
            StartupNotification.Notify(this, true, leagueAutoLaunch);
        }
        await Task.WhenAll(Task.Run(delegate { StopOwnedHelpers(); }),
            Task.Delay(clientExitRequested ? StartupNotification.DisplayMs : 0));
        allowClose = true; tray.Visible = false; Close();
    }
    void UpdatePerfSubscription() {
        if(preview || closing || IsDisposed || Disposing) return;
        if(skin==null) return;
        if((Visible && skin.CurrentPage=="performance") || skin.PerfContinue.IsChecked==true) {
            perfTimer.Start();
            RefreshPerformance();
        } else {
            perfTimer.Stop();
            if(perfWorker!=null) {
                perfJob.Terminate();
                perfWorker.Dispose();
                perfWorker=null;
            }
            displayedPerfWall=-1;
            nextPerfStart=DateTime.MinValue;
        }
    }
    void RefreshPerformance() {
        if(preview || closing || IsDisposed || Disposing) return;
        bool show=Visible && skin.CurrentPage=="performance";
        if(perfWorker!=null && perfWorker.HasExited) { perfWorker.Dispose(); perfWorker=null; }
        if(!show && perfWorker!=null) return;
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"LOLHextechAssistant\performance\latest.json");
        PerformanceReport report=null;
        try { report=Program.ReadJson<PerformanceReport>(path); }
        catch(IOException) { }
        catch(SerializationException) { }
        catch(UnauthorizedAccessException) { }
        double now=(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds;
        if(report!=null && report.running && report.wall<=now+2 && now-report.wall<=Math.Max(15,report.intervalSeconds*2+2)
            && report.monitorPid>0 && Program.Alive(report.monitorPid)) {
            if(show && report.wall!=displayedPerfWall) {
                skin.ShowPerformance(report,null);
                displayedPerfWall=report.wall;
            }
            return;
        }
        string message="正在等待读数。首次采样显示内存，下一次采样显示 CPU。";
        if(perfWorker==null && DateTime.UtcNow>=nextPerfStart) {
            nextPerfStart=DateTime.UtcNow.AddSeconds(15);
            try {
                var cmd=Program.PythonCommand("assistant_monitor.py","player --assistant-exe "+Program.Quote(Assembly.GetExecutingAssembly().Location));
                perfWorker=perfJob.Start(cmd);
            } catch(Exception e) {
                message="采集器启动失败，正在重试。";
                Program.Log("performance monitor: "+e.Message);
            }
        }
        if(show) { displayedPerfWall=-1; skin.ShowPerformance(null,message); }
    }
    protected override void Dispose(bool disposing) {
        if (disposing) {
            perfTimer.Dispose(); perfJob.Dispose(); if(perfWorker!=null) perfWorker.Dispose();
            job.Dispose(); pulse.Dispose(); tray.Visible = false;
            if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose();
            if (trayMenu!=null) trayMenu.Dispose();
            tray.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class OwnedJob : IDisposable {
    IntPtr handle;
    readonly object gate = new object(); bool disposed;
    void Ensure() {
        if (disposed) throw new ObjectDisposedException("OwnedJob");
        if (handle != IntPtr.Zero) return;
        handle = Native.CreateJobObject(IntPtr.Zero, null);
        if (handle == IntPtr.Zero) throw new Win32Exception();
        var limits = new Native.JobLimits(); limits.BasicLimitInformation.LimitFlags = 0x2000;
        if (!Native.SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf(limits))) throw new Win32Exception();
    }
    internal Process Start(ProcessStartInfo start) {
        lock (gate) {
            Ensure(); var startup = new Native.Startup(); startup.cb = Marshal.SizeOf(startup);
            var values = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in start.EnvironmentVariables.Keys) values[key] = start.EnvironmentVariables[key];
            var environment = new StringBuilder();
            foreach (var item in values) environment.Append(item.Key).Append('=').Append(item.Value).Append('\0');
            environment.Append('\0');
            IntPtr block = Marshal.StringToHGlobalUni(environment.ToString()); Native.ProcessInfo process;
            try {
                // Assign suspended, before Python can spawn descendants.
                if (!Native.CreateProcess(start.FileName, new StringBuilder(Program.Quote(start.FileName) + " " + start.Arguments), IntPtr.Zero, IntPtr.Zero, false,
                    0x08000000 | 0x00000004 | 0x00000400, block, start.WorkingDirectory, ref startup, out process)) throw new Win32Exception();
            } finally { Marshal.FreeHGlobal(block); }
            try {
                if (!Native.AssignProcessToJobObject(handle, process.process)) { Native.TerminateProcess(process.process, 1); throw new Win32Exception(); }
                if (Native.ResumeThread(process.thread) == UInt32.MaxValue) { Native.TerminateProcess(process.process, 1); throw new Win32Exception(); }
                return Process.GetProcessById((int)process.pid);
            } finally { Native.CloseHandle(process.thread); Native.CloseHandle(process.process); }
        }
    }
    internal void Terminate() { lock (gate) { if (handle != IntPtr.Zero) { Native.CloseHandle(handle); handle = IntPtr.Zero; } } }
    public void Dispose() { lock (gate) { disposed = true; Terminate(); } }
}
internal sealed class ShortcutSettings {
    internal bool portraitOnCards, hoverBlueEdge;
    internal bool draftRankEnabled=true, draftRankFrame;
    internal int draftRankFrameWidth=2;
    internal bool recommendationSound=true;
    internal bool team=true, routes=true, loading=true, tab=true, shop=true;
    internal string effect="full";
    internal int volume=100;
    static bool DefaultOn(XmlElement node) { return node==null || node.GetAttribute("type")!="boolean" || node.InnerText!="false"; }
    // The .NET JSON reader exposes a typed XML tree. Edit only our own keys so
    // unrelated JSON values, including nested values, retain their types.
    readonly XmlDocument document = new XmlDocument();
    internal static ShortcutSettings Load(string path) {
        var settings = new ShortcutSettings();
        if (!File.Exists(path)) return settings;
        byte[] json = Encoding.UTF8.GetBytes(File.ReadAllText(path, Encoding.UTF8));
        using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max))
            settings.document.Load(reader);
        var root = settings.document.DocumentElement;
        if (root == null || root.GetAttribute("type") != "object") throw new SerializationException("设置文件格式有误。");
        settings.portraitOnCards=ExplicitlyEnabled(root["champion_portrait_on_cards"]);
        settings.hoverBlueEdge=ExplicitlyEnabled(root["card_hover_blue_edge"]);
        settings.draftRankEnabled=DefaultOn(root["draft_rank_enabled"]);
        settings.draftRankFrame=ExplicitlyEnabled(root["draft_rank_frame"]);
        var width=root["draft_rank_frame_width"];
        int pixels;
        if(width!=null && width.GetAttribute("type")=="number" && Int32.TryParse(width.InnerText,out pixels) && pixels>=1 && pixels<=5)
            settings.draftRankFrameWidth=pixels;
        settings.team=DefaultOn(root["draft_team_enabled"]);
        settings.routes=DefaultOn(root["draft_routes_enabled"]);
        settings.loading=DefaultOn(root["loading_stats_enabled"]);
        settings.tab=DefaultOn(root["tab_strip_enabled"]);
        settings.shop=DefaultOn(root["shop_panel_enabled"]);
        var effect=root["choice_effect_mode"];
        if(effect!=null && effect.GetAttribute("type")=="string" && (effect.InnerText=="off" || effect.InnerText=="static")) settings.effect=effect.InnerText;
        var volume=root["recommendation_volume"];
        int v;
        if(volume!=null && volume.GetAttribute("type")=="number" && Int32.TryParse(volume.InnerText,out v) && v>=0 && v<=100) settings.volume=v;
        var sound=root["recommendation_sound"];
        settings.recommendationSound=sound==null || sound.GetAttribute("type")!="boolean" || sound.InnerText!="false";
        return settings;
    }
    static bool ExplicitlyEnabled(XmlElement node) {
        return node!=null && node.GetAttribute("type")=="boolean" && node.InnerText=="true";
    }
    void SetValue(string name, string type, string value) {
        var root = document.DocumentElement;
        var node = root[name] ?? (XmlElement)root.AppendChild(document.CreateElement(name));
        node.SetAttribute("type", type);
        node.InnerText = value;
    }
    internal void Save(string path) {
        if (document.DocumentElement == null) {
            document.LoadXml("<root type='object'/>");
            SetValue("language", "string", "zh-CN");
        }
        var root = document.DocumentElement;
        foreach (string retired in new [] {"playbookPickPlacement", "playbookTabPlacement", "game_badge_position"})
            if (root[retired] != null) root.RemoveChild(root[retired]);
        SetValue("champion_portrait_on_cards", "boolean", portraitOnCards ? "true" : "false");
        SetValue("card_hover_blue_edge", "boolean", hoverBlueEdge ? "true" : "false");
        SetValue("draft_rank_enabled","boolean",draftRankEnabled?"true":"false");
        SetValue("draft_rank_frame", "boolean", draftRankFrame ? "true" : "false");
        SetValue("draft_rank_frame_width", "number", draftRankFrameWidth.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SetValue("draft_team_enabled","boolean",team?"true":"false");
        SetValue("draft_routes_enabled","boolean",routes?"true":"false");
        SetValue("loading_stats_enabled","boolean",loading?"true":"false");
        SetValue("tab_strip_enabled","boolean",tab?"true":"false");
        SetValue("shop_panel_enabled","boolean",shop?"true":"false");
        SetValue("choice_effect_mode","string",effect);
        SetValue("recommendation_volume","number",volume.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SetValue("recommendation_sound", "boolean", recommendationSound ? "true" : "false");
        WriteDocument(path);
    }
    void WriteDocument(string path) {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(file))
                document.WriteTo(writer);
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
internal static class Native {
    [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr hwnd, int command);
    [StructLayout(LayoutKind.Sequential)] internal struct Startup {
        internal int cb; internal IntPtr reserved, desktop, title;
        internal uint x, y, xSize, ySize, xChars, yChars, fill, flags;
        internal ushort showWindow, reserved2; internal IntPtr reserved3, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct ProcessInfo { internal IntPtr process, thread; internal uint pid, tid; }
    [StructLayout(LayoutKind.Sequential)] internal struct BasicLimits {
        internal long PerProcessUserTimeLimit, PerJobUserTimeLimit; internal uint LimitFlags;
        internal UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; internal uint ActiveProcessLimit;
        internal UIntPtr Affinity; internal uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct IoCounters { internal ulong read, write, other, readBytes, writeBytes, otherBytes; }
    [StructLayout(LayoutKind.Sequential)] internal struct JobLimits {
        internal BasicLimits BasicLimitInformation; internal IoCounters IoInfo;
        internal UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool CreateProcess(string app, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string directory, ref Startup startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] internal static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] internal static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
}
