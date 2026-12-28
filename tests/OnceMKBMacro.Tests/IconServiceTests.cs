using System.IO;
using OnceMKBMacro.Services;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

namespace OnceMKBMacro.Tests;

public class IconServiceTests
{
    private static byte[] CreateSolidPngBytes(Drawing.Color color, int size = 64)
    {
        using var bmp = new Drawing.Bitmap(size, size, DrawingImaging.PixelFormat.Format32bppArgb);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.Clear(color);
        using var ms = new MemoryStream();
        bmp.Save(ms, DrawingImaging.ImageFormat.Png);
        return ms.ToArray();
    }

    public void ImportCustomIcon_NormalizesToCache_AndPersistsLocally()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Icons_{Guid.NewGuid():N}");
        var sourcePngPath = Path.Combine(tempDir, "source.png");

        try
        {
            Directory.CreateDirectory(tempDir);
            var rawBytes = CreateSolidPngBytes(Drawing.Color.CornflowerBlue, 200);
            File.WriteAllBytes(sourcePngPath, rawBytes);

            var cacheDir = Path.Combine(tempDir, "cache");
            var service = new IconService(cacheDir);
            var cachedFileName = service.ImportCustomIconFile(sourcePngPath);

            TestAssert.NotNull(cachedFileName);
            TestAssert.True(cachedFileName!.StartsWith("custom_", StringComparison.Ordinal));
            TestAssert.True(File.Exists(Path.Combine(cacheDir, cachedFileName)));

            var cachedBytes = service.TryReadCachedIconBytes(cachedFileName);
            TestAssert.NotNull(cachedBytes);
            using var ms = new MemoryStream(cachedBytes!);
            using var img = Drawing.Image.FromStream(ms);
            TestAssert.Equal(IconService.StandardIconSize, img.Width);
            TestAssert.Equal(IconService.StandardIconSize, img.Height);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void ComposeOverlay_DrawsPlatformOverlayInTopLeftCorner_AndCreatesCompactShareIcon()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Overlay_{Guid.NewGuid():N}");
        try
        {
            var service = new IconService(tempDir);
            var gameBytes = CreateSolidPngBytes(Drawing.Color.ForestGreen, 128);
            var platformBytes = CreateSolidPngBytes(Drawing.Color.OrangeRed, 64);

            var composed = service.ComposeOverlayPngBytes(gameBytes, platformBytes, 128);
            TestAssert.NotNull(composed);

            using var ms = new MemoryStream(composed!);
            using var bmp = new Drawing.Bitmap(ms);
            TestAssert.Equal(128, bmp.Width);
            TestAssert.Equal(128, bmp.Height);

            // Top-left area should reflect the orange-red platform overlay badge rather than pure green.
            var topLeftPixel = bmp.GetPixel(22, 22);
            TestAssert.True(topLeftPixel.R > topLeftPixel.G, $"Expected red/orange platform overlay at top-left, got R={topLeftPixel.R}, G={topLeftPixel.G}.");

            // Center/bottom-right must remain the main green game icon unobstructed.
            var centerPixel = bmp.GetPixel(90, 90);
            TestAssert.True(centerPixel.G > centerPixel.R, $"Expected green main icon in center/bottom-right, got R={centerPixel.R}, G={centerPixel.G}.");

            // Share icon downscales cleanly within maxBytes.
            var savedName = service.SavePngBytesToCache(gameBytes, "game");
            var shareBytes = service.CreateShareIconPngBytes(savedName, maxBytes: 24576);
            TestAssert.NotNull(shareBytes);
            TestAssert.True(shareBytes!.Length <= 24576);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
