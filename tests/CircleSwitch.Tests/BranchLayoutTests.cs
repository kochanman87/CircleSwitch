using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class BranchLayoutTests
{
    private const double Outer = 142.5;
    private static readonly ScreenRect Work = new(0, 0, 1920, 1040);
    private static readonly ScreenRect Negative = new(-1920, -200, 0, 840);
    private static readonly ScreenPoint Middle = new(960, 520);
    private static readonly double[] Angles = [0, 45, 90, 135, 180, 225, 270, 315, 350, 355, 10, -30, 380];

    private static BranchLayout Make(int count, double angle = 0) => BranchLayout.Create(Middle, Outer, angle, count, Work);

    private static double Mid(BranchCell c) => (c.From + c.To) / 2;

    private static (double X, double Y) Position(BranchLayout l, double deg, double r)
    {
        double rad = deg * Math.PI / 180;
        return (l.Centre.X + r * Math.Sin(rad), l.Centre.Y - r * Math.Cos(rad));
    }

    /// <summary>セルの中心の位置（丸めない）。</summary>
    private static (double X, double Y) CellCentre(BranchLayout l, int i) => Position(l, Mid(l.Cells[i]), (l.Cells[i].Inner + l.Cells[i].Outer) / 2);

    private static ScreenPoint Round((double X, double Y) p) => new((int)Math.Round(p.X), (int)Math.Round(p.Y));

    private static bool AllInside(BranchLayout l, ScreenRect work)
    {
        const int samples = 40;
        foreach (var c in l.Cells)
        {
            for (int i = 0; i <= samples; i++)
            {
                foreach (double r in new[] { c.Inner, c.Outer })
                {
                    var (x, y) = Position(l, c.From + (c.To - c.From) * i / samples, r);
                    if (x < work.Left - 1 || x > work.Right + 1 || y < work.Top - 1 || y > work.Bottom + 1) return false;
                }
            }
        }
        return true;
    }

    private static void Throws(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        Check.True(false, "例外が出ない");
    }

    // ── 個数と段 ──

    [Test] static void 個数どおりのセルができる()
    {
        for (int n = 1; n <= 8; n++) Check.Equal(n, Make(n).Cells.Count, $"{n}個");
    }

    [Test] static void 範囲外の個数は例外()
    {
        Throws(() => Make(0));
        Throws(() => Make(9));
        Throws(() => Make(-1));
    }

    [Test] static void 一段目は4個_五個目から二段目()
    {
        for (int n = 1; n <= 8; n++)
        {
            var cells = Make(n).Cells;
            for (int i = 0; i < n; i++)
            {
                if (i < 4) Check.Equal(cells[0].Inner, cells[i].Inner, $"{n}個 {i}は1段目");
                else
                {
                    Check.Equal(cells[4].Inner, cells[i].Inner, $"{n}個 {i}は2段目");
                    Check.True(cells[i].Inner > cells[0].Outer, $"{n}個 {i}は1段目の外");
                }
            }
        }
    }

    [Test] static void 段は円の外にある()
    {
        for (int n = 1; n <= 8; n++)
            foreach (var c in Make(n).Cells) Check.True(c.Inner > Outer && c.Outer > c.Inner, $"{n}個");
    }

    // ── 向きと当たり ──

    [Test] static void 一段目の中心は親の向き()
    {
        foreach (double angle in Angles)
        {
            for (int n = 1; n <= 8; n++)
            {
                var cells = Make(n, angle).Cells;
                int inFirst = Math.Min(4, n);
                double mean = cells.Take(inFirst).Average(Mid);
                Check.True(Math.Abs(mean - angle) < 1e-9, $"親{angle}° {n}個 平均={mean}");
            }
        }
    }

    [Test] static void 各セルの中心点は自分の番号に当たる()
    {
        foreach (double angle in Angles)
        {
            for (int n = 1; n <= 8; n++)
            {
                var layout = Make(n, angle);
                for (int i = 0; i < n; i++)
                    Check.Equal(i, layout.Hit(Round(CellCentre(layout, i))), $"親{angle}° {n}個 セル{i}");
            }
        }
    }

    [Test] static void 中央_円内_遠く_隙間_向き違いは当たらない()
    {
        var eight = Make(8);
        Check.Equal(-1, eight.Hit(Middle), "中央");
        Check.Equal(-1, eight.Hit(new ScreenPoint(960, 420)), "円内 r=100");
        Check.Equal(-1, eight.Hit(new ScreenPoint(5000, 5000)), "遠く");
        Check.Equal(-1, eight.Hit(new ScreenPoint(-5000, 0)), "遠く");
        Check.Equal(-1, eight.Hit(new ScreenPoint(960, 310)), "1段目と2段目の隙間 r=210");
        Check.Equal(-1, Make(4).Hit(new ScreenPoint(960, 697)), "真下（4個・上向き。角度の範囲外）");
    }

    [Test] static void 三百六十度をまたぐ角度でも当たる()
    {
        // 親350°・4個: 中心は 311, 337, 363, 389°（= 3°, 29°）
        var layout = Make(4, 350);
        Check.Equal(2, layout.Hit(Round(Position(layout, 2, 177))), "2°");
        Check.Equal(3, layout.Hit(Round(Position(layout, 20, 177))), "20°");
        Check.Equal(1, layout.Hit(Round(Position(layout, 340, 177))), "340°");
        Check.Equal(0, layout.Hit(Round(Position(layout, 315, 177))), "315°");
    }

    [Test] static void 読む向き_上は左から右_右は上から下_下は左から右_左は上から下()
    {
        foreach (var (angle, byX) in new[] { (0.0, true), (90.0, false), (180.0, true), (270.0, false) })
        {
            var layout = Make(8, angle);
            foreach (int first in new[] { 0, 4 })
            {
                for (int i = first; i < first + 3; i++)
                {
                    var a = CellCentre(layout, i);
                    var b = CellCentre(layout, i + 1);
                    if (byX) Check.True(a.X < b.X, $"{angle}° セル{i}→{i + 1} X");
                    else Check.True(a.Y < b.Y, $"{angle}° セル{i}→{i + 1} Y");
                }
            }
        }
    }

    // ── 画面に収まる ──

    [Test] static void 全枠_全個数_どこに円を置いても外周が作業領域に収まる()
    {
        var parents = new List<(string Name, double Angle)>();
        foreach (int top in new[] { 6, 8 })
            for (int s = 0; s < top; s++) parents.Add(($"上{top}-{s}", RingShape.TopAngle(s, top)));
        for (int s = 0; s < BottomLayout.Default.Slots.Count; s++) parents.Add(($"下-{s}", BottomLayout.Default.AngleOf(s)));

        var fails = new List<string>();
        foreach (var work in new[] { Work, Negative })
        {
            int[] xs = [work.Left - 30, work.Left + 5, work.Left + work.Width / 2, work.Right - 5, work.Right + 30];
            int[] ys = [work.Top - 30, work.Top + 5, work.Top + work.Height / 2, work.Bottom - 5, work.Bottom + 30];
            foreach (int x in xs)
            {
                foreach (int y in ys)
                {
                    var centre = RingShape.Fit(new ScreenPoint(x, y), 145, work);
                    foreach (var (name, angle) in parents)
                    {
                        for (int n = 1; n <= 8; n++)
                        {
                            var layout = BranchLayout.Create(centre, Outer, angle, n, work);
                            if (layout.Centre != centre) fails.Add($"Centre が変わった {work} {centre}");
                            if (!AllInside(layout, work)) fails.Add($"はみ出し {work} カーソル({x},{y}) 親{name} {n}個");
                        }
                    }
                }
            }
        }
        Check.True(fails.Count == 0, $"{fails.Count}件 " + string.Join(" / ", fails.Take(8)));
    }

    // ── MenuShape ──

    [Test] static void MenuShape_環と子はクリックを受け_隙間と中央は受けない()
    {
        var ring = new RingShape(Middle, 50, Outer, 6);
        var shape = new MenuShape(ring, Make(8), 2);
        Check.True(shape.TakesClick(new ScreenPoint(960, 420)), "環");
        Check.True(shape.TakesClick(Round(CellCentre(shape.Branch!, 0))), "子0");
        Check.True(shape.TakesClick(Round(CellCentre(shape.Branch!, 7))), "子7");
        Check.False(shape.TakesClick(new ScreenPoint(960, 375)), "環と子の隙間 r=145");
        Check.False(shape.TakesClick(Middle), "中央");
        Check.False(shape.TakesClick(new ScreenPoint(5000, 5000)), "遠く");

        var noBranch = new MenuShape(ring);
        Check.False(noBranch.TakesClick(Round(CellCentre(Make(8), 0))), "外周なしでは子の位置は素通し");
        Check.True(noBranch.TakesClick(new ScreenPoint(960, 420)), "外周なしでも環は受ける");
    }

    [Test] static void MenuShape_ページ送りは複数ページで塗ってある所だけ()
    {
        var ring = new RingShape(Middle, 50, Outer, 6);
        var paged = new MenuShape(ring, Make(8), 2);
        Check.True(paged.CanPage(new ScreenPoint(960, 420)), "環");
        Check.True(paged.CanPage(Round(CellCentre(paged.Branch!, 3))), "子");
        Check.False(paged.CanPage(new ScreenPoint(960, 375)), "隙間");
        Check.False(paged.CanPage(Middle), "中央");
        Check.False(paged.CanPage(new ScreenPoint(5000, 5000)), "遠く");

        var single = new MenuShape(ring, Make(8), 1);
        Check.False(single.CanPage(new ScreenPoint(960, 420)), "1ページなら環でも送れない");
        Check.False(single.CanPage(Round(CellCentre(single.Branch!, 3))), "1ページなら子でも送れない");
    }
}
