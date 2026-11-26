using System;
using System.Windows;
using System.Windows.Media;

namespace CircleSwitch.App;

/// <summary>円の色と図形。意匠はこのアプリ独自（既存ゲームの素材・見た目は使わない）。</summary>
internal static class RingArt
{
    internal static readonly Brush Base = Solid(0xF2, 0x09, 0x11, 0x1B);
    internal static readonly Brush Tile = Solid(0xFF, 0x14, 0x21, 0x31);
    internal static readonly Brush EmptyTile = Solid(0xFF, 0x0C, 0x15, 0x20);
    internal static readonly Brush Edge = Solid(0xFF, 0x2C, 0x40, 0x56);
    internal static readonly Brush EmptyEdge = Solid(0xFF, 0x4C, 0x72, 0x7D);
    internal static readonly Brush Auto = Solid(0xFF, 0x43, 0xE0, 0xD0);
    internal static readonly Brush AutoHover = Solid(0xFF, 0x1D, 0x5C, 0x59);
    internal static readonly Brush Pinned = Solid(0xFF, 0xFF, 0xB5, 0x47);
    internal static readonly Brush PinnedHover = Solid(0xFF, 0x5A, 0x44, 0x25);
    internal static readonly Brush Danger = Solid(0xFF, 0xFF, 0x64, 0x7C);
    internal static readonly Brush Ink = Solid(0xFF, 0xEA, 0xF6, 0xFF);
    internal static readonly Brush Muted = Solid(0xFF, 0x8F, 0xA3, 0xB8);
    internal static readonly Brush Dark = Solid(0xFF, 0x09, 0x11, 0x1B);

    private static Brush Solid(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static Point At(Point centre, double radius, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return new Point(centre.X + radius * Math.Sin(a), centre.Y - radius * Math.Cos(a));
    }

    internal static Geometry Donut(Point centre, double inner, double outer)
    {
        var donut = new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(centre, outer, outer), new EllipseGeometry(centre, inner, inner));
        donut.Freeze();
        return donut;
    }

    internal static Geometry Sector(Point centre, double inner, double outer, double from, double to)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(At(centre, outer, from), isFilled: true, isClosed: true);
            g.ArcTo(At(centre, outer, to), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(At(centre, inner, to), true, false);
            g.ArcTo(At(centre, inner, from), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        shape.Freeze();
        return shape;
    }

    /// <summary>最小化中の印（「−」）。未起動の灰色と見分けられるよう、色と透明度でなく形で示す。初めは隠す。</summary>
    internal static FrameworkElement MinimizedMark(double size)
    {
        var mark = new System.Windows.Controls.Grid { Width = size, Height = size, Visibility = Visibility.Hidden };
        mark.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Ink, Stroke = Dark, StrokeThickness = 1 });
        mark.Children.Add(new System.Windows.Shapes.Rectangle { Width = size * 0.58, Height = Math.Max(2, size * 0.15), Fill = Dark });
        return mark;
    }

    /// <summary>未起動のアイコンは灰色。透明度は保つ。</summary>
    internal static ImageSource Grey(ImageSource source)
    {
        if (source is not System.Windows.Media.Imaging.BitmapSource bitmap) return source;

        var straight = new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int width = straight.PixelWidth, height = straight.PixelHeight;
        var pixels = new byte[width * height * 4];
        straight.CopyPixels(pixels, width * 4, 0);
        for (int i = 0; i < pixels.Length; i += 4)
            pixels[i] = pixels[i + 1] = pixels[i + 2] = (byte)((pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8);

        var grey = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        grey.Freeze();
        return grey;
    }
}
