using System.Drawing;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SnapShelf;

public partial class App : System.Windows.Application
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "SnapShelf";

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private Forms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;

    public static App? Instance => Current as App;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "SnapShelf_SingleInstance_Mutex_v1", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        SetupTrayIcon();

        bool startSilent = e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        _mainWindow = new MainWindow(startSilent);
        _mainWindow.Show();
    }

    public void ShowBalloonNotice(string title, string message)
    {
        if (_trayIcon == null)
            return;

        _trayIcon.BalloonTipTitle = title;
        _trayIcon.BalloonTipText = message;
        _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Warning;
        _trayIcon.ShowBalloonTip(4000);
    }

    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("展开 / 关闭窗口", null, (_, _) => _mainWindow?.ToggleExpanded());
        menu.Items.Add("框选截图 (Ctrl+Shift+A)", null, (_, _) => _mainWindow?.TriggerRegionCapture());
        menu.Items.Add("清空所有截图", null, (_, _) => _mainWindow?.ClearAllShots());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var autoStartItem = new Forms.ToolStripMenuItem("开机自启")
        {
            CheckOnClick = true,
            Checked = IsAutoStartEnabled()
        };
        autoStartItem.Click += (_, _) => SetAutoStart(autoStartItem.Checked);
        menu.Items.Add(autoStartItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 SnapShelf", null, (_, _) => Shutdown());

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "SnapShelf - 截图悬浮收纳栏",
            Icon = LoadTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => _mainWindow?.ToggleExpanded();
    }

    public static bool IsAutoStartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
        return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
    }

    public static void SetAutoStart(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
        if (key == null)
            return;

        if (enable)
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
                key.SetValue(RunValueName, $"\"{exePath}\" --silent");
        }
        else
        {
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
    }

    private static Icon LoadTrayIcon()
    {
        string? exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            try
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null)
                    return extracted;
            }
            catch
            {
                // Fall back to generated icon
            }
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var bgBrush = new SolidBrush(Color.FromArgb(255, 43, 124, 211));
            g.FillEllipse(bgBrush, 2, 2, 28, 28);
            using var pen = new Pen(Color.White, 2.5f);
            g.DrawRectangle(pen, 9, 10, 14, 12);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        if (_ownsMutex)
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
