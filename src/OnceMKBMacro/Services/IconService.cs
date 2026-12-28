using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OnceMKBMacro.Interop;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using DrawingImaging = System.Drawing.Imaging;

namespace OnceMKBMacro.Services;

/// <summary>
/// Extracts native application icons, downloads and caches online game icons locally,
/// imports custom user images, and composites platform overlay badges cleanly onto game icons.
/// </summary>
public sealed class IconService : IIconService
{
    public const int StandardIconSize = 128;
    private const int MaxDownloadBytes = 5 * 1024 * 1024;

    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, ImageSource> _displayCache = new(StringComparer.Ordinal);

    public string IconCacheDirectory { get; }

    public IconService(string? customCacheDirectory = null, HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;

        if (!string.IsNullOrWhiteSpace(customCacheDirectory))
        {
            IconCacheDirectory = customCacheDirectory;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            IconCacheDirectory = Path.Combine(appData, "Once MKB Macro", "icons");
        }
    }

    public string? EnsureNativeAppIconCached(string? executablePath, IntPtr windowHandle = default)
    {
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            var deterministicName = $"native_{ComputeHashHex(executablePath.ToLowerInvariant())}.png";
            var existingPath = GetSafeCachePath(deterministicName);
            if (existingPath is not null && File.Exists(existingPath))
            {
                return deterministicName;
            }
        }

