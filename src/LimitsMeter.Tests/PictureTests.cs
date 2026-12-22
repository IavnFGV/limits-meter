using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AppSupport;
using LimitsMeter.App;

namespace LimitsMeter.Tests;

[Collection("windows")]
public sealed class PictureTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("limits-pictures-").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    private static BitmapSource Paint(int width, int height, bool noise = false)
    {
        var pixels = new byte[width * height * 4];
        if (noise) new Random(1).NextBytes(pixels);
        else
            for (var i = 0; i < pixels.Length; i += 4) (pixels[i + 2], pixels[i + 3]) = (i / 4 % width < width / 2 ? (byte)255 : (byte)0, 255); // Red on the left, black on the right.
        return BitmapSource.Create(width, height, 96, 96, noise ? PixelFormats.Bgr32 : PixelFormats.Bgra32, null, pixels, width * 4);
    }

    private string Save(BitmapEncoder encoder, BitmapSource image, string name, BitmapMetadata? metadata = null)
    {
        encoder.Frames.Add(BitmapFrame.Create(image, null, metadata, null));
        var path = Path.Combine(folder, name);
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    [Fact]
    public void A_screenshot_stays_exact_and_a_huge_one_becomes_smaller()
    {
        var exact = Picture.FromFile(Save(new PngBitmapEncoder(), Paint(640, 480), "a.png"))!;
        Assert.Equal((0x89, 640), (exact[0], Picture.Show(exact).PixelWidth));
        var huge = Picture.Encode(Paint(4000, 2000, noise: true), photo: false); // Noise does not compress: no PNG of 5 MB can hold it.
        Assert.Equal(0xFF, huge[0]);
        Assert.True(huge.Length <= Feedback.MaxPicture);
        Assert.InRange(Picture.Show(huge).PixelWidth, 500, 2560);
    }

    [Fact]
    public void A_photo_loses_its_metadata_but_not_its_position()
    {
        var metadata = new BitmapMetadata("jpg") { CameraModel = "SecretCamera" };
        metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)6); // Held sideways: to be turned right by 90 degrees.
        var path = Save(new JpegBitmapEncoder(), Paint(400, 200), "Иван дома.jpg", metadata);
        Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf("SecretCamera"u8) > 0);
        var sent = Picture.FromFile(path)!;
        Assert.Equal(-1, sent.AsSpan().IndexOf("SecretCamera"u8));
        Assert.Equal(-1, sent.AsSpan().IndexOf("Exif"u8));
        var shown = Picture.Show(sent);
        Assert.Equal((200, 400), (shown.PixelWidth, shown.PixelHeight));
        var dot = new byte[4];
        new FormatConvertedBitmap(shown, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(100, 50, 1, 1), dot, 4, 0);
        Assert.True(dot[2] > 200); // What was on the left is now on top.
    }

    [Fact]
    public void Something_else_is_not_a_picture()
    {
        var path = Path.Combine(folder, "x.png");
        File.WriteAllText(path, "not a picture");
        Assert.Null(Picture.FromFile(path));
        Assert.Null(Picture.FromFile(Path.Combine(folder, "missing.png")));
    }

    [Fact]
    public void The_message_page_sends_pictures_without_text_and_clears_them()
    {
        Exception? error = null;
        Application? styles = null;
        var sta = new Thread(() =>
        {
            try
            {
                // The page takes its styles from the application, and there can be only one in a process.
                styles = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var theme in new[] { "Dark", "Styles" })
                    styles.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/LimitsMeter;component/Themes/{theme}.xaml") });
                var app = new AppInfo("limits-meter", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, 5), null);
                var page = new FeedbackPage();
                page.Use(new Feedback(app, new Journal(app), null)); // Can only be saved, like a build made by hand.
                var send = (Button)page.FindName("SendButton");
                var thumbnails = (Panel)page.FindName("Thumbnails");
                Assert.False(send.IsEnabled);
                var picture = Picture.Encode(Paint(300, 200), photo: false);
                page.Add([picture, null]);
                Assert.True(send.IsEnabled);
                Assert.Equal(Visibility.Visible, ((UIElement)page.FindName("PictureProblem")).Visibility);
                page.Add([picture, picture, picture, picture, picture]);
                Assert.Equal(5, thumbnails.Children.Count);
                Assert.False(((Button)page.FindName("AttachButton")).IsEnabled);
                Click((Button)((Grid)thumbnails.Children[0]).Children[1]);
                Assert.Equal(4, thumbnails.Children.Count);
                Click((Button)page.FindName("PreviewButton"));
                Assert.Equal(4, ((Panel)page.FindName("PreviewPictures")).Children.Count);
                Assert.Contains("screenshots/04.png", ((TextBox)page.FindName("PreviewBox")).Text);
                Click(send);
                Assert.Equal(4, thumbnails.Children.Count); // Saved is not sent: the message stays.
                var saved = Assert.Single(Directory.GetFiles(Path.Combine(folder, "reports")));
                if (Environment.GetEnvironmentVariable("KEEP_REPORT") is { } copy) File.Copy(saved, copy, true);
            }
            catch (Exception caught) { error = caught; }
            finally
            {
                styles?.Resources.MergedDictionaries.Clear(); // Other tests open their windows on other threads.
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }

            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
