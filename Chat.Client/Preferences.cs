using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Chat.Shared;

namespace Chat.Client;

public partial class MainWindow
{
    private Settings? _pending;
    private byte[]? _lastCustom;
    private BitmapSource? _customPicture;
    private Brush ThemeBrush(string key) => (Brush)FindResource(key);

    private void SavePreferences()
    {
        try { _settings.Save(); }
        catch (Exception) { Toast("Не удалось сохранить настройки на диске."); }
    }

    private sealed record Swatch(string Key, string Name, string Day, string Night)
    {
        public Brush Brush(bool dark) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? Night : Day));
    }

    private static readonly Swatch[] Palette =
    [
        new("sky", "Голубой", "#D9ECFC", "#122236"),
        new("mint", "Мятный", "#C7EBD9", "#1B3E36"),
        new("lilac", "Сиреневый", "#E1D5F2", "#3D314C"),
        new("sand", "Песочный", "#EFDEC0", "#483D2D"),
        new("rose", "Розовый", "#F3D1D9", "#482F3A"),
        new("gray", "Серый", "#D8DDE2", "#323941")
    ];

    private static Swatch CurrentSwatch(Settings options) =>
        Palette.FirstOrDefault(s => s.Key == options.SolidColor) ?? Palette[0];

    private Brush Wallpaper(Settings options, int index, bool preview = false)
    {
        if (index is 0 or 1)
        {
            var background = CurrentSwatch(options).Brush(options.Dark);
            return index == 0 ? PatternWallpaper.Create(background, options.Dark, preview) : background;
        }
        BitmapSource picture;
        if (index == 4 && options.Custom != null)
        {
            if (_lastCustom != options.Custom || _customPicture == null)
            {
                _customPicture = Pictures.Decode(options.Custom, 2560);
                _lastCustom = options.Custom;
            }
            picture = _customPicture;
        }
        else picture = Pictures.Asset(index == 3 ? "Sunset" : "Sea");
        return new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
    }

    private void ApplyLook(Settings options)
    {
        Theme.Apply(options.Dark);
        Lake.Source = Pictures.Asset(options.Dark ? "LakeDark" : "LakeLight");
        try { BackgroundArt.Background = Wallpaper(options, options.Wallpaper); }
        catch (Exception)
        {
            options.Wallpaper = 0;
            options.Custom = null;
            BackgroundArt.Background = Wallpaper(options, 0);
        }
        Shade.Opacity = options.Dimming / 100.0;
        LoginAvatar.ImageSource = Pictures.Avatar(options.Avatar);
    }

    private async Task<byte[]?> ChooseImage(bool avatar)
    {
        string? path = SelectImage(avatar ? "Фото профиля" : "Обои чата");
        if (path == null) return null;
        try
        {
            if (new FileInfo(path).Length > 32 * 1024 * 1024) { Toast("Выберите фото до 32 МБ."); return null; }
            return await Task.Run(() => Pictures.Resize(File.ReadAllBytes(path), avatar));
        }
        catch (Exception) { Toast("Не удалось открыть изображение. Выберите PNG или JPEG."); return null; }
    }

    private async void PickAvatar(object sender, RoutedEventArgs e)
    {
        var pending = _pending;
        var target = pending ?? _settings;
        var picker = new AvatarPicker(target.Avatar) { Owner = this };
        if (picker.ShowDialog() != true) return;
        var data = picker.UploadRequested ? await ChooseImage(true) : picker.SelectedImage;
        if (data == null || !ReferenceEquals(pending, _pending)) return;
        if (pending == null && _chat != null) return;
        target.Avatar = data;
        if (pending != null) PreviewSettings();
        else LoginAvatar.ImageSource = Pictures.Avatar(data);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (_pending != null) return;
        _pending = _settings with { };
        ProfileName.Text = Nick.Text.Trim().Length > 0 ? Nick.Text.Trim() : "Мой профиль";
        Preferences.Visibility = Visibility.Visible;
        Login.IsEnabled = ChatPane.IsEnabled = false;
        Dimmer.Value = _pending.Dimming;
        Amount.Text = $"{_pending.Dimming}%";
        PreviewSettings();
        Light.Focus();
    }

    private void PreviewSettings()
    {
        if (_pending == null) return;
        ApplyLook(_pending);
        SettingsAvatar.ImageSource = LoginAvatar.ImageSource;
        Dark.Tag = _pending.Dark ? "selected" : "";
        Light.Tag = _pending.Dark ? "" : "selected";
        ShowPalette(_pending);
        string[] names = ["С узором", "Без узора", "Море", "Закат", "Свои"];
        WallChoices.Children.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            var stack = new StackPanel();
            var tile = new Border { Width = 53, Height = 32, CornerRadius = new CornerRadius(6) };
            if (i == 4 && _pending.Custom == null)
            {
                tile.Background = ThemeBrush("Soft");
                tile.Child = new TextBlock { Text = "+", FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
            }
            else tile.Background = Wallpaper(_pending, i, preview: true);
            stack.Children.Add(tile);
            stack.Children.Add(new TextBlock { Text = names[i], FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center });
            var button = new Button
            {
                Content = stack, Style = (Style)FindResource("Choice"), Tag = _pending.Wallpaper == i ? "selected" : ""
            };
            int index = i;
            if (index == 4) button.ToolTip = "Выбрать свои обои из файла";
            button.Click += (_, _) =>
            {
                if (index == 4) PickCustom(this, new RoutedEventArgs());
                else if (_pending != null) { _pending.Wallpaper = index; PreviewSettings(); }
            };
            WallChoices.Children.Add(button);
        }
    }

    private void ShowPalette(Settings settings)
    {
        PalettePanel.Visibility = settings.Wallpaper is 0 or 1 ? Visibility.Visible : Visibility.Collapsed;
        if (settings.Wallpaper is not (0 or 1)) return;
        var current = CurrentSwatch(settings);
        ColorCaption.Text = $"Цвет фона · {current.Name}";
        ColorChoices.Children.Clear();
        foreach (var swatch in Palette)
        {
            var selected = swatch == current;
            var sample = new Border
            {
                Background = swatch.Brush(settings.Dark), Width = 40, Height = 26,
                CornerRadius = new CornerRadius(8)
            };
            if (selected) sample.Child = new TextBlock
            {
                Text = "✓", Foreground = ThemeBrush("Ink"), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var button = new Button
            {
                Content = sample, ToolTip = swatch.Name, Tag = selected ? "selected" : "",
                Style = (Style)FindResource("Choice")
            };
            System.Windows.Automation.AutomationProperties.SetName(button, swatch.Name);
            button.Click += (_, _) =>
            {
                settings.SolidColor = swatch.Key;
                PreviewSettings();
            };
            ColorChoices.Children.Add(button);
        }
    }

    private void PickTheme(object sender, RoutedEventArgs e)
    {
        if (_pending == null) return;
        _pending.Dark = sender == Dark;
        PreviewSettings();
    }

    private async void PickCustom(object sender, RoutedEventArgs e)
    {
        var settings = _pending;
        if (await ChooseImage(false) is not { } photo || settings == null || !ReferenceEquals(settings, _pending)) return;
        settings.Custom = photo;
        settings.Wallpaper = 4;
        PreviewSettings();
    }

    private void ResetWallpaper(object sender, RoutedEventArgs e)
    {
        if (_pending == null) return;
        _pending.Wallpaper = 0;
        _pending.SolidColor = "sky";
        Dimmer.Value = 0;
        PreviewSettings();
    }

    private void DimWallpaper(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_pending == null) return;
        _pending.Dimming = (int)e.NewValue;
        Amount.Text = $"{_pending.Dimming}%";
        Shade.Opacity = _pending.Dimming / 100.0;
    }

    private void HidePreferences()
    {
        _pending = null;
        Preferences.Visibility = Visibility.Collapsed;
        ChatPane.IsEnabled = Login.IsEnabled = true;
        if (ChatPane.IsVisible) Draft.Focus(); else Nick.Focus();
    }

    private void CancelSettings(object sender, RoutedEventArgs e)
    {
        ApplyLook(_settings);
        HidePreferences();
    }

    private async void SaveSettings(object sender, RoutedEventArgs e)
    {
        if (_pending == null) return;
        bool changed = _pending.Avatar != _settings.Avatar;
        _settings = _pending;
        HidePreferences();
        SavePreferences();
        if (_chat != null && changed)
            await Transmit(new Packet(Kind.Avatar) { Data = _settings.Avatar });
    }
}
