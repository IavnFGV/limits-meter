using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using LimitsMeter.App.Pasta;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;

namespace LimitsMeter.App;

/// <summary>Who eats for one service. A choice is seen in the widget at once.</summary>
public partial class EaterWindow : Window
{
    internal EaterWindow(Service service, Func<Settings> current, Func<Settings, bool> apply)
    {
        InitializeComponent();
        Title = TitleText.Text = $"Кто ест: {service}";
        var now = Rules.EaterOf(current().Of(service).Eater, service);
        foreach (var eater in Script.Eaters)
        {
            var face = new StackPanel();
            face.Children.Add(new Image { Source = PastaView.Portrait(eater.Id, 168), Width = 84, Height = 84 });
            face.Children.Add(new TextBlock { Text = eater.Name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            var choice = new RadioButton { Content = face, Style = (Style)Resources["EaterChoice"], GroupName = "Eater", IsChecked = eater.Id == now };
            AutomationProperties.SetName(choice, eater.Name);
            choice.Checked += (_, _) => apply(current().With(service, current().Of(service) with { Eater = eater.Id }));
            Eaters.Children.Add(choice);
        }
        PreviewKeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Enter) Close(); };
    }
}
