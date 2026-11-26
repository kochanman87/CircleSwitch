using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>
/// 設定画面の円の絵でのドラッグ（2026-11-25 ユーザー要望）: SlotDrop.DecideOnDiagram と、本体の割り当ての写し（SlotAllocator.Copy）。
/// 上は本物も絵もいつも最大数の枠（2026-11-25「案 A」）。規則そのものは本物の円と同じ（DropTests）。
/// </summary>
internal static class DiagramDropTests
{
    private static RingHit T(int n) => new(RingArea.Top, n);
    private static RingHit B(int n) => new(RingArea.Bottom, n);

    private static string Path(string key) => $@"C:\Apps\{key}.exe";

    private static AppEntry Run(string key) => new(Path(key), key, [new AppWindowInfo(key.Length, Path(key), key, "t", 0)], null);

    private static AppEntry Pin(string key, bool running = true) =>
        new(Path(key), key, running ? [new AppWindowInfo(key.Length, Path(key), key, "t", 0)] : [], new RegisteredApp(Path(key), key, Path(key)));

    private static string Keys(IEnumerable<AppEntry?> slots) => string.Join(",", slots.Select(e => e?.Name ?? "-"));

    /// <summary>最大数6の上。</summary>
    private static readonly AppEntry?[] Top6 = [Run("a"), Run("b"), null, null, null, null];

    private static readonly AppEntry?[] Bottom6 = [Pin("p"), Pin("q", running: false), null, null, null, null];

    private static DropAction On(RingHit from, RingHit to, AppEntry?[]? top = null, AppEntry?[]? bottom = null) =>
        SlotDrop.DecideOnDiagram(from, to, top ?? Top6, bottom ?? Bottom6);

    // ── 上どうし ──

    [Test] static void 絵のドラッグ_上どうしは入れ替え_空きへは移動()
    {
        Check.Equal(DropAction.Swap, On(T(0), T(1)), "入れ替え");
        Check.Equal(DropAction.Swap, On(T(0), T(5)), "本物に出ている空きへは移動");
        var (t, _) = SlotDrop.Apply(DropAction.Swap, T(0), T(5), Top6, Bottom6);
        Check.Equal("-,b,-,-,-,a", Keys(t));
    }

    [Test] static void 絵のドラッグ_最大8ならアプリが少なくても6番7番の空きへ落とせる()
    {
        AppEntry?[] top8 = [Run("a"), Run("b"), null, null, null, null, null, null];
        Check.Equal(DropAction.Swap, On(T(0), T(7), top8), "上→最後の空き");
        Check.Equal(DropAction.Unpin, On(B(0), T(6), top8), "下の登録（起動中）→6番の空き");
        Check.Equal(DropAction.None, On(T(0), T(8), top8), "最大数を超える番号は不可");
    }

    // ── 上と下の間（本物の円と同じ決まり） ──

    [Test] static void 絵のドラッグ_上から下の空きは登録_下の登録へは入れ替え()
    {
        Check.Equal(DropAction.Pin, On(T(0), B(2)), "空きへ登録");
        Check.Equal(DropAction.Pin, On(T(0), B(0)), "登録（起動中）と入れ替え");
        Check.Equal(DropAction.Pin, On(T(0), B(1)), "登録（未起動）と入れ替え");
        var (t, b) = SlotDrop.Apply(DropAction.Pin, T(0), B(0), Top6, Bottom6);
        Check.Equal("p,b,-,-,-,-", Keys(t), "元の登録（起動中）は上のドラッグ元へ");
        Check.Equal("a,q,-,-,-,-", Keys(b));
    }

    [Test] static void 絵のドラッグ_下の起動中は上へ解除_未起動は止める()
    {
        Check.Equal(DropAction.Unpin, On(B(0), T(2)), "空きへ解除");
        Check.Equal(DropAction.Unpin, On(B(0), T(1)), "上のアプリと入れ替えで解除");
        Check.Equal(DropAction.None, On(B(1), T(2)), "未起動は上に置けない");
        var (t, b) = SlotDrop.Apply(DropAction.Unpin, B(0), T(1), Top6, Bottom6);
        Check.Equal("a,p,-,-,-,-", Keys(t));
        Check.Equal("b,q,-,-,-,-", Keys(b), "上にいたアプリは下のその枠に登録");
    }

