using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class BranchListTests
{
    private static AppWindowInfo W(long handle, string title, string app = "Memo") => new(handle, "memo", app, title, 0);
    private static AppEntry E(params AppWindowInfo[] windows) => new("memo", "Memo", windows, null);
    private static long[] Handles(IEnumerable<AppWindowInfo> windows) => windows.Select(w => w.Handle).ToArray();

    // ── 外周の有無 ──

    [Test] static void 外周は2窓以上で出す()
    {
        Check.False(BranchList.HasBranch(E()), "0窓");
        Check.False(BranchList.HasBranch(E(W(1, "a"))), "1窓");
        Check.True(BranchList.HasBranch(E(W(1, "a"), W(2, "b"))), "2窓");
        Check.True(BranchList.HasBranch(E(W(1, "a"), W(2, "b"), W(3, "c"))), "3窓");
    }

    // ── 並び ──

    [Test] static void 名前順はLabel順_アプリ名の付き方に引きずられない()
    {
        // 題名そのままなら b, Memo - a の順。Label は a, b
        var entry = E(W(1, "b"), W(2, "Memo - a"), W(3, "c"), W(4, "d - Memo"));
        Check.Sequence(new long[] { 2, 1, 3, 4 }, Handles(BranchList.Order(entry, BranchSort.Name)));
    }

    [Test] static void 名前順は入力の使用順に依らず安定()
    {
        var windows = new[] { W(1, "b"), W(2, "a"), W(3, "c"), W(5, "x"), W(6, "x") };
        var forward = Handles(BranchList.Order(E(windows), BranchSort.Name));
        var reversed = Handles(BranchList.Order(E(windows.Reverse().ToArray()), BranchSort.Name));
        var shuffled = Handles(BranchList.Order(E(windows[3], windows[1], windows[4], windows[0], windows[2]), BranchSort.Name));
        Check.Sequence(forward, reversed);
        Check.Sequence(forward, shuffled);
        Check.Sequence(new long[] { 2, 1, 3 }, forward.Take(3));
    }

    [Test] static void 最近順は入力順のまま()
    {
        var entry = E(W(3, "z"), W(1, "a"), W(2, "m"));
        Check.Sequence(new long[] { 3, 1, 2 }, Handles(BranchList.Order(entry, BranchSort.Recent)));
    }

    // ── 表示名 ──

    [Test] static void Label_後ろに付くアプリ名を落とす()
    {
        Check.Equal("売上.xlsx", BranchList.Label("売上.xlsx - Excel", "Microsoft Excel"));
        Check.Equal("動画", BranchList.Label("動画 - Google Chrome", "Google Chrome"));
        Check.Equal("A - B", BranchList.Label("A - B - Google Chrome", "Google Chrome"));
    }

    [Test] static void Label_前に付くアプリ名を落とす()
    {
        Check.Equal("売上.xlsx", BranchList.Label("Microsoft Excel - 売上.xlsx", "Microsoft Excel"));
    }

    [Test] static void Label_関係ない語や語の一部は落とさない()
    {
        Check.Equal("A - B", BranchList.Label("A - B", "Google Chrome"));
        Check.Equal("メモ - Chro", BranchList.Label("メモ - Chro", "Google Chrome"));
        Check.Equal("Notes - Memo", BranchList.Label("Notes - Memo", "Google Chrome"));
    }

    [Test] static void Label_空ならアプリ名()
    {
        Check.Equal("Google Chrome", BranchList.Label("", "Google Chrome"));
    }

    // ── ページ ──

    [Test] static void ページ数()
    {
        Check.Equal(1, BranchList.PageCount(0), "0");
        Check.Equal(1, BranchList.PageCount(1), "1");
        Check.Equal(1, BranchList.PageCount(8), "8");
        Check.Equal(2, BranchList.PageCount(9), "9");
        Check.Equal(2, BranchList.PageCount(16), "16");
        Check.Equal(3, BranchList.PageCount(17), "17");
    }

    [Test] static void ページ送りは端で止まる()
    {
        Check.Equal(0, BranchList.StepPage(0, -1, 17), "先頭から戻る");
        Check.Equal(1, BranchList.StepPage(0, 1, 17), "進む");
        Check.Equal(2, BranchList.StepPage(1, 1, 17), "最後へ");
        Check.Equal(2, BranchList.StepPage(2, 1, 17), "最後から進む");
        Check.Equal(1, BranchList.StepPage(2, -1, 17), "戻る");
        Check.Equal(0, BranchList.StepPage(0, 1, 8), "1ページだけ");
        Check.Equal(0, BranchList.StepPage(0, -1, 8), "1ページだけ");
    }

    [Test] static void ページに重複も漏れも無い()
    {
        var items = Enumerable.Range(0, 20).ToArray();
        var all = new List<int>();
        for (int page = 0; page < BranchList.PageCount(items.Length); page++)
        {
            var part = BranchList.Page<int>(items, page);
            Check.True(part.Count <= BranchLayout.PageSize, $"ページ{page}の件数");
            all.AddRange(part);
        }
        Check.Sequence(items, all);
        Check.Equal(8, BranchList.Page<int>(items, 0).Count, "1ページ目");
        Check.Equal(4, BranchList.Page<int>(items, 2).Count, "最後");
    }
}
