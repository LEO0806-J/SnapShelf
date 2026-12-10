using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapShelf.Models;
using SnapShelf.Services;

namespace SnapShelf;

public partial class MainWindow : Window
{
    private enum ShelfState { Visible, AutoHidden, Dismissed }

    private const int HotKeyCaptureId = 9001;
    private const double VerticalMargin = 16;
    private const double RightMargin = 12;
    private const double SlideDurationMs = 230;
    private const double AutoHideDelaySeconds = 5.0;

    private readonly ShotStore _store = new();
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly bool _startSilent;

    private HwndSource? _hwndSource;
    private ShelfState _state = ShelfState.Dismissed;
    private bool _isDraggingOut;
    private bool _isCapturing;
    private bool _hiddenForSystemSnip;
    private DateTime _idleSince = DateTime.UtcNow;

    private bool _isAnimating;
    private DateTime _animStartTime;
    private double _animFromProgress;
    private double _animToProgress;
    private double _currentProgress;
    private ShelfState _animTargetState;

    private System.Windows.Point _dragStartPoint;
    private ShotItem? _dragCandidate;

    public MainWindow(bool startSilent = false)
    {
        InitializeComponent();
        _startSilent = startSilent;

        ShotItemsControl.ItemsSource = _store.Items;
        _store.Items.CollectionChanged += (_, _) => UpdateCounts();

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _pollTimer.Tick += PollTimer_Tick;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            StatusText.Text = "按住缩略图直接拖入其他应用  ·  单击复制";
        };

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        NativeMethods.ConfigureShelfWindow(hwnd);
        NativeMethods.AddClipboardFormatListener(hwnd);
        NativeMethods.RegisterHotKey(
            hwnd,
            HotKeyCaptureId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
            0x41 /* A */);
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateCounts();
        ApplySlideProgress(0);

        if (_startSilent)
        {
            _state = ShelfState.Dismissed;
            Visibility = Visibility.Hidden;
        }
        else
        {
            SlideIn();
        }

