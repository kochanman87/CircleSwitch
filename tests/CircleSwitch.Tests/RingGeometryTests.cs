using System;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class RingGeometryTests
{
    private static RingShape Shape(int top, int cx = 500, int cy = 500) => new(new ScreenPoint(cx, cy), 100, 300, top);

    /// <summary>中心から見て、真上を0°とした時計回りの角度 deg・距離 r の点。</summary>
    private static ScreenPoint At(RingShape s, double deg, double r = 250)
    {
        double rad = deg * Math.PI / 180;
        return new ScreenPoint(s.Centre.X + (int)Math.Round(r * Math.Sin(rad)), s.Centre.Y - (int)Math.Round(r * Math.Cos(rad)));
    }

    private static void Near(double expected, double actual, string? label = null) =>
        Check.True(Math.Abs(expected - actual) < 1e-9, $"{label} 期待={expected} 実際={actual}");

    private static RingHit Hit(RingShape s, int x, int y) => s.Hit(new ScreenPoint(x, y));

    // 2026-11-25: アイコンが枠からはみ出さない大きさ（RingShape.IconSize）。値は倍率100%・中央100%の本物の円と同じ寸法
    private static double Icon(double preferred, double width) =>
        RingShape.IconSize(preferred, Tuning.RingOuterDip * 0.73, Tuning.RingInnerDip + 3, Tuning.RingOuterDip - 5, width);

    [Test] static void 広い枠では標準に近い大きさで_標準を超えない()
    {
        double s = Icon(Tuning.IconDip, RingShape.TopWidth(6));
        Check.True(s <= Tuning.IconDip);
        Check.True(s >= Tuning.IconDip * 0.9, $"一辺 {s:0.0}");
        Check.Equal(20.0, Icon(20, RingShape.TopWidth(6))); // 標準が小さければそのまま
    }

    [Test] static void 狭い枠ほどアイコンが小さく_標準を超えない()
    {
        double w8 = Icon(Tuning.IconSmallDip, RingShape.TopWidth(8)), w12 = Icon(Tuning.IconDip, 15);
        Check.True(w8 <= Tuning.IconSmallDip);
        Check.True(w12 < w8);
        Check.True(w12 > 0);
    }

    [Test] static void 狭い枠のアイコンは角まで扇形の内側に収まる()
    {
        // 12枠（15°）。アイコンの外接円（一辺×√2/2）が扇形の両辺から離れている
        double r = Tuning.RingOuterDip * 0.73, half = (15 / 2.0 - 0.8) * Math.PI / 180;
        double s = Icon(Tuning.IconDip, 15);
        Check.True(s * Math.Sqrt(2) / 2 <= r * Math.Sin(half) + 1e-9, $"一辺 {s:0.0}");
        Check.True(r - s / 2 >= Tuning.RingInnerDip + 3, "内側");
        Check.True(r + s / 2 <= Tuning.RingOuterDip - 5, "外側");
    }

    [Test] static void 枠が無いほど狭い時は0()
    {
        Check.Equal(0.0, Icon(Tuning.IconDip, 1.6));
    }

    [Test] static void 中央と外と上と下の判定()
    {
        var s = Shape(6);
        Check.Equal(RingArea.Centre, s.Hit(s.Centre).Area);
        Check.Equal(RingArea.Centre, Hit(s, 500, 550).Area);
        Check.Equal(RingArea.Outside, Hit(s, 900, 500).Area);
        Check.Equal(RingArea.Outside, Hit(s, -5000, 7000).Area);
        Check.Equal(new RingHit(RingArea.Top, 0), Hit(s, 500, 300));
        Check.Equal(new RingHit(RingArea.Bottom, 3), Hit(s, 500, 700));
    }

    [Test] static void 半径ちょうどの境界は環に含む()
    {
        var s = Shape(6);
        Check.Equal(RingArea.Centre, Hit(s, 500, 401).Area);
        Check.Equal(RingArea.Top, Hit(s, 500, 400).Area);
        Check.Equal(RingArea.Top, Hit(s, 500, 200).Area);
        Check.Equal(RingArea.Outside, Hit(s, 500, 199).Area);
        Check.Equal(RingArea.Bottom, Hit(s, 800, 500).Area);
        Check.Equal(RingArea.Outside, Hit(s, 801, 500).Area);
        Check.Equal(RingArea.Bottom, Hit(s, 500, 800).Area);
        Check.Equal(RingArea.Outside, Hit(s, 500, 801).Area);
    }

    [Test] static void 各枠の中心角の方向の点がその枠に当たる()
    {
        foreach (var (cx, cy) in new[] { (500, 500), (-1000, -500), (-300, 800) })
        {
            foreach (int count in new[] { 6, 7, 8 })
            {
                var s = Shape(count, cx, cy);
                for (int slot = 0; slot < count; slot++)
                    Check.Equal(new RingHit(RingArea.Top, slot), s.Hit(At(s, RingShape.TopAngle(slot, count))), $"上 {count}枠 {slot} 中心({cx},{cy})");
            }

            var b = Shape(6, cx, cy);
            for (int slot = 0; slot < BottomLayout.Default.Slots.Count; slot++)
                Check.Equal(new RingHit(RingArea.Bottom, slot), b.Hit(At(b, BottomLayout.Default.AngleOf(slot))), $"下 {slot} 中心({cx},{cy})");
        }
    }

    [Test] static void 上の6枠の角度()
    {
        double[] expected = [15, -15, 45, -45, 75, -75];
        for (int i = 0; i < 6; i++) Near(expected[i], RingShape.TopAngle(i, 6), $"6枠 {i}");
    }

    [Test] static void 上の8枠の角度()
    {
        double[] expected = [11.25, -11.25, 33.75, -33.75, 56.25, -56.25, 78.75, -78.75];
        for (int i = 0; i < 8; i++) Near(expected[i], RingShape.TopAngle(i, 8), $"8枠 {i}");
    }

    [Test] static void 下の6枠の角度()
    {
        for (int i = 0; i < 6; i++) Near(105 + 30 * i, BottomLayout.Default.AngleOf(i), $"下 {i}");
    }

    [Test] static void 枠数が6_7_8と変わっても左右の並び順は変わらない()
    {
        int[] Order(int count) => Enumerable.Range(0, 6).OrderBy(slot => RingShape.TopAngle(slot, count)).ToArray();
        var six = Order(6);
        Check.Sequence(six, Order(7));
        Check.Sequence(six, Order(8));
    }

    [Test] static void 枠が広がっても動く角度は最大18点75度()
    {
        double Max(int from, int to) => Enumerable.Range(0, 6).Max(slot => Math.Abs(RingShape.TopAngle(slot, from) - RingShape.TopAngle(slot, to)));
        Near(18.75, Max(6, 8), "6→8");
        Near(75 - (-90 + 5.5 * 180 / 7), Max(6, 7), "6→7（最大7は未採用の選択肢。約23.6°）");
        // 7枠→8枠は動作中に起きない（最大8なら7個目で一度に8枠。SlotAllocatorTests で検査）
    }

    [Test] static void 真横は右が下で左が上()
    {
        foreach (int count in new[] { 6, 7, 8 })
        {
            var s = Shape(count);
            Check.Equal(new RingHit(RingArea.Bottom, 0), Hit(s, 750, 500), $"右 {count}枠");
            var leftmost = Enumerable.Range(0, count).MinBy(slot => RingShape.TopAngle(slot, count));
            Check.Equal(new RingHit(RingArea.Top, leftmost), Hit(s, 250, 500), $"左 {count}枠");
        }
    }

    [Test] static void 全周を回しても範囲外の番号が出ない()
    {
        foreach (int count in new[] { 6, 7, 8 })
        {
            var s = Shape(count);
            foreach (double r in new[] { 102.0, 200, 298 })
            {
                for (double deg = 0; deg < 360; deg += 0.25)
                {
                    var hit = s.Hit(At(s, deg, r));
                    if (hit.Area == RingArea.Top) Check.True(hit.Slot >= 0 && hit.Slot < count, $"上 {count}枠 {deg}° → {hit.Slot}");
                    else if (hit.Area == RingArea.Bottom) Check.True(hit.Slot >= 0 && hit.Slot < BottomLayout.Default.Slots.Count, $"下 {deg}° → {hit.Slot}");
                    else Check.True(false, $"環の上なのに {hit.Area} （{deg}° r={r}）");
                }
            }
        }
    }

    [Test] static void 全枠が少なくとも一周のどこかで当たる()
    {
        foreach (int count in new[] { 6, 7, 8 })
        {
            var s = Shape(count);
            var seen = Enumerable.Range(0, 1440).Select(i => s.Hit(At(s, i * 0.25))).Where(h => h.Area == RingArea.Top).Select(h => h.Slot).Distinct().Order().ToArray();
            Check.Sequence(Enumerable.Range(0, count), seen);
        }
    }

    [Test] static void クリックを受けるのは環だけ()
    {
        var s = Shape(6);
        Check.False(s.TakesClick(s.Centre), "中央");
        Check.False(s.TakesClick(new ScreenPoint(500, 450)), "中央の縁の内側");
        Check.False(s.TakesClick(new ScreenPoint(900, 500)), "外");
        Check.True(s.TakesClick(new ScreenPoint(500, 400)), "環の内側の縁");
        Check.True(s.TakesClick(new ScreenPoint(500, 200)), "環の外側の縁");
        Check.True(s.TakesClick(new ScreenPoint(500, 300)), "上");
        Check.True(s.TakesClick(new ScreenPoint(500, 700)), "下");
    }

    private static readonly ScreenRect Main = new(0, 0, 1920, 1080);
    private static readonly ScreenRect Left = new(-1920, -200, 0, 880);

    [Test] static void Fit_余裕があれば動かさない()
    {
        Check.Equal(new ScreenPoint(960, 540), RingShape.Fit(new ScreenPoint(960, 540), 100, Main));
        Check.Equal(new ScreenPoint(100, 100), RingShape.Fit(new ScreenPoint(100, 100), 100, Main));
        Check.Equal(new ScreenPoint(1820, 980), RingShape.Fit(new ScreenPoint(1820, 980), 100, Main));
    }

    [Test] static void Fit_端では全体が収まる位置へ寄せる()
    {
        Check.Equal(new ScreenPoint(100, 100), RingShape.Fit(new ScreenPoint(5, 5), 100, Main));
        Check.Equal(new ScreenPoint(1820, 980), RingShape.Fit(new ScreenPoint(1915, 1075), 100, Main));
        Check.Equal(new ScreenPoint(100, 540), RingShape.Fit(new ScreenPoint(5, 540), 100, Main));
        Check.Equal(new ScreenPoint(960, 980), RingShape.Fit(new ScreenPoint(960, 1079), 100, Main));
    }

    [Test] static void Fit_領域が小さければ真ん中()
    {
        Check.Equal(new ScreenPoint(75, 540), RingShape.Fit(new ScreenPoint(10, 540), 100, new ScreenRect(0, 0, 150, 1080)));
        Check.Equal(new ScreenPoint(100, 100), RingShape.Fit(new ScreenPoint(0, 0), 100, new ScreenRect(0, 0, 200, 200)));
        Check.Equal(new ScreenPoint(60, 40), RingShape.Fit(new ScreenPoint(0, 0), 100, new ScreenRect(10, 20, 110, 60)));
    }

    [Test] static void Fit_負座標の画面でも収まる()
    {
        Check.Equal(new ScreenPoint(-100, 500), RingShape.Fit(new ScreenPoint(-3, 500), 100, Left));
        Check.Equal(new ScreenPoint(-1820, -100), RingShape.Fit(new ScreenPoint(-1919, -199), 100, Left));
        Check.Equal(new ScreenPoint(-1000, 300), RingShape.Fit(new ScreenPoint(-1000, 300), 100, Left));
        Check.Equal(new ScreenPoint(-100, 780), RingShape.Fit(new ScreenPoint(5000, 5000), 100, Left));
    }

    [Test] static void Fit_どこに置いても円が収まる()
    {
        foreach (var work in new[] { Main, Left })
        {
            for (int x = work.Left - 50; x < work.Right + 50; x += 37)
            {
                for (int y = work.Top - 50; y < work.Bottom + 50; y += 41)
                {
                    var c = RingShape.Fit(new ScreenPoint(x, y), 150, work);
                    Check.True(c.X - 150 >= work.Left && c.X + 150 <= work.Right && c.Y - 150 >= work.Top && c.Y + 150 <= work.Bottom, $"({x},{y}) → {c}");
                }
            }
        }
    }
}
