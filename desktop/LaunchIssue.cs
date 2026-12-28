using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

// Available even if the runtime archive has not been prepared. The only
// exported fields are fixed labels, a version, an entrypoint and a code.
internal sealed class LaunchIssue {
    internal readonly string Code, Title, Action;
    LaunchIssue(string code, string title, string action) {
        Code=code; Title=title; Action=action;
    }
    internal static LaunchIssue Denied(DesktopAccess.Consent result, int native) {
        if (result==DesktopAccess.Consent.Cancelled)
            return new LaunchIssue("AUTH-1223","已取消管理员授权","海斗小抄没有启动。需要使用时，请重新打开助手并确认 Windows 授权。");
        if (result==DesktopAccess.Consent.Failed) {
            if (native==32 || native==33 || native==112 || native==39 || native==225 || native==226) return Explain(new Win32Exception(native));
            return new LaunchIssue(native>0 ? "AUTH-"+native : "AUTH-02","无法打开授权窗口","请从开始菜单重新打开海斗小抄。如果仍然失败，请将下方诊断信息发给作者。");
        }
        return new LaunchIssue("AUTH-01","助手需要管理员权限","当前进程没有管理员权限，推荐服务未启动。请由本机管理员登录后打开助手。");
    }
    internal static LaunchIssue Explain(Exception ex) {
        if (StandaloneBundle.IsBlocked(ex))
            return new LaunchIssue("BOOT-AV","Windows 已阻止助手文件","启动已停止。请在 Windows 安全中心查看「保护历史记录」，保留隔离状态，并向作者反馈检测名称。");
        for (var e=ex;e!=null;e=e.InnerException) {
            int n=StandaloneBundle.FileCode(e);
            if(n==32 || n==33)
                return new LaunchIssue("BOOT-"+n,"助手文件正在使用中","请先等当前更新或文件复制完成，再重新打开助手。");
            if(n==112 || n==39)
                return new LaunchIssue("BOOT-"+n,"磁盘空间不足","请检查系统盘和助手所在磁盘的可用空间，腾出空间后再打开。");
            if(n==5 || e is UnauthorizedAccessException)
                return new LaunchIssue("BOOT-5","无法访问助手文件","请检查助手所在目录的读写权限。如有安全提醒，请保留拦截记录。");
            if(e is TimeoutException)
                return new LaunchIssue("BOOT-TIME","助手启动超时","请稍后重新打开助手。若仍然超时，请复制诊断信息发给作者。");
            if(e is InvalidDataException)
                return new LaunchIssue("BOOT-DATA","无法验证助手资源","请检查下载是否完整。若有安全提醒，请保留拦截记录。");
        }
        return new LaunchIssue("BOOT-ERR","助手启动中断","请重新打开助手。如果仍然失败，请复制诊断信息发给作者。");
    }
    internal string Diagnostic(bool automatic,bool rollback=false) {
        var ver=(AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
            Assembly.GetExecutingAssembly(),typeof(AssemblyInformationalVersionAttribute));
        Version v;
        string version=ver!=null && Version.TryParse(ver.InformationalVersion,out v) ? v.ToString() : "版本未知";
        return "海斗小抄 "+version+" · "+(rollback?"恢复旧版":automatic?"随联盟启动":"手动启动")+" · "+Code+" · "+Title;
    }
    internal static void Tray() {
        new LaunchIssue("BOOT-TRAY","无法唤醒已有窗口","请先查看任务栏右下角的系统托盘。如果海斗小抄正在运行，双击它的图标即可打开。").Present(false);
    }
    internal static void Permission(bool automatic) {
        Denied(DesktopAccess.Outcome, DesktopAccess.FailureCode).Present(automatic);
    }
    internal static void Failure(Exception error,bool automatic) { Explain(error).Present(automatic); }
    static Brush Ink(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    static TextBlock Label(string text, int size,string color) {
        return new TextBlock {Text=text,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,
                             LineHeight=size+8,Margin=new Thickness(0,0,0,8)};
    }
    static Button ButtonFor(string caption,bool primary) {
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty,Ink("#997640"));
        border.SetValue(Border.BorderThicknessProperty,new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
        var name=new FrameworkElementFactory(typeof(ContentPresenter));
        name.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        name.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        border.AppendChild(name);
        var button=new Button {Content=caption,Height=34,MinWidth=106,FontSize=14,Margin=new Thickness(10,0,0,0),
                               Template=new ControlTemplate(typeof(Button)){VisualTree=border},
                               Foreground=Ink(primary?"#02111D":"#F0D59B")};
        Brush normal=Ink(primary?"#D9B76F":"#0B1C2B"),over=Ink(primary?"#F4D393":"#193346");
        System.Action sync=delegate {button.Background=button.IsMouseOver || button.IsKeyboardFocused ? over : normal;};
        button.MouseEnter+=delegate {sync();};button.MouseLeave+=delegate {sync();};
        button.IsKeyboardFocusedChanged+=delegate {sync();};sync();
        return button;
    }
    internal Border Content(bool automatic,System.Action close,bool rollback=false) {
        var root=new StackPanel {Margin=new Thickness(24,18,24,20)};
        string diagnostic=Diagnostic(automatic,rollback);
        root.Children.Add(Label(diagnostic.Substring(0,diagnostic.LastIndexOf(" · ",StringComparison.Ordinal)),13,"#DAB879"));
        var heading=Label(Title,21,"#F6EDD7"); heading.FontWeight=FontWeights.SemiBold;
        root.Children.Add(heading);
        root.Children.Add(Label(Action,15,"#C8D5DB"));
        var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,9,0,0)};
        var copy=ButtonFor("复制诊断",false);
        copy.Click+=async delegate {
            copy.IsEnabled=false;
            try {
                for(int i=0;;i++) {
                    try { Clipboard.SetText(diagnostic); copy.Content="已复制"; break; }
                    catch (COMException e) {
                        if(i==2 || e.ErrorCode!=unchecked((int)0x800401D0)) throw;
                    }
                    await System.Threading.Tasks.Task.Delay(60*(i+1));
                    if(!copy.IsLoaded)return;
                }
            } catch (Exception) { copy.Content="复制失败，重试"; }
            finally {copy.IsEnabled=true;}
        };
        var done=ButtonFor("知道了",true); done.IsDefault=true;
        done.Click+=delegate {close();};
        row.Children.Add(copy); row.Children.Add(done);root.Children.Add(row);
        return new Border {Child=root,Background=Ink("#06121F"),BorderBrush=Ink("#927443"),BorderThickness=new Thickness(1)};
    }
    void Present(bool automatic) {
        Program.Log("startup issue "+Code+" automatic="+automatic);
        if (UpgradeHandoff.Pending) return;
        try {
            var w=new Window {Title="海斗小抄 · "+Title,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                Width=Math.Min(424,SystemParameters.WorkArea.Width),MaxHeight=SystemParameters.WorkArea.Height,
                WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowActivated=!automatic,ShowInTaskbar=!automatic,
                SizeToContent=SizeToContent.Height,FontFamily=new FontFamily("Microsoft YaHei UI"),Background=Ink("#06121F")};
            w.Content=new ScrollViewer {Content=Content(automatic,w.Close,Program.RolledBack),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            w.KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e) { if(e.Key==System.Windows.Input.Key.Escape)w.Close(); };
            if(!automatic) { w.ShowDialog();return; }
            var area=SystemParameters.WorkArea;
            w.WindowStartupLocation=WindowStartupLocation.Manual;
            var view=(FrameworkElement)w.Content;
            view.Measure(new Size(w.Width,w.MaxHeight));
            w.Left=area.Right-w.Width;
            w.Top=Math.Max(area.Top,area.Bottom-view.DesiredSize.Height);
            w.Topmost=true;
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(12)};
            int ticks=0;
            timer.Tick+=delegate {if(++ticks>=5 || (!w.IsMouseOver && !w.IsActive))w.Close();};
            w.Closed+=delegate {timer.Stop();frame.Continue=false;};
            w.Show();timer.Start();
            try { Dispatcher.PushFrame(frame); } finally {timer.Stop();}
        } catch(Exception e) {Program.Log("startup notice "+e.GetType().Name+" "+Code);}
    }
}