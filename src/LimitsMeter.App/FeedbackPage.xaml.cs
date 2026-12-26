using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AppSupport;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>A message to the developer. What is shown before sending is exactly what is sent.</summary>
public partial class FeedbackPage : UserControl
{
    private readonly List<byte[]> pictures = [];
    private Feedback? feedback;
    private byte[]? report; // Built once for the current text, so a repeated attempt is recognised by the server.
    private string? file;
    private bool tooBig;

    public FeedbackPage() => InitializeComponent();

    public void Use(Feedback value)
    {
        feedback = value;
        MessageBox.MaxLength = Feedback.MaxText;
        Draw();
    }

    /// <summary>Opens with the first words written. What the user has written already stays.</summary>
    internal void Problem(string words)
    {
        ShowForm();
        ProblemChoice.IsChecked = true;
        if (string.IsNullOrWhiteSpace(MessageBox.Text)) MessageBox.Text = words + "\n";
        MessageBox.CaretIndex = MessageBox.Text.Length;
    }

    private void Draw()
    {
        if (feedback == null) return; // Still being created from XAML.
        var preview = PreviewPane.Visibility == Visibility.Visible;
        AutomationProperties.SetName(MessageBox, ProblemChoice.IsChecked == true ? "Что случилось" : "Что предлагаете");
        KindPanel.Visibility = Details.Visibility = preview ? Visibility.Collapsed : Visibility.Visible; // All the room to what is being checked.
        PreviewButton.Content = preview ? "Вернуться к сообщению" : "Посмотреть, что уйдёт";
        SendButton.Content = !Form.IsEnabled ? "Отправляем…" : feedback.CanSend ? "Отправить" : "Сохранить в файл";
        SendButton.ToolTip = feedback.CanSend ? null : "Эта сборка сделана вручную, отправка в ней не подключена";
        SendButton.IsEnabled = (pictures.Count > 0 || !string.IsNullOrWhiteSpace(MessageBox.Text)) && !tooBig;
        AttachButton.IsEnabled = pictures.Count < Feedback.MaxPictures;
        AttachHint.Text = pictures.Count < Feedback.MaxPictures ? "или Ctrl+V" : $"Больше {Feedback.MaxPictures} не поместится";
    }

    private void FitForm(object sender, SizeChangedEventArgs e) =>
        Form.Height = Math.Max(FormScroll.ActualHeight, KindPanel.ActualHeight + BottomPanel.ActualHeight + 90);

    private void Edited(object sender, RoutedEventArgs e)
    {
        (report, file) = (null, null);
        if (feedback != null) ShowMessage();
    }

    private void ShowMessage()
    {
        PreviewPane.Visibility = Visibility.Collapsed;
        MessageBox.Visibility = Visibility.Visible;
        Draw();
    }

    private byte[] Report() => report ??= feedback!.Build(ProblemChoice.IsChecked == true, MessageBox.Text, ContactBox.Text, pictures);

    private void Attach(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Скриншот для разработчика", Filter = "Картинки|*.png;*.jpg;*.jpeg;*.webp", Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Add([.. dialog.FileNames.Select(Picture.FromFile)]);
    }

    /// <summary>Text goes the usual way, also when a picture lies in the clipboard beside it.</summary>
    private void CanPaste(object sender, CanExecuteRoutedEventArgs e)
    {
        if (!Form.IsVisible || !Form.IsEnabled || !HasOnlyPicture()) return;
        (e.CanExecute, e.Handled) = (true, true);
    }

    private void Paste(object sender, ExecutedRoutedEventArgs e)
    {
        if (!HasOnlyPicture()) return;
        e.Handled = true;
        Add([Picture.FromClipboard()]);
    }

    private static bool HasOnlyPicture()
    {
        try { return Picture.InClipboard() && !Clipboard.ContainsText(); }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }

    /// <param name="added">Null stands for a picture that could not be read.</param>
    internal void Add(IReadOnlyList<byte[]?> added)
    {
        var read = added.OfType<byte[]>().ToArray();
        var free = Feedback.MaxPictures - pictures.Count;
        pictures.AddRange(read.Take(free));
        ShowPictures(read.Length < added.Count ? "Не удалось открыть картинку. Подойдут PNG, JPEG и WebP."
            : read.Length > free ? $"Можно приложить не больше {Feedback.MaxPictures} скриншотов, лишние не добавлены." : null);
    }

