using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>ドラッグの規則（2026-11-24 ユーザー承認）: SlotDrop の判断・結果・設定への写し。</summary>
internal static class DropTests
{
    private static RingHit T(int n) => new(RingArea.Top, n);
    private static RingHit B(int n) => new(RingArea.Bottom, n);
    private static readonly RingHit Centre = new(RingArea.Centre), Outside = new(RingArea.Outside), Blank = new(RingArea.Bottom, -1);

    private static string Path(string key) => $@"C:\Apps\{key}.exe";

    /// <summary>起動中（窓1つ）。登録していない。</summary>
    private static AppEntry Run(string key) => new(Path(key), key, [new AppWindowInfo(key.Length, Path(key), key, "t", 0)], null);

    /// <summary>登録済み。running なら窓1つ。</summary>
    private static AppEntry Pin(string key, bool running = true) =>
        new(Path(key), key, running ? [new AppWindowInfo(key.Length, Path(key), key, "t", 0)] : [], new RegisteredApp(Path(key), key, Path(key)));

    /// <summary>窓番号でしか分からない（登録できない）起動中の物。</summary>
    private static AppEntry Loose(int handle) => new($"hwnd:{handle}", "x", [new AppWindowInfo(handle, $"hwnd:{handle}", "x", "t", 0)], null);

    private static string Keys(IEnumerable<AppEntry?> slots) =>
        string.Join(",", slots.Select(e => e is null ? "-" : e.Name + (e.Registered is null ? "" : "*")));

    private static AppSettings SettingsOf(IReadOnlyList<AppEntry?> bottom) =>
        new AppSettings
        {
            Bottom = bottom.Select(e => e?.Registered is { } app ? new BottomSlot(SlotKind.Pinned, app) : BottomSlot.None).ToArray(),
        }.Normalize();

    private static string Saved(AppSettings s, int count = 6) =>
        string.Join(",", s.Bottom.Take(count).Select(b => b.App?.Name ?? "-"));

    /// <summary>判断→当てる→設定へ写す。設定は表示中の写しと同じ物から始める。</summary>
    private static (DropAction Action, string Top, string Bottom, string Saved) Drop(
        RingHit from, RingHit to, AppEntry?[] top, AppEntry?[] bottom)
    {
        AppEntry? At(RingHit h) => h.Area == RingArea.Top ? top[h.Slot] : bottom[h.Slot];
        var action = SlotDrop.Decide(from, to, At(from), At(to));
        if (action == DropAction.None) return (action, Keys(top), Keys(bottom), "");
        var (t, b) = SlotDrop.Apply(action, from, to, top, bottom);
        var next = SlotDrop.Settle(SettingsOf(bottom), action, from, to, bottom, b);
        Check.True(next is not null, "設定へ写せる");
        // 写した設定が、表示中の写しと一致する
        for (int i = 0; i < b.Length; i++)
            Check.Equal(b[i]?.Registered?.AppKey, next!.Bottom[i].App?.AppKey, $"設定と表示の一致 {i}");
        return (action, Keys(t), Keys(b), Saved(next!, b.Length));
    }

    // ── 上どうし・下どうし（今まで通り） ──

