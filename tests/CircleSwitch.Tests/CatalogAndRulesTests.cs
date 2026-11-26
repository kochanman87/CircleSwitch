using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class WindowRulesTests
{
    private static readonly WindowTraits Normal = new(
        Visible: true, Cloaked: false, OnCurrentDesktop: true, ToolWindow: false, AppWindow: false,
        Owned: false, NoActivate: false, OwnProcess: false, ClassName: "Example", HasTitle: true, HasArea: true);

    private static bool Ok(WindowTraits w) => WindowRules.IsSwitchable(w);

    [Test] static void 普通の窓は入る() => Check.True(Ok(Normal));
    [Test] static void 見えない窓は除外() => Check.False(Ok(Normal with { Visible = false }));
    [Test] static void 隠された窓は除外() => Check.False(Ok(Normal with { Cloaked = true }));
    [Test] static void 他の仮想デスクトップは除外() => Check.False(Ok(Normal with { OnCurrentDesktop = false }));
    [Test] static void デスクトップ不明なら入る() => Check.True(Ok(Normal with { OnCurrentDesktop = null }));
    [Test] static void デスクトップ不明でも隠れていれば除外() => Check.False(Ok(Normal with { OnCurrentDesktop = null, Cloaked = true }));
    [Test] static void ツール窓は除外() => Check.False(Ok(Normal with { ToolWindow = true }));
    [Test] static void 所有者のある窓は除外() => Check.False(Ok(Normal with { Owned = true }));
    [Test] static void 操作を受けない窓は除外() => Check.False(Ok(Normal with { NoActivate = true }));
    [Test] static void 自分自身は除外() => Check.False(Ok(Normal with { OwnProcess = true }));

    [Test] static void タスクバー強制表示は入る()
    {
        Check.True(Ok(Normal with { AppWindow = true, ToolWindow = true }));
        Check.True(Ok(Normal with { AppWindow = true, Owned = true }));
        Check.True(Ok(Normal with { AppWindow = true, NoActivate = true }));
    }

    [Test] static void 強制表示でも除外条件は勝つ()
    {
        var w = Normal with { AppWindow = true };
        Check.False(Ok(w with { Visible = false }));
        Check.False(Ok(w with { Cloaked = true }));
        Check.False(Ok(w with { OnCurrentDesktop = false }));
        Check.False(Ok(w with { OwnProcess = true }));
        Check.False(Ok(w with { ClassName = "Progman" }));
    }

    [Test] static void デスクトップとタスクバー自体は除外()
    {
        foreach (var name in new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            Check.False(Ok(Normal with { ClassName = name }), name);
    }

    [Test] static void 題名も大きさも無ければ除外() => Check.False(Ok(Normal with { HasTitle = false, HasArea = false }));
    [Test] static void 題名が無くても大きさがあれば入る() => Check.True(Ok(Normal with { HasTitle = false }));
    [Test] static void 大きさ0の題名付き本体は入る() => Check.True(Ok(Normal with { HasArea = false }));
}

internal static class AppCatalogTests
{
    private static AppWindowInfo Window(long handle, string key, int z, string? name = null) =>
        new(handle, key, name ?? key, $"window {handle}", z);

    [Test] static void 同じアプリは1個に集約()
    {
        var c = AppCatalog.Build([Window(1, "a", 0), Window(2, "A", 1), Window(3, "b", 2)], [], _ => 0);
        Check.Equal(2, c.Running.Count);
        Check.Equal(2, c.Running[0].Windows.Count);
    }

    [Test] static void 別のアプリは同名でもまとめない()
    {
        var c = AppCatalog.Build([Window(1, "x/app", 0, "App"), Window(2, "y/app", 1, "App")], [], _ => 0);
        Check.Equal(2, c.Running.Count);
    }

    [Test] static void 先頭は最後に使った窓_最小化して奥でも()
    {
        var c = AppCatalog.Build([Window(1, "a", 0), Window(2, "a", 9)], [], h => h == 2 ? 5 : 1);
        Check.Sequence(new long[] { 2, 1 }, c.Running[0].Windows.Select(w => w.Handle));
    }

    [Test] static void 使用順が不明なら手前の窓()
    {
        var c = AppCatalog.Build([Window(1, "a", 4), Window(2, "a", 2)], [], _ => 0);
        Check.Equal(2L, c.Running[0].Windows[0].Handle);
    }

    [Test] static void 登録済みは上に出さない()
    {
        var c = AppCatalog.Build([Window(1, "a", 0), Window(2, "b", 1)], [new("A", "登録A", "a.exe")], _ => 0);
        Check.Sequence(new[] { "b" }, c.Running.Select(e => e.AppKey));
        Check.True(c.Registered[0].IsRunning);
    }

    [Test] static void 未起動の登録は残る()
    {
        var c = AppCatalog.Build([], [new("z", "Z", "z.exe"), new("a", "A", "a.exe")], _ => 0);
        Check.Sequence(new[] { "z", "a" }, c.Registered.Select(e => e.AppKey));
        Check.False(c.Registered[0].IsRunning);
        Check.Equal(0, c.Running.Count);
    }

    [Test] static void 使っても並びが動かない()
    {
        AppWindowInfo[] windows = [Window(1, "b", 0), Window(2, "a", 1), Window(3, "c", 2)];
        var first = AppCatalog.Build(windows, [], _ => 0);
        var later = AppCatalog.Build(windows.Reverse(), [], h => h * 10);
        Check.Sequence(first.Running.Select(e => e.AppKey), later.Running.Select(e => e.AppKey));
    }

    [Test] static void 個数を中核で切らない()
    {
        foreach (var n in new[] { 0, 6, 7, 8, 9, 30 })
        {
            var windows = Enumerable.Range(1, n).Select(i => Window(i, $"app{i}", i));
            Check.Equal(n, AppCatalog.Build(windows, [], _ => 0).Running.Count);
        }
    }
}

internal static class ScreenRectTests
{
    [Test] static void 右端と下端は含まない()
    {
        var r = new ScreenRect(0, 0, 10, 10);
        Check.True(r.Contains(new ScreenPoint(0, 0)));
        Check.False(r.Contains(new ScreenPoint(10, 5)));
        Check.False(r.Contains(new ScreenPoint(5, 10)));
    }
}
