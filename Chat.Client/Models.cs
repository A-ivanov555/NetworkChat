using System.Windows.Media.Imaging;

namespace Chat.Client;

public sealed record Notice(string Caption);
public sealed record Participant(string Name, BitmapSource Avatar);
public sealed record ChatLine(long Id, Guid Session, string Sender, string Body,
    string Stamp, bool Mine, int Tint, BitmapSource Avatar, bool HasPhoto, BitmapSource? Thumb)
{
    // Отметка нужна только до первого показа только что отправленной строки.
    internal long? SentAtTicks { get; set; }

    // Размер превью рассчитывается в пикселях, независимо от DPI исходного снимка.
    private double Scale => Thumb == null ? 0 : Math.Min(1, Math.Min(315.0 / Thumb.PixelWidth, 218.0 / Thumb.PixelHeight));
    public double PhotoWidth => (Thumb?.PixelWidth ?? 0) * Scale;
    public double PhotoHeight => (Thumb?.PixelHeight ?? 0) * Scale;
    public string OriginalTime => Stamp.Split(' ')[0];
}