    [Test] static void 絵のドラッグ_登録できない上のアプリは下へ動かせない()
    {
        AppEntry?[] top = [new AppEntry("hwnd:9", "x", [new AppWindowInfo(9, "hwnd:9", "x", "t", 0)], null), null, null, null, null, null];
        Check.Equal(DropAction.None, On(T(0), B(2), top));
        Check.Equal(DropAction.None, On(B(0), T(0), top), "そのアプリと入れ替える解除も不可");
    }

    [Test] static void 絵のドラッグ_下の範囲外や空きや中央や外は動かない()
    {
        Check.Equal(DropAction.None, On(T(0), B(6)), "本物の下の枠数を超える");
        Check.Equal(DropAction.None, On(T(0), B(-1)), "何も選べない下半分");
        Check.Equal(DropAction.None, On(T(2), T(0)), "空きからは動かせない");
        Check.Equal(DropAction.None, On(T(0), new RingHit(RingArea.Centre)));
        Check.Equal(DropAction.None, On(T(0), new RingHit(RingArea.Outside)));
        Check.Equal(DropAction.None, On(T(0), T(0)), "同じ枠");
        Check.Equal(DropAction.Swap, On(B(0), B(1)), "下どうしは今まで通り");
    }

    [Test] static void 絵のドラッグ_並びの範囲の判定()
    {
        Check.True(SlotDrop.Reaches(T(5), 6, 4));
        Check.False(SlotDrop.Reaches(T(6), 6, 4), "上の枠数以上（食い違い時の安全策）");
        Check.True(SlotDrop.Reaches(B(3), 6, 4));
        Check.False(SlotDrop.Reaches(B(4), 6, 4), "下の枠数以上");
        Check.False(SlotDrop.Reaches(T(-1), 6, 4));
        Check.False(SlotDrop.Reaches(new RingHit(RingArea.Centre, 0), 6, 4));
    }

    // ── 本体の割り当ての写し（設定画面の絵の上半分） ──

    private static IReadOnlyList<AppEntry?> Up(SlotAllocator a, params string[] keys) =>
        a.Update(keys.Select(Run).ToArray(), _ => 0);

    [Test] static void 写し_計算しても本体の位置の記憶は変わらない()
    {
        var real = new SlotAllocator(8);
        Up(real, "a", "b", "c");
        real.Swap(T(0), T(2));
        var before = string.Join(",", real.Export());

        var copy = real.Copy();
        Check.Equal("c,b,a,-,-,-,-,-", Keys(Up(copy, "a", "b", "c")), "写しは本体と同じ並び");
        Up(copy, "b", "d", "e", "f", "g", "h", "i");
        copy.Swap(T(0), T(1));
        Check.Equal(before, string.Join(",", real.Export()), "写しの変更は本体に及ばない");
        Check.Equal("c,b,a,-,-,-,-,-", Keys(Up(real, "a", "b", "c")));
    }

    [Test] static void 写し_上の枠数は保存前の最大数で_本体は変わらない()
    {
        var real = new SlotAllocator(6);
        Up(real, "a", "b");
        var copy = real.Copy();
        copy.Configure(8); // 設定画面の保存前の最大数
        Check.Equal("a,b,-,-,-,-,-,-", Keys(Up(copy, "a", "b")), "絵も本物と同じく最大数の枠");
        Check.Equal("a,b,-,-,-,-", Keys(Up(real, "a", "b")), "本体は元の最大数のまま");
    }

    [Test] static void 写し_本体の割り当てで上どうしを入れ替えると次の表示もその並び()
    {
        // 本体（MoveFromSettings→Store）と同じ: 判断→割り当ての Swap→次の Update
        var real = new SlotAllocator(8);
        var top = Up(real, "a", "b").ToArray();
        var action = SlotDrop.DecideOnDiagram(T(0), T(3), top, new AppEntry?[6]);
        Check.Equal(DropAction.Swap, action);
        real.Swap(T(0), T(3));
        Check.Equal("-,b,-,a,-,-,-,-", Keys(Up(real, "a", "b")));
    }
}
