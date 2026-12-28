using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Automation;

// Shared by the last diagnostics tab and Windows Settings. Only an explicit
// click in this UI can begin removal. No command-line flag selects user data.
internal sealed class UninstallPanel : StackPanel {
    internal readonly CheckBox Keep = new CheckBox { IsChecked=false };
    internal readonly Button Remove = new Button { Content="一键卸载", IsDefault=false };
    internal readonly Button Cancel = new Button { Content="取消", Visibility=Visibility.Collapsed };
    internal readonly TextBlock Notice;
    readonly TextBlock choice;
    readonly System.Diagnostics.Stopwatch confirmation=new System.Diagnostics.Stopwatch();
    bool armed;
    internal Func<bool,Task> Execute;
    internal bool Working { get; private set; }

    static TextBlock Label(string style,string text,int top) {
        var result=new TextBlock { Text=text, Margin=new Thickness(0,top,0,0),TextWrapping=TextWrapping.Wrap };
        result.SetResourceReference(StyleProperty,style);
        return result;
    }
    static Brush Solid(string hex) {
        var brush=(Brush)new BrushConverter().ConvertFromString(hex);
        brush.Freeze(); return brush;
    }
    internal UninstallPanel() {
        var heading=Label("SettingsTitle","卸载海斗小抄",0);
        Children.Add(heading);
        Children.Add(Label("SettingsCopy","卸载时助手会自动退出。英雄联盟、WeGame 和系统中文识别组件不受影响。",8));
        Children.Add(new Border {Height=1,Background=Solid("#1AF0E6D2"),Margin=new Thickness(0,24,0,0)});
        Children.Add(Label("SettingsValue","移除已核验的助手版本并解除联动",20));
        Children.Add(Label("SettingsCopy","清理已核验的启动任务、快捷方式、缓存和日志。桌面及下载目录只检查第一层，能核验的原版安装包也会移除。",6));
        var row=new DockPanel{ Margin=new Thickness(0,24,0,0),LastChildFill=true };
        Keep.SetResourceReference(StyleProperty,"LeaguePreferenceCheck");
        Keep.ToolTip="保留个人设置和自建套路，其他目录中的资料不会清理";
        AutomationProperties.SetName(Keep,"保留个人设置和自建套路");
        DockPanel.SetDock(Keep,Dock.Right);row.Children.Add(Keep);
        var explanation=new StackPanel();
        var option=Label("SettingsValue","保留个人设置和自建套路",0);
        option.MouseLeftButtonUp+=delegate { if(Keep.IsEnabled) Keep.IsChecked=Keep.IsChecked!=true; };
        explanation.Children.Add(option);
        choice=Label("SettingsCopy","重新安装后可继续使用。",5);
        explanation.Children.Add(choice);row.Children.Add(explanation);Children.Add(row);
        Keep.Checked+=delegate { Reset(); };Keep.Unchecked+=delegate { Reset(); };
        Children.Add(new Border {Height=1,Background=Solid("#1AF0E6D2"),Margin=new Thickness(0,24,0,0)});
        var buttons=new DockPanel { Margin=new Thickness(0,20,0,0) };
        Remove.SetResourceReference(StyleProperty,"SettingsAction");
        Cancel.SetResourceReference(StyleProperty,"SettingsAction");
        Remove.VerticalAlignment=Cancel.VerticalAlignment=VerticalAlignment.Top;
        Cancel.Margin=new Thickness(12,0,0,0);
        DockPanel.SetDock(Remove,Dock.Right);DockPanel.SetDock(Cancel,Dock.Right);
        buttons.Children.Add(Cancel);buttons.Children.Add(Remove);
        Notice=Label("SettingsCopy","",7);Notice.Margin=new Thickness(0,6,16,0);
        buttons.Children.Add(Notice);Children.Add(buttons);
        Cancel.Click+=delegate { Reset(); Remove.Focus(); };
        Remove.PreviewMouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e) {
            if (armed && e.ClickCount>1) e.Handled=true;
        };
        Remove.Click+=async delegate {
            if(Working)return;
            if(!armed) {
                confirmation.Restart();
                armed=true;Cancel.Visibility=Visibility.Visible;
                Remove.Content="确认卸载";
                Notice.Foreground=Solid("#D9B77B");
                Notice.Text=Keep.IsChecked==true?"卸载助手并保留个人设置和自建套路？":"确认卸载并清除默认目录中的个人设置和自建套路？";
                Cancel.Focus();
                return;
            }
            if (confirmation.ElapsedMilliseconds<=System.Windows.Forms.SystemInformation.DoubleClickTime) {
                confirmation.Restart();
                return;
            }
            if(Execute==null){Reset();Notice.Text="预览模式不会卸载程序。";return;}
            Working=true; Keep.IsEnabled=false;Remove.IsEnabled=false;Cancel.Visibility=Visibility.Collapsed;
            Notice.Text="正在退出助手并解除联动…";
            try { await Execute(Keep.IsChecked==true); }
            catch(Exception error) {
                Working=false;Keep.IsEnabled=true;Remove.IsEnabled=true;Reset();
                Notice.Foreground=Solid("#E6B576");Notice.Text=error.Message;
            }
        };
        PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e) {
            if (e.Key==System.Windows.Input.Key.Escape && armed && !Working) {
                Reset(); e.Handled=true;Remove.Focus();
            }
        };
        IsVisibleChanged+=delegate { if(!IsVisible && !Working)Reset(); };
        Reset();
    }
    internal void Reset() {
        if(Working)return;
        armed=false;Remove.Content="一键卸载";Cancel.Visibility=Visibility.Collapsed;
        bool save=Keep.IsChecked==true;
        choice.Text=save?"重新安装后可继续使用默认目录中的资料。":"默认目录中的个人设置和自建套路会一并删除，无法恢复。";
        choice.Foreground=Solid(save?"#A09B8C":"#E6B576");
        Notice.Foreground=Solid("#A09B8C");
        Notice.Text="当前版本  "+System.Windows.Forms.Application.ProductVersion;
    }
}

