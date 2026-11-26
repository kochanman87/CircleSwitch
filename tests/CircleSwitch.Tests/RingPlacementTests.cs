using System;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class RingPlacementTests
{
    private const double Extent = 386, User = 0.75;

    // 解像度・拡大率・位置（負座標、高さ違い）の混在
    private static readonly (ScreenRect Work, double Scale)[] Screens =
    [
        (new(0, 0, 1920, 1040), 1.0),
        (new(-2880, -300, 0, 1440), 1.5),
        (new(1920, 200, 5760, 2300), 2.0),
        (new(-1366, 0, 0, 728), 1.0),
        (new(0, -1440, 2560, -48), 1.25),
        (new(1920, -600, 3000, 1320), 1.75),
        (new(5760, 0, 6784, 560), 2.25),
    ];

    [Test] static void 実寸はその画面の拡大率に比例()
    {
        var work = new ScreenRect(0, 0, 3840, 2100);
        foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.5 })
            Check.True(Math.Abs(RingPlacement.For(new(1900, 1000), work, scale, User, Extent).Factor - User * scale) < 1e-9, $"{scale}");
    }

    [Test] static void 余裕があれば中心はカーソルのまま()
    {
        foreach (var (work, scale) in Screens)
        {
            var middle = new ScreenPoint(work.Left + work.Width / 2, work.Top + work.Height / 2);
            Check.Equal(middle, RingPlacement.For(middle, work, scale, User, Extent).Centre, $"{work}");
        }
    }

    [Test] static void どの解像度_倍率_位置でもその画面に収まる()
    {
        foreach (var (work, scale) in Screens)
        {
            for (int x = work.Left; x < work.Right; x += 23)
            {
                for (int y = work.Top; y < work.Bottom; y += 29)
                {
                    var p = RingPlacement.For(new(x, y), work, scale, User, Extent);
                    double r = Extent * p.Factor / 2 - 1; // 丸め1px
                    Check.True(p.Centre.X - r >= work.Left && p.Centre.X + r <= work.Right
                        && p.Centre.Y - r >= work.Top && p.Centre.Y + r <= work.Bottom, $"{work} {scale} ({x},{y})");
                }
            }
        }
    }

    [Test] static void 画面に入らない時だけ縮む()
    {
        var work = new ScreenRect(0, 0, 1024, 560);
        Check.True(Math.Abs(RingPlacement.For(new(500, 280), work, 3, User, Extent).Factor - 560 / Extent) < 1e-9);
    }
}
