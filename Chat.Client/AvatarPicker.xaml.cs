using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Chat.Client;

public partial class AvatarPicker : Window
{
    public byte[]? SelectedImage { get; private set; }
    public bool UploadRequested { get; private set; }

    public AvatarPicker(byte[]? current)
    {
        InitializeComponent();
        (string asset, string caption)[] choices =
        [
            ("Avatar0", "Лиса"), ("Avatar3", "Мишка"), ("Avatar2", "Кот"),
            ("Rabbit", "Заяц"), ("Panda", "Панда"), ("Owl", "Сова")
        ];
        foreach (var (asset, caption) in choices)
        {
            var bytes = Pictures.AssetBytes(asset);
            bool selected = current == null ? asset == Pictures.DefaultFace : bytes.AsSpan().SequenceEqual(current);
            var tile = new StackPanel { Margin = new Thickness(3) };
            tile.Children.Add(new Ellipse
            {
                Width = 66, Height = 66, Fill = new ImageBrush(Pictures.Asset(asset))
            });
            tile.Children.Add(new TextBlock
            {
                Text = caption, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,5,0,0)
            });
            var button = new Button { Style = (Style)FindResource("Choice"), Tag = selected ? "selected" : "", Content = tile };
            System.Windows.Automation.AutomationProperties.SetName(button, caption);
            button.Click += (_, _) => { SelectedImage = bytes; DialogResult = true; };
            Animals.Children.Add(button);
        }
    }

    private void Upload(object sender, RoutedEventArgs e)
    {
        UploadRequested = true;
        DialogResult = true;
    }
}
