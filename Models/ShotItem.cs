using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace SnapShelf.Models;

public sealed class ShotItem : INotifyPropertyChanged
{
    private int _index;

    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public string FilePath { get; init; } = string.Empty;
    public string ContentHash { get; init; } = string.Empty;
    public BitmapImage Thumbnail { get; init; } = null!;
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public DateTime CapturedAt { get; init; } = DateTime.Now;

    public int Index
    {
        get => _index;
        set
        {
            if (_index != value)
            {
                _index = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(MetaText));
            }
        }
    }

    public string MetaText => $"#{Index}  ·  {PixelWidth}×{PixelHeight}  ·  {CapturedAt:HH:mm:ss}";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
