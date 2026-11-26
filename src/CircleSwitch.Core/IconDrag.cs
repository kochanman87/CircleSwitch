using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

public enum LeftRelease
{
    None,
    /// <summary>動かさずに離した。今までどおり切替・起動。</summary>
    Click,
    Drop,
}

/// <summary>
/// 左ボタンが「クリック」か「入れ替えのドラッグ」か。
/// 押した枠を出て、かつ一定以上動いた時だけドラッグ（境目の手ぶれでクリックを失わない）。
/// 一度ドラッグになったら、元の枠へ戻して離してもクリックにしない。
/// </summary>
public sealed class IconDrag
{
    private ScreenPoint _start;
    private double _threshold;
    private bool _pressed, _movable;

    public RingHit Source { get; private set; }
    public bool IsDragging { get; private set; }
    public bool IsPressed => _pressed;

    /// <param name="movable">入れ替えられる物（円の上のアプリ）か。外周・空きはクリックだけ。</param>
    public void Press(RingHit hit, bool movable, ScreenPoint point, double threshold)
    {
        (Source, _movable, _start, _threshold) = (hit, movable, point, threshold);
        _pressed = true;
        IsDragging = false;
    }

    /// <returns>今ちょうどドラッグになった。</returns>
    public bool Move(RingHit hit, ScreenPoint point)
    {
        if (!_pressed || !_movable || IsDragging || hit == Source) return false;
        double dx = point.X - _start.X, dy = point.Y - _start.Y;
        if (Math.Sqrt(dx * dx + dy * dy) < _threshold) return false;
        IsDragging = true;
        return true;
    }

    public LeftRelease Release(RingHit hit, ScreenPoint point)
    {
        if (!_pressed) return LeftRelease.None;
        Move(hit, point); // 動いた知らせより先に離しが来ることがある
        var result = !IsDragging ? LeftRelease.Click : hit == Source ? LeftRelease.None : LeftRelease.Drop;
        Cancel();
        return result;
    }

    public void Cancel() => _pressed = IsDragging = false;
}

/// <summary>ドラッグで落とした時に起きること。</summary>
public enum DropAction
{
    None,
    /// <summary>上どうし・下どうしの入れ替え（今まで通り）。</summary>
    Swap,
    /// <summary>上 → 下: 上のアプリをその枠に登録。元の登録は外し、起動中なら上のドラッグ元の位置へ入る。</summary>
    Pin,
    /// <summary>下の登録（起動中）→ 上: 登録を外して落とした位置へ。そこにいたアプリは下のその枠に登録。</summary>
    Unpin,
}

/// <summary>
/// ドラッグの規則（2026-11-24 ユーザー承認）。判断と結果の計算だけ。表示・保存は画面側。
/// 外周の窓は対象外（画面側でドラッグにしない）。途中で呼び出しキーを離したら何もしない（画面側）。
/// </summary>
public static class SlotDrop
{
    /// <summary>上から下へ登録できるアプリか（窓番号などでしか分からない物は起動し直せないので不可）。</summary>
    public static bool CanPin(AppEntry entry) => RegisteredApp.FromRunning(entry.AppKey, entry.Name) is not null;

    /// <param name="source">ドラッグ元の枠の物。</param>
    /// <param name="target">落とした枠の物。null は空き。</param>
    /// <param name="canPin">上のアプリを下へ登録できるか（既定は CanPin）。</param>
    public static DropAction Decide(RingHit from, RingHit to, AppEntry? source, AppEntry? target, Func<AppEntry, bool>? canPin = null)
    {
        canPin ??= CanPin;
        if (from == to || source is null || from.Slot < 0 || to.Slot < 0) return DropAction.None;
        return (from.Area, to.Area) switch
        {
            (RingArea.Top, RingArea.Top) or (RingArea.Bottom, RingArea.Bottom) => DropAction.Swap,
            (RingArea.Top, RingArea.Bottom) => canPin(source) ? DropAction.Pin : DropAction.None,
            // 未起動の登録は上に置けない（上は起動中のアプリの場所）
            (RingArea.Bottom, RingArea.Top) => source.IsRunning && (target is null || canPin(target)) ? DropAction.Unpin : DropAction.None,
            _ => DropAction.None,
        };
    }

