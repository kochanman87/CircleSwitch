using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

public enum RingArea { Centre, Top, Bottom, Outside }

/// <param name="Slot">Top / Bottom の時だけ意味がある。下の -1 は、登録が無い時の「何も選べない下半分」（BottomLayout.IsBlank）。</param>
public readonly record struct RingHit(RingArea Area, int Slot = -1);

/// <summary>
/// 円の方向判定。物理ピクセル。角度は真上が0°、時計回り。
/// 上の枠は番号の若い順に真上から左右へ（偶数＝右、奇数＝左）。枠数が変わっても左右の並び順は変わらない。
/// 下の枠は右から時計回り。並び（どの枠が何度か）は Bottom が決める。
/// </summary>
public sealed record RingShape(ScreenPoint Centre, double Inner, double Outer, int TopCount)
{
    /// <summary>下半分の並び。既定は固定角度の6枠（従来と同じ）。</summary>
    public BottomLayout Bottom { get; init; } = BottomLayout.Default;

    public RingHit Hit(ScreenPoint p)
    {
        double dx = p.X - Centre.X, dy = p.Y - Centre.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < Inner) return new RingHit(RingArea.Centre);
        if (distance > Outer) return new RingHit(RingArea.Outside);

        double angle = Math.Atan2(dx, -dy) * 180 / Math.PI; // -180..180
        if (angle is >= -90 and < 90)
        {
            int position = Math.Min(TopCount - 1, (int)((angle + 90) / TopWidth(TopCount)));
            int left = TopCount / 2;
            int slot = position >= left ? 2 * (position - left) : 2 * (left - 1 - position) + 1;
            return new RingHit(RingArea.Top, slot);
        }

        if (angle < 0) angle += 360;
        return Bottom.HitAt(angle);
    }

    /// <summary>
    /// クリックを受け取る所。中央と外は素通しする（Shift＋クリックの範囲選択を壊さない）。
    /// 何も選べない下半分（登録0個の自動角度）も受け取る（押しても取消にしない。2026-11-24 ユーザー決定）。
    /// </summary>
    public bool TakesClick(ScreenPoint p) => Hit(p).Area is RingArea.Top or RingArea.Bottom;

    public static double TopWidth(int count) => 180.0 / count;

    /// <summary>
    /// 枠（扇形）にきれいに収まるアイコンの一辺。標準の大きさ（preferred）を上限に、
    /// アイコンの中心（radius）に置いて扇形の両辺・内側・外側に触れない円の直径 × Tuning.IconFitFill まで縮める。
    /// 2026-11-25: 弧の長さだけで決めていたため、狭い枠（12枠で15°）で四角いアイコンの角がはみ出していた（ユーザー指摘）。
    /// </summary>
    /// <param name="inner">アイコンを置ける帯の内側の半径（枠の内縁）。</param>
    /// <param name="outer">同じく外側の半径（外縁の色の帯の内側）。</param>
    /// <param name="widthDegrees">枠の角度。両側の隙間（各 0.8°）を除いて計算する。</param>
    public static double IconSize(double preferred, double radius, double inner, double outer, double widthDegrees)
    {
        double half = Math.Max(0, widthDegrees / 2 - 0.8) * Math.PI / 180;
        double room = Math.Min(radius * Math.Sin(half), Math.Min(radius - inner, outer - radius));
        return Math.Clamp(2 * room * Tuning.IconFitFill, 0, preferred);
    }

    public static double TopAngle(int slot, int count)
    {
        int left = count / 2;
        int position = slot % 2 == 0 ? left + slot / 2 : left - 1 - slot / 2;
        return -90 + (position + 0.5) * TopWidth(count);
    }

    /// <summary>円が作業領域に収まる中心。領域の方が小さければ、その真ん中。</summary>
    public static ScreenPoint Fit(ScreenPoint cursor, int radius, ScreenRect work) =>
        new(FitAxis(cursor.X, radius, work.Left, work.Right), FitAxis(cursor.Y, radius, work.Top, work.Bottom));

    private static int FitAxis(int value, int radius, int from, int to) =>
        to - from <= radius * 2 ? from + (to - from) / 2 : Math.Clamp(value, from + radius, to - radius);
}

