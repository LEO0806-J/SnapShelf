using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace SnapShelf;

public partial class CaptureOverlayWindow : Window
{
    private readonly BitmapSource _screenBitmap;
    private bool _isDragging;
    private System.Windows.Point _startPoint;
    private Rect _selectionRect;

    public BitmapSource? CapturedBitmap { get; private set; }

    public CaptureOverlayWindow()
    {
        InitializeComponent();

        _screenBitmap = CaptureVirtualScreen();
        ScreenImage.Source = _screenBitmap;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        Loaded += (_, _) =>
        {
            FullRectGeom.Rect = new Rect(0, 0, RootCanvas.ActualWidth, RootCanvas.ActualHeight);

            // Center hint banner on primary monitor
            double primaryCenterX = (SystemParameters.PrimaryScreenWidth / 2.0) - SystemParameters.VirtualScreenLeft;
            HintBanner.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(HintBanner, primaryCenterX - HintBanner.DesiredSize.Width / 2.0);
            Canvas.SetTop(HintBanner, 28 - SystemParameters.VirtualScreenTop);

            Activate();
            Focus();
        };
    }

    private static BitmapSource CaptureVirtualScreen()
    {
        var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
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
        {
            DialogResult = false;
            Close();
        }
    }

    private void RootCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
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

        if (_selectionRect.Width >= 4 && _selectionRect.Height >= 4 && RootCanvas.ActualWidth > 0 && RootCanvas.ActualHeight > 0)
        {
            double scaleX = _screenBitmap.PixelWidth / RootCanvas.ActualWidth;
            double scaleY = _screenBitmap.PixelHeight / RootCanvas.ActualHeight;

            int px = Math.Clamp((int)Math.Round(_selectionRect.X * scaleX), 0, _screenBitmap.PixelWidth - 1);
            int py = Math.Clamp((int)Math.Round(_selectionRect.Y * scaleY), 0, _screenBitmap.PixelHeight - 1);
            int pw = Math.Clamp((int)Math.Round(_selectionRect.Width * scaleX), 1, _screenBitmap.PixelWidth - px);
            int ph = Math.Clamp((int)Math.Round(_selectionRect.Height * scaleY), 1, _screenBitmap.PixelHeight - py);

            var cropped = new CroppedBitmap(_screenBitmap, new Int32Rect(px, py, pw, ph));
            cropped.Freeze();
            CapturedBitmap = cropped;
            DialogResult = true;
        }
        else
        {
            DialogResult = false;
        }

        Close();
    }

    private void UpdateSelectionVisuals(System.Windows.Point current)
    {
        double x = Math.Min(_startPoint.X, current.X);
        double y = Math.Min(_startPoint.Y, current.Y);
        double w = Math.Abs(current.X - _startPoint.X);
        double h = Math.Abs(current.Y - _startPoint.Y);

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