    /// <summary>
    /// 設定画面の円の絵でのドラッグ（2026-11-25 ユーザー要望）。規則は本物の円と同じ Decide。
    /// 上は本物も絵もいつも最大数の枠で出る（2026-11-25「案 A」）ので、上の範囲の確認は食い違った時の安全策。
    /// 下は本物に出る枠（bottom の長さ未満）だけ。
    /// </summary>
    /// <param name="top">本物の円と同じ割り当ての上の枠（長さ＝最大数、null は空き）。</param>
    /// <param name="bottom">添字が下の枠番号（長さ＝表示する下の枠数、null は空き）。</param>
    public static DropAction DecideOnDiagram(RingHit from, RingHit to, IReadOnlyList<AppEntry?> top, IReadOnlyList<AppEntry?> bottom,
        Func<AppEntry, bool>? canPin = null)
    {
        if (!Reaches(from, top.Count, bottom.Count) || !Reaches(to, top.Count, bottom.Count)) return DropAction.None;
        AppEntry? At(RingHit h) => h.Area == RingArea.Top ? top[h.Slot] : bottom[h.Slot];
        return Decide(from, to, At(from), At(to), canPin);
    }

    /// <summary>その枠が並びの範囲内か（上は topCount 未満、下は bottomCount 未満）。</summary>
    public static bool Reaches(RingHit hit, int topCount, int bottomCount) => hit.Area switch
    {
        RingArea.Top => hit.Slot >= 0 && hit.Slot < topCount,
        RingArea.Bottom => hit.Slot >= 0 && hit.Slot < bottomCount,
        _ => false,
    };

    /// <summary>
    /// 表示中の写し（上・下の枠）に当てた結果。元の一覧は変えない。
    /// 登録が変わったアプリは Registered を差し替えた別の実体になる（画面側は参照で照合するので、差し替えを伝えること）。
    /// </summary>
    /// <param name="bottom">添字が下の枠番号。</param>
    public static (AppEntry?[] Top, AppEntry?[] Bottom) Apply(
        DropAction action, RingHit from, RingHit to, IReadOnlyList<AppEntry?> top, IReadOnlyList<AppEntry?> bottom)
    {
        var t = top.ToArray();
        var b = bottom.ToArray();
        switch (action)
        {
            case DropAction.Swap when from.Area == RingArea.Top:
                (t[from.Slot], t[to.Slot]) = (t[to.Slot], t[from.Slot]);
                break;
            case DropAction.Swap:
                (b[from.Slot], b[to.Slot]) = (b[to.Slot], b[from.Slot]);
                break;
            case DropAction.Pin:
                var moving = t[from.Slot]!;
                var old = b[to.Slot];
                b[to.Slot] = Pinned(moving);
                t[from.Slot] = old is { IsRunning: true } ? old with { Registered = null } : null;
                break;
            case DropAction.Unpin:
                var leaving = b[from.Slot]!;
                var occupant = t[to.Slot];
                t[to.Slot] = leaving with { Registered = null };
                b[from.Slot] = occupant is null ? null : Pinned(occupant);
                break;
        }
        return (t, b);

        static AppEntry Pinned(AppEntry e) =>
            e with { Registered = RegisteredApp.FromRunning(e.AppKey, e.Name) ?? throw new InvalidOperationException("登録できない物") };
    }

    /// <summary>
    /// 結果を設定へ写す。変わった下の枠だけを書く。
    /// 表示した後に設定画面でその枠が変わっていたら、上書きせず null（Register と同じ考え方）。
    /// 上どうしの入れ替えは設定を変えない（元の設定を返す）。
    /// </summary>
    /// <param name="before">表示中の写しの下の枠（当てる前）。</param>
    /// <param name="after">Apply の結果の下の枠。</param>
    public static AppSettings? Settle(AppSettings settings, DropAction action, RingHit from, RingHit to,
        IReadOnlyList<AppEntry?> before, IReadOnlyList<AppEntry?> after)
    {
        if (action == DropAction.None) return null;
        if (action == DropAction.Swap && from.Area == RingArea.Top) return settings;

        var slots = new[] { from, to }.Where(h => h.Area == RingArea.Bottom).Select(h => h.Slot).Distinct().ToArray();
        foreach (int slot in slots)
            if (!Same(slot < settings.Bottom.Count ? settings.Bottom[slot] : BottomSlot.None, before[slot])) return null;

        if (action == DropAction.Swap) return settings.WithSwapped(from.Slot, to.Slot);

        AppSettings? next = settings;
        foreach (int slot in slots)
            next = after[slot]?.Registered is { } app ? next?.WithPinned(slot, app) : next?.WithUnpinned(slot);
        return next;
    }

    private static bool Same(BottomSlot saved, AppEntry? shown) =>
        shown is null ? saved.Kind != SlotKind.Pinned
        : saved is { Kind: SlotKind.Pinned, App: { } app } && string.Equals(app.AppKey, shown.AppKey, StringComparison.OrdinalIgnoreCase);
}