    [Test] static void ドロップ_上どうしは入れ替えで_設定は変えない()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var r = Drop(T(0), T(1), top, bottom);
        Check.Equal(DropAction.Swap, r.Action);
        Check.Equal("b,a,-,-,-,-", r.Top);
        Check.Equal("p*,-,-,-,-,-", r.Bottom);
        Check.Equal("p,-,-,-,-,-", r.Saved);
        Check.Equal("-,b,a,-,-,-", Drop(T(0), T(2), top, bottom).Top, "空きへも動ける");
    }

    [Test] static void ドロップ_下どうしは入れ替えで_空きへも動き_設定も入れ替わる()
    {
        AppEntry?[] top = [Run("a"), null, null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), Pin("q", running: false), null, null, null, null];
        var r = Drop(B(0), B(1), top, bottom);
        Check.Equal(DropAction.Swap, r.Action);
        Check.Equal("q*,p*,-,-,-,-", r.Bottom);
        Check.Equal("q,p,-,-,-,-", r.Saved);

        var empty = Drop(B(0), B(4), top, bottom);
        Check.Equal(DropAction.Swap, empty.Action);
        Check.Equal("-,q*,-,-,p*,-", empty.Bottom);
        Check.Equal("-,q,-,-,p,-", empty.Saved);
        Check.Equal("a,-,-,-,-,-", empty.Top, "上は変わらない");
    }

    [Test] static void ドロップ_下の未起動どうしも入れ替えられる()
    {
        AppEntry?[] bottom = [Pin("p", running: false), Pin("q", running: false), null, null, null, null];
        Check.Equal(DropAction.Swap, SlotDrop.Decide(B(0), B(1), bottom[0], bottom[1]));
    }

    // ── 上 → 下 ──

    [Test] static void ドロップ_上から下の空きへは_その枠に登録し上は空く()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var r = Drop(T(1), B(2), top, bottom);
        Check.Equal(DropAction.Pin, r.Action);
        Check.Equal("a,-,-,-,-,-", r.Top);
        Check.Equal("p*,-,b*,-,-,-", r.Bottom);
        Check.Equal("p,-,b,-,-,-", r.Saved);
    }

    [Test] static void ドロップ_上から下の起動中の登録へは入れ替え_外れた方は上のドラッグ元へ()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var r = Drop(T(1), B(0), top, bottom);
        Check.Equal(DropAction.Pin, r.Action);
        Check.Equal("a,p,-,-,-,-", r.Top, "p は登録が外れて上の1番へ");
        Check.Equal("b*,-,-,-,-,-", r.Bottom);
        Check.Equal("b,-,-,-,-,-", r.Saved);
    }

    [Test] static void ドロップ_上から下の未起動の登録へは入れ替え_外れた方は上に出ず元の位置は空く()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p", running: false), null, null, null, null, null];
        var r = Drop(T(0), B(0), top, bottom);
        Check.Equal(DropAction.Pin, r.Action);
        Check.Equal("-,b,-,-,-,-", r.Top);
        Check.Equal("a*,-,-,-,-,-", r.Bottom);
        Check.Equal("a,-,-,-,-,-", r.Saved);
    }

    [Test] static void ドロップ_上の登録できない物は下へ移せない()
    {
        var loose = Loose(77);
        Check.Equal(DropAction.None, SlotDrop.Decide(T(0), B(0), loose, null));
        Check.Equal(DropAction.None, SlotDrop.Decide(T(0), B(0), loose, Pin("p")));
        Check.Equal(DropAction.Swap, SlotDrop.Decide(T(0), T(1), loose, null), "上どうしは動かせる");
    }

    // ── 下 → 上 ──

    [Test] static void ドロップ_下の起動中から上の空きへは_登録を外して移り下は空く()
    {
        AppEntry?[] top = [Run("a"), null, null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), Pin("q"), null, null, null, null];
        var r = Drop(B(1), T(3), top, bottom);
        Check.Equal(DropAction.Unpin, r.Action);
        Check.Equal("a,-,-,q,-,-", r.Top);
        Check.Equal("p*,-,-,-,-,-", r.Bottom);
        Check.Equal("p,-,-,-,-,-", r.Saved);
    }

    [Test] static void ドロップ_下の起動中から上のアプリへは入れ替え_上にいた方が下のその枠に登録()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var r = Drop(B(0), T(1), top, bottom);
        Check.Equal(DropAction.Unpin, r.Action);
        Check.Equal("a,p,-,-,-,-", r.Top);
        Check.Equal("b*,-,-,-,-,-", r.Bottom);
        Check.Equal("b,-,-,-,-,-", r.Saved);
    }

    [Test] static void ドロップ_下の未起動の登録は上へ移せない()
    {
        var idle = Pin("p", running: false);
        Check.Equal(DropAction.None, SlotDrop.Decide(B(0), T(0), idle, null), "上の空きへ");
        Check.Equal(DropAction.None, SlotDrop.Decide(B(0), T(1), idle, Run("a")), "上のアプリへ");
    }

    [Test] static void ドロップ_上にいた物が登録できないなら下から上への入れ替えはしない()
    {
        Check.Equal(DropAction.None, SlotDrop.Decide(B(0), T(0), Pin("p"), Loose(5)));
        Check.Equal(DropAction.Unpin, SlotDrop.Decide(B(0), T(0), Pin("p"), Run("a")));
    }

    // ── 起きない物 ──

    [Test] static void ドロップ_同じ枠_空きから_中央_外_何も選べない下半分は何もしない()
    {
        var a = Run("a");
        Check.Equal(DropAction.None, SlotDrop.Decide(T(0), T(0), a, a));
        Check.Equal(DropAction.None, SlotDrop.Decide(B(0), B(0), Pin("p"), Pin("p")));
        Check.Equal(DropAction.None, SlotDrop.Decide(T(0), T(1), null, a), "空きはドラッグ元にならない");
        foreach (var other in new[] { Centre, Outside, Blank })
        {
            Check.Equal(DropAction.None, SlotDrop.Decide(T(0), other, a, null), $"上→{other}");
            Check.Equal(DropAction.None, SlotDrop.Decide(B(0), other, Pin("p"), null), $"下→{other}");
            Check.Equal(DropAction.None, SlotDrop.Decide(other, T(0), a, null), $"{other}→上");
        }
    }

    [Test] static void ドロップ_呼び出しキーを途中で離すとドラッグは消え_落とさない()
    {
        // 画面側は離した合図で円を閉じ（Dismiss → CancelLeft）、その後の離しは Drop にならない
        var drag = new IconDrag();
        drag.Press(T(0), true, new ScreenPoint(0, 0), 5);
        Check.True(drag.Move(B(0), new ScreenPoint(0, 50)));
        drag.Cancel();
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.None, drag.Release(B(0), new ScreenPoint(0, 50)));
    }

    // ── 当てる・写す ──

    [Test] static void ドロップ_当てても元の一覧は変えず_登録が変わった物だけ別の実体になる()
    {
        AppEntry?[] top = [Run("a"), Run("b"), null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var (t, b) = SlotDrop.Apply(DropAction.Pin, T(1), B(0), top, bottom);
        Check.Equal("a,b,-,-,-,-", Keys(top));
        Check.Equal("p*,-,-,-,-,-", Keys(bottom));
        Check.True(ReferenceEquals(top[0], t[0]), "触れていない枠は同じ実体");
        Check.False(ReferenceEquals(top[1], b[0]), "登録した物は別の実体");
        Check.Equal(top[1]!.AppKey, b[0]!.AppKey);
        Check.True(b[0]!.Registered is not null);
        Check.True(t[1]!.Registered is null, "外れた物は登録なし");

        var (t2, _) = SlotDrop.Apply(DropAction.Swap, T(0), T(1), top, bottom);
        Check.True(ReferenceEquals(top[0], t2[1]) && ReferenceEquals(top[1], t2[0]), "入れ替えは同じ実体のまま");
    }

    [Test] static void ドロップ_表示した後に設定画面でその枠が変わっていたら書かない()
    {
        AppEntry?[] top = [Run("a"), null, null, null, null, null];
        AppEntry?[] bottom = [Pin("p"), null, null, null, null, null];
        var changed = SettingsOf(bottom).WithPinned(0, new RegisteredApp(Path("z"), "z", Path("z")))!;
        var (t, b) = SlotDrop.Apply(DropAction.Pin, T(0), B(0), top, bottom);
        Check.True(SlotDrop.Settle(changed, DropAction.Pin, T(0), B(0), bottom, b) is null, "登録が差し替わっていた");

        var filled = SettingsOf(bottom).WithPinned(2, new RegisteredApp(Path("z"), "z", Path("z")))!;
        var (_, b2) = SlotDrop.Apply(DropAction.Pin, T(0), B(2), top, bottom);
        Check.True(SlotDrop.Settle(filled, DropAction.Pin, T(0), B(2), bottom, b2) is null, "空きだった枠に登録が入っていた");

        var other = SettingsOf(bottom).WithPinned(3, new RegisteredApp(Path("z"), "z", Path("z")))!;
        var ok = SlotDrop.Settle(other, DropAction.Pin, T(0), B(0), bottom, b);
        Check.Equal("a,-,-,z,-,-", Saved(ok!), "他の枠の変更は残して書く");
    }

    [Test] static void ドロップ_何もしない判断は設定へ写さない() =>
        Check.True(SlotDrop.Settle(new AppSettings().Normalize(), DropAction.None, T(0), B(0), new AppEntry?[6], new AppEntry?[6]) is null);

    [Test] static void ドロップ_登録した物が隠れた枠にもあれば_隠れた方は外す()
    {
        // 最大数を4に減らし、5番目（隠れた枠）に a がある。上の a を下の0番へ登録すると、隠れた方は外れる（暫定）
        var hidden = new AppSettings
        {
            BottomMaxSlots = 4,
            Bottom = [BottomSlot.None, BottomSlot.None, BottomSlot.None, BottomSlot.None, new BottomSlot(SlotKind.Pinned, new RegisteredApp(Path("a"), "a", Path("a")))],
        }.Normalize();
        AppEntry?[] top = [Run("a"), null, null, null, null, null];
        AppEntry?[] bottom = [null, null, null, null];
        var (_, b) = SlotDrop.Apply(DropAction.Pin, T(0), B(0), top, bottom);
        var next = SlotDrop.Settle(hidden, DropAction.Pin, T(0), B(0), bottom, b)!;
        Check.Equal("a,-,-,-,-,-", Saved(next));
    }
}
