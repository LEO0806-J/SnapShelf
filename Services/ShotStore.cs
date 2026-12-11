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
    public string? ActiveDragFilePath { get; set; }

    public ShotStore()
    {
        _storageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnapShelf",
            "Shots");
        Directory.CreateDirectory(_storageDir);
        CleanupOldFiles();
    }

    public async Task<ShotItem?> AddBitmapAsync(BitmapSource source, bool checkSuppressed = false)
    {
        // Ensure the BitmapSource is frozen before handing off to a background thread
        BitmapSource frozenSource = source.IsFrozen ? source : (BitmapSource)source.GetAsFrozen();
        int pixelWidth = frozenSource.PixelWidth;
        int pixelHeight = frozenSource.PixelHeight;
        string? suppressed = checkSuppressed ? LastSuppressedHash : null;
        string? latestHash = Items.Count > 0 ? Items[^1].ContentHash : null;

        var prepared = await Task.Run(() =>
        {
            byte[] pngBytes = EncodePng(frozenSource);
            string hash = Convert.ToHexString(SHA256.HashData(pngBytes));

            if (checkSuppressed && string.Equals(hash, suppressed, StringComparison.Ordinal))
                return (Suppressed: true, Item: (ShotItem?)null);

            if (string.Equals(latestHash, hash, StringComparison.Ordinal))
                return (Suppressed: false, Item: (ShotItem?)null);

            string fileName = $"shot_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..8]}.png";
            string filePath = Path.Combine(_storageDir, fileName);
            File.WriteAllBytes(filePath, pngBytes);

            var thumb = CreateThumbnail(pngBytes, 440);
            var item = new ShotItem
            {
                FilePath = filePath,
                ContentHash = hash,
                Thumbnail = thumb,
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
                CapturedAt = DateTime.Now
            };
            return (Suppressed: false, Item: (ShotItem?)item);
        });

        if (prepared.Suppressed)
        {
            LastSuppressedHash = null;
            return null;
        }

        if (prepared.Item == null)
            return null;

        // Re-check consecutive duplicate on UI thread in case two captures raced
        if (Items.Count > 0 && string.Equals(Items[^1].ContentHash, prepared.Item.ContentHash, StringComparison.Ordinal))
        {
            TryDeleteFile(prepared.Item.FilePath);
            return null;
        }

        Items.Add(prepared.Item);

        while (Items.Count > MaxItems)
        {
            var oldest = Items.FirstOrDefault(i => !string.Equals(i.FilePath, ActiveDragFilePath, StringComparison.Ordinal));
            if (oldest == null)
                break;
            RemoveItem(oldest);
        }

        Reindex();
        return prepared.Item;
    }

    public void RemoveItem(ShotItem item)
    {
        if (string.Equals(item.FilePath, ActiveDragFilePath, StringComparison.Ordinal))
            return;

        if (Items.Remove(item))
        {
            TryDeleteFile(item.FilePath);
            Reindex();
        }
    }

    public void Clear()
    {
        var removable = Items
            .Where(i => !string.Equals(i.FilePath, ActiveDragFilePath, StringComparison.Ordinal))
            .ToList();

        foreach (var item in removable)
        {
            Items.Remove(item);
            TryDeleteFile(item.FilePath);
        }

        Reindex();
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
            Items[i].Index = i + 1;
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
                TryDeleteFile(file);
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
