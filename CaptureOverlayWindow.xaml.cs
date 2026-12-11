using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SnapShelf;

public partial class CaptureOverlayWindow : Window
{
    private readonly Rectangle _physicalBounds;
    private readonly BitmapSource _screenBitmap;
    private readonly Action<BitmapSource?> _onCompleted;
    private bool _isDragging;
    private bool _finished;
    private System.Windows.Point _startPoint;
    private Rect _selectionRect;

    public CaptureOverlayWindow(Rectangle physicalBounds, BitmapSource screenBitmap, bool showHint, Action<BitmapSource?> onCompleted)
    {
        InitializeComponent();

        _physicalBounds = physicalBounds;
        _screenBitmap = screenBitmap;
        _onCompleted = onCompleted;

        ScreenImage.Source = _screenBitmap;
        HintBanner.Visibility = showHint ? Visibility.Visible : Visibility.Collapsed;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.PositionWindowPhysical(
                hwnd,
                _physicalBounds.Left,
                _physicalBounds.Top,
                _physicalBounds.Width,
                _physicalBounds.Height);
        };

        Loaded += (_, _) =>
        {
            FullRectGeom.Rect = new Rect(0, 0, RootCanvas.ActualWidth, RootCanvas.ActualHeight);

            if (HintBanner.Visibility == Visibility.Visible)
            {
                HintBanner.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(HintBanner, (RootCanvas.ActualWidth - HintBanner.DesiredSize.Width) / 2.0);
                Canvas.SetTop(HintBanner, 28);
            }
        };

        SizeChanged += (_, _) =>
        {
            FullRectGeom.Rect = new Rect(0, 0, RootCanvas.ActualWidth, RootCanvas.ActualHeight);
        };
    }

    /// <summary>
    /// Captures each monitor at its own native physical resolution and Per-Monitor DPI,
    /// avoiding stretching or coordinate drift on mixed-DPI multi-monitor setups.
    /// </summary>
    public static Task<BitmapSource?> CaptureAcrossMonitorsAsync()
    {
        var tcs = new TaskCompletionSource<BitmapSource?>();
        var overlays = new List<CaptureOverlayWindow>();
        bool completed = false;

        void Finish(BitmapSource? result)
        {
            if (completed)
                return;
            completed = true;

            foreach (var win in overlays)
            {
                win._finished = true;
                win.Close();
            }

            tcs.TrySetResult(result);
        }

        var screens = Forms.Screen.AllScreens;
        foreach (var screen in screens)
        {
            var bmp = CaptureMonitor(screen.Bounds);
            var win = new CaptureOverlayWindow(screen.Bounds, bmp, screen.Primary, Finish);
            win.Closed += (_, _) =>
            {
                if (!completed)
                    Finish(null);
            };
            overlays.Add(win);
        }

        foreach (var win in overlays)
        {
            win.Show();
        }

        var primaryWin = overlays.FirstOrDefault(w => w.HintBanner.Visibility == Visibility.Visible) ?? overlays.FirstOrDefault();
        primaryWin?.Activate();
        primaryWin?.Focus();

        return tcs.Task;
    }

    private static BitmapSource CaptureMonitor(Rectangle bounds)
    {
        using var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        var bitmapImage = new BitmapImage();
        bitmapImage.BeginInit();
        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
        bitmapImage.StreamSource = ms;
        bitmapImage.EndInit();
        bitmapImage.Freeze();
        return bitmapImage;
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Complete(null);
    }

    private void RootCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        Complete(null);
    }

    private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Activate();
        _isDragging = true;
        _startPoint = e.GetPosition(RootCanvas);
        _selectionRect = new Rect(_startPoint, new System.Windows.Size(0, 0));
        HintBanner.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        RootCanvas.CaptureMouse();
        UpdateSelectionVisuals(_startPoint);
    }

    private void RootCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging)
            return;

        UpdateSelectionVisuals(e.GetPosition(RootCanvas));
    }

    private void RootCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        RootCanvas.ReleaseMouseCapture();
        UpdateSelectionVisuals(e.GetPosition(RootCanvas));

        if (_selectionRect.Width >= 4 && _selectionRect.Height >= 4 &&
            RootCanvas.ActualWidth > 0 && RootCanvas.ActualHeight > 0)
        {
            // Single-monitor window has uniform DPI, so ratio maps 1:1 to physical pixels
            double scaleX = _screenBitmap.PixelWidth / RootCanvas.ActualWidth;
            double scaleY = _screenBitmap.PixelHeight / RootCanvas.ActualHeight;

            int px = Math.Clamp((int)Math.Round(_selectionRect.X * scaleX), 0, _screenBitmap.PixelWidth - 1);
            int py = Math.Clamp((int)Math.Round(_selectionRect.Y * scaleY), 0, _screenBitmap.PixelHeight - 1);
            int pw = Math.Clamp((int)Math.Round(_selectionRect.Width * scaleX), 1, _screenBitmap.PixelWidth - px);
            int ph = Math.Clamp((int)Math.Round(_selectionRect.Height * scaleY), 1, _screenBitmap.PixelHeight - py);

            var cropped = new CroppedBitmap(_screenBitmap, new Int32Rect(px, py, pw, ph));
            cropped.Freeze();
            Complete(cropped);
        }
        else
        {
            Complete(null);
        }
    }

    private void Complete(BitmapSource? result)
    {
        if (_finished)
            return;
        _finished = true;
        _onCompleted(result);
    }

    private void UpdateSelectionVisuals(System.Windows.Point current)
    {
        double cx = Math.Clamp(current.X, 0, RootCanvas.ActualWidth);
        double cy = Math.Clamp(current.Y, 0, RootCanvas.ActualHeight);

        double x = Math.Min(_startPoint.X, cx);
        double y = Math.Min(_startPoint.Y, cy);
        double w = Math.Abs(cx - _startPoint.X);
        double h = Math.Abs(cy - _startPoint.Y);

        _selectionRect = new Rect(x, y, w, h);
        SelectionRectGeom.Rect = _selectionRect;

        Canvas.SetLeft(SelectionBorder, x);
        Canvas.SetTop(SelectionBorder, y);
        SelectionBorder.Width = w;
        SelectionBorder.Height = h;

        double scaleX = RootCanvas.ActualWidth > 0 ? _screenBitmap.PixelWidth / RootCanvas.ActualWidth : 1.0;
        double scaleY = RootCanvas.ActualHeight > 0 ? _screenBitmap.PixelHeight / RootCanvas.ActualHeight : 1.0;
        SizeText.Text = $"{(int)Math.Round(w * scaleX)} × {(int)Math.Round(h * scaleY)}";

        double badgeY = y >= 32 ? y - 28 : y + h + 6;
        Canvas.SetLeft(SizeBadge, x);
        Canvas.SetTop(SizeBadge, badgeY);
    }
}