internal sealed partial class LeagueSkin {
    internal Func<bool,Task> RemoveAssistant;
    internal UninstallPanel Removal;
    void SetupUninstall() {
        if(Removal==null) {
            Removal=new UninstallPanel();
            ((Grid)Element("UninstallView")).Children.Add(Removal);
        }
        Removal.Execute=RemoveAssistant;
        Removal.Reset();
    }
}

internal sealed partial class AssistantWindow {
    volatile bool removing;
    bool UninstallVisible { get { return Visible && skin!=null && skin.CurrentPage=="uninstall"; } }
    async Task RemoveAssistant(bool keep) {
        if(preview || !LeagueAutoStart.IsManagedDesktop)
            throw new InvalidOperationException("请从开始菜单打开已安装的海斗小抄，再执行卸载。");
        if(removing || closing || exitRequested || busy || autoLaunchBusy || updatingData ||
            confirmingUpgrade || UpgradeHandoff.Pending || upgradeDownload!=null || UpgradeHandoff.InProgress)
            throw new InvalidOperationException("正在处理其他任务，请在完成后重试。");
        removing=true; skin.View.IsEnabled=false;
        try {
            await Task.Run(()=>LeagueAutoStart.BeginUninstall(keep));
        } catch {
            removing=false;skin.View.IsEnabled=true;exitRequested=false;
            throw;
        }
        removing=false;
        exitRequested=true; clientExitRequested=false;
        Close();
    }
}

internal static partial class Program {
    internal static Border UninstallSurface(out UninstallPanel panel) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Rune.skin.xaml")) {
            var shell=(Border)XamlReader.Load(stream);
            var body=(Grid)shell.Child;
            var scroll=(ScrollViewer)shell.FindName("ContentScroll");
            panel=new UninstallPanel { Margin=new Thickness(32,25,32,30) };
            var view=new ScrollViewer {Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            scroll.Content=null;
            view.Resources=scroll.Resources;
            body.Children.Clear();body.RowDefinitions.Clear();body.ColumnDefinitions.Clear();
            body.Children.Add(view);
            return shell;
        }
    }
    static int ShowUninstall() {
        if(!LeagueAutoStart.IsManagedDesktop)return 2;
        try {
            if(UpgradeHandoff.InProgress)throw new InvalidOperationException("助手正在更新或卸载，请稍后重试。");
            bool first;
            using(var mutex=new Mutex(true,@"Local\LOLHextechAssistant.Desktop.v1",out first)) {
                if(!first) {
                    if(ShowMatchingDesktop(DesktopShowName()+".uninstall"))return 0;
                    throw new InvalidOperationException("请先从托盘退出正在运行的旧版助手，再重新卸载。");
                }
                // Do not start OCR, league integration, updates, payload extraction or
                // a new game session just because Windows requested uninstallation.
                ConfigureDpi();
                UninstallPanel panel;
                var shell=UninstallSurface(out panel);
                { 
                    var dialog=new Window { Title="卸载海斗小抄",Content=shell,WindowStartupLocation=WindowStartupLocation.CenterScreen,
                        Width=Math.Min(720,SystemParameters.WorkArea.Width),MaxHeight=SystemParameters.WorkArea.Height,
                        SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize, Background=shell.Background };
                    bool issued=false;
                    panel.Execute=async keep=>{
                        await Task.Run(()=>LeagueAutoStart.BeginUninstall(keep));
                        issued=true; dialog.Close();
                    };
                    dialog.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){e.Cancel=panel.Working&&!issued;};
                    dialog.ShowDialog();
                    return 0;
                }
            }
        } catch(Exception e) {
            MessageBox.Show(e.Message,"卸载海斗小抄",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 2;
        }
    }
}
