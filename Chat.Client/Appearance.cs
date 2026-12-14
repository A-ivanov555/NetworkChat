using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Chat.Client;

internal sealed record Settings
{
    public string Nick { get; set; } = "";
    public string Address { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5000;
    public bool Dark { get; set; }
    public int Wallpaper { get; set; }
    public string SolidColor { get; set; } = "sky";
    public int Dimming { get; set; }
    public byte[]? Custom { get; set; }
    public byte[]? Avatar { get; set; }

    private static readonly string Folder = Path.Combine(
        Environment.GetEnvironmentVariable("NETWORKCHAT_DATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkChat", "Client");
    private static readonly string FileName = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(FileName)) ?? new();
            settings.Dimming = Math.Clamp(settings.Dimming, 0, 100);
            if (settings.Wallpaper is < 0 or > 4 || settings.Wallpaper == 4 && settings.Custom == null)
                settings.Wallpaper = 0;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        string temp = FileName + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(temp, FileName, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class Theme
{
    public static void Apply(bool dark)
    {
        void Brush(string key, string day, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : day));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
        Brush("Paper", "#FFFFFF", "#1D2B3E");
        Brush("Ink", "#192C43", "#F1F6FC");
        Brush("Muted", "#607890", "#A5B6CD");
        Brush("Accent", "#1376C1", "#75BEFF");
        Brush("Soft", "#E8F4FF", "#2B4965");
        Brush("Secondary", "#476784", "#BCCFE1");
        Brush("Own", "#B9E1FF", "#29557D");
        Brush("MineText", "#106AA6", "#B3DEFF");
        Brush("Line", "#D4E2F0", "#405775");
        Brush("Input", "#F7FAFD", "#162337");
        Brush("NoticeBg", "#BCD8EF", "#2A4056");
        Brush("NoticeText", "#264763", "#E0EEFA");
        Brush("Danger", "#C33638", "#FF9696");
        Brush("Orange", "#B4511D", "#FFB681");
        Brush("Purple", "#8148B4", "#C6A5FF");
        Brush("Green", "#007963", "#7BE0C7");
    }
}

internal static class Pictures
{
    private static readonly Dictionary<string, BitmapSource> Cache = new();

    public static BitmapSource Asset(string key)
    {
        if (Cache.TryGetValue(key, out var value)) return value;
        var image = new BitmapImage(new Uri($"pack://application:,,,/Chat.Client;component/Assets/{key}.png"));
        image.Freeze();
        Cache[key] = image;
        return image;
    }

    public static int ColorIndex(string name) =>
        name.Aggregate(0, (n, c) => (n * 31 + c) % 5);

    public const string DefaultFace = "Avatar0";

    public static byte[] AssetBytes(string key)
    {
        var uri = new Uri($"pack://application:,,,/Chat.Client;component/Assets/{key}.png");
        using var stream = Application.GetResourceStream(uri).Stream;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    public static BitmapSource Avatar(byte[]? data, string? legacyName = null)
    {
        if (data != null)
        {
            try { return Decode(data, 160); }
            catch (Exception) { /* Если файл повреждён, показываем встроенную картинку. */ }
        }
        // В старой истории стандартный аватар определялся по имени и не записывался в базу.
        return Asset(legacyName == null ? DefaultFace : "Avatar" + ColorIndex(legacyName));
    }

    public static BitmapSource Decode(byte[] data, int edge)
    {
        using var source = new MemoryStream(data, writable: false);
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (decoder is not PngBitmapDecoder and not JpegBitmapDecoder)
            throw new InvalidDataException("Поддерживаются PNG, JPG и JPEG.");
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if (width <= 0 || height <= 0 || (long)width * height > 100_000_000)
            throw new InvalidDataException("Слишком большое разрешение изображения.");

        using var input = new MemoryStream(data, writable: false);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = input;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height && width > edge) bitmap.DecodePixelWidth = edge;
        if (height > width && height > edge) bitmap.DecodePixelHeight = edge;
        bitmap.EndInit();
        bitmap.Freeze(); // Разрешает передать картинку из фоновой задачи в поток интерфейса.
        return bitmap;
    }

    public static byte[] Resize(byte[] data, bool avatar)
    {
        var image = Decode(data, avatar ? 1600 : 2560);
        BitmapSource result = image;
        if (avatar)
        {
            int size = Math.Min(image.PixelWidth, image.PixelHeight);
            var crop = new CroppedBitmap(image, new Int32Rect(
                (image.PixelWidth - size) / 2, (image.PixelHeight - size) / 2, size, size));
            double scale = Math.Min(1, 160.0 / size);
            result = new TransformedBitmap(crop, new ScaleTransform(scale, scale));
        }
        using var output = new MemoryStream();
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(result));
        encoder.Save(output);
        return output.ToArray();
    }
}
