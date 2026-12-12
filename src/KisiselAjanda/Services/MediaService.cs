using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using KisiselAjanda.Data;

namespace KisiselAjanda.Services;

public class MediaService
{
    private readonly AppPaths _paths;

    public MediaService(AppPaths paths)
    {
        _paths = paths;
    }

    public string? SaveClipboardImage()
    {
        if (!System.Windows.Clipboard.ContainsImage())
            return null;

        var image = System.Windows.Clipboard.GetImage();
        if (image == null) return null;

        _paths.EnsureDirectories();
        var fileName = $"img_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}.png";
        var fullPath = Path.Combine(_paths.MediaDirectory, fileName);

        using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(fs);
        }

        return $"Media/{fileName}";
    }

    public string? SaveImageFromFile(string sourceFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            return null;

        _paths.EnsureDirectories();
        var ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext)) ext = ".png";

        var fileName = $"img_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}{ext}";
        var fullPath = Path.Combine(_paths.MediaDirectory, fileName);
        File.Copy(sourceFilePath, fullPath, overwrite: true);
        return $"Media/{fileName}";
    }

    public string? SavePdfFromFile(string sourceFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            return null;

        _paths.EnsureDirectories();
        var fileName = $"pdf_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}.pdf";
        var fullPath = Path.Combine(_paths.MediaDirectory, fileName);
        File.Copy(sourceFilePath, fullPath, overwrite: true);
        return $"Media/{fileName}";
    }

    public string GetFormattedFileSize(string relativePath)
    {
        try
        {
            var fullPath = _paths.ResolveMediaPath(relativePath);
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
                return "Dosya bulunamadı";

            var len = new FileInfo(fullPath).Length;
            if (len < 1024) return $"{len} B";
            if (len < 1024 * 1024) return $"{len / 1024.0:0.0} KB";
            return $"{len / (1024.0 * 1024.0):0.00} MB";
        }
        catch
        {
            return "";
        }
    }

    public BitmapImage? LoadBitmap(string relativePath)
    {
        try
        {
            var fullPath = _paths.ResolveMediaPath(relativePath);
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
                return null;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
