using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace LimitsMeter.App;

/// <summary>Everything chosen for one service: is it shown, how, under what name and color.</summary>
public partial class ServiceRow : UserControl
{
    private Look look = new("", "#ffffff", true, Scene.Engine, "");
    private bool drawing = true;

    public ServiceRow(string service)
    {
        InitializeComponent();
        ShownBox.Content = service;
        foreach (var (element, name) in new (FrameworkElement, string)[] { (SceneBox, "Вид"), (EaterButton, "Кто ест"), (NameBox, "Название"), (ColorBox, "Цвет") })
            AutomationProperties.SetName(element, $"{name}: {service}");
    }

    /// <summary>Something has been chosen here; Look already holds it.</summary>
    public event Action? Changed;
    public event Action? Choose;

    public Look Look
    {
        get => look;
        set
        {
            look = value;
            drawing = true;
            (ShownBox.IsChecked, SceneBox.SelectedIndex, NameBox.Text, ColorBox.Text) = (value.Shown, (int)value.Scene, value.Name, value.Color);
            drawing = false;
            Paint();
        }
    }

    /// <summary>The last one cannot be switched off.</summary>
    public bool Fixed { set => ShownBox.IsEnabled = !value; }

    private void Paint()
    {
        Swatch.Background = Settings.ColorOf(ColorBox.Text) is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
        EaterButton.Visibility = look.Scene == Scene.Pasta ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ColorTyped(object sender, RoutedEventArgs e)
    {
        if (drawing) return;
        Paint();
        if (Settings.ColorOf(ColorBox.Text) != null) Edited(sender, e); // Half a color is not a choice yet.
    }

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (drawing) return;
        look = look with
        {
            Shown = ShownBox.IsChecked == true, Scene = (Scene)Math.Max(0, SceneBox.SelectedIndex),
            Name = NameBox.Text.Trim() is { Length: > 0 } name ? name : look.Name,
            Color = Settings.ColorOf(ColorBox.Text) != null ? ColorBox.Text : look.Color,
        };
        Paint();
        Changed?.Invoke();
    }

    private void Ask(object sender, RoutedEventArgs e) => Choose?.Invoke();
}
