using System.Collections.Generic;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class SuppressTests
{
    private static readonly ScreenRect Primary = new(0, 0, 1920, 1080);

    private static bool Full(ScreenRect window, ScreenRect monitor, bool maximized = false, bool frame = false, string cls = "GameWindow") =>
        SuppressRules.IsFullscreen(window, monitor, maximized, frame, cls);

    // ── 全画面 ──

    [Test] static void 枠なしで画面を覆えば全画面() => Check.True(Full(Primary, Primary));

    [Test] static void 画面より大きい窓も全画面() => Check.True(Full(new ScreenRect(-10, -10, 1930, 1090), Primary));

    [Test] static void 枠のある最大化は全画面にしない() =>
        Check.False(Full(Primary, Primary, maximized: true, frame: true));

    [Test] static void 枠の無い最大化は全画面() => Check.True(Full(Primary, Primary, maximized: true, frame: false));

    [Test] static void 最大化でない窓は枠があっても画面を覆えば全画面() =>
        Check.True(Full(Primary, Primary, maximized: false, frame: true));

    [Test] static void 最大化の枠付きは画面を覆わなくても全画面ではない() =>
        Check.False(Full(new ScreenRect(0, 0, 800, 600), Primary, maximized: true, frame: true));

    [Test] static void デスクトップとタスクバーは覆っていても全画面にしない()
    {
        foreach (var cls in new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            Check.False(Full(Primary, Primary, cls: cls), cls);
            Check.False(Full(Primary, Primary, maximized: true, cls: cls), cls);
        }
    }

    [Test] static void デスクトップに似た別のクラス名は除外しない()
    {
        Check.True(Full(Primary, Primary, cls: "ProgmanX"));
        Check.True(Full(Primary, Primary, cls: "Shell_TrayWnd2"));
        Check.True(Full(Primary, Primary, cls: ""));
    }

    [Test] static void 一画素でも足りなければ全画面ではない()
    {
        Check.False(Full(new ScreenRect(1, 0, 1920, 1080), Primary), "左");
        Check.False(Full(new ScreenRect(0, 1, 1920, 1080), Primary), "上");
        Check.False(Full(new ScreenRect(0, 0, 1919, 1080), Primary), "右");
        Check.False(Full(new ScreenRect(0, 0, 1920, 1079), Primary), "下");
    }

    [Test] static void 小さな窓や別の場所の窓は全画面ではない()
    {
        Check.False(Full(new ScreenRect(100, 100, 500, 500), Primary));
        Check.False(Full(new ScreenRect(0, 0, 0, 0), Primary));
    }

    [Test] static void 左の副画面_負の座標でも判定できる()
    {
        var left = new ScreenRect(-1920, 0, 0, 1080);
        Check.True(Full(left, left));
        Check.True(Full(new ScreenRect(-1921, -1, 1, 1081), left));
        Check.False(Full(new ScreenRect(-1919, 0, 0, 1080), left), "左が1足りない");
        Check.False(Full(new ScreenRect(-1920, 0, -1, 1080), left), "右が1足りない");
        Check.False(Full(Primary, left), "主画面の全画面窓は副画面を覆わない");
        Check.False(Full(left, Primary), "副画面の全画面窓は主画面を覆わない");
        Check.False(Full(left, left, maximized: true, frame: true));
    }

    [Test] static void 上の副画面_負のYでも判定できる()
    {
        var above = new ScreenRect(0, -1080, 1920, 0);
        Check.True(Full(above, above));
        Check.False(Full(new ScreenRect(0, -1079, 1920, 0), above));
        Check.False(Full(new ScreenRect(0, -1080, 1920, -1), above));
    }

    [Test] static void 主画面の右の副画面() =>
        Check.True(Full(new ScreenRect(1920, 0, 3840, 1080), new ScreenRect(1920, 0, 3840, 1080)));

    // ── 除外 ──

    private static IReadOnlyList<RegisteredApp> Excluded(params string[] keys)
    {
        var list = new List<RegisteredApp>();
        foreach (var k in keys) list.Add(new RegisteredApp(k, "n", @"C:\a.exe"));
        return list;
    }

    [Test] static void 除外は完全一致で当たる() =>
        Check.True(SuppressRules.IsExcluded("game.exe", Excluded("other.exe", "game.exe")));

    [Test] static void 除外は大文字小文字を区別しない()
    {
        Check.True(SuppressRules.IsExcluded("GAME.EXE", Excluded("game.exe")));
        Check.True(SuppressRules.IsExcluded("game.exe", Excluded("Game.Exe")));
    }

    [Test] static void 除外は前方一致や部分一致で当たらない()
    {
        Check.False(SuppressRules.IsExcluded("game.exe", Excluded("game")));
        Check.False(SuppressRules.IsExcluded("game", Excluded("game.exe")));
        Check.False(SuppressRules.IsExcluded("mygame.exe", Excluded("game.exe")));
        Check.False(SuppressRules.IsExcluded("game.exe.bak", Excluded("game.exe")));
        Check.False(SuppressRules.IsExcluded(@"C:\x\game.exe", Excluded("game.exe")));
        Check.False(SuppressRules.IsExcluded(" game.exe", Excluded("game.exe")));
    }

    [Test] static void 除外の一覧が空やキーがnullなら当たらない()
    {
        Check.False(SuppressRules.IsExcluded("game.exe", Excluded()));
        Check.False(SuppressRules.IsExcluded(null, Excluded("game.exe")));
        Check.False(SuppressRules.IsExcluded(null, Excluded()));
    }
}
