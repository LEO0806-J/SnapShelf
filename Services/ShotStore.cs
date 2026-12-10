using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using SnapShelf.Models;

namespace SnapShelf.Services;

public sealed class ShotStore
{
    private const int MaxItems = 30;
    private readonly string _storageDir;

    public ObservableCollection<ShotItem> Items { get; } = new();
    public string? LastSuppressedHash { get; set; }

    public ShotStore()
    {
        _storageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnapShelf",
            "Shots");
        Directory.CreateDirectory(_storageDir);
        CleanupOldFiles();
    }

    public ShotItem? AddBitmap(BitmapSource source, bool checkSuppressed = false)
    {
        byte[] pngBytes = EncodePng(source);
        string hash = Convert.ToHexString(SHA256.HashData(pngBytes));

        if (checkSuppressed && string.Equals(hash, LastSuppressedHash, StringComparison.Ordinal))
        {
            LastSuppressedHash = null;
            return null;
        }

        // Avoid duplicate if the exact same image is already the most recent item
        if (Items.Count > 0 && string.Equals(Items[^1].ContentHash, hash, StringComparison.Ordinal))
        {
            return null;
        }

        string fileName = $"shot_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..4]}.png";
        string filePath = Path.Combine(_storageDir, fileName);
        File.WriteAllBytes(filePath, pngBytes);

        var thumb = CreateThumbnail(pngBytes, 440);
        var item = new ShotItem
        {
            FilePath = filePath,
            ContentHash = hash,
            Thumbnail = thumb,
            PixelWidth = source.PixelWidth,
            PixelHeight = source.PixelHeight,
            CapturedAt = DateTime.Now
        };

        Items.Add(item);

        while (Items.Count > MaxItems)
        {
            RemoveItem(Items[0]);
        }

        Reindex();
        return item;
    }

    public void RemoveItem(ShotItem item)
    {
        if (Items.Remove(item))
        {
            TryDeleteFile(item.FilePath);
            Reindex();
        }
    }

    public void Clear()
    {
        var paths = Items.Select(i => i.FilePath).ToList();
        Items.Clear();
        foreach (var path in paths)
        {
            TryDeleteFile(path);
        }
    }

    public BitmapImage? LoadFullImage(ShotItem item)
    {
        if (!File.Exists(item.FilePath))
            return null;

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.UriSource = new Uri(item.FilePath, UriKind.Absolute);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private void Reindex()
    {
        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].Index = i + 1;
        }
    }

    private static byte[] EncodePng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static BitmapImage CreateThumbnail(byte[] pngBytes, int decodeWidth)
    {
        using var ms = new MemoryStream(pngBytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = decodeWidth;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private void CleanupOldFiles()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_storageDir, "shot_*.png"))
            {
                TryDeleteFile(file);
            }
        }
        catch
        {
            // Ignore cleanup errors on startup
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // File may still be in use by a drop target
        }
    }
}