    private void ShowPictures(string? problem = null)
    {
        (report, file) = (null, null);
        tooBig = pictures.Count > 0 && feedback!.CanSend && !Feedback.Fits(Report());
        if (tooBig) problem = "Вместе со скриншотами отчёт больше 20 МБ. Уберите один из них.";
        PictureProblem.Text = problem ?? "";
        PictureProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        PicturePanel.Visibility = pictures.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Thumbnails.Children.Clear();
        for (var i = 0; i < pictures.Count; i++) Thumbnails.Children.Add(Thumbnail(pictures[i], i + 1));
        ShowMessage();
    }

    private Grid Thumbnail(byte[] picture, int number)
    {
        var look = new Button
        {
            Content = new Image { Source = Picture.Show(picture, 160), Width = 64, Height = 44, Stretch = Stretch.Uniform },
            Padding = new Thickness(3), ToolTip = "Посмотреть",
        };
        look.SetResourceReference(BackgroundProperty, "Line");
        look.Click += (_, _) => { if (PreviewPane.Visibility != Visibility.Visible) TogglePreview(this, new()); };
        AutomationProperties.SetName(look, $"Посмотреть скриншот {number}");
        var remove = new Button
        {
            Content = "✕", FontSize = 11, MinHeight = 0, Width = 22, Height = 22, Padding = new Thickness(0), ToolTip = "Убрать",
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        };
        remove.SetResourceReference(BackgroundProperty, "Surface");
        remove.Click += (_, _) => { pictures.RemoveAt(number - 1); ShowPictures(); AttachButton.Focus(); };
        AutomationProperties.SetName(remove, $"Убрать скриншот {number}");
        return new Grid { Margin = new Thickness(0, 0, 6, 6), Children = { look, remove } };
    }

    private void TogglePreview(object sender, RoutedEventArgs e)
    {
        var show = PreviewPane.Visibility != Visibility.Visible;
        PreviewPictures.Children.Clear();
        if (show)
        {
            PreviewBox.Text = Feedback.Describe(Report());
            foreach (var picture in pictures)
                PreviewPictures.Children.Add(new Image { Source = Picture.Show(picture), StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 0, 0, 8) });
            PreviewPane.ScrollToTop();
        }
        PreviewPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MessageBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Draw();
    }

    private async void Send(object sender, RoutedEventArgs e)
    {
        var sending = Report();
        if (!feedback!.CanSend)
        {
            file = null; // Earlier saved messages are the user's now.
            Keep(sending, "Сообщение сохранено. Передайте этот файл разработчику.");
            return;
        }
        if (!Feedback.Fits(sending))
        {
            ShowPictures();
            return;
        }
        Form.IsEnabled = false;
        Draw();
        file = Store(sending); // Closing the window while sending must not lose the message.
        try
        {
            await feedback.SendAsync(sending);
            Forget();
            Finish("Отправлено. Спасибо!", sent: true);
        }
        catch (SendException error)
        {
            Keep(sending, $"{error.Message} Сообщение сохранено в файл, его можно передать разработчику самому.");
        }
        finally
        {
            Form.IsEnabled = true;
            Draw();
        }
    }

    private void Keep(byte[] sending, string message)
    {
        file ??= Store(sending);
        Finish(file != null ? message : "Не удалось ни отправить, ни сохранить сообщение. Текст остался в форме.", sent: false);
    }

    private string? Store(byte[] sending)
    {
        Forget(); // The same message from the previous attempt.
        try { return feedback!.Save(sending); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private void Forget()
    {
        try { if (file != null) File.Delete(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // An extra copy does no harm.
        file = null;
    }

    private void Finish(string message, bool sent)
    {
        if (sent)
        {
            file = null;
            MessageBox.Clear();
            pictures.Clear();
            ShowPictures();
        }
        FinishedText.Text = message;
        FinishedText.SetResourceReference(TextBlock.ForegroundProperty, !sent && file == null ? "Warning" : "Ink");
        AgainButton.Content = sent ? "Написать ещё" : "Вернуться к сообщению";
        FileButton.Visibility = file != null ? Visibility.Visible : Visibility.Collapsed;
        FormScroll.Visibility = Visibility.Collapsed;
        Finished.Visibility = Visibility.Visible;
    }

    private void ShowForm()
    {
        Finished.Visibility = Visibility.Collapsed;
        FormScroll.Visibility = Visibility.Visible;
    }

    private void Again(object sender, RoutedEventArgs e)
    {
        ShowForm();
        MessageBox.Focus();
    }

    private void ShowFile(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\""))?.Dispose();
}