/// <summary>下の角度の決め方（2026-11-24 ユーザー決定）。</summary>
public enum BottomAngleMode
{
    /// <summary>下半分 180° を最大数で等分。空きは「+」の枠として幅を取る。</summary>
    Fixed,
    /// <summary>登録している枠だけを枠番号順に詰めて、180° を登録数で等分。「+」は出さない（登録は設定画面からだけ）。</summary>
    Auto,
}

/// <summary>
/// 下半分の並び。角度は真上が0°・時計回り（下半分は 90°〜270°、右から）。
/// Slots[i] は右から i 番目に置く枠の番号。枠番号は設定の Bottom の添字のまま（並びが変わっても登録の位置は変えない）。
/// Slots が空（自動角度で登録0個）なら、下半分は何も選べない1つの領域（番号 -1）。
/// </summary>
public sealed class BottomLayout
{
    public BottomAngleMode Mode { get; }
    public int Max { get; }
    public IReadOnlyList<int> Slots { get; }

    private BottomLayout(BottomAngleMode mode, int max, int[] slots) => (Mode, Max, Slots) = (mode, max, slots);

    /// <summary>従来どおりの固定角度・6枠。設定を読む前の既定。</summary>
    public static readonly BottomLayout Default = Create(BottomAngleMode.Fixed, Tuning.BottomMaxSlots, _ => false);

    /// <param name="max">下の最大枠数（範囲は Tuning.BottomMinSlots..BottomMostSlots に収める）。</param>
    /// <param name="isPinned">その枠に登録があるか（自動角度でだけ使う）。</param>
    public static BottomLayout Create(BottomAngleMode mode, int max, Func<int, bool> isPinned)
    {
        max = Math.Clamp(max, Tuning.BottomMinSlots, Tuning.BottomMostSlots);
        var all = Enumerable.Range(0, max);
        return new BottomLayout(mode, max, (mode == BottomAngleMode.Auto ? all.Where(isPinned) : all).ToArray());
    }

    /// <summary>設定どおりの並び（範囲外の枠の登録は数えない）。</summary>
    public static BottomLayout For(AppSettings settings) =>
        Create(settings.BottomAngle, settings.BottomMaxSlots, i => i < settings.Bottom.Count && settings.Bottom[i].Kind == SlotKind.Pinned);

    /// <summary>同じ決め方で、登録の有無だけ変わった時の並び（ドラッグで登録を外した時など）。</summary>
    public BottomLayout Recount(Func<int, bool> isPinned) => Create(Mode, Max, isPinned);

    /// <summary>何も選べない下半分か（自動角度で登録0個）。</summary>
    public bool IsBlank => Slots.Count == 0;

    /// <summary>1枠の幅（度）。何も選べない下半分なら 180。</summary>
    public double Width => 180.0 / Math.Max(1, Slots.Count);

    public bool Shows(int slot) => slot >= 0 && Slots.Contains(slot);

    /// <summary>その枠の中心の角度。並んでいない枠（と -1）は下半分の真ん中（180°）。</summary>
    public double AngleOf(int slot)
    {
        int position = slot < 0 ? -1 : IndexOf(slot);
        return position < 0 ? 180 : 90 + (position + 0.5) * Width;
    }

    /// <param name="angle">90〜270（両端を含む。範囲外は端へ寄せる）。</param>
    public RingHit HitAt(double angle)
    {
        if (IsBlank) return new RingHit(RingArea.Bottom, -1);
        int position = Math.Clamp((int)((angle - 90) / Width), 0, Slots.Count - 1);
        return new RingHit(RingArea.Bottom, Slots[position]);
    }

    private int IndexOf(int slot)
    {
        for (int i = 0; i < Slots.Count; i++)
            if (Slots[i] == slot) return i;
        return -1;
    }
}
