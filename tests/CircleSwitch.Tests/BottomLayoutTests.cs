using System;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>下の最大数と角度の決め方（2026-11-24 ユーザー承認）。物理px の当たり判定は RingShape 経由で確かめる。</summary>
internal static class BottomLayoutTests
{
    private static RingShape Shape(BottomLayout layout, int top = 6) => new(new ScreenPoint(500, 500), 100, 300, top) { Bottom = layout };

    /// <summary>中心から見て、真上を0°とした時計回りの角度 deg・距離 r の点。</summary>
    private static ScreenPoint At(RingShape s, double deg, double r = 250)
    {
        double rad = deg * Math.PI / 180;
        return new ScreenPoint(s.Centre.X + (int)Math.Round(r * Math.Sin(rad)), s.Centre.Y - (int)Math.Round(r * Math.Cos(rad)));
    }

    private static void Near(double expected, double actual, string? label = null) =>
        Check.True(Math.Abs(expected - actual) < 1e-9, $"{label} 期待={expected} 実際={actual}");

    private static BottomLayout Fixed(int max) => BottomLayout.Create(BottomAngleMode.Fixed, max, _ => false);
    private static BottomLayout Auto(int max, params int[] pinned) => BottomLayout.Create(BottomAngleMode.Auto, max, pinned.Contains);

    private static RingHit B(int slot) => new(RingArea.Bottom, slot);

    // ── 固定角度 ──

    [Test] static void 固定角度の6枠は従来と同じ角度()
    {
        var layout = Fixed(6);
        Check.Sequence(Enumerable.Range(0, 6), layout.Slots);
        for (int i = 0; i < 6; i++) Near(105 + 30 * i, layout.AngleOf(i), $"下 {i}");
        Near(30, layout.Width);
        Check.Equal(6, BottomLayout.Default.Slots.Count);
        Check.Equal(BottomAngleMode.Fixed, BottomLayout.Default.Mode);
    }

    [Test] static void 固定角度は最大数で等分し_空きの枠も幅を取る()
    {
        foreach (int max in new[] { 1, 2, 5, 8, 12 })
        {
            var layout = BottomLayout.Create(BottomAngleMode.Fixed, max, i => i == 0); // 登録の有無は関係ない
            Check.Equal(max, layout.Slots.Count, $"{max}枠");
            Near(180.0 / max, layout.Width, $"{max}枠の幅");
            for (int i = 0; i < max; i++) Near(90 + (i + 0.5) * 180.0 / max, layout.AngleOf(i), $"{max}枠 {i}");
        }
    }

    [Test] static void 固定角度の各枠の中心でその枠に当たる()
    {
        foreach (int max in new[] { 1, 3, 6, 7, 12 })
        {
            var s = Shape(Fixed(max));
            for (int slot = 0; slot < max; slot++)
                Check.Equal(B(slot), s.Hit(At(s, s.Bottom.AngleOf(slot))), $"{max}枠 {slot}");
        }
    }

    [Test] static void 固定角度12枠の境目と端()
    {
        var layout = Fixed(12);
        Check.Equal(B(0), layout.HitAt(90));
        Check.Equal(B(0), layout.HitAt(104.99));
        Check.Equal(B(1), layout.HitAt(105));
        Check.Equal(B(11), layout.HitAt(269.99));
        Check.Equal(B(11), layout.HitAt(270), "端は最後の枠へ寄せる");
        Check.Equal(B(0), layout.HitAt(80), "範囲外は端へ寄せる");
    }

    [Test] static void 真右は下の最初の枠で_真左は上()
    {
        foreach (var layout in new[] { Fixed(1), Fixed(12), Auto(6, 2, 4) })
        {
            var s = Shape(layout);
            Check.Equal(B(layout.Slots[0]), s.Hit(new ScreenPoint(750, 500)), $"右 {layout.Mode}{layout.Slots.Count}");
            Check.Equal(RingArea.Top, s.Hit(new ScreenPoint(250, 500)).Area, $"左 {layout.Mode}{layout.Slots.Count}");
        }
    }

    [Test] static void 最大数は1から12に収める()
    {
        Check.Equal(1, Fixed(0).Max);
        Check.Equal(1, Fixed(-5).Slots.Count);
        Check.Equal(12, Fixed(13).Max);
        Check.Equal(12, Fixed(int.MaxValue).Slots.Count);
    }

    // ── 自動角度 ──