        _pollTimer.Start();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        StopSlideAnimation();
        _pollTimer.Stop();
        if (_hwndSource != null)
        {
            NativeMethods.RemoveClipboardFormatListener(_hwndSource.Handle);
            NativeMethods.UnregisterHotKey(_hwndSource.Handle, HotKeyCaptureId);
            _hwndSource.RemoveHook(WndProc);
        }
        _store.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_CLIPBOARDUPDATE && ClipboardToggle.IsChecked == true && !_isCapturing)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, TryCaptureFromClipboard);
        }
        else if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotKeyCaptureId)
        {
            handled = true;
            Dispatcher.BeginInvoke(TriggerRegionCapture);
        }

        return IntPtr.Zero;
    }

    private void TryCaptureFromClipboard()
    {
        try
        {
            if (!System.Windows.Clipboard.ContainsImage())
                return;

            var img = System.Windows.Clipboard.GetImage();
            var added = img != null ? _store.AddBitmap(img, checkSuppressed: true) : null;
            if (added != null)
            {
                _hiddenForSystemSnip = false;
                OnNewShotAdded(added);
            }
        }
        catch
        {
            // Ignore transient clipboard lock
        }
    }

    public void TriggerRegionCapture()
    {
        if (_isCapturing)
            return;

        _isCapturing = true;
        bool wasVisible = _state == ShelfState.Visible;
        StopSlideAnimation();
        Visibility = Visibility.Hidden;

        try
        {
            Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            Thread.Sleep(110);

            var overlay = new CaptureOverlayWindow();
            if (overlay.ShowDialog() == true && overlay.CapturedBitmap != null)
            {
                var added = _store.AddBitmap(overlay.CapturedBitmap);
                if (added != null)
                {
                    _store.LastSuppressedHash = added.ContentHash;
                    TrySetClipboardImage(overlay.CapturedBitmap);
                    OnNewShotAdded(added);
                    return;
                }
            }

            if (wasVisible)
                SlideIn();
        }
        finally
        {
            _isCapturing = false;
        }
    }

    private void OnNewShotAdded(ShotItem item)
    {
        ShowToast($"已收入 #{item.Index} ({item.PixelWidth}×{item.PixelHeight})");
        SlideIn();
        ShotScrollViewer.ScrollToEnd();
    }

    public void ToggleExpanded()
    {
        if (_state == ShelfState.Visible)
            SlideOut(ShelfState.Dismissed);
        else
            SlideIn();
    }

    public void ClearAllShots()
    {
        _store.Clear();
        ShowToast("已清空全部截图");
    }

    private double GetPanelWidth() => Math.Round(Math.Clamp(SystemParameters.WorkArea.Width * 0.20, 280, 420));

    private void ApplySlideProgress(double progress)
    {
        _currentProgress = Math.Clamp(progress, 0.0, 1.0);
        var workArea = SystemParameters.WorkArea;
        double panelWidth = GetPanelWidth();
        ExpandedPanel.Width = panelWidth;

        Top = workArea.Top + VerticalMargin;
        Height = Math.Max(320, workArea.Height - VerticalMargin * 2);

        double left = workArea.Right - _currentProgress * (panelWidth + RightMargin);
        Left = left;
        Width = Math.Clamp(workArea.Right - left, 1, panelWidth);
    }

    private void SlideIn()
    {
        _idleSince = DateTime.UtcNow;

        if (_state == ShelfState.Visible && !_isAnimating && Visibility == Visibility.Visible)
        {
            ApplySlideProgress(1.0);
            return;
        }

        if (_isAnimating && _animTargetState == ShelfState.Visible)
            return;

        if (Visibility != Visibility.Visible)
        {
            ApplySlideProgress(0.0);
            Visibility = Visibility.Visible;
        }

        StartSlide(ShelfState.Visible, 1.0);
    }

    private void SlideOut(ShelfState targetState)
    {
        if (_state == targetState && !_isAnimating && Visibility != Visibility.Visible)
            return;

        if (_isAnimating && _animTargetState == targetState)
            return;

        StartSlide(targetState, 0.0);
    }

    private void StartSlide(ShelfState targetState, double targetProgress)
    {
        _state = targetState;
        _animFromProgress = _currentProgress;
        _animToProgress = targetProgress;
        _animTargetState = targetState;
        _animStartTime = DateTime.UtcNow;

        if (!_isAnimating)
        {
            _isAnimating = true;
            CompositionTarget.Rendering += SlideAnimation_Rendering;
        }
    }

    private void StopSlideAnimation()
    {
        if (_isAnimating)
        {
            CompositionTarget.Rendering -= SlideAnimation_Rendering;
            _isAnimating = false;
        }
    }

    private void SlideAnimation_Rendering(object? sender, EventArgs e)
    {
        double t = Math.Clamp((DateTime.UtcNow - _animStartTime).TotalMilliseconds / SlideDurationMs, 0.0, 1.0);
        double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
        ApplySlideProgress(_animFromProgress + (_animToProgress - _animFromProgress) * ease);

        if (t >= 1.0)
        {
            StopSlideAnimation();
            if (_animTargetState == ShelfState.Visible)
            {
                ApplySlideProgress(1.0);
                _idleSince = DateTime.UtcNow;
            }
            else
            {
                ApplySlideProgress(0.0);
                Visibility = Visibility.Hidden;
            }
        }
    }

    private void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (_isCapturing || _isDraggingOut)
            return;

        // Automatically hide while Windows Snipping Tool (PrtSc) is active so it never blocks the view
        bool snippingNow = NativeMethods.IsSystemSnippingActive();
        if (snippingNow)
        {
            if (_state == ShelfState.Visible && Visibility == Visibility.Visible)
            {
                StopSlideAnimation();
                Visibility = Visibility.Hidden;
                _hiddenForSystemSnip = true;
            }
            return;
        }

        if (_hiddenForSystemSnip)
        {
            _hiddenForSystemSnip = false;
            if (_state == ShelfState.Visible && Visibility != Visibility.Visible)
            {
                SlideIn();
            }
        }

        if (!NativeMethods.GetCursorPos(out var pt))
            return;

        var dpi = VisualTreeHelper.GetDpi(this);
        double cursorX = pt.X / dpi.DpiScaleX;
        double cursorY = pt.Y / dpi.DpiScaleY;
        var workArea = SystemParameters.WorkArea;

        if (_state == ShelfState.AutoHidden && !_isAnimating)
        {
            bool atRightEdge = cursorX >= workArea.Right - 4 && cursorX <= workArea.Right + 2 &&
                               cursorY >= workArea.Top && cursorY <= workArea.Bottom;
            if (atRightEdge)
                SlideIn();
        }
        else if (_state == ShelfState.Visible && !_isAnimating)
        {
            if (PinToggle.IsChecked == true)
            {
                _idleSince = DateTime.UtcNow;
                return;
            }

            bool insideWindow = cursorX >= Left - 8 && cursorX <= Left + Width + RightMargin + 4 &&
                                cursorY >= Top - 8 && cursorY <= Top + Height + 8;

            if (insideWindow)
                _idleSince = DateTime.UtcNow;
            else if ((DateTime.UtcNow - _idleSince).TotalSeconds >= AutoHideDelaySeconds)
                SlideOut(ShelfState.AutoHidden);
        }
    }

    private void UpdateCounts()
    {
        CountBadgeText.Text = _store.Items.Count.ToString();
        EmptyStatePanel.Visibility = _store.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowToast(string message)
    {
        StatusText.Text = message;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void PinToggle_Changed(object sender, RoutedEventArgs e)
    {
        _idleSince = DateTime.UtcNow;
        ShowToast(PinToggle.IsChecked == true ? "已固定窗口" : "已开启 5 秒无操作自动收纳");
    }

    private void CaptureButton_Click(object sender, RoutedEventArgs e) => TriggerRegionCapture();
    private void ClearButton_Click(object sender, RoutedEventArgs e) => ClearAllShots();

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        PinToggle.IsChecked = false;
        SlideOut(ShelfState.Dismissed);
    }

    private void DeleteButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _dragCandidate = null;

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { Tag: ShotItem item })
        {
            _store.RemoveItem(item);
            ShowToast("已移除截图");
        }
    }

    private void ShotCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && FindAncestor<System.Windows.Controls.Button>(src) != null)
            return;

        if (sender is FrameworkElement { Tag: ShotItem item })
        {
            _dragStartPoint = e.GetPosition(this);
            _dragCandidate = item;
        }
    }

    private void ShotCard_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate == null || _isDraggingOut)
            return;

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var item = _dragCandidate;
        _dragCandidate = null;
        if (!File.Exists(item.FilePath))
            return;

        _isDraggingOut = true;
        try
        {
            var data = new System.Windows.DataObject();
            data.SetData(System.Windows.DataFormats.FileDrop, new[] { item.FilePath });
            if (_store.LoadFullImage(item) is { } fullBmp)
                data.SetData(System.Windows.DataFormats.Bitmap, fullBmp);

            ShowToast($"正在拖出 #{item.Index}...");
            DragDrop.DoDragDrop((DependencyObject)sender, data, System.Windows.DragDropEffects.Copy);
            ShowToast($"已拖出 #{item.Index}（列表中已保留）");
        }
        finally
        {
            _isDraggingOut = false;
            _idleSince = DateTime.UtcNow;
        }
    }

    private void ShotCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragCandidate == null)
            return;

        var item = _dragCandidate;
        _dragCandidate = null;

        if (_store.LoadFullImage(item) is { } fullBmp)
        {
            _store.LastSuppressedHash = item.ContentHash;
            TrySetClipboardImage(fullBmp);
            ShowToast($"已复制 #{item.Index} 到剪贴板");
        }
    }

    private static void TrySetClipboardImage(BitmapSource bmp)
    {
        try { System.Windows.Clipboard.SetImage(bmp); }
        catch { /* Ignore transient clipboard lock */ }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match)
                return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
