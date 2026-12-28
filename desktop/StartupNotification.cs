using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// The notification belongs to this desktop, never to the game window.
internal sealed class StartupNotification : Form {
    internal const string AppName = "海斗小抄";
    internal const string ClosingText = "检测到联盟客户端关闭，海斗小抄即将自动关闭";
    internal const int DisplayMs = 3200;
    internal const int ReleaseDisplayMs = 8000;
    static StartupNotification current;
    internal static bool IsShowing { get { return current != null; } }
    readonly Action openRelease;
    readonly bool installation;
    readonly Timer timer = new Timer { Interval = DisplayMs };
    readonly string heading;
    string message;
    readonly Image icon;
    readonly float scale;
    readonly Font titleFont, bodyFont;

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return p;
        }
    }
    internal StartupNotification(bool ending, bool automatic, string logo, Rectangle area, float dpi)
        : this(ending, automatic, logo, area, dpi, null, null) { }
    internal StartupNotification(bool ending, bool automatic, string logo, Rectangle area, float dpi,
                                 Version available, Action visit, string checkFailure = null,
                                 string installedVersion = null, string installedDetail = null) {
        openRelease = visit;
        installation = installedVersion != null;
        if (installation) {
            heading = AppName + " " + installedVersion;
            message = installedDetail;
            timer.Interval = 5200;
        } else if (checkFailure != null) {
            heading = AppName + " · 检查更新失败";
            message = checkFailure;
            timer.Interval = ReleaseDisplayMs;
            Cursor = Cursors.Hand;
        } else if (available != null) {
            heading = AppName + " · 更新至 " + available;
            message = "正在自动下载，完成后将重启助手";
            timer.Interval = ReleaseDisplayMs;
            Cursor = Cursors.Hand;
        } else if (visit!=null) {
            heading=AppName+" 已恢复原版本";
            message="新版未能启动，可稍后重新检查更新。";
            timer.Interval=ReleaseDisplayMs;
            Cursor=Cursors.Hand;
        } else {
            heading = ending ? AppName : (automatic ? "海斗小抄已随联盟启动" : "海斗小抄已启动");
            message = ending ? ClosingText : "进入选人后，自动显示英雄胜率和符文推荐。";
        }
        Text = heading;
        AccessibleDescription = message;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(2, 12, 21);
        scale = Math.Max(1f, dpi / 96f);
        titleFont = new Font("Microsoft YaHei UI", Px(16), FontStyle.Bold, GraphicsUnit.Pixel);
        bodyFont = new Font("Microsoft YaHei UI", Px(14), FontStyle.Regular, GraphicsUnit.Pixel);
        if (File.Exists(logo)) {
            using (var img = Image.FromFile(logo)) icon = new Bitmap(img);
        }
        int w = Math.Min(Px(available == null ? 414 : 324), area.Width - Px(24)), h = Px(96);
        Bounds = new Rectangle(area.Right - w - Px(12), area.Bottom - h - Px(12), w, h);
        timer.Tick += delegate { Close(); };
        Shown += delegate {
            timer.Start();
            Program.Log("notification shown: " + heading + " | " + message);
        };
        FormClosed += delegate { Program.Log("notification closed: " + heading + " | " + message); };
        MouseClick += delegate(object sender, MouseEventArgs e) {
            bool visitPage = openRelease != null && e.Button == MouseButtons.Left && !CloseArea.Contains(e.Location);
            Close();
            if (visitPage) openRelease();
        };
    }
    Rectangle CloseArea { get { return new Rectangle(Width - Px(34), 0, Px(34), Px(34)); } }
    int Px(int size) { return (int)Math.Round(size * scale); }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g = e.Graphics;
        using (var pen = new Pen(Color.FromArgb(171, 143, 86), Px(1)))
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        int x = Px(82);
        if (icon != null) {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, Px(16), Px(22), Px(52), Px(52));
        }
        var style = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        if (openRelease != null || installation)
            TextRenderer.DrawText(g, "×", titleFont, CloseArea, Color.FromArgb(205,194,169),
                style | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g, heading, titleFont, new Rectangle(x, Px(17), Width-x-Px(openRelease == null && !installation ? 10 : 34), Px(26)),
            Color.FromArgb(240,230,210), style | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, message, bodyFont, new Rectangle(x, Px(49), Width-x-Px(10), Px(43)),
            openRelease == null ? Color.FromArgb(205, 194, 169) : Color.FromArgb(234, 204, 135), style | TextFormatFlags.WordBreak);
    }
    protected override void Dispose(bool disposing) {
        if (disposing) {
            if (current == this) current = null;
            timer.Dispose();
            if (icon != null) icon.Dispose();
            titleFont.Dispose();
            bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }
    internal static void Notify(Form host, bool ending, bool automatic) {
        ShowNotice(host, ending, automatic, null, null);
    }
    internal static void NotifyCheckFailure(Form host, string reason, Action visit) {
        ShowNotice(host,false,false,null,visit,reason);
    }
    internal static void NotifyRollback(Form host, Action visit) {
        ShowNotice(host,false,false,null,visit);
    }
    internal static void NotifyRelease(Form host, Version available, Action visit) {
        ShowNotice(host, false, false, available, visit);
    }
    internal static void UpdateRelease(string text) {
        if (current==null || current.openRelease==null || current.IsDisposed || current.message==text) return;
        current.message=text;
        current.AccessibleDescription=text;
        current.Invalidate();
    }
    internal static void HideRelease() {
        if (current != null && current.openRelease != null) current.Close();
    }
    internal static void NotifyInstalled(Form host, string version, string detail, bool updateOnly) {
        if (current!=null && !current.IsDisposed && current.installation) {
            // Keep a single notice. Do not extend its lifetime on background cleanup.
            current.message=detail;
            current.AccessibleDescription=detail;
            current.Invalidate();
            Program.Log("notification updated: "+current.heading+" | "+detail);
            return;
        }
        if (updateOnly || (current!=null && current.openRelease!=null)) return;
        ShowNotice(host, false, false, null, null, null, version, detail);
    }
    static void ShowNotice(Form host, bool ending, bool automatic, Version available, Action visit, string checkFailure = null,
                           string installedVersion = null, string installedDetail = null) {
        try {
            if (current != null) current.Close();
            var area = Screen.FromHandle(host.Handle).WorkingArea;
            using (var g = host.CreateGraphics()) {
                current = new StartupNotification(ending, automatic,
                    Path.Combine(Program.Bundle, @"resources\desktop\notification-logo.png"), area, g.DpiX, available, visit, checkFailure, installedVersion, installedDetail);
            }
            current.Show();
        } catch (Exception ex) { Program.Log("notification: " + ex.Message); }
    }
}