        var pngBytes = ExtractNativeIconPngBytes(executablePath, windowHandle);
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return null;
        }

        var fileName = !string.IsNullOrWhiteSpace(executablePath)
            ? $"native_{ComputeHashHex(executablePath.ToLowerInvariant())}.png"
            : $"native_{ComputeHashHex(pngBytes)}.png";

        WriteCacheBytes(fileName, pngBytes);
        return fileName;
    }

    public string? ImportCustomIconFile(string sourceImagePath)
    {
        if (string.IsNullOrWhiteSpace(sourceImagePath) || !File.Exists(sourceImagePath))
        {
            return null;
        }

        try
        {
            var rawBytes = File.ReadAllBytes(sourceImagePath);
            var normalized = NormalizeImageBytesToPng(rawBytes, StandardIconSize);
            if (normalized is null || normalized.Length == 0)
            {
                return null;
            }

            var fileName = $"custom_{ComputeHashHex(normalized)}.png";
            WriteCacheBytes(fileName, normalized);
            return fileName;
        }
        catch
        {
            return null;
        }
    }

    public string? SavePngBytesToCache(byte[] pngBytes, string prefix = "embedded")
    {
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return null;
        }

        var normalized = NormalizeImageBytesToPng(pngBytes, StandardIconSize);
        if (normalized is null || normalized.Length == 0)
        {
            return null;
        }

        var safePrefix = string.IsNullOrWhiteSpace(prefix) ? "icon" : prefix.Trim().ToLowerInvariant();
        var fileName = $"{safePrefix}_{ComputeHashHex(normalized)}.png";
        WriteCacheBytes(fileName, normalized);
        return fileName;
    }

    public async Task<string?> DownloadAndCacheIconAsync(string imageUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !Uri.TryCreate(imageUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        var fileName = $"online_{ComputeHashHex(uri.AbsoluteUri)}.png";
        var cachedPath = GetSafeCachePath(fileName);
        if (cachedPath is not null && File.Exists(cachedPath))
        {
            return fileName;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength.HasValue && contentLength.Value > MaxDownloadBytes)
            {
                return null;
            }

            var rawBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (rawBytes.Length == 0 || rawBytes.Length > MaxDownloadBytes)
            {
                return null;
            }

            var normalized = NormalizeImageBytesToPng(rawBytes, StandardIconSize);
            if (normalized is null || normalized.Length == 0)
            {
                return null;
            }

            WriteCacheBytes(fileName, normalized);
            return fileName;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public byte[]? TryReadCachedIconBytes(string? cachedFileName)
    {
        var path = GetSafeCachePath(cachedFileName);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return File.ReadAllBytes(path);
        }
        catch
        {
            return null;
        }
    }

    public byte[]? ComposeOverlayPngBytes(byte[] mainIconPng, byte[] platformIconPng, int outputSize = StandardIconSize)
    {
        if (mainIconPng is null || mainIconPng.Length == 0)
        {
            return null;
        }

        if (platformIconPng is null || platformIconPng.Length == 0)
        {
            return NormalizeImageBytesToPng(mainIconPng, outputSize);
        }

        try
        {
            using var mainMs = new MemoryStream(mainIconPng);
            using var platformMs = new MemoryStream(platformIconPng);
            using var mainImage = Drawing.Image.FromStream(mainMs);
            using var platformImage = Drawing.Image.FromStream(platformMs);
            using var canvas = new Drawing.Bitmap(outputSize, outputSize, DrawingImaging.PixelFormat.Format32bppArgb);
            using var graphics = Drawing.Graphics.FromImage(canvas);

            graphics.Clear(Drawing.Color.Transparent);
            graphics.CompositingMode = Drawing2D.CompositingMode.SourceOver;
            graphics.CompositingQuality = Drawing2D.CompositingQuality.HighQuality;
            graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality;

            // Draw main game icon full-bleed inside a softly rounded clip or full square.
            DrawAspectFit(graphics, mainImage, new Drawing.RectangleF(0, 0, outputSize, outputSize));

            // Top-left platform overlay badge (~34% width/height ≈ 1/8 surface area so it stays crisp and unobstructed).
            var badgeSize = Math.Max(16f, outputSize * 0.34f);
            var inset = Math.Max(2f, outputSize * 0.03f);
            var badgeRect = new Drawing.RectangleF(inset, inset, badgeSize, badgeSize);
            var cornerRadius = Math.Max(3f, badgeSize * 0.22f);

            using (var path = CreateRoundedRectPath(badgeRect, cornerRadius))
            using (var bgBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(236, 17, 20, 27)))
            using (var borderPen = new Drawing.Pen(Drawing.Color.FromArgb(220, 100, 116, 139), Math.Max(1f, outputSize / 80f)))
            {
                graphics.FillPath(bgBrush, path);
                graphics.DrawPath(borderPen, path);
            }

            var innerPad = Math.Max(2f, badgeSize * 0.14f);
            var iconRect = new Drawing.RectangleF(
                badgeRect.X + innerPad,
                badgeRect.Y + innerPad,
                badgeRect.Width - (innerPad * 2f),
                badgeRect.Height - (innerPad * 2f));
            DrawAspectFit(graphics, platformImage, iconRect);

            using var outMs = new MemoryStream();
            canvas.Save(outMs, DrawingImaging.ImageFormat.Png);
            return outMs.ToArray();
        }
        catch
        {
            return NormalizeImageBytesToPng(mainIconPng, outputSize);
        }
    }

    public byte[]? CreateShareIconPngBytes(string? cachedFileName, int maxBytes = 24576)
    {
        var raw = TryReadCachedIconBytes(cachedFileName);
        if (raw is null || raw.Length == 0)
        {
            return null;
        }

        var size48 = NormalizeImageBytesToPng(raw, 48);
        if (size48 is not null && size48.Length <= maxBytes)
        {
            return size48;
        }

        var size32 = NormalizeImageBytesToPng(raw, 32);
        if (size32 is not null && size32.Length <= maxBytes)
        {
            return size32;
        }

        return null;
    }

    public ImageSource? LoadDisplayIcon(
        string? gameIconFileName,
        string? platformIconFileName,
        bool usePlatformOverlay)
    {
        var effectiveMain = !string.IsNullOrWhiteSpace(gameIconFileName)
            ? gameIconFileName
            : platformIconFileName;

        if (string.IsNullOrWhiteSpace(effectiveMain))
        {
            return null;
        }

        var applyOverlay = usePlatformOverlay &&
                           !string.IsNullOrWhiteSpace(gameIconFileName) &&
                           !string.IsNullOrWhiteSpace(platformIconFileName) &&
                           !string.Equals(gameIconFileName, platformIconFileName, StringComparison.OrdinalIgnoreCase);

        var cacheKey = $"{effectiveMain}|{(applyOverlay ? platformIconFileName : string.Empty)}|{applyOverlay}";
        if (_displayCache.TryGetValue(cacheKey, out var cachedImage))
        {
            return cachedImage;
        }

        var mainBytes = TryReadCachedIconBytes(effectiveMain);
        if (mainBytes is null || mainBytes.Length == 0)
        {
            return null;
        }

        byte[]? displayBytes = mainBytes;
        if (applyOverlay)
        {
            var platformBytes = TryReadCachedIconBytes(platformIconFileName);
            if (platformBytes is { Length: > 0 })
            {
                displayBytes = ComposeOverlayPngBytes(mainBytes, platformBytes, StandardIconSize) ?? mainBytes;
            }
        }

        var imageSource = LoadIconFromBytes(displayBytes);
        if (imageSource is not null)
        {
            _displayCache.TryAdd(cacheKey, imageSource);
        }

        return imageSource;
    }

    public ImageSource? LoadIconFromBytes(byte[]? pngBytes)
    {
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return null;
        }

        try
        {
            using var ms = new MemoryStream(pngBytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? ExtractNativeIconPngBytes(string? executablePath, IntPtr windowHandle)
    {
        if (!string.IsNullOrWhiteSpace(executablePath) && File.Exists(executablePath))
        {
            var icons = new IntPtr[1];
            var ids = new uint[1];
            var extracted = NativeMethods.PrivateExtractIconsW(executablePath, 0, 64, 64, icons, ids, 1, 0);
            if (extracted > 0 && icons[0] != IntPtr.Zero)
            {
                try
                {
                    var png = IconHandleToPngBytes(icons[0]);
                    if (png is not null)
                    {
                        return png;
                    }
                }
                finally
                {
                    _ = NativeMethods.DestroyIcon(icons[0]);
                }
            }

            var shfi = new NativeMethods.SHFILEINFOW();
            var res = NativeMethods.SHGetFileInfoW(
                executablePath,
                0,
                ref shfi,
                (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.SHFILEINFOW>(),
                NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
            if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
            {
                try
                {
                    var png = IconHandleToPngBytes(shfi.hIcon);
                    if (png is not null)
                    {
                        return png;
                    }
                }
                finally
                {
                    _ = NativeMethods.DestroyIcon(shfi.hIcon);
                }
            }

            try
            {
                using var associated = Drawing.Icon.ExtractAssociatedIcon(executablePath);
                if (associated is not null)
                {
                    using var bmp = associated.ToBitmap();
                    var png = NormalizeDrawingBitmapToPng(bmp, StandardIconSize);
                    if (png is not null)
                    {
                        return png;
                    }
                }
            }
            catch
            {
                // Continue to window handle icon fallback.
            }
        }

        if (windowHandle != IntPtr.Zero)
        {
            var iconHandle = QueryWindowIconHandle(windowHandle);
            if (iconHandle != IntPtr.Zero)
            {
                var png = IconHandleToPngBytes(iconHandle);
                if (png is not null)
                {
                    return png;
                }
            }
        }

        return null;
    }

    private static IntPtr QueryWindowIconHandle(IntPtr hWnd)
    {
        foreach (var iconKind in new[] { NativeMethods.ICON_BIG, NativeMethods.ICON_SMALL2, NativeMethods.ICON_SMALL })
        {
            var sent = NativeMethods.SendMessageTimeoutW(
                hWnd,
                NativeMethods.WM_GETICON,
                iconKind,
                IntPtr.Zero,
                NativeMethods.SMTO_ABORTIFHUNG,
                150,
                out var result);
            if (sent != IntPtr.Zero && result != IntPtr.Zero)
            {
                return result;
            }
        }

        var classIcon = NativeMethods.GetClassLongPtrSafe(hWnd, NativeMethods.GCLP_HICON);
        if (classIcon != IntPtr.Zero)
        {
            return classIcon;
        }

        return NativeMethods.GetClassLongPtrSafe(hWnd, NativeMethods.GCLP_HICONSM);
    }

    private static byte[]? IconHandleToPngBytes(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            using var icon = Drawing.Icon.FromHandle(hIcon);
            using var bmp = icon.ToBitmap();
            return NormalizeDrawingBitmapToPng(bmp, StandardIconSize);
        }
        catch
        {
            return null;
        }
    }

    public static byte[]? NormalizeImageBytesToPng(byte[] rawBytes, int outputSize = StandardIconSize)
    {
        if (rawBytes is null || rawBytes.Length == 0)
        {
            return null;
        }

        try
        {
            using var ms = new MemoryStream(rawBytes);
            using var img = Drawing.Image.FromStream(ms);
            return NormalizeDrawingBitmapToPng(img, outputSize);
        }
        catch
        {
            // Fallback to WPF BitmapDecoder (supports ICO frames and some formats GDI+ skips).
            try
            {
                using var ms = new MemoryStream(rawBytes);
                var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault();
                if (frame is null)
                {
                    return null;
                }

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using var pngStream = new MemoryStream();
                encoder.Save(pngStream);
                pngStream.Position = 0;

                using var img = Drawing.Image.FromStream(pngStream);
                return NormalizeDrawingBitmapToPng(img, outputSize);
            }
            catch
            {
                return null;
            }
        }
    }

    private static byte[]? NormalizeDrawingBitmapToPng(Drawing.Image source, int outputSize)
    {
        try
        {
            using var canvas = new Drawing.Bitmap(outputSize, outputSize, DrawingImaging.PixelFormat.Format32bppArgb);
            using var graphics = Drawing.Graphics.FromImage(canvas);
            graphics.Clear(Drawing.Color.Transparent);
            graphics.CompositingMode = Drawing2D.CompositingMode.SourceOver;
            graphics.CompositingQuality = Drawing2D.CompositingQuality.HighQuality;
            graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality;

            DrawAspectFit(graphics, source, new Drawing.RectangleF(0, 0, outputSize, outputSize));

            using var outMs = new MemoryStream();
            canvas.Save(outMs, DrawingImaging.ImageFormat.Png);
            return outMs.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static void DrawAspectFit(Drawing.Graphics graphics, Drawing.Image image, Drawing.RectangleF targetBounds)
    {
        if (image.Width <= 0 || image.Height <= 0)
        {
            return;
        }

        var scale = Math.Min(targetBounds.Width / image.Width, targetBounds.Height / image.Height);
        var drawWidth = image.Width * scale;
        var drawHeight = image.Height * scale;
        var drawX = targetBounds.X + (targetBounds.Width - drawWidth) / 2f;
        var drawY = targetBounds.Y + (targetBounds.Height - drawHeight) / 2f;

        graphics.DrawImage(image, new Drawing.RectangleF(drawX, drawY, drawWidth, drawHeight));
    }

    private static Drawing2D.GraphicsPath CreateRoundedRectPath(Drawing.RectangleF rect, float radius)
    {
        var diameter = radius * 2f;
        var path = new Drawing2D.GraphicsPath();
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private string? GetSafeCachePath(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var safeName = Path.GetFileName(fileName.Trim());
        return string.IsNullOrWhiteSpace(safeName)
            ? null
            : Path.Combine(IconCacheDirectory, safeName);
    }

    private void WriteCacheBytes(string fileName, byte[] bytes)
    {
        Directory.CreateDirectory(IconCacheDirectory);
        var path = GetSafeCachePath(fileName);
        if (path is null)
        {
            return;
        }

        var tmpPath = path + ".tmp";
        File.WriteAllBytes(tmpPath, bytes);
        File.Move(tmpPath, path, overwrite: true);
    }

    private static string ComputeHashHex(string text)
        => ComputeHashHex(Encoding.UTF8.GetBytes(text));

    private static string ComputeHashHex(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }
}