    [Test] static void 自動角度は登録した枠だけを番号順に詰めて等分する()
    {
        var layout = Auto(8, 7, 1, 4);
        Check.Sequence(new[] { 1, 4, 7 }, layout.Slots);
        Near(60, layout.Width);
        Near(120, layout.AngleOf(1));
        Near(180, layout.AngleOf(4));
        Near(240, layout.AngleOf(7));
        Check.False(layout.IsBlank);
    }

    [Test] static void 自動角度では空きの枠が並ばない_プラスの枠が無い()
    {
        var layout = Auto(6, 0, 5);
        foreach (int empty in new[] { 1, 2, 3, 4 }) Check.False(layout.Shows(empty), $"空き {empty}");
        Check.True(layout.Shows(0) && layout.Shows(5));
        var s = Shape(layout);
        for (double deg = 90; deg < 270; deg += 0.5)
        {
            var hit = s.Hit(At(s, deg));
            Check.True(hit.Area == RingArea.Bottom && (hit.Slot == 0 || hit.Slot == 5), $"{deg}° → {hit}");
        }
    }

    [Test] static void 自動角度の境目()
    {
        var layout = Auto(6, 0, 5);
        Check.Equal(B(0), layout.HitAt(90));
        Check.Equal(B(0), layout.HitAt(179.99));
        Check.Equal(B(5), layout.HitAt(180));
        Check.Equal(B(5), layout.HitAt(270));
    }

    [Test] static void 自動角度は最大数より後ろの登録を数えない()
    {
        var settings = new AppSettings
        {
            BottomAngle = BottomAngleMode.Auto, BottomMaxSlots = 3,
            Bottom = Enumerable.Range(0, 12).Select(i => i is 1 or 5 or 11
                ? new BottomSlot(SlotKind.Pinned, new RegisteredApp($@"C:\{i}.exe", $"{i}", $@"C:\{i}.exe")) : BottomSlot.None).ToArray(),
        }.Normalize();
        Check.Sequence(new[] { 1 }, BottomLayout.For(settings).Slots);
        Check.Sequence(new[] { 0, 1, 2 }, BottomLayout.For(settings with { BottomAngle = BottomAngleMode.Fixed }).Slots);
    }

    [Test] static void 自動角度で登録0個なら下半分は何も選べない1つの領域()
    {
        var layout = Auto(6);
        Check.True(layout.IsBlank);
        Near(180, layout.Width);
        Near(180, layout.AngleOf(-1));
        var s = Shape(layout);
        for (double deg = 90; deg < 270; deg += 0.5)
            Check.Equal(B(-1), s.Hit(At(s, deg)), $"{deg}°");
        // 押しても取消にしない（クリックを受け取る）。中央・外は今まで通り
        Check.True(s.TakesClick(At(s, 180)));
        Check.False(s.TakesClick(s.Centre));
        Check.False(s.TakesClick(new ScreenPoint(900, 900)));
        Check.Equal(RingArea.Top, s.Hit(At(s, 0)).Area, "上は変わらない");
    }

    [Test] static void 固定角度は登録0個でも何も選べない領域にならない() =>
        Check.False(Fixed(6).IsBlank);

    [Test] static void Recountは決め方と最大数を保って登録だけ数え直す()
    {
        var layout = Auto(8, 1, 4);
        var after = layout.Recount(i => i == 4);
        Check.Equal(BottomAngleMode.Auto, after.Mode);
        Check.Equal(8, after.Max);
        Check.Sequence(new[] { 4 }, after.Slots);
        Check.True(layout.Recount(_ => false).IsBlank);
        Check.Sequence(Enumerable.Range(0, 5), Fixed(5).Recount(_ => false).Slots);
    }

    [Test] static void 全周を回しても範囲外の番号が出ない()
    {
        foreach (var layout in new[] { Fixed(1), Fixed(6), Fixed(12), Auto(12, 0, 11), Auto(12, 3), Auto(12) })
        {
            var s = Shape(layout, 8);
            foreach (double r in new[] { 102.0, 200, 298 })
                for (double deg = 0; deg < 360; deg += 0.25)
                {
                    var hit = s.Hit(At(s, deg, r));
                    if (hit.Area == RingArea.Top) Check.True(hit.Slot is >= 0 and < 8, $"上 {deg}°");
                    else if (hit.Area == RingArea.Bottom) Check.True(layout.IsBlank ? hit.Slot == -1 : layout.Shows(hit.Slot), $"下 {deg}° → {hit.Slot}");
                    else Check.True(false, $"環の上なのに {hit.Area}（{deg}° r={r}）");
                }
        }
    }
}
