using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AppSupport;

namespace LimitsMeter.App;

/// <summary>
/// A picture for the message to the developer. It is always drawn anew: that makes it small enough
/// and leaves out everything a file may tell besides the picture, such as the place and the camera.
/// </summary>
internal static class Picture
{
    private const int Longest = 2560;
    private const long MostPixels = 200_000_000, MostBytes = 100_000_000;

    /// <summary>PNG or JPEG ready to be sent, or null when this is not a picture that can be read.</summary>
    public static byte[]? FromFile(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > MostBytes) return null;
            var decoder = BitmapDecoder.Create(file, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > MostPixels) return null;
            return Encode(Upright(frame), photo: decoder is not PngBitmapDecoder);
        }
        catch (Exception error) when (Unreadable(error)) { return null; }
    }

    public static bool InClipboard()
    {
        try { return Clipboard.ContainsImage(); }
        catch (ExternalException) { return false; } // Another program holds it.
    }

    public static byte[]? FromClipboard()
    {
        // Screenshots often come with an empty alpha channel, so it is dropped: otherwise the picture would be invisible.
        try { return Clipboard.GetImage() is { } image ? Encode(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0), photo: false) : null; }
        catch (Exception error) when (error is ExternalException || Unreadable(error)) { return null; }
    }

    /// <summary>Decoded from the very bytes that will be sent.</summary>
    public static BitmapSource Show(byte[] picture, int width = 0)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = new MemoryStream(picture);
        image.EndInit();
        image.Freeze();
        return image;
    }

    internal static byte[] Encode(BitmapSource image, bool photo)
    {
        image = Fit(image, Longest);
        if (!photo && Write(new PngBitmapEncoder(), image) is { } exact && exact.Length <= Feedback.MaxPicture) return exact;
        for (var side = Longest; ; side = side * 3 / 4)
        {
            var solid = OnWhite(Fit(image, side));
            foreach (var quality in new[] { 90, 75 })
                if (Write(new JpegBitmapEncoder { QualityLevel = quality }, solid) is { } small && small.Length <= Feedback.MaxPicture) return small;
        }
    }

    private static byte[] Write(BitmapEncoder encoder, BitmapSource image)
    {
        encoder.Frames.Add(BitmapFrame.Create(image, null, null, null)); // Without thumbnail, metadata and color profile.
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return memory.ToArray();
    }

    private static BitmapSource Fit(BitmapSource image, int side)
    {
        var scale = (double)side / Math.Max(image.PixelWidth, image.PixelHeight);
        return scale >= 1 ? image : new TransformedBitmap(image, new ScaleTransform(scale, scale));
    }

    /// <summary>JPEG knows no transparency and would make it black.</summary>
    private static BitmapSource OnWhite(BitmapSource image)
    {
        var area = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
        var drawing = new DrawingVisual();
        using (var canvas = drawing.RenderOpen())
        {
            canvas.DrawRectangle(Brushes.White, null, area);
            canvas.DrawImage(image, area);
        }
        var result = new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(drawing);
        return new FormatConvertedBitmap(result, PixelFormats.Bgr24, null, 0);
    }

    /// <summary>A phone writes how it was held into the metadata, and they are left out.</summary>
    private static BitmapSource Upright(BitmapFrame frame)
    {
        object? held = null;
        try
        {
            var metadata = frame.Metadata as BitmapMetadata;
            foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                if (held == null && metadata?.ContainsQuery(query) == true) held = metadata.GetQuery(query);
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException or IOException or COMException) { }
        var (angle, mirrored) = held is ushort value ? value switch
        {
            2 => (0, true), 3 => (180, false), 4 => (180, true), 5 => (270, true), 6 => (90, false), 7 => (90, true), 8 => (270, false), _ => (0, false),
        } : (0, false);
        if (angle == 0 && !mirrored) return frame;
        var turn = new TransformGroup();
        if (mirrored) turn.Children.Add(new ScaleTransform(-1, 1));
        turn.Children.Add(new RotateTransform(angle));
        return new TransformedBitmap(frame, turn);
    }

    private static bool Unreadable(Exception error) => error is IOException or UnauthorizedAccessException or NotSupportedException
        or FileFormatException or COMException or OverflowException or ArgumentException or InvalidOperationException or OutOfMemoryException;
}
