using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using Path=System.IO.Path;

internal sealed class SkinText {
    internal readonly TextBlock View;
    internal SkinText(TextBlock view) { View = view; }
    internal string Text { get { return View.Text; } set { View.Text = value; } }
}
internal sealed class SkinButton {
    internal readonly Button View;
    internal SkinButton(Button view) { View = view; }
    internal string Text { get { return (string)View.Content; } set { View.Content = value; } }
    internal bool Enabled { get { return View.IsEnabled; } set { View.IsEnabled = value; } }
    internal bool Visible { get { return View.Visibility == Visibility.Visible; } set { View.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
}

// Native WPF client-settings surface based on the user-selected reference.
internal sealed partial class LeagueSkin {
    internal const string ProjectUrl = "https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet";
    internal readonly FrameworkElement View;
    internal Grid ScaledSurface() {
        var canvas = new Grid();
        var zoom = new ScaleTransform();
        View.LayoutTransform = zoom;
        canvas.Children.Add(View);
        canvas.SizeChanged += delegate {
            // The parent reports logical units so WPF applies the monitor's DPI
            // exactly once. Layout and hit testing share the same transform.
            double factor = AssistantWindow.ContentScale(canvas.ActualWidth, canvas.ActualHeight);
            if (factor > 0 && zoom.ScaleX != factor) zoom.ScaleX = zoom.ScaleY = factor;
        };
        return canvas;
    }
    internal readonly SkinText Title, Description;
    internal readonly SkinButton Primary, Settings;
    internal readonly Button Close, Minimize;
    internal readonly Button CheckAppUpdate;
    internal Action RequestUpgrade;
    Version offeredUpgrade;
    bool upgrading;
    internal readonly string VersionLabel;
    readonly System.Windows.Threading.DispatcherTimer dismissResult =
        new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
    internal readonly Grid Caption;
    internal readonly System.Drawing.Icon AppIcon;
    readonly TextBlock ocrValue, ocrState;
    internal readonly Button NavStatus, NavOcr, OcrAction;
    internal readonly Button NavCardLayouts, NavPerformance;
    internal readonly Button NavChoiceLight;
    internal readonly Button NavGameBadge;
    internal readonly CheckBox RecommendationSound;
    readonly StackPanel gameBadgeView;
    internal readonly CheckBox PortraitOnCards, HoverBlueEdge, DraftRankFrame;
    internal readonly Slider DraftRankFrameWidth;
    readonly StackPanel choiceLightView;
    readonly TextBlock choiceLightStatus;
    internal readonly CheckBox PerfContinue;
    readonly StackPanel performanceView, perfRows, perfDetails, perfReading;
    readonly TextBlock perfSummary, perfCpu, perfRam;
    internal readonly Button NavAutoLaunch, AutoLaunchDetect;
    internal readonly CheckBox AutoLaunchToggle, AutoExitToggle;
    readonly StackPanel autoLaunchView;
    readonly TextBlock autoLaunchDetail, autoLaunchBinding;
    internal readonly CardLayoutsPage CardLayouts;
    readonly ScrollViewer ordinaryContent;
    readonly FrameworkElement cardLayoutsView;
    internal readonly CheckBox Pause;
    internal string CurrentPage { get; private set; }
    readonly Ellipse signal1, signal2;
    readonly StackPanel statusView, ocrView;
    // ToolTipOpening is direct. In the WinForms host, string tooltips are
    // created outside the view and cannot rely on implicit Application styles.
    static LeagueSkin() {
        EventManager.RegisterClassHandler(typeof(FrameworkElement),ToolTipService.ToolTipOpeningEvent,
            new ToolTipEventHandler(StyleDesktopTip));
    }
    static void StyleDesktopTip(object sender, ToolTipEventArgs args) {
        var owner=(FrameworkElement)sender;
        var text=owner.ToolTip as string;
        if (String.IsNullOrEmpty(text)) return;
        var style=owner.TryFindResource("RuneDesktopTip") as Style;
        if (style==null) return;
        var tip=new ToolTip { Style=style, Content=text };
        tip.Closed+=delegate {
            if (ReferenceEquals(owner.ToolTip,tip)) owner.SetCurrentValue(FrameworkElement.ToolTipProperty,text);
        };
        owner.SetCurrentValue(FrameworkElement.ToolTipProperty,tip);
    }
    internal LeagueSkin() : this(null) { }
    internal LeagueSkin(System.Drawing.Icon icon) {
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Rune.skin.xaml")) {
            if (stream == null) throw new InvalidOperationException("界面资源缺失，请重新获取完整程序。");
            View = (FrameworkElement)XamlReader.Load(stream);
        }
        TextElement.SetFontFamily(View,UiFamily());
        var version = (TextBlock)View.FindName("AssistantVersion");
        var release = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
            typeof(LeagueSkin).Assembly, typeof(AssemblyInformationalVersionAttribute));
        if (release == null) version.Visibility = Visibility.Collapsed;
        else version.Text = VersionLabel = release.InformationalVersion;
        CheckAppUpdate = Button("CheckAppUpdate");
        dismissResult.Tick += delegate { dismissResult.Stop(); Text("AppUpdateResult").Text = ""; };
        Button("StarGitHub").Click += delegate {
            if (!OpenRepository()) UpdateMessage("无法打开浏览器，请检查默认浏览器设置。");
        };
        Button("OpenRelease").Click += delegate {
            if (upgrading || !CheckAppUpdate.IsEnabled) return;
            if (offeredUpgrade != null && RequestUpgrade != null) RequestUpgrade();
            else VisitRelease();
        };
        Title = Text("Title"); Description = Text("Description");
        Primary = new SkinButton(Button("Primary")); Settings = new SkinButton(Button("Settings"));
        Close = Button("Close"); Minimize = Button("Minimize");
        Caption = (Grid)View.FindName("Caption");
        AppIcon = icon ?? System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        if (AppIcon != null) {
            var logo = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                AppIcon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            logo.Freeze();
            ((Image)View.FindName("CaptionLogo")).Source = logo;
        }
        NavStatus=Button("NavStatus"); NavOcr=Button("NavOcr"); OcrAction=Button("OcrAction");
        NavCardLayouts=Button("NavCardLayouts");
        NavChoiceLight=Button("NavChoiceLight");
        NavGameBadge=Button("NavGameBadge");
        RecommendationSound=(CheckBox)View.FindName("RecommendationSound");
        gameBadgeView=(StackPanel)View.FindName("GameBadgeView");
        PortraitOnCards=(CheckBox)View.FindName("PortraitOnCards");
        HoverBlueEdge=(CheckBox)View.FindName("HoverBlueEdge");
        DraftRankFrame=(CheckBox)View.FindName("DraftRankFrame");
        DraftRankFrameWidth=(Slider)View.FindName("DraftRankFrameWidth");
        choiceLightView=(StackPanel)View.FindName("ChoiceLightView");
        choiceLightStatus=(TextBlock)View.FindName("ChoiceLightStatus");
        NavPerformance=Button("NavPerformance");
        PerfContinue=(CheckBox)View.FindName("PerfContinue");
        performanceView=(StackPanel)View.FindName("PerformanceView");
        perfRows=(StackPanel)View.FindName("PerfRows");
        perfReading=(StackPanel)View.FindName("PerfReading");
        perfDetails=(StackPanel)View.FindName("PerfDetails");
        perfCpu=(TextBlock)View.FindName("PerfCpu");
        perfRam=(TextBlock)View.FindName("PerfRam");
        perfSummary=(TextBlock)View.FindName("PerfSummary");
        NavPerformance.Click+=delegate { ShowPage("performance"); };
        NavAutoLaunch=Button("NavAutoLaunch");
        AutoLaunchToggle=(CheckBox)View.FindName("AutoLaunchToggle"); AutoLaunchDetect=Button("AutoLaunchDetect");
        AutoExitToggle=(CheckBox)View.FindName("AutoExitToggle");
        autoLaunchView=(StackPanel)View.FindName("AutoLaunchView");
        autoLaunchDetail=(TextBlock)View.FindName("AutoLaunchDetail");
        autoLaunchBinding=(TextBlock)View.FindName("AutoLaunchBinding");
        ordinaryContent=(ScrollViewer)View.FindName("ContentScroll");
        // Keep the centre of this settings column fixed when a longer history needs the scrollbar.
        var perfOffset=new TranslateTransform();
        performanceView.RenderTransform=perfOffset;
        ordinaryContent.ScrollChanged+=delegate {
            perfOffset.X=ordinaryContent.ComputedVerticalScrollBarVisibility==Visibility.Visible
                ? Math.Max(0,ordinaryContent.ActualWidth-ordinaryContent.ViewportWidth)/2 : 0;
        };
        cardLayoutsView=(FrameworkElement)View.FindName("CardLayoutsView");
        CardLayouts=new CardLayoutsPage(View);
        Pause=(CheckBox)View.FindName("Pause");
        ocrValue=(TextBlock)View.FindName("OcrValue"); ocrState=(TextBlock)View.FindName("OcrState");
        signal1=(Ellipse)View.FindName("Signal1"); signal2=(Ellipse)View.FindName("Signal2");
        statusView=(StackPanel)View.FindName("StatusView"); ocrView=(StackPanel)View.FindName("OcrView");
        NavStatus.Click+=delegate { ShowPage("status"); };
        NavOcr.Click+=delegate { ShowPage("ocr"); };
        NavCardLayouts.Click+=delegate { ShowPage("card-layouts"); };
        NavAutoLaunch.Click+=delegate { ShowPage("autolaunch"); };
        AutoLaunchStatus(true, "正在定位 LeagueClient.exe…", false, "正在核验");
        InitReports();
        HomeActionInit();
        InitialisePages();
        Button("NavData").Click += delegate { RefreshSyncHistory(); };
        ShowPage("status");
    }
    SkinText Text(string name) { return new SkinText((TextBlock)View.FindName(name)); }
    internal static FontFamily UiFamily() {
        string folder=Path.Combine(Program.Bundle,@"resources\desktop");
        if(!File.Exists(Path.Combine(folder,"DesktopUI-Regular.ttf")))throw new IOException("界面字体缺失，请重新获取完整程序。");
        return new FontFamily(new Uri(folder+Path.DirectorySeparatorChar),"./#Hextech Desktop UI");
    }
    Button Button(string name) { return (Button)View.FindName(name); }
    // Persist only validated fields in the existing bounded desktop log. Never
    // restore a message, account, URL, file path or free text from that file.
    sealed class Problem {
        public string Code, Reason, Header;
        public DateTimeOffset At;
        public string Line { get { return At.ToString("yyyy-MM-dd HH:mm:ss zzz",System.Globalization.CultureInfo.InvariantCulture)+"  "+Code+"  "+Reason; } }
    }
    static readonly string[] AccessStages={"旧后台检查","旧后台退出请求","运行目录","启动配置","进程组初始化","后台创建","进程组接管","后台执行"};
    internal static string AccessCode(string stage) {
        int index=Array.IndexOf(AccessStages,stage);
        return index<0?"5":"5"+(char)('A'+index);
    }
    // The log is untrusted, so restore the description from this codebook.
    static string IssueName(string code) {
        if(String.IsNullOrEmpty(code) || code.Length>12)return null;
        int n;
        if(code.Length==3 && code[0]=='B' && code[1]=='5' && code[2]>='A' && code[2]-'A'<AccessStages.Length)
            return "Windows 拒绝访问（"+AccessStages[code[2]-'A']+"）";
        if(code[0]=='B' || code[0]=='S') {
            if(!Int32.TryParse(code.Substring(1),System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture,out n) ||
                (code[0]+n.ToString(System.Globalization.CultureInfo.InvariantCulture))!=code)return null;
            if(n==225 || n==226)return "安全软件阻止后台启动，请查看保护历史";
            if(code[0]=='S' && n>=21 && n<=26)
                return new[]{"另一个助手仍在运行","后台启动锁被占用或无法访问","无法确认旧后台身份","停止标记无法清除","启动记录无法写入","运行目录无法创建"}[n-21];
            return code[0]=='B'?"助手后台启动失败":"助手后台退出";
        }
        if(code.Length!=3 || code[1]<'0' || code[1]>'9' || code[2]<'0' || code[2]>'9')return null;
        n=(code[1]-'0')*10+code[2]-'0';
        string[] names;
        switch(code[0]) {
            case 'J': names=new[]{null,"选卡检测没有响应","推荐计算没有响应","面板没有响应","对局状态没有响应","运行监测暂不可用","推荐结果尚未送达","面板尚未确认绘制"};break;
            case 'H': names=new[]{"后台未就绪","无法访问后台状态","未收到后台状态","后台状态格式异常","后台状态读取失败","后台状态长时间未刷新","后台状态异常"};break;
            case 'W': names=new[]{null,"选卡检测进程异常","推荐进程异常","面板进程异常","对局状态进程异常"};break;
            case 'R': names=new[]{null,"未识别英雄","推荐写入失败","推荐计算超时","推荐结果格式异常","推荐计算失败"};break;
            case 'L': return code=="L01"?"启动联动核验失败":null;
            case 'D': names=new[]{null,"本地胜率读取失败","胜率数据同步失败"};break;
            case 'O': names=new[]{null,"未安装中文识别","中文识别安装权限不足","中文识别下载中断","中文识别安装失败","语言组件下载受限","需要重启 Windows","中文识别检测失败"};break;
            case 'P': names=new[]{null,"设置保存失败","无法打开语言设置","设置读取失败","个人套路保存失败","卡面设置保存失败","卡面列表读取失败","设置保存冲突"};break;
            case 'E': names=new[]{"环境检查未完成","环境检查超时","检测文件权限不足","检测文件被占用","启动文件缺失","启动被安全软件阻止","磁盘空间不足","检测结果不完整","环境检查失败","检测程序异常","运行组件加载失败","推荐计算自检失败","绘制自检失败","中文识别自检失败"};break;
            case 'U': names=new[]{null,"检查更新超时","下载更新超时","安全连接失败","版本校验失败","更新文件被阻止","新版启动失败，已回退","版本检查失败","更新未完成","更新目录权限不足","磁盘空间不足","更新文件被占用","等待更新确认","代理要求登录","GitHub 暂时限流","无法解析 GitHub 地址","版本清单格式错误","无法解析代理地址","下载连接中断","新版预检失败，尚未切换版本","已取消更新授权"};break;
            default:return null;
        }
        return n<names.Length?names[n]:null;
    }
    static string Context(string version,string os,string arch,string level) {
        return "海斗小抄 "+version+" · Windows "+os+" · "+arch+" · "+(level=="A"?"管理员":"普通权限");
    }
    static string StatusNumber(string code,string reason) {
        if((code=="U07" || code=="U08") && reason!=null) {
            var m=System.Text.RegularExpressions.Regex.Match(reason,@"\bHTTP ([1-5][0-9]{2})\b");
            if(m.Success)return m.Groups[1].Value;
        }
        return "-";
    }
    static string SummaryText(string name,string http) {
        return http=="-"?name:name+"（HTTP "+http+"）";
    }
    void Remember(Problem p,string status) {
        string arch=Environment.Is64BitProcess?"x64":"x86", level=DesktopAccess.Elevated()?"A":"N";
        string os=Environment.OSVersion.Version.ToString();
        p.Header=Context(VersionLabel,os,arch,level);
        Program.Log("diagnostics "+p.Code+" v1 "+p.At.ToString("o",System.Globalization.CultureInfo.InvariantCulture)
            +" "+VersionLabel+" "+os+" "+arch+" "+level+" "+status);
    }
    static Problem ReadRecord(string line) {
        if(line.Length>160 || line.Length<64 || line.IndexOf(" diagnostics ",StringComparison.Ordinal)!=19)return null;
        var fields=line.Split(' ');
        if(fields.Length!=10 || fields[3]!="v1")return null;
        string code=fields[2],name=IssueName(code),http=fields[9];
        DateTimeOffset at;
        Version version,os;
        if(name==null || !DateTimeOffset.TryParseExact(fields[4],"o",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out at) ||
            !Version.TryParse(fields[5],out version) || version.ToString()!=fields[5] ||
            !Version.TryParse(fields[6],out os) || os.ToString()!=fields[6] ||
            (fields[7]!="x64" && fields[7]!="x86") || (fields[8]!="A" && fields[8]!="N") ||
            (http!="-" && StatusNumber(code,"HTTP "+http)!=http))return null;
        return new Problem {At=at,Code=code,Reason=SummaryText(name,http),Header=Context(fields[5],fields[6],fields[7],fields[8])};
    }
    static Problem LastReport(string folder,bool startupOnly=false) {
        foreach(var file in new[]{"desktop.log","desktop.previous.log"}) {
            try {
                string path=Path.Combine(folder,file);
                var info=new FileInfo(path);
                if(!info.Exists || (info.Attributes&FileAttributes.ReparsePoint)!=0 || info.Length>1048576)continue;
                Problem record=null;
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(stream,System.Text.Encoding.UTF8,false)) {
                    long end=stream.Length;
                    if(end>1048576)continue;
                    string line;
                    int seen=0;
                    while((line=reader.ReadLine())!=null) {
                        if((seen+=line.Length+1)>1048576)break;
                        if(line.Length<=63 || line[20]!='d')continue;
                        var item=ReadRecord(line);
                        if(item==null)continue;
                        if(startupOnly && ("BSEHOWJ".IndexOf(item.Code[0])<0 ||
                            item.At>DateTimeOffset.Now || DateTimeOffset.Now-item.At>TimeSpan.FromMinutes(4))) continue;
                        record=item;
                    }
                }
                if(record!=null)return record;
            } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(System.Security.SecurityException) {}
        }
        return null;
    }
    readonly System.Collections.Generic.List<string> problemOrder=new System.Collections.Generic.List<string>();
    readonly System.Collections.Generic.Dictionary<string,Problem> problems=new System.Collections.Generic.Dictionary<string,Problem>();
    readonly System.Windows.Threading.DispatcherTimer copyReset=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};
    Problem previous, rollbackCause;
    void InitReports() {
        copyReset.Tick+=delegate { copyReset.Stop(); RenderReports(); };
        Button("CopyReport").Click+=CopyReport;
        Button("ExportReport").Click+=ExportReport;
        RenderReports();
        if(previous!=null)return;
        var dispatcher=View.Dispatcher;
        System.Threading.Tasks.Task.Run(delegate {
            var saved=LastReport(Program.Output,Program.RolledBack);
            if(saved!=null && !dispatcher.HasShutdownStarted)
                dispatcher.BeginInvoke(new Action(delegate { RestoreReport(saved); }));
        });
    }
    void RestoreReport(Problem saved) {
        if(Program.RolledBack && saved!=null) {
            rollbackCause=saved;
            if(previous!=null)return;
        }
        if(previous!=null || saved==null)return;
        previous=saved;
        RenderReports();
    }
    internal void Report(string area,string code=null,string reason=null) {
        Problem entry;
        bool found=problems.TryGetValue(area,out entry);
        if(String.IsNullOrEmpty(code)) {
            if(!found)return;
            problems.Remove(area);
            problemOrder.Remove(area);
        } else {
            string name=IssueName(code);
            if(name==null){code="E00";name=IssueName(code);}
            string status=StatusNumber(code,reason),summary=SummaryText(name,status);
            if(found && entry.Code==code && entry.Reason==summary)return;
            if(found)problemOrder.Remove(area);
            problems[area]=new Problem {At=DateTimeOffset.Now, Code=code, Reason=summary};
            previous=problems[area];
            problemOrder.Add(area);
            Remember(previous,status);
        }
        copyReset.Stop();
        RenderReports();
    }
    internal string ReportSummary() {
        string state=Title.Text;
        switch(state) {
            case "待机中": case "等待对局": case "未启用": case "识别中": case "生效中": case "部分可用":
            case "等待确认": case "匹配中": case "推荐重试中": case "已暂停": case "启动中": case "恢复中":
            case "检测中": case "安装中": case "停止中": case "服务异常": case "待处理": break;
            default:state="状态待确认";break;
        }
        var lines=new System.Collections.Generic.List<string>();
        string current=Context(VersionLabel,Environment.OSVersion.Version.ToString(),
            Environment.Is64BitProcess?"x64":"x86",DesktopAccess.Elevated()?"A":"N");
        lines.Add(current);
        lines.Add(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz",System.Globalization.CultureInfo.InvariantCulture)+"  当前状态  "+state);
        if(problems.Count==0) {
            lines.Add("当前没有收到异常报告，尚不能确认推荐是否送达。");
            if(previous!=null) {
                if(previous.Header!=current)lines.Add("异常发生时  "+previous.Header);
                lines.Add("上次异常（当前未报告） "+previous.Line);
            }
        }
        else foreach(var key in problemOrder)lines.Add(problems[key].Line);
        if(rollbackCause!=null && rollbackCause!=previous) {
            lines.Add("回退前近期记录  "+rollbackCause.Header);
            lines.Add(rollbackCause.Line);
        }
        return String.Join(Environment.NewLine,lines.ToArray());
    }
    void RenderReports() {
        var copy=Button("CopyReport");
        var export=Button("ExportReport");
        bool active=problems.Count>0;
        Problem p=active?problems[problemOrder[problemOrder.Count-1]]:previous;
        bool historical=!active && p!=null;
        copy.Content=historical?"复制上次异常":"复制诊断信息";
        export.Content="导出报告";
        var label=Text("ReportLabel");
        label.Text=active?p.Code+(problems.Count>1?" · 共 "+problems.Count+" 项":""):"";
        label.View.Foreground=Brush("#E2BF78");
        string when=historical?previous.At.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture)+"  ":"";
        string heading=p==null?"":when+p.Reason+"\n";
        copy.ToolTip=heading+"复制当前状态、版本、系统、权限和异常摘要。不会自动发送。";
        export.ToolTip=heading+"仅保存脱敏摘要至本机，不含账号、路径或原始日志。";
        System.Windows.Automation.AutomationProperties.SetName(copy,(p==null?"":p.Code+" ")+copy.Content);
        System.Windows.Automation.AutomationProperties.SetName(export,historical?"导出含上次异常的诊断报告":"导出诊断报告");
    }
    static void SaveReport(string path,string text) {
        if(!String.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase))
            throw new IOException("需要文本文件");
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(true)))
            writer.WriteLine(text);
    }
    void ExportReport(object sender,RoutedEventArgs e) {
        var export=Button("ExportReport");
        if(!export.IsEnabled)return;
        string text=ReportSummary();
        if(text.Length==0)return;
        export.IsEnabled=false;
        string message=null;
        try {
            var dialog=new Microsoft.Win32.SaveFileDialog {
                Title="保存脱敏诊断报告", Filter="文本文件 (*.txt)|*.txt", DefaultExt=".txt",
                FileName="海斗小抄-诊断-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+".txt",
                AddExtension=true,OverwritePrompt=false
            };
            if(dialog.ShowDialog()!=true)return;
            SaveReport(dialog.FileName,text);
            message="已导出";
        } catch(UnauthorizedAccessException) { message="请换保存位置"; }
          catch(IOException) { message="请换文件名或位置"; }
          catch(Exception ex) { Program.Log("diagnostic export: "+ex.GetType().Name);message="导出失败，请重试"; }
        finally {
            export.IsEnabled=true;
            if(message!=null) {
                export.Content=message;
                copyReset.Stop();
                copyReset.Start();
            }
        }
    }
    async void CopyReport(object sender,RoutedEventArgs e) {
        var copy=Button("CopyReport");
        if(!copy.IsEnabled)return;
        copy.IsEnabled=false;
        bool ok=false;
        try {
            string note=ReportSummary();
            if(note.Length==0)return;
            for(int attempt=0;attempt<3;attempt++) {
                try { Clipboard.SetText(note); ok=true; break; }
                catch(COMException ex) {
                    if(ex.ErrorCode!=unchecked((int)0x800401D0) || attempt==2)break;
                }
                await System.Threading.Tasks.Task.Delay(60*(attempt+1));
            }
        } catch(Exception ex) { Program.Log("diagnostic copy: "+ex.GetType().Name); }
        finally {
            copy.IsEnabled=true;
            copy.Content=ok?"已复制，可发给作者":"复制失败，请重试";
            copyReset.Stop();
            copyReset.Start();
        }
    }
    internal void UpdateIssue(string text,bool checking) {
        string message=text??"";
        if(message.Contains("拦截")) Report("update","U05","安全软件拦截了更新。请查看保护历史，保持防护开启。");
        else if(message.Contains("代理要求身份验证") || System.Text.RegularExpressions.Regex.IsMatch(message,@"\bHTTP\s+407\b"))
            Report("update","U13","代理要求身份验证，请检查系统代理的登录状态后重试。");
        else if(message.Contains("限流") || message.Contains("请求次数已达上限") || System.Text.RegularExpressions.Regex.IsMatch(message,@"\bHTTP\s+429\b"))
            Report("update","U14","GitHub 暂时限制请求次数，请稍后重新检查，避免反复点击。");
        else if(message.Contains("无法解析 GitHub 地址"))Report("update","U15","无法解析 GitHub 地址，请检查网络后重试。");
        else if(message.Contains("版本清单格式错误"))Report("update","U16","版本清单格式错误，已停止更新。请稍后重新检查。");
        else if(message.Contains("无法解析代理地址"))Report("update","U17","无法解析代理地址，请检查系统代理。");
        else if(message.Contains("连接中断"))Report("update","U18","连接中断，已保留当前版本。请检查网络后重试。");
        else if(message.Contains("权限"))Report("update","U09","无法写入更新目录，请检查文件权限。");
        else if(message.Contains("磁盘空间"))Report("update","U10","磁盘空间不足，请清理后重试。");
        else if(message.Contains("被占用"))Report("update","U11","更新文件被占用，请稍后重试。");
        else if(message.Contains("超时"))Report("update",checking?"U01":"U02",checking?"版本检查超时，请稍后重新检查。":"下载超时，已保留当前版本。请稍后重试。");
        else if(message.Contains("安全连接"))Report("update","U03","无法建立安全连接，请检查系统时间和网络。");
        else if(message.Contains("校验") || message.Contains("冲突"))Report("update","U04","版本文件校验失败，已停止更新。请重新检查版本。");
        else if(message.Contains("取消更新授权"))Report("update","U20",message);
        else if(message.Contains("新版预检失败"))Report("update","U19",message);
        else if(message.Contains("已恢复"))Report("update","U06","新版启动失败，已回到原版本。");
        else {
            var match=System.Text.RegularExpressions.Regex.Match(message,@"\bHTTP\s+([1-5]\d\d)\b");
            string http=match.Success?"（HTTP "+match.Groups[1].Value+"）":"";
            Report("update",checking?"U07":"U08",(checking?"版本检查失败":"更新未完成")+http+"，请稍后重试。");
        }
        dismissResult.Stop();
    }
    void UpdateMessage(string text) {
        dismissResult.Stop();
        Text("AppUpdateResult").Text = text;
        if (text.Length != 0 && CheckAppUpdate.IsEnabled) dismissResult.Start();
    }
    internal void VisitRelease() {
        if (!OpenRelease()) UpdateMessage("无法打开浏览器，请检查默认浏览器设置。");
    }
    internal void BeginVersionCheck() {
        if (upgrading) return;
        CheckAppUpdate.IsEnabled = false;
        Button("OpenRelease").IsEnabled = false;
        UpdateMessage("正在检查版本…");
    }
    internal void ShowVersionResult(AssistantUpdate.Result result, bool manual) {
        if (upgrading) return;
        CheckAppUpdate.IsEnabled = true;
        CheckAppUpdate.ToolTip="上次检查 "+DateTime.Now.ToString("HH:mm")+"  "+result.Message+"\n独立启动时自动检查，托盘唤回不重复检查。";
        var link = Button("OpenRelease");
        link.IsEnabled = true;
        if (result.Failed) {
            // A failed retry does not revoke a release already seen in this
            // session. Offer the fixed GitHub page even on a first manual failure.
            if (manual) {
                if (link.Visibility != Visibility.Visible) {
                    link.Content = "查看发布页";
                    link.ToolTip = "前往 GitHub 官方发布页";
                    link.Visibility = Visibility.Visible;
                }
            }
            UpdateMessage(result.Message);
            UpdateIssue(result.Message,true);
            // Keep the last failure visible until the player checks again.
            dismissResult.Stop();
            return;
        }
        Report("update");
        offeredUpgrade = result.Available;
        DisplayUpgrade();
        UpdateMessage(manual && result.Available == null ? result.Message : "");
    }
    void DisplayUpgrade() {
        var link = Button("OpenRelease");
        link.Visibility = offeredUpgrade == null ? Visibility.Collapsed : Visibility.Visible;
        if (offeredUpgrade == null) return;
        link.Content = (RequestUpgrade == null ? "下载新版 " : "更新到 ") + offeredUpgrade;
        link.ToolTip = RequestUpgrade == null ? "前往 GitHub 官方发布页下载新版" :
            "从 GitHub 下载并校验新版，无需手动删除旧包。";
    }
    internal void BeginUpgrade() {
        upgrading = true;
        AutoLaunchToggle.IsEnabled = AutoExitToggle.IsEnabled = AutoLaunchDetect.IsEnabled = false;
        CheckAppUpdate.IsEnabled = false;
        Button("OpenRelease").IsEnabled = false;
        UpdateMessage("正在核对发布版本…");
    }
    internal void WaitForDataSync() { if (upgrading) UpdateMessage("等待数据同步完成…"); }
    internal void ShowReceived(string text) {
        if (upgrading) UpdateMessage(text);
    }
    internal void ShowUpgradeProgress(int percent) {
        if (!upgrading) return;
        UpdateMessage(percent >= 100 ? "已校验，正在更新…" :
            percent <= 0 ? "正在下载新版…" : "正在下载 " + percent + "%");
    }
    internal void EndUpgrade(string message, bool installed = false, DateTimeOffset? when=null) {
        if (upgrading) AutoLaunchToggle.IsEnabled = AutoExitToggle.IsEnabled = AutoLaunchDetect.IsEnabled = true;
        upgrading = false;
        CheckAppUpdate.IsEnabled = true;
        Button("OpenRelease").IsEnabled = true;
        if (installed) offeredUpgrade = null;
        DisplayUpgrade();
        UpdateMessage(message ?? "");
        if (installed) Report("update");
        else if (!String.IsNullOrEmpty(message) && message!="已校验，正在重启…" && !message.Contains("编辑后") && !message.Contains("正忙"))
        {
            UpdateIssue(message,message.Contains("检查超时"));
            Problem stored;
            if(when.HasValue && problems.TryGetValue("update",out stored))stored.At=when.Value;
        }
    }
    bool showChecks=true;
    readonly bool[] attention=new bool[5];
    void HomeActionInit() {
        Button("MoreChecks").Click+=delegate { showChecks=!showChecks; RefreshChecks(); };
        foreach(Grid item in ((System.Windows.Controls.Primitives.UniformGrid)Element("PhaseBar")).Children) {
            var tip=(ToolTip)item.ToolTip;
            tip.PlacementTarget=item;
            tip.Placement=System.Windows.Controls.Primitives.PlacementMode.Top;
            item.GotKeyboardFocus+=delegate { tip.IsOpen=true; };
            item.LostKeyboardFocus+=delegate { tip.IsOpen=false; };
            item.IsVisibleChanged+=delegate { if(!item.IsVisible)tip.IsOpen=false; };
            item.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Key==Key.Escape && tip.IsOpen) { tip.IsOpen=false; e.Handled=true; }
            };
        }
        Element("StatusView").IsVisibleChanged+=delegate { RefreshArtwork(); };
        Element("StatusView").Unloaded+=delegate { showingArt=0; artGeneration++; ((Image)Element("HeroArt")).Source=null; };
        Element("StatusView").Loaded+=delegate { RefreshArtwork(); };
    }
    string adviceNote;
    internal void AdviceNote(string message) {
        if (adviceNote==message) return;
        adviceNote=message;
        if (String.IsNullOrEmpty(message)) Report("advice");
        else if(message.Contains("英雄")) Report("advice","R01","暂未识别英雄，正在重试。");
        else if(message.Contains("写入")) Report("advice","R02","推荐写入失败，正在重试。");
        else if(message.Contains("超时")) Report("advice","R03","推荐计算超时，正在重试。");
        else if(message.Contains("结果异常")) Report("advice","R04","推荐结果格式异常，正在重试。");
        else Report("advice","R05","推荐计算失败，正在重试。");
        if(lastPhase>=3 && lastMode=="KIWI" && !lastAwaiting)
            ApplyGameSignal(lastOCR);
        RefreshChecks();
    }
    void RefreshChecks() {
        int ready=checks.Count(x=>x);
        Text("ReadyCount").Text=adviceNote ?? (ready==checks.Length?"5 项环境检查通过":ready+" / "+checks.Length+" 已就绪");
        Text("ReadyCount").View.Foreground=Brush(adviceNote==null?"#A09B8C":"#E2BF78");
        Button("MoreChecks").Content=showChecks?"收起详情":"查看详情";
        Button("MoreChecks").Visibility=attention.All(x=>x)?Visibility.Hidden:Visibility.Visible;
        for(int i=0;i<checkNames.Length;i++) {
            string key=checkNames[i];
            bool detail=showChecks || attention[i];
            VisibleIf(key+"OK",checks[i]);
            VisibleIf(key+"Dot",!checks[i]);
            VisibleIf(key+"Note",detail);
            VisibleIf(key+"Value",!detail);
            Text(key+"Note").View.Foreground=Brush(attention[i]?"#E2BF78":"#B9B5A9");
        }
    }
    int artId,showingArt;
    // Only the UI thread advances this value. Workers check it without touching WPF.
    volatile int artGeneration;
    string heroName;
    internal void HeroSummary(string hero,int id) {
        if(lastPhase<2 || lastMode!="KIWI" || lastAwaiting || String.IsNullOrWhiteSpace(hero)) { hero=null; id=0; }
        if(heroName==hero && artId==id)return;
        heroName=hero;
        SetHero(hero);
        if(!String.IsNullOrWhiteSpace(hero))Text("ConfirmedHero").Text="当前英雄　"+hero;
        artId=String.IsNullOrWhiteSpace(hero)?0:id;
        RefreshArtwork();
    }
    // 0 = hidden, -1 = idle bridge, positive = confirmed hero.
    static ImageSource BridgeArtwork() {
        try {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Rune.home.abyss.png")) {
                if(stream==null)return null;
                var image=new BitmapImage();
                image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.DecodePixelWidth=960;
                image.StreamSource=stream; image.EndInit(); image.Freeze();
                return image;
            }
        } catch(Exception) { return null; }
    }
    ImageSource LoadArtwork(int id,int generation,out bool portrait) {
        portrait=false;
        if(generation!=artGeneration)return null;
        ImageSource source=null;
        if(id>0) {
            string path=Path.Combine(Program.Bundle,"dist","assets","splash",id.ToString(System.Globalization.CultureInfo.InvariantCulture)+".jpg");
            source=RuneUI.Picture(path,768);
        }
        portrait=source!=null;
        if(source==null && generation==artGeneration)source=BridgeArtwork();
        return generation==artGeneration?FrameArtwork(source,portrait):null;
    }
    // Reuse the decoded frame. A small, smoothly enlarged copy supplies the soft
    // edges; the original stays sharp at the subject. No live full-pane blur.
    static ImageSource FrameArtwork(ImageSource source,bool portrait) {
        var bitmap=source as BitmapSource;
        if(bitmap==null || bitmap.PixelWidth<64 || bitmap.PixelHeight<32)return source;
        var frame=new Rect(0,0,bitmap.Width,bitmap.Height);
        var center=portrait ? new Point(.50,.32) : new Point(.73,.30);
        var focus=new RadialGradientBrush {
            Center=center,GradientOrigin=center,RadiusX=portrait ? .39 : .255,RadiusY=.255
        };
        focus.GradientStops.Add(new GradientStop(Colors.White,.34));
        focus.GradientStops.Add(new GradientStop(Color.FromArgb(210,255,255,255),.54));
        focus.GradientStops.Add(new GradientStop(Color.FromArgb(35,255,255,255),.81));
        focus.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        double scale=Math.Min(1,44.0/bitmap.PixelWidth);
        var soft=new TransformedBitmap(bitmap,new ScaleTransform(scale,scale));
        var layers=new DrawingGroup();
        using(var dc=layers.Open()) {
            dc.DrawImage(soft,frame);
            dc.PushOpacityMask(focus);
            dc.DrawImage(bitmap,frame);
            dc.Pop();
        }
        var result=new DrawingImage(layers);
        result.Freeze();
        return result;
    }
    void DisplayArtwork(ImageSource source,bool portrait) {
        var target=(Image)Element("HeroArt");
        Grid.SetColumn(target,portrait?1:0);
        Grid.SetColumnSpan(target,portrait?1:2);
        target.Margin=portrait?new Thickness(0,0,-56,-108):new Thickness(0,0,0,-122);
        // Fade only the portrait's exposed left edge. The landscape uses the full pane.
        target.OpacityMask=portrait?new LinearGradientBrush(Colors.Transparent,Colors.White,
            new Point(0,0),new Point(.34,0)):null;
        target.Source=source;
    }
    bool inTray, collectionQueued, retiredArtwork;
    long nextDesktopCollection, nextHideCollection;
    internal void HostVisible(bool visible) {
        if (inTray == !visible) return;
        inTray=!visible;
        retiredArtwork=inTray && ((Image)Element("HeroArt")).Source!=null;
        RefreshArtwork();
        if (!visible) ReleaseIdleViews();
    }
    void ReleaseIdleViews() {
        // Keep the active page, draft choices and all in-progress edits intact.
        if (CurrentPage!="library") ReleaseLibrary();
        if (CurrentPage!="card-layouts") CardLayouts.ReleaseTiles();
        if (collectionQueued || View.Dispatcher.HasShutdownStarted) return;
        collectionQueued=true;
        View.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            new Action(delegate {
                collectionQueued=false;
                if (View.Dispatcher.HasShutdownStarted || (!inTray && lastPhase<3)) return;
                // The loading transition usually runs while the portrait is still
                // visible. Let the first real image release through that cooldown,
                // but coalesce rapid hide/restore cycles and hidden phase changes.
                var stamp=System.Diagnostics.Stopwatch.GetTimestamp();
                bool released=inTray && retiredArtwork;
                retiredArtwork=false;
                if (stamp<nextDesktopCollection && (!released || stamp<nextHideCollection)) return;
                nextDesktopCollection=stamp+5L*System.Diagnostics.Stopwatch.Frequency;
                if (released) nextHideCollection=nextDesktopCollection;
                // Reclaim retired images/controls on this desktop process only.
                // Never trim working sets, wait for finalizers or run from a polling timer.
                GC.Collect(2,GCCollectionMode.Forced,false);
            }));
    }
    void RefreshArtwork() {
        int id=!inTray && statusView.IsLoaded && statusView.IsVisible?(artId>0?artId:-1):0;
        if(showingArt==id)return;
        showingArt=id;
        int generation=++artGeneration;
        var target=(Image)Element("HeroArt");
        target.Source=null;
        if(id==0)return;
        var dispatcher=target.Dispatcher;
        bool portrait=false;
        System.Threading.Tasks.Task.Run(()=>LoadArtwork(id,generation,out portrait)).ContinueWith(task=>{
            if(artGeneration!=generation)return;
            if(task.Status!=System.Threading.Tasks.TaskStatus.RanToCompletion || task.Result==null || dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(new Action(delegate {
                if(artGeneration==generation && statusView.IsLoaded && statusView.IsVisible)DisplayArtwork(task.Result,portrait);
            }));
        });
    }
    internal Button HomeAction(string key) { return Button(key+"Fix"); }
    readonly bool[] checks=new bool[5];
    static readonly string[] checkNames={"WindowMode","Launch","Ocr","Data","Admin"};
    void CheckRow(int index,bool ok,string value,string note,string action=null,bool neutral=false) {
        string key=checkNames[index];
        checks[index]=ok;
        neutral=neutral || value=="检测中";
        var tone=Brush(ok?"#0AC8B9":neutral?"#A09B8C":"#C89B3C");
        ((Ellipse)View.FindName(key+"Dot")).Fill=tone;
        var label=Text(key+"Value").View;
        label.Text=ok && index!=4?new[]{"已开启","已联动","已就绪","已载入"}[index]:value;
        label.Foreground=Brush(ok || neutral?"#A09B8C":"#C8AA6E");
        Element(key+"Indicator").ToolTip=note;
        attention[index]=!ok && (!String.IsNullOrEmpty(action) || value!="检测中" && !neutral || index==4 && value=="普通权限");
        Text(key+"Note").Text=note;
        var button=HomeAction(key);
        button.Content=action;
        button.Visibility=String.IsNullOrEmpty(action)?Visibility.Collapsed:Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(button,
            new[]{"无边框模式","启动联动","中文识别","胜率数据","管理员权限"}[index]+" "+action);
        RefreshChecks();
    }
    int lastPhase=-2;
    string lastMode, lastLobbyPhase, lastLobbyMode;
    int? lastPartySize;
    bool lastOCR,lastAwaiting;
    void ApplyGameSignal(bool ocrReady) {
        Title.Text=adviceNote!=null?"推荐重试中":ocrReady?"生效中":"部分可用";
        signal1.Fill=Brush(adviceNote!=null?"#F0BE52":ocrReady?"#0AC8B9":"#C89B3C");
    }
    internal void Phase(int index,string mode=null,bool ocrReady=true,bool awaiting=false,
            string lobbyPhase=null,int? partySize=null,string lobbyMode=null) {
        if(index!=1) { lobbyPhase=null; partySize=null; lobbyMode=null; }
        if(lastPhase==index && lastMode==mode && lastOCR==ocrReady && lastAwaiting==awaiting
            && lastLobbyPhase==lobbyPhase && lastPartySize==partySize && lastLobbyMode==lobbyMode)return;
        lastLobbyPhase=lobbyPhase; lastPartySize=partySize; lastLobbyMode=lobbyMode;
        bool enteringGame=index>=3 && lastPhase<3;
        lastPhase=index; lastMode=mode; lastOCR=ocrReady; lastAwaiting=awaiting;
        if (enteringGame) ReleaseIdleViews();
        bool queue=lobbyPhase=="Matchmaking" || lobbyPhase=="ReadyCheck";
        // Matchmaking only changes the desktop timeline. In-game detection keeps its own phase IDs.
        int selected=index>=2?index+1:queue?2:index;
        for(int i=0;i<6;i++) {
            bool current=i==selected;
            var box=(Border)View.FindName("Phase"+i);
            box.Height=current?2:1;
            box.Background=Brush(current?"#C8AA6E":"#1AA09B8C");
            var name=Text("PhaseLabel"+i).View;
            name.Foreground=Brush(current?"#F0E6D2":"#A09B8C");
            name.FontWeight=current?FontWeights.SemiBold:FontWeights.Normal;
            System.Windows.Automation.AutomationProperties.SetName((Grid)box.Parent,
                (current?"当前阶段，":"")+name.Text);
        }
        bool known=index>=2 && !awaiting && !String.IsNullOrWhiteSpace(mode);
        bool supported=known && mode=="KIWI";
        bool other=known && !supported;
        if(!supported)HeroSummary(null,0);
        if(index<0)return;
        Text("Headline").Text=index==0?"等待联盟启动":index==1?"联盟客户端已启动":supported?"海克斯大乱斗":
            other?"当前模式不支持":index==2?"正在读取选人信息":"正在读取对局信息";
        Title.Text=index==0?"待机中":index==1?"等待对局":other?"未启用":!supported?"识别中":ocrReady?"生效中":"部分可用";
        signal1.Fill=Brush(supported && ocrReady?"#0AC8B9":other || index==0?"#A09B8C":index==1?"#F0BE52":"#C89B3C");
        if (index>=3 && supported && adviceNote!=null) ApplyGameSignal(ocrReady);
        Description.Text=index==0?"打开客户端后，助手会自动识别游戏阶段。":index==1?"进入海克斯大乱斗后自动显示推荐。":
            other?"只在海克斯大乱斗中显示推荐。":!supported?"识别为海克斯大乱斗后，助手会自动显示推荐。":
            !ocrReady?"中文识别未就绪，选卡识别受限。":"";
        if(index==1 && (queue || lobbyPhase=="Lobby")) {
            bool confirm=lobbyPhase=="ReadyCheck";
            string party=partySize>1 && partySize<=5 ? partySize+" 人组队" : partySize==1?"单人":partySize>5 && partySize<=10?partySize+" 人房间":"";
            string info=String.IsNullOrWhiteSpace(lobbyMode)?party:lobbyMode+(party.Length==0?"":"  ·  "+party);
            if(queue) {
                Title.Text=confirm?"等待确认":"匹配中";
                Text("Headline").Text=confirm?"已找到对局":"正在寻找对局";
                Description.Text=info.Length>0?info:confirm?"请在联盟客户端确认对局。":"进入选人后，助手会自动识别模式。";
            } else {
                // The phase itself confirms the room. Metadata may arrive on a later tick.
                Text("Headline").Text=partySize>1 && partySize<=5?"正在组队":"已进入房间";
                Description.Text=info.Length>0?info:"等待开始匹配。";
            }
        }
        Description.View.Visibility=String.IsNullOrEmpty(Description.Text)?Visibility.Collapsed:Visibility.Visible;
    }
    internal void Status(string state, bool ocrReady=false) {
        if(state!="ready") AdviceNote(null);
        if(state!="ready") {
            Phase(-1);
            HeroSummary(null,0);
            Description.View.Visibility=Visibility.Visible;
            Text("Headline").Text=state=="paused"?"推荐已暂停":state=="runtime-error"?"助手后台未就绪":
                state=="installing"?"正在安装中文识别":state=="stopping"?"正在停止识别":state=="starting"?"正在启动助手":
                state=="checking"?"正在检测环境":state=="recovering"?"正在恢复助手后台":state=="error"?"启动检查未完成":"中文识别未就绪";
        }
        Title.Text=state=="paused"?"已暂停":state=="starting"?"启动中":state=="recovering"?"恢复中":
            state=="checking"?"检测中":state=="installing"?"安装中":state=="stopping"?"停止中":
            state=="ready"?"待机中":state=="runtime-error"?"服务异常":"待处理";
        Primary.Visible=state=="runtime-error" || state=="error";
        Primary.View.IsDefault=CurrentPage=="status" && Primary.Visible;
        signal1.Fill=Brush(state=="ready" || state=="paused"?"#A09B8C":"#C8AA6E");
        Pause.IsChecked=state=="paused";

        // A supervisor failure does not invalidate a successful Windows OCR probe.
        signal2.Fill=Brush(ocrReady?"#0AC8B9":"#C8AA6E");
        OcrAction.Visibility=ocrReady?Visibility.Collapsed:Visibility.Visible;
        OcrAction.IsEnabled=!ocrReady&&state!="installing"&&state!="checking"&&state!="starting"&&state!="stopping"&&state!="recovering";
        OcrAction.IsDefault=CurrentPage=="ocr"&&OcrAction.IsEnabled;
        string status;
        if(ocrReady) status="已就绪";
        else switch(state) {
            case "checking": status="检测中"; break;
            case "installing": status="正在安装"; break;
            case "missing": status="未安装"; break;
            case "cancelled": status="安装已取消"; break;
            case "denied": status="安装权限不足"; break;
            case "download": status="下载未完成"; break;
            case "failed": status="安装未完成"; break;
            case "policy": status="安装受系统限制"; break;
            case "restart": status="需要重启系统"; break;
            case "error": case "probe-error": case "ocr-error": status="检测失败"; break;
            default: status="尚未确认"; break;
        }
        if(state=="ready")lastPhase=-2;
        ocrState.Text="中文识别"+status;
        bool needsInstall=state=="missing"||state=="cancelled"||state=="denied"||state=="download"||state=="failed";
        bool installBusy=state=="installing" || state=="checking";
        CheckRow(2,ocrReady,installBusy?(state=="installing"?"安装中":"检测中"):status,
            ocrReady?"使用本机 Windows 简体中文组件":state=="policy"?"请在 Windows 语言设置中检查安装限制。":
            state=="restart"?"请先重启 Windows，再重新检测。":needsInstall?"安装 Windows 简体中文识别组件后即可识别选卡。":
            installBusy?"正在检查 Windows 中文识别组件。":"暂时无法确认中文识别组件。",
            ocrReady || !OcrAction.IsEnabled || state=="error"?null:state=="policy"?"语言设置":needsInstall?"安装组件":"重新检测");
        OcrAction.Content=ocrReady?"":state=="installing"?"正在安装…":state=="checking"?"正在检测…":needsInstall?"安装 Windows 中文识别":"重新检测";
        OcrAction.BorderBrush=Brush(needsInstall?"#0AC8B9":"#C8AA6E");
        OcrAction.Background=Brush(needsInstall?"#0A1E29":"#1E2328");
    }
    int displayedAdmin = -1;
    bool lastRetry;
    internal void AdminStatus(PlaybookReader.Access access,bool retry=false) {
        if (displayedAdmin==(int)access && retry==lastRetry) return;
        lastRetry=retry;
        displayedAdmin=(int)access;
        string title, detail;
        bool ok=access==PlaybookReader.Access.Desktop;
        switch (access) {
            case PlaybookReader.Access.Desktop:
                title="已开启"; detail="海斗小抄正在以管理员身份运行。"; break;
            case PlaybookReader.Access.Reader:
                title="仅按键检测"; detail="仅按键检测已授权。主程序仍可能读不到客户端信息。"; break;
            case PlaybookReader.Access.Pending:
                title="等待授权"; detail="正在申请管理员权限，用于检测游戏中的手册按键。"; break;
            case PlaybookReader.Access.Cancelled:
                title="普通权限"; detail="已取消授权。选人信息可能受限，可点圆标打开玩法盘。"; break;
            case PlaybookReader.Access.ConsentFailed:
                title="普通权限"; detail="助手未获得管理员权限。可单独授权按键检测。"; break;
            case PlaybookReader.Access.Failed:
                title="普通权限"; detail="按键检测程序未能启动或已退出。可点右侧圆标打开玩法盘。"; break;
            case PlaybookReader.Access.Standard:
                title="普通权限"; detail="助手以普通权限运行。选人信息和手册按键可能受限。"; break;
            default:
                title="检测中"; detail="正在检查助手的运行权限。"; break;
        }
        CheckRow(4,ok,title,detail,retry?"授权按键检测":null,access==PlaybookReader.Access.Standard);
        var panel=Element("AdminIndicator");
        System.Windows.Automation.AutomationProperties.SetName(panel,"管理员权限"+title+"。"+detail);
    }
    internal void CanPause(bool enabled) { Pause.IsEnabled=enabled; }
    internal void WindowRechecked() {
        if(displayedMode!=2)Text("WindowModeNote").Text="刚刚已复查 · "+(displayedMode==null?
            "尚未读到游戏设置，进入对局后会自动复查。":"按 Esc → 视频 → 窗口模式 → 无边框 → 确认");
    }
    internal void WindowModeStatus(int? mode) {
        if(modeChecked && displayedMode==mode)return;
        displayedMode=mode; modeChecked=true;
        CheckRow(0,mode==2,mode==0?"全屏模式":mode==1?"窗口模式":"未读到设置",
            mode==2?"局内面板可叠加显示":mode==null?"暂未读到游戏设置，进入对局后会自动复查。":
            "对局内按 Esc → 视频 → 窗口模式 → 无边框 → 确认",
            mode==2?null:"重新检测",mode==null);
    }
    int? displayedMode;
    bool modeChecked;
    internal bool RequestLinkEnable {get; private set;}
    internal void AutoLaunchStatus(bool enabled, string detail, bool error=false, string binding=null) {
        AutoLaunchToggle.IsChecked=enabled;
        autoLaunchDetail.Text=String.IsNullOrWhiteSpace(detail)
            ? "未找到 LeagueClient.exe。打开联盟后点「重新检测」。"
            : detail;
        autoLaunchDetail.ToolTip=autoLaunchDetail.Text;
        autoLaunchDetail.Foreground=Brush(String.IsNullOrWhiteSpace(detail)?"#E4AE9B":"#B8B0A0");
        autoLaunchBinding.Text=binding ?? (enabled?"已登记":"已关闭");
        bool checking=binding=="正在核验";
        bool confirmed=enabled && !error && !checking && !String.IsNullOrWhiteSpace(binding) && !String.IsNullOrWhiteSpace(detail);
        bool missing=String.IsNullOrWhiteSpace(detail);
        if (!checking) {
            if(error)Report("link","L01",missing?"未找到联盟客户端，请打开联盟后重新检测。":"联动核验失败，请在游戏联动页重新检测。");
            else Report("link");
        }
        RequestLinkEnable=!checking && ((!enabled && !error) || (error && enabled && !missing));
        CheckRow(1,confirmed,checking?"检测中":error?"待修复":!enabled?"已关闭":missing?"未找到客户端":"需重新检测",
            checking?"正在核对客户端和启动项。":confirmed?"随联盟客户端启动":
            !enabled && !error?"已关闭随联盟启动，仍可手动打开助手。":missing?"请打开联盟客户端，再重新检测。":
            "联动尚未核实，请重新检测启动项。",
            checking || confirmed?null:!enabled && !error?"开启联动":error && enabled && !missing?"恢复联动":"重新检测",!enabled && !error);
        Text("LaunchValue").View.ToolTip=autoLaunchBinding.Text;
        autoLaunchBinding.Foreground=Brush(error?"#E4AE9B":enabled?"#77D3C6":"#B8B0A0");
    }
    internal void AutoExitStatus(bool enabled) {
        AutoExitToggle.IsChecked=enabled;
    }
    internal void ChoiceLightStatus(ShortcutSettings settings, bool error=false) {
        PortraitOnCards.IsChecked=settings.portraitOnCards;
        HoverBlueEdge.IsChecked=settings.hoverBlueEdge;
        DraftRankFrame.IsChecked=settings.draftRankFrame;
        DraftRankFrameWidth.Value=settings.draftRankFrameWidth;
        DraftRankFrameWidth.IsEnabled=settings.draftRankFrame;
        RecommendationSound.IsChecked=settings.recommendationSound;
        if(settings.conflict) Report("settings","P07","设置已被其他窗口修改，已重新读取，请再改一次。");
        else if(error && !settings.unreadable) Report("settings","P01","助手设置未保存，原文件保留，请稍后重试。");
        PopulatePreferences(settings,error);
    }
    internal void DataStatus(string version,string value,string detail,string cutoff=null,string batch=null) {
        var label=(TextBlock)View.FindName("DataVersion");
        label.Text=String.IsNullOrWhiteSpace(version) ? "未读到数据版本"
            : version + (String.IsNullOrEmpty(batch)?"":"  ·  "+batch) + "\n"
                + (String.IsNullOrEmpty(cutoff) || cutoff=="待确认"
                   ? "统计截止时间未知" : "统计截至 "+cutoff);
        label.ToolTip=String.IsNullOrEmpty(detail)?"在「启动与诊断」中查看数据更新":detail;
        Text("DataPatch").Text=String.IsNullOrWhiteSpace(version)?"未读到数据版本":version;
        bool loaded=value=="已载入";
        dataAvailable=loaded;
        if(!loaded && value=="读取失败") Report("data","D01","未读到本地胜率数据，请重新检查。");
        Text("ActiveDataState").Text=loaded?"本地数据可用":"数据不可用";
        CanRetryData=!loaded;
        dataHint=loaded?version+" · "+detail:!String.IsNullOrWhiteSpace(detail)?detail:"尚未确认胜率数据。";
        CheckRow(3,loaded,String.IsNullOrWhiteSpace(value)||value=="待确认"?"未读到版本":value,dataHint,loaded?"更新记录":"重新检查");
        if(loaded)Text("DataValue").Text=version;
    }
    internal bool CanRetryData {get; private set;}
    bool dataAvailable;
    string dataHint;
    internal void DataNotice(string message,bool waiting=false) {
        checks[3]=false;
        ((Ellipse)View.FindName("DataDot")).Fill=Brush(waiting?"#A09B8C":"#C89B3C");
        Text("DataNote").Text=message??dataHint;
        Element("DataIndicator").ToolTip=message??dataHint;
        attention[3]=true;
        RefreshChecks();
        HomeAction("Data").IsEnabled=!waiting;
    }
    internal void DataResult(bool failed,bool pending,bool deferred) {
        if(!dataAvailable)return;
        if(!failed) Report("data");
        if(failed) {
            Report("data","D02","同步失败，已保留本地胜率数据。请重新检查。");
            DataNotice("上次同步失败，仍可使用本地数据。");
            CanRetryData=true;
            var action=HomeAction("Data");
            action.Content="重新检查";
            System.Windows.Automation.AutomationProperties.SetName(action,"胜率数据 重新检查");
        } else if(pending || deferred) DataNotice(pending?"已下载新数据，空闲后自动启用。":"对局结束后自动检查，本地数据可用。");
    }
    internal void DataOverview(string batch,string snapshot,string lastCheck,string result,string schedule,string warning) {
        Text("DataBatch").Text=batch;
        Text("DataSnapshot").Text=snapshot;
        Text("DataChecked").Text=lastCheck;
        Text("DataCheckResult").Text=result;
        Text("DataSchedule").Text=schedule=="每小时"?"每小时检查":schedule=="每 15 分钟"?"每 15 分钟检查":schedule;
        Text("DataWarning").Text=warning;
        VisibleIf("DataWarning",!String.IsNullOrWhiteSpace(warning));
        ((StackPanel)View.FindName("DataDetails")).Children.Clear();
        VisibleIf("DataInspector",false);
        RefreshSyncHistory();
    }
    [DataContract] sealed class SyncRecord {
        [DataMember] public string at, state, patch, reason, change;
        [DataMember] public int? seq;
    }
    [DataContract] sealed class SyncHistory {
        [DataMember] public SyncRecord[] rows;
    }
    internal static string PackageResult(string change) {
        switch (change) {
            case "snapshot": return "已切换统计批次";
            case "revision": return "同批次统计文件有变";
            case "metadata": return "数据包变更，样本未变";
            default: return "已切换数据包";
        }
    }
    static string SyncResult(SyncRecord row) {
        switch (row.state) {
            case "current": return "数据包无变化";
            case "updated": return PackageResult(row.change);
            case "pending-idle": return "已下载，空闲时启用";
            case "deferred-game": return "对局中，延后检查";
            case "error":
            case "kept-previous":
                switch (row.reason) {
                    case "检查超时": return "检查失败 · 连接超时";
                    case "网络连接失败": return "检查失败 · 网络异常";
                    case "安全连接失败": return "检查失败 · 安全连接异常";
                    case "请求受限": return "检查失败 · 请求受限";
                    case "数据校验失败": return "更新失败 · 数据校验异常";
                    case "数据格式不兼容": return "更新失败 · 数据格式不兼容";
                    case "更新源版本较旧": return "更新失败 · 更新源版本较旧";
                    default: return "检查失败";
                }
            default: return "结果待确认";
        }
    }
    void RefreshSyncHistory() {
        string folder=Path.Combine(Program.Profile,"data-updates-v2");
        var rows=(StackPanel)View.FindName("HistoryRows");
        rows.Children.Clear();
        SyncRecord[] records=null;
        try {
            var file=new FileInfo(Path.Combine(folder,"history.json"));
            if(file.Exists && file.Length<=262144) records=Program.ReadJson<SyncHistory>(file.FullName).rows;
        } catch(Exception) { /* Older installations have only the last status. */ }
        if(records==null || records.Length==0) {
            try {
                var last=Program.ReadJson<DataUpdateStatus>(Path.Combine(folder,"status.json"));
                records=new[]{new SyncRecord { at=last.checkedAt,state=last.state,change=last.change,
                    patch=last.installed==null?null:last.installed.patch,
                    seq=last.state=="pending-idle"?last.sourceSeq:(last.installed==null?null:last.installed.sourceSeq) }};
            } catch(Exception) { records=new SyncRecord[0]; }
        }
        var style=(Style)rows.FindResource("SettingsCopy");
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        VisibleIf("LastDataCheck",true);
        foreach(var row in records.Take(100)) {
            DateTimeOffset stamp;
            if(row==null || !DateTimeOffset.TryParse(row.at,culture,System.Globalization.DateTimeStyles.None,out stamp))continue;
            var line=new Grid { MinHeight=29 };
            foreach(int width in new[]{192,210,92})line.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(width) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            string patch=System.Text.RegularExpressions.Regex.IsMatch(row.patch??"",@"^[0-9]{1,4}\.[0-9]{1,4}$")?row.patch:"—";
            string[] values={stamp.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss",culture),
                SyncResult(row),patch,row.seq>0?"第 "+row.seq+" 期":"—"};
            // If the first history row already shows this exact result and time,
            // keep just the row. Missing history and later errors stay visible.
            if(rows.Children.Count==0 && values[0]==Text("DataChecked").Text &&
               values[1]==Text("DataCheckResult").Text)VisibleIf("LastDataCheck",false);
            string color=row.state=="updated"?"#0AC8B9":row.state=="current"?"#F0E6D2":
                row.state=="error"||row.state=="kept-previous"?"#E4AE9B":"#C8AA6E";
            for(int i=0;i<values.Length;i++) {
                var cell=new TextBlock { Style=style,Text=values[i],Foreground=Brush(i==1?color:"#D3C7AD"),
                    VerticalAlignment=VerticalAlignment.Center };
                Grid.SetColumn(cell,i);
                line.Children.Add(cell);
            }
            rows.Children.Add(line);
        }
        if(rows.Children.Count==0)rows.Children.Add(new TextBlock {Style=style,Text="暂无同步记录，空闲时会自动检查。"});
        ((ScrollViewer)View.FindName("HistoryScroll")).ScrollToTop();
    }
    internal void DataDetail(string title,string value) {
        if(String.IsNullOrWhiteSpace(value))return;
        var rows=(StackPanel)View.FindName("DataDetails");
        var line=new Grid { Margin=new Thickness(0,5,0,0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(88) });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var style=(Style)rows.FindResource("SettingsCopy");
        line.Children.Add(new TextBlock { Style=style, Text=title });
        var description=new TextBlock { Style=style, Text=value, Foreground=Brush("#F0E6D2") };
        Grid.SetColumn(description,1);
        line.Children.Add(description);
        rows.Children.Add(line);
        VisibleIf("DataInspector",true);
    }
    static string Metric(double? value, string format, string unit) {
        return value.HasValue ? value.Value.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + unit : "—";
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus {
        public uint length, load;
        public ulong totalPhysical, availablePhysical, totalPageFile, availablePageFile,
            totalVirtual, availableVirtual, availableExtendedVirtual;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    static double TotalPhysicalMiB() {
        var status=new MemoryStatus { length=(uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        return GlobalMemoryStatusEx(ref status) ? status.totalPhysical / (1024.0*1024.0) : 0;
    }
    static string MemoryShare(double? amount, double total) {
        if(!amount.HasValue || total<=0) return "—";
        double percent=amount.Value*100/total;
        return percent>0 && percent<0.01 ? "<0.01%" : Metric(percent,"0.##","%");
    }
    TextBlock PerfText(string text, bool value) {
        // Resolve through the settings pane so type, weight and baselines follow the other pages.
        return new TextBlock {
            Text=text, Style=(Style)perfRows.FindResource(value ? "SettingsValue" : "SettingsCopy"),
            VerticalAlignment=VerticalAlignment.Center
        };
    }
    void PerfTableRow(StackPanel target, string[] cells, bool header, string[] hints=null) {
        var grid=new Grid { Margin=new Thickness(0, header ? 8 : 2, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1.35,GridUnitType.Star) });
        for(int i=1;i<cells.Length;i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for(int i=0;i<cells.Length;i++) {
            var text=PerfText(cells[i],!header && i>0);
            if(hints!=null && hints[i]!=null) text.ToolTip=hints[i];
            if(!header && i==0) text.Foreground=Brush("#F0E6D2");
            if(i>0) text.TextAlignment=TextAlignment.Right;
            text.Margin=new Thickness(i>0 ? 5 : 0,0,0,0);
            Grid.SetColumn(text,i);
            grid.Children.Add(text);
        }
        target.Children.Add(grid);
    }
    static string GamePhase(string raw) {
        return raw=="联盟客户端" ? "客户端开启" : String.IsNullOrWhiteSpace(raw) ? "阶段未知" : raw;
    }
    static readonly string[] perfPhaseOrder={"联盟未运行","客户端开启","选人","加载","对局","选卡","阵亡"};
    static int PhaseOrder(PerfPhase phase) {
        int order=Array.IndexOf(perfPhaseOrder,GamePhase(phase.phase));
        return order<0 ? perfPhaseOrder.Length : order;
    }
    static string SampleClock(string stamp) {
        DateTimeOffset time;
        return DateTimeOffset.TryParse(stamp, out time) ? time.ToLocalTime().ToString("HH:mm:ss") : "—";
    }
    static string WindowCaption(PerformanceReport report) {
        DateTimeOffset end;
        if(!DateTimeOffset.TryParse(report.sampledAt,out end)) return "游戏阶段  " + GamePhase(report.phase);
        end=end.ToLocalTime();
        int window=report.windowSeconds;
        if(window<=0) return "游戏阶段  " + GamePhase(report.phase) + "     采样于  " + end.ToString("HH:mm:ss");
        var start=end.AddSeconds(-window);
        var format=start.Date==end.Date ? "HH:mm:ss" : "MM-dd HH:mm:ss";
        string length=window%60==0 ? (window/60)+" 分钟" : window+" 秒";
        return "游戏阶段  " + GamePhase(report.phase) + "     最近 " + length + "   " + start.ToString(format) + " – " + end.ToString(format);
    }
    static string Duration(double? seconds) {
        return seconds.HasValue ? (seconds.Value<60 ? seconds.Value.ToString("0.#")+" 秒" : (seconds.Value/60).ToString("0.#")+" 分钟") : "—";
    }
    void PerfValuesRow(string name,PerfDistribution stats,string format,string unit) {
        stats=stats ?? new PerfDistribution();
        PerfTableRow(perfDetails,new[]{name, Metric(stats.mean,format,unit),
            Metric(stats.p95,format,unit),Metric(stats.peak,format,unit),
            Duration(stats.coverageSeconds)},false);
    }
    void PerfTotals(TextBlock current, double? reading, PerfDistribution stats, string format, string unit) {
        stats=stats ?? new PerfDistribution();
        current.Text=Metric(reading,format,unit);
        Text(current.Name+"Mean").Text=Metric(stats.mean,format,unit);
        Text(current.Name+"Peak").Text=Metric(stats.peak,format,unit);
        Text(current.Name+"Time").Text=SampleClock(stats.peakAt);
    }
    void PerfPhaseRow(PerfPhase phase, bool shared) {
        var ram=(shared ? phase.stats.workingSetMiB : phase.stats.privateWorkingSetMiB) ?? new PerfDistribution();
        var cpu=phase.stats.cpuPct ?? new PerfDistribution();
        PerfTableRow(perfRows,new[]{GamePhase(phase.phase),
                Metric(ram.mean,"0.#"," MB"), Metric(ram.peak,"0.#"," MB"),
                Metric(cpu.mean,"0.###","%"), Metric(cpu.peak,"0.###","%")},false,
            new[]{null,null,"峰值时间  "+SampleClock(ram.peakAt),null,"峰值时间  "+SampleClock(cpu.peakAt)});
    }
    void PerfNote(string text) {
        var note=PerfText(text,false);
        note.Margin=new Thickness(0,5,0,0);
        perfDetails.Children.Add(note);
    }
    internal void ShowPerformance(PerformanceReport report, string message) {
        perfRows.Children.Clear();
        perfDetails.Children.Clear();
        perfReading.Visibility=report==null ? Visibility.Collapsed : Visibility.Visible;
        if(report==null) { perfSummary.Text=message; return; }
        perfSummary.Text=WindowCaption(report);
        var current=report.current ?? new PerfValues();
        var stats=report.stats ?? new PerfMetrics();
        // Keep the same measure for the whole table, including the historical
        // rows. PrivateUsage (commit) must never stand in for resident memory.
        bool shared=!current.privateWorkingSetMiB.HasValue && current.workingSetMiB.HasValue
            && (stats.privateWorkingSetMiB==null || !stats.privateWorkingSetMiB.peak.HasValue);
        var ram=(shared ? stats.workingSetMiB : stats.privateWorkingSetMiB) ?? new PerfDistribution();
        var currentRam=shared ? current.workingSetMiB : current.privateWorkingSetMiB;
        double total=TotalPhysicalMiB();
        string label=shared?"内存（含共享）":"内存";
        Text("PerfRamLabel").Text=label;
        PerfTotals(perfRam,currentRam,ram,"0.#"," MB");
        Text("PerfRamShare").Text=MemoryShare(currentRam,total);
        Text("PerfRamShareMean").Text=MemoryShare(ram.mean,total);
        Text("PerfRamSharePeak").Text=MemoryShare(ram.peak,total);
        PerfTotals(perfCpu,current.cpuPct,stats.cpuPct,"0.###","%");
        string capacity=total>0 ? "本机总内存 "+Metric(total/1024,"0.#"," GB。") : "未读到总内存，无法计算占比。";
        int processors=report.logicalProcessors>0 ? report.logicalProcessors : Environment.ProcessorCount;
        Text("PerfScope").Text=capacity+(shared
            ? "占用含共享内存，多个组件可能重复计算。"
            : "助手独占的内存可对照任务管理器的「专用工作集」。")
            +"\nCPU 按整机 100% 计算。本机有 "+processors+" 个逻辑处理器，单个满载约占 "+Metric(100.0/processors,"0.##","%。");
        if(ram.peak.HasValue && !ram.mean.HasValue)
            perfSummary.Text+="    等待下一次采样计算平均值";
        PerfNote("不含游戏。CPU 按整机算。进程分组和刷新时间不同，读数可能与任务管理器略有差异。");
        PerfNote("旧版「私有内存」指系统为助手分配的总量（私有提交量），其中部分数据可能已移到磁盘。");
        PerfTableRow(perfDetails,new[]{"助手指标","平均","P95","峰值","有效时长"},true);
        PerfValuesRow(label,ram,"0.#"," MB");
        PerfValuesRow("私有提交量",stats.privateMiB,"0.#"," MB");
        PerfValuesRow("CPU（整机）",stats.cpuPct,"0.###","%");
        PerfNote((report.intervalSeconds>0 ? "每 "+report.intervalSeconds+" 秒采样一次。" : "")+
            "平均按有效时长算，峰值取最高读数。95% 的有效时长内，占用不超过 P95。");
        if(report.phaseStats!=null && report.phaseStats.Length>0) {
            var heading=PerfText("各阶段占用",true);
            heading.Margin=new Thickness(0,10,0,0);
            perfRows.Children.Add(heading);
            PerfTableRow(perfRows,new[]{"游戏阶段","内存平均","内存峰值","CPU 平均","CPU 峰值"},true);
            foreach(var phase in report.phaseStats.Where(p=>p!=null && p.stats!=null).OrderBy(PhaseOrder)) {
                PerfPhaseRow(phase,shared);
            }
        }
        var observer=report.monitor ?? new PerfValues();
        PerfNote("监测工具另计    "+label+"  "+
            Metric(shared?observer.workingSetMiB:observer.privateWorkingSetMiB,"0.#"," MB")
            +"     CPU  "+Metric(observer.cpuPct,"0.###","%"));
    }
    static SolidColorBrush Brush(string color) { return RuneUI.Ink(color); }
}

[DataContract] internal sealed class PerfValues {
    [DataMember] public double? cpuPct, privateMiB, workingSetMiB, privateWorkingSetMiB;
}
[DataContract] internal sealed class PerfDistribution {
    [DataMember] public double? mean,p95,peak,coverageSeconds;
    [DataMember] public string peakAt;
}
[DataContract] internal sealed class PerfMetrics {
    [DataMember] public PerfDistribution cpuPct, privateMiB, workingSetMiB, privateWorkingSetMiB;
}
[DataContract] internal sealed class PerfPhase {
    [DataMember] public string phase;
    [DataMember] public PerfMetrics stats;
}
[DataContract] internal sealed class PerformanceReport {
    [DataMember] public string phase,sampledAt;
    [DataMember] public double wall,coverageSeconds;
    [DataMember] public bool running;
    [DataMember] public int monitorPid,intervalSeconds,windowSeconds,logicalProcessors;
    [DataMember] public PerfValues current, monitor;
    [DataMember] public PerfMetrics stats;
    [DataMember] public PerfPhase[] phaseStats;
}

[DataContract] internal sealed class CardPreviewIndex {
    [DataMember] public int cardWidth, cardHeight;
    [DataMember] public CardPreviewSample[] samples;
}
[DataContract] internal sealed class CardPreviewSample {
    [DataMember] public string id { get; set; }
    [DataMember] public string name { get; set; }
    [DataMember] public int height;
    [DataMember] public CardPreviewPlacement[] positions;
}
[DataContract] internal sealed class CardPreviewPlacement {
    [DataMember] public string id;
    [DataMember] public int top;
}

internal sealed class CardLayoutTile : INotifyPropertyChanged {
    public string Id { get; private set; }
    public string Name { get; private set; }
    public string Mark { get; private set; }
    public DrawingImage Thumbnail { get; private set; }
    internal readonly DrawingImage Card;
    public event PropertyChangedEventHandler PropertyChanged;

    internal CardLayoutTile(CardLayoutOption option, DrawingImage card, DrawingImage thumbnail) {
        Id=option.id; Name=option.id=="original"?"经典":option.name; Card=card; Thumbnail=thumbnail;
    }
    internal void MarkCurrent(string key) {
        Mark=key==Id?"当前":"";
        var notify=PropertyChanged;
        if(notify!=null)notify(this,new PropertyChangedEventArgs("Mark"));
    }
}

internal sealed class CardLayoutsPage {
    const int GalleryColumns=2;
    internal readonly ListBox Samples, Gallery;
    internal readonly Button Save;
    readonly Image savedCard, draftCard;
    readonly TextBlock savedName, draftName, feedback, sampleMode, layoutCount;
    readonly string folder=Path.Combine(Program.Bundle,@"mvp\data\card-style-preview");
    CardPreviewIndex index;
    CardLayoutOption[] layouts;
    CardLayoutTile[] tiles;
    string saved;

    internal CardLayoutsPage(FrameworkElement view) {
        Samples=(ListBox)view.FindName("CardSampleSelect"); Gallery=(ListBox)view.FindName("CardLayoutSelect");
        Save=(Button)view.FindName("CardLayoutSave");
        savedCard=(Image)view.FindName("SavedCardPreview"); draftCard=(Image)view.FindName("DraftCardPreview");
        savedName=(TextBlock)view.FindName("SavedLayoutName"); draftName=(TextBlock)view.FindName("DraftLayoutName");
        feedback=(TextBlock)view.FindName("CardLayoutFeedback");
        sampleMode=(TextBlock)view.FindName("CardSampleMode");
        layoutCount=(TextBlock)view.FindName("CardLayoutCount");
        Samples.SelectionChanged+=delegate {
            var sample=Samples.SelectedItem as CardPreviewSample;
            if(sample!=null)LoadSample(sample);
        };
        Gallery.SelectionChanged+=delegate { Compare(); };
        Gallery.PreviewKeyDown+=OnGalleryKeyDown;
    }
    internal string SavedName {
        get { var opt=layouts==null?null:Array.Find(layouts,v=>v.id==saved); return opt==null?"":opt.id=="original"?"经典":opt.name; }
    }
    internal ImageSource SampleArt() {
        if(index==null || index.samples.Length==0)return null;
        var s=index.samples[0];
        var pos=Array.Find(s.positions,v=>v.id==saved);
        return pos==null?null:Compose(Load(s.id+".png"),Load(s.id+"-"+saved+".png"),pos.top,0);
    }
    internal string SelectedKey { get { return Gallery.SelectedValue as string; } }
    internal void Configure(CardLayoutIndex presets, string selected) {
        index=Program.ReadJson<CardPreviewIndex>(Path.Combine(folder,"index.json"));
        layouts=presets.layouts; saved=selected;
        layoutCount.Text = layouts.Length + " 套";
        Samples.ItemsSource=index.samples;
    }
    string parkedKey;
    internal void ReleaseTiles() {
        if(tiles==null)return;
        parkedKey=SelectedKey??saved;
        tiles=null;
        savedCard.Source=draftCard.Source=null;
        Gallery.ItemsSource=null;
    }
    internal void Open() {
        if(Samples.SelectedIndex<0)Samples.SelectedIndex=0;
        else if(tiles==null && Samples.SelectedItem is CardPreviewSample)
            LoadSample((CardPreviewSample)Samples.SelectedItem);
        FocusSelection();
    }
    void OnGalleryKeyDown(object sender, KeyEventArgs args) {
        if(Keyboard.Modifiers!=ModifierKeys.None || Gallery.Items.Count==0) return;
        int index=Math.Max(0,Gallery.SelectedIndex);
        int next=index;
        switch(args.Key) {
            case Key.Left: if(index%GalleryColumns>0)next--; break;
            case Key.Right: if(index%GalleryColumns<GalleryColumns-1)next++; break;
            case Key.Up: next-=GalleryColumns; break;
            case Key.Down: next+=GalleryColumns; break;
            default: return;
        }
        args.Handled=true;
        if(next<0 || next>=Gallery.Items.Count || next==Gallery.SelectedIndex) return;
        Gallery.SelectedIndex=next;
        FocusSelection();
    }
    void FocusSelection() {
        var selected=Gallery.SelectedItem;
        if(selected==null) return;
        Gallery.ScrollIntoView(selected);
        var item=Gallery.ItemContainerGenerator.ContainerFromItem(selected) as UIElement;
        (item??Gallery).Focus();
    }
    void LoadSample(CardPreviewSample sample) {
        try {
            var background=Load(sample.id+".png");
            var draft=SelectedKey??parkedKey??saved;
            var choices=new CardLayoutTile[layouts.Length];
            for(int i=0;i<layouts.Length;i++) {
                var option=layouts[i];
                var placement=Array.Find(sample.positions, pos=>pos.id==option.id);
                var art=Load(sample.id+"-"+option.id+".png");
                int thumbnailHeight=sample.height==90?188:266;
                choices[i]=new CardLayoutTile(option,Compose(background,art,placement.top,0),
                                               Compose(background,art,placement.top,index.cardHeight-thumbnailHeight));
                choices[i].MarkCurrent(saved);
            }
            sampleMode.Text=sample.height==90?"紧凑版 · 90 px":"正常版 · 180 px";
            tiles=choices; Gallery.ItemsSource=choices; Gallery.SelectedValue=draft; parkedKey=null;
            Gallery.ScrollIntoView(Gallery.SelectedItem);
        } catch(Exception error) {
            Program.Log("card preview: "+error.Message);
            Save.IsEnabled=false;
            Message("示例加载失败。",true);
        }
    }
    BitmapImage Load(string file) {
        var bitmap=new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.UriSource=new Uri(Path.Combine(folder,file)); bitmap.EndInit(); bitmap.Freeze();
        return bitmap;
    }
    DrawingImage Compose(BitmapSource background,BitmapSource art,int top,int crop) {
        var drawings=new DrawingGroup();
        drawings.Children.Add(new ImageDrawing(background,new Rect(0,-crop,index.cardWidth,index.cardHeight)));
        drawings.Children.Add(new ImageDrawing(art,new Rect(0,top-crop,index.cardWidth,art.PixelHeight)));
        if(crop>0)drawings.ClipGeometry=new RectangleGeometry(new Rect(0,0,index.cardWidth,index.cardHeight-crop));
        var result=new DrawingImage(drawings);
        result.Freeze(); return result;
    }
    void Compare() {
        var draft=Gallery.SelectedItem as CardLayoutTile;
        if(tiles==null || draft==null) return;
        var current=Array.Find(tiles,tile=>tile.Id==saved);
        savedName.Text=current.Name; savedCard.Source=current.Card;
        draftName.Text=draft.Name; draftCard.Source=draft.Card;
        Save.IsEnabled=draft.Id!=saved;
        feedback.Text=Save.IsEnabled?"保存后应用到选卡":"正在使用此版式";
        feedback.Foreground=new SolidColorBrush(Color.FromRgb(181,176,162));
    }
    internal void MarkSaved(string key) {
        saved=key;
        foreach(var tile in tiles)tile.MarkCurrent(key);
        Compare(); Message("已保存 · 下次选卡生效",false);
        FocusSelection();
    }
    internal void Message(string text,bool error) {
        feedback.Text=text;
        feedback.Foreground=new SolidColorBrush(error?Color.FromRgb(228,174,155):Color.FromRgb(164,214,178));
    }
}
