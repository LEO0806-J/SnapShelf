using System.Drawing;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using SnapShelf.Services;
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
    private ThemePreference _themePreference = ThemePreference.System;

    private Forms.ToolStripMenuItem? _themeSystemItem;
    private Forms.ToolStripMenuItem? _themeLightItem;
    private Forms.ToolStripMenuItem? _themeDarkItem;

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

        _themePreference = ThemeManager.LoadPreference();
        ThemeManager.ApplyTheme(_themePreference);
        SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

        SetupTrayIcon();

        bool startSilent = e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        _mainWindow = new MainWindow(startSilent);
        _mainWindow.Show();
    }

    private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _themePreference == ThemePreference.System)
        {
            Dispatcher.BeginInvoke(() => ThemeManager.ApplyTheme(_themePreference));
        }
    }

    private void SetThemePreference(ThemePreference preference)
    {
        _themePreference = preference;
        ThemeManager.SavePreference(preference);
        ThemeManager.ApplyTheme(preference);
        UpdateThemeMenuChecks();
    }

    private void UpdateThemeMenuChecks()
    {
        if (_themeSystemItem != null) _themeSystemItem.Checked = _themePreference == ThemePreference.System;
        if (_themeLightItem != null) _themeLightItem.Checked = _themePreference == ThemePreference.Light;
        if (_themeDarkItem != null) _themeDarkItem.Checked = _themePreference == ThemePreference.Dark;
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

        var themeMenu = new Forms.ToolStripMenuItem("外观主题");
        _themeSystemItem = new Forms.ToolStripMenuItem("跟随系统", null, (_, _) => SetThemePreference(ThemePreference.System));
        _themeLightItem = new Forms.ToolStripMenuItem("浅色模式", null, (_, _) => SetThemePreference(ThemePreference.Light));
        _themeDarkItem = new Forms.ToolStripMenuItem("深色模式", null, (_, _) => SetThemePreference(ThemePreference.Dark));
        themeMenu.DropDownItems.AddRange(new Forms.ToolStripItem[] { _themeSystemItem, _themeLightItem, _themeDarkItem });
        UpdateThemeMenuChecks();
        menu.Items.Add(themeMenu);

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
        SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        if (_ownsMutex)
            _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
