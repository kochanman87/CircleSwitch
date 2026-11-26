using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class BranchTrackerTests
{
    private const double Outer = 142, IconRatio = 0.73;
    private static readonly ScreenPoint C = new(960, 520);
    private static readonly ScreenRect Work = new(0, 0, 1920, 1040);

    private static RingShape Ring(int top = 6) => new(C, 50, Outer, top);
    private static RingHit Top(int slot) => new(RingArea.Top, slot);
    private static bool Any(RingHit _) => true;
    private static BranchTracker Tracker(Func<RingHit, bool>? hasBranch = null) => new(hasBranch ?? Any, 150, 3);

    /// <summary>中心から見て、真上を0°とした時計回りの角度・距離の点。</summary>
    private static ScreenPoint At(double deg, double r)
    {
        double rad = deg * Math.PI / 180;
        return new ScreenPoint(C.X + (int)Math.Round(r * Math.Sin(rad)), C.Y - (int)Math.Round(r * Math.Cos(rad)));
    }

    private static ScreenPoint Lerp(ScreenPoint a, ScreenPoint b, int k, int n) =>
        new((int)Math.Round(a.X + (b.X - a.X) * (double)k / n), (int)Math.Round(a.Y + (b.Y - a.Y) * (double)k / n));

    /// <summary>上の枠0（15°）で開いた状態の追跡。</summary>
    private static BranchTracker OpenedAtTop0(RingShape ring, double r, Func<RingHit, bool>? hasBranch = null)
    {
        var t = Tracker(hasBranch);
        Check.Equal(Top(0), t.Update(ring, At(15, r), 0), "前提: 枠0で開く");
        return t;
    }

    // ── 開く・閉じる ──

    [Test] static void 外周のある枠に入ると開く()
    {
        var t = Tracker(h => h == Top(0));
        Check.Equal(Top(0), t.Update(Ring(), At(15, 90), 0));
        Check.Equal(Top(0), t.Open);
    }

    [Test] static void 外周の無い枠では開かない()
    {
        var t = Tracker(h => h == Top(0));
        Check.True(t.Update(Ring(), At(-15, 90), 0) is null);
        Check.True(t.Open is null);
    }

    [Test] static void 中央で閉じる()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        Check.True(t.Update(ring, C, 16) is null);
        Check.True(t.Open is null);
    }

    [Test] static void Resetで消える()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        t.Reset();
        Check.True(t.Open is null);
        Check.True(t.Update(ring, At(15, 200), 1000) is null, "Reset 後に円の外へ出ても開かない");
    }

    [Test] static void 開いた後に円の外へ出ても維持()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        Check.Equal(Top(0), t.Update(ring, At(15, 200), 16));
        Check.Equal(Top(0), t.Update(ring, At(15, 500), 5000), "時間が経っても維持");
        Check.Equal(Top(0), t.Open);
    }

    [Test] static void 最初から円の外なら開かない()
    {
        var t = Tracker();
        Check.True(t.Update(Ring(), At(15, 200), 0) is null);
        Check.True(t.Open is null);
    }

    // ── 隣の枠 ──

    [Test] static void 隣の枠_外向きに移動中は維持()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 100);
        long now = 0;
        foreach (double r in new[] { 100.0, 115, 130 })
        {
            now += 16;
            var p = At(-15, r);
            Check.Equal(Top(1), ring.Hit(p), $"前提: r={r} は隣の枠");
            Check.Equal(Top(0), t.Update(ring, p, now), $"r={r}");
        }
    }

    [Test] static void 隣の枠_強い外向きが続けば猶予を超えても維持()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 85);
        Check.Equal(Top(0), t.Update(ring, At(-15, 85), 16), "隣へ入る");
        long now = 16;
        for (double r = 90; r <= 140; r += 5)
        {
            now += 16;
            var p = At(-15, r);
            Check.Equal(Top(1), ring.Hit(p), $"前提: r={r} は隣の枠");
            Check.Equal(Top(0), t.Update(ring, p, now), $"t={now} r={r}");
        }
        Check.True(now > 150, "猶予を超えている");
    }

    [Test] static void 止まれば猶予の後に隣へ_猶予内は維持()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        var neighbour = At(-15, 90);
        Check.Equal(Top(1), ring.Hit(neighbour), "前提");
        Check.Equal(Top(0), t.Update(ring, neighbour, 16));
        Check.Equal(Top(0), t.Update(ring, neighbour, 140), "猶予内");
        Check.Equal(Top(1), t.Update(ring, neighbour, 160), "猶予後");
        Check.Equal(Top(1), t.Open);
    }

    [Test] static void 猶予は直前の外向きの延長から数える()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        Check.Equal(Top(0), t.Update(ring, At(-15, 90), 16));
        var outward = At(-15, 95);
        Check.Equal(Top(0), t.Update(ring, outward, 32), "外向き（ここで延長）");
        Check.Equal(Top(0), t.Update(ring, outward, 170), "最初の猶予（150）は過ぎているが、延長の分は維持");
        Check.Equal(Top(1), t.Update(ring, outward, 200), "延長から150ms経てば隣へ");
    }

    [Test] static void はっきり内向きなら即切替()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 120);
        Check.Equal(Top(0), t.Update(ring, At(-15, 120), 16));
        Check.Equal(Top(1), t.Update(ring, At(-15, 100), 32));
    }

    [Test] static void 中心寄りの点からの移動は即切替()
    {
        var ring = Ring();
        Check.True(70 < 0.55 * Outer, "前提: 70 は中心寄り");
        var t = OpenedAtTop0(ring, 70);
        Check.Equal(Top(1), t.Update(ring, At(-15, 70), 16));
    }

    [Test] static void 三ピクセル未満の手ぶれは猶予を延長しない()
    {
        var ring = Ring();
        var t = OpenedAtTop0(ring, 90);
        var b = At(-15, 90);
        Check.Equal(Top(0), t.Update(ring, b, 16));
        var shake1 = new ScreenPoint(b.X, b.Y - 2);
        var shake2 = new ScreenPoint(b.X, b.Y - 1);
        Check.Equal(Top(1), ring.Hit(shake1), "前提");
        Check.Equal(Top(0), t.Update(ring, shake1, 32));
        Check.Equal(Top(0), t.Update(ring, shake2, 64));
        Check.Equal(Top(1), t.Update(ring, shake1, 160), "最初の猶予（150）で切り替わる");
    }

    // ── 到達試験 ──

    private static List<(string Name, int Top, RingHit Hit, double Angle)> Parents()
    {
        var list = new List<(string, int, RingHit, double)>();
        foreach (int top in new[] { 6, 8 })
            for (int s = 0; s < top; s++) list.Add(($"上{top}枠-{s}", top, Top(s), RingShape.TopAngle(s, top)));
        for (int s = 0; s < BottomLayout.Default.Slots.Count; s++)
            list.Add(($"下-{s}", 6, new RingHit(RingArea.Bottom, s), BottomLayout.Default.AngleOf(s)));
        return list;
    }

    [Test] static void 到達_親のアイコンから8個のどの子へ直線で動かしても親が開いたままで子に当たる()
    {
        var fails = new List<string>();
        foreach (var (name, top, parent, angle) in Parents())
        {
            var ring = Ring(top);
            var layout = BranchLayout.Create(C, Outer, angle, 8, Work);
            var start = At(angle, IconRatio * Outer);
            for (int child = 0; child < 8; child++)
            {
                var cell = layout.Cells[child];
                double mid = (cell.From + cell.To) / 2, r = (cell.Inner + cell.Outer) / 2;
                double rad = mid * Math.PI / 180;
                var end = new ScreenPoint((int)Math.Round(C.X + r * Math.Sin(rad)), (int)Math.Round(C.Y - r * Math.Cos(rad)));

                var t = Tracker();
                if (t.Update(ring, start, 0) != parent) { fails.Add($"{name}: 前提が崩れた（親が開かない）"); continue; }
                ScreenPoint p = start;
                for (int k = 1; k <= 10; k++)
                {
                    p = Lerp(start, end, k, 10);
                    t.Update(ring, p, 16 * k);
                }
                if (t.Open != parent || layout.Hit(p) != child)
                    fails.Add($"{name} → 子{child}: Open={t.Open} Hit={layout.Hit(p)}");
            }
        }
        Check.True(fails.Count == 0, $"{fails.Count}件 " + string.Join(" / ", fails.Take(12)));
    }

    [Test] static void 到達_親のアイコンから隣のアイコンへ動かして止まれば隣に切り替わる()
    {
        var fails = new List<string>();
        foreach (int top in new[] { 6, 8 })
        {
            var ring = Ring(top);
            var slots = new List<(double Angle, RingHit Hit)>();
            for (int s = 0; s < top; s++) slots.Add(((RingShape.TopAngle(s, top) + 360) % 360, Top(s)));
            for (int s = 0; s < BottomLayout.Default.Slots.Count; s++) slots.Add((BottomLayout.Default.AngleOf(s) % 360, new RingHit(RingArea.Bottom, s)));
            slots = slots.OrderBy(x => x.Angle).ToList();

            for (int i = 0; i < slots.Count; i++)
            {
                int j = (i + 1) % slots.Count;
                foreach (var (a, b) in new[] { (slots[i], slots[j]), (slots[j], slots[i]) })
                {
                    var from = At(a.Angle, IconRatio * Outer);
                    var to = At(b.Angle, IconRatio * Outer);
                    var t = Tracker();
                    if (t.Update(ring, from, 0) != a.Hit) { fails.Add($"上{top}枠 {a.Hit}: 前提が崩れた"); continue; }
                    for (int k = 1; k <= 10; k++) t.Update(ring, Lerp(from, to, k, 10), 16 * k);
                    var result = t.Update(ring, to, 16 * 10 + 160);
                    if (ring.Hit(to) != b.Hit) fails.Add($"上{top}枠 {b.Hit}: 前提が崩れた（アイコンの位置が別の枠）");
                    else if (result != b.Hit) fails.Add($"上{top}枠 {a.Hit} → {b.Hit}: Open={result}");
                }
            }
        }
        Check.True(fails.Count == 0, $"{fails.Count}件 " + string.Join(" / ", fails.Take(12)));
    }
}
