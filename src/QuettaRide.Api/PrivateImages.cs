using SkiaSharp;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

internal static class PrivateImages
{
    public static async Task Store(Stream input,string path,bool portrait,CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        buffer.Position = 0;
        using var codec = SKCodec.Create(buffer) ?? throw new RuleError("Unsupported image.", 400);
        int width = codec.Info.Width, height = codec.Info.Height;
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png) ||
            width < 1 || height < 1 || (long)width * height > 20_000_000)
            throw new RuleError("Choose a JPEG or PNG under 20 megapixels.", 400);

        using var pixels = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success)
            throw new RuleError("Damaged image.", 400);
        var origin = codec.EncodedOrigin;
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int orientedWidth = swap ? height : width, orientedHeight = swap ? width : height;
        double scale = Math.Min(1, (portrait ? 320d : 2000d) / Math.Max(width, height));
        int outputWidth = Math.Max(1, (int)Math.Round(orientedWidth * scale));
        int outputHeight = Math.Max(1, (int)Math.Round(orientedHeight * scale));
        using var resized = new SKBitmap(outputWidth, outputHeight);
        using (var canvas = new SKCanvas(resized))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale((float)outputWidth / orientedWidth, (float)outputHeight / orientedHeight);
            var transform = Orientation(origin, width, height);
            canvas.Concat(ref transform);
            using var source = SKImage.FromBitmap(pixels);
            canvas.DrawImage(source, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        }
        using var result = SKImage.FromBitmap(resized);
        using var encoded = result.Encode(SKEncodedImageFormat.Jpeg, 85);
        using var jpeg = encoded.AsStream();
        await using var output = File.Create(path);
        await jpeg.CopyToAsync(output, ct);
    }

    private static SKMatrix Orientation(SKEncodedOrigin origin, int width, int height)
    {
        // Map EXIF orientations into the positive quadrant before scaling.
        (int a, int b, int x, int c, int d, int y) = origin switch
        {
            SKEncodedOrigin.TopRight    => (-1,  0, width,   0,  1, 0),
            SKEncodedOrigin.BottomRight => (-1,  0, width,   0, -1, height),
            SKEncodedOrigin.BottomLeft  => ( 1,  0, 0,       0, -1, height),
            SKEncodedOrigin.LeftTop     => ( 0,  1, 0,       1,  0, 0),
            SKEncodedOrigin.RightTop    => ( 0, -1, height,  1,  0, 0),
            SKEncodedOrigin.RightBottom => ( 0, -1, height, -1,  0, width),
            SKEncodedOrigin.LeftBottom  => ( 0,  1, 0,      -1,  0, width),
            _                           => ( 1,  0, 0,       0,  1, 0)
        };
        return new SKMatrix(a, b, x, c, d, y, 0, 0, 1);
    }

    public static async Task Retire(RideDb db,DateTime cutoff,CancellationToken ct)
    {
        // Preserve the current submission for each type while staff need it for approval.
        await db.Set<Document>().Where(d=>d.Created<cutoff&&
            (d.Status=="Rejected"||db.Set<Document>().Any(n=>n.RiderId==d.RiderId&&n.Kind==d.Kind&&n.Created>d.Created)))
            .ExecuteDeleteAsync(ct);
    }

    public static async Task CollectOrphans(RideDb db,string root,DateTime cutoff,CancellationToken ct)
    {
        string dir=Path.Combine(root,"documents");
        if(!Directory.Exists(dir))return;
        foreach(var path in Directory.EnumerateFiles(dir)){
            string key=Path.GetFileName(path);
            if(Guid.TryParseExact(key,"N",out _)&&File.GetLastWriteTimeUtc(path)<cutoff&&
               !await db.Set<Document>().AnyAsync(d=>d.FileKey==key,ct))File.Delete(path);
        }
    }
}
