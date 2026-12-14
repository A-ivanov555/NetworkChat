using System.Windows;
using System.Windows.Media;

namespace Chat.Client;

internal static class PatternWallpaper
{
    private static readonly Rect Tile = new(0, 0, 237, 174);
    private static readonly Geometry Outlines = CreateOutlines();

    private static Geometry CreateOutlines()
    {
        var geometry = Geometry.Parse("""
            M10 30 44 12 33 47 26 31 10 30
            M26 31 44 12
            M121 66l9-5 3-10 7 8 11 1-6 9 2 10-10-3-9 5 1-10Z
            M200 19q-1 13 12 13-23 9-12-13Z
            M81 103q-8-16-19-7-9 10 18 26 25-25 14-29-9-4-13 10Z
            M178 139q-11-11 3-15 3-17 17-8 5 3 5 8 14-3 12 10-1 6-16 5Z
            M95 21q6-5 10 1 5-8 12-6
            M16 120q3 10 10 10-9 4-8 13-3-10-11-11 9-3 9-12Z
            M190 82q2 10 11 10-9 2-11 10-1-9-10-10 8-2 10-10Z
            M124 135q-8 19 9 24l4-6 3 6q20-7 4-24l-5 6-7-1Z
            M59 55a4 4 0 1 0 8 0a4 4 0 1 0 -8 0Z
            M212 64a3 3 0 1 0 6 0a3 3 0 1 0 -6 0Z
            M109 111a3 3 0 1 0 6 0a3 3 0 1 0 -6 0Z
            M157 17a4 4 0 1 0 8 0a4 4 0 1 0 -8 0Z
            M38 158a3 3 0 1 0 6 0a3 3 0 1 0 -6 0Z
            M5 82h10m-5-5v10
            M78 149h10m-5-5v10
            M163 103h8m-4-4v8
            """);
        geometry.Freeze();
        return geometry;
    }

    public static Brush Create(Brush background, bool dark, bool preview)
    {
        var tile = new DrawingGroup();
        using (var drawing = tile.Open())
        {
            drawing.DrawRectangle(background, null, Tile);
            var ink = dark ? Color.FromArgb(40, 210, 226, 243) : Color.FromArgb(44, 55, 89, 116);
            var pen = new Pen(new SolidColorBrush(ink), 1.6)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            drawing.DrawGeometry(null, pen, Outlines);
        }

        var brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile,
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = preview ? new Rect(0, 0, 70, 51) : Tile
        };
        brush.Freeze();
        return brush;
    }
}
