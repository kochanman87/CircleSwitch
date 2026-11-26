using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class SettingsTests
{
    private static RegisteredApp App(string key, string? path = null) => new(key, "名前" + key, path ?? $@"C:\Apps\{key}.exe");

    private static BottomSlot Pin(RegisteredApp app) => new(SlotKind.Pinned, app);
    private static BottomSlot Auto => new(SlotKind.Auto);

    private static AppSettings WithBottom(params BottomSlot[] slots) => new AppSettings { Bottom = slots }.Normalize();

    /// <summary>設定の中身を比べるための文字列（record の等価は一覧の参照で比べるため使えない）。</summary>
    internal static string Print(AppSettings s) => string.Join("|",
        s.Version, s.Trigger, s.HoldMilliseconds, s.RingPercent, s.CentrePercent, s.TopMaxSlots, s.BottomMaxSlots, s.BottomAngle, s.Sort, s.DisableInFullscreen, s.Language, s.Theme,
        string.Join(",", s.Bottom.Select(b => $"{b.Kind}:{b.App?.AppKey}:{b.App?.Name}:{b.App?.LaunchPath}")),
        string.Join(",", s.Excluded.Select(a => $"{a.AppKey}:{a.Name}:{a.LaunchPath}")));

    /// <summary>下限・上限とその外側・極端な値が、すべて [min, max] に収まる。</summary>
    private static void Clamps(Func<int, AppSettings> make, Func<AppSettings, int> get, int min, int max, string label)
    {
        Check.Equal(min, get(make(int.MinValue).Normalize()), $"{label} MinValue");
        Check.Equal(min, get(make(min - 1).Normalize()), $"{label} min-1");
        Check.Equal(min, get(make(min).Normalize()), $"{label} min");
        Check.Equal(min + 1, get(make(min + 1).Normalize()), $"{label} min+1");
        Check.Equal(max - 1, get(make(max - 1).Normalize()), $"{label} max-1");
        Check.Equal(max, get(make(max).Normalize()), $"{label} max");
        Check.Equal(max, get(make(max + 1).Normalize()), $"{label} max+1");
        Check.Equal(max, get(make(int.MaxValue).Normalize()), $"{label} MaxValue");
    }

    // ── 既定値・形 ──

    [Test] static void 既定値で正規化すると標準の設定になる()
    {
        var s = new AppSettings().Normalize();
        Check.Equal(TriggerKey.Shift, s.Trigger);
        Check.Equal(Tuning.HoldMilliseconds, s.HoldMilliseconds);
        Check.Equal(100, s.RingPercent);
        Check.Equal(100, s.CentrePercent);
        Check.Equal(Tuning.TopMaxSlots, s.TopMaxSlots);
        Check.Equal(Tuning.DefaultBranchSort, s.Sort);
        Check.True(s.DisableInFullscreen);
        Check.Equal(UiLanguage.Auto, s.Language);
        Check.Equal(0, s.Excluded.Count);
        Check.Equal(Tuning.BottomMostSlots, s.Bottom.Count);
        Check.True(s.Bottom.All(b => b.Kind == SlotKind.Empty && b.App is null));
        Check.Equal(6, s.BottomMaxSlots);
        Check.Equal(BottomAngleMode.Fixed, s.BottomAngle);
    }

    [Test] static void 下の枠はどんな入力でも必ず設定幅の上限の個数()
    {
        int most = Tuning.BottomMostSlots;
        Check.Equal(most, WithBottom().Bottom.Count);
        Check.Equal(most, WithBottom(Auto, Auto).Bottom.Count);
        Check.Equal(most, WithBottom(Enumerable.Range(0, 15).Select(i => Pin(App($"k{i}"))).ToArray()).Bottom.Count);
        Check.Equal(most, (new AppSettings { Bottom = null! }).Normalize().Bottom.Count);
        Check.True(new AppSettings { Bottom = null! }.Normalize().Bottom.All(b => b.Kind == SlotKind.Empty));
    }

    [Test] static void 下の枠が上限を超えたら余りは捨てる()
    {
        var s = WithBottom(Enumerable.Range(0, 15).Select(i => Pin(App($"k{i}"))).ToArray());
        Check.Sequence(Enumerable.Range(0, Tuning.BottomMostSlots).Select(i => $"k{i}"), s.Bottom.Select(b => b.App!.AppKey));
    }

    [Test] static void 足りない下の枠は後ろが空になり_位置は動かない()
    {
        var s = WithBottom(BottomSlot.None, Pin(App("a")), BottomSlot.None, Auto);
        Check.Sequence(new[] { "Empty", "Pinned", "Empty", "Empty", "Empty", "Empty" }, s.Bottom.Take(6).Select(b => b.Kind.ToString()));
        Check.Equal("a", s.Bottom[1].App!.AppKey);
    }

    [Test] static void 下の最大数は1から12に収める() =>
        Clamps(v => new AppSettings { BottomMaxSlots = v }, s => s.BottomMaxSlots, Tuning.BottomMinSlots, Tuning.BottomMostSlots, "下の最大数");

    [Test] static void 最大数を減らしても範囲外の枠の登録は消さず_増やせば戻る()
    {
        var full = new AppSettings { BottomMaxSlots = 12, Bottom = Enumerable.Range(0, 12).Select(i => Pin(App($"k{i}"))).ToArray() }.Normalize();
        var small = (full with { BottomMaxSlots = 3 }).Normalize();
        Check.Equal("k11", small.Bottom[11].App!.AppKey, "保存は残る");
        Check.Sequence(new[] { 0, 1, 2 }, small.ShownPins().Select(p => p.Slot));
        var back = (small with { BottomMaxSlots = 12 }).Normalize();
        Check.Equal(12, back.ShownPins().Count());
        Check.Equal("k7", back.Bottom[7].App!.AppKey);
    }

    [Test] static void 角度の決め方の定義外の値は固定角度に戻す()
    {
        Check.Equal(BottomAngleMode.Fixed, new AppSettings { BottomAngle = (BottomAngleMode)99 }.Normalize().BottomAngle);
        Check.Equal(BottomAngleMode.Auto, new AppSettings { BottomAngle = BottomAngleMode.Auto }.Normalize().BottomAngle);
    }

    [Test] static void 下の枠のnull要素は空として扱う()
    {
        var s = WithBottom(null!, Pin(App("a")), null!);
        Check.Equal(SlotKind.Empty, s.Bottom[0].Kind);
        Check.Equal("a", s.Bottom[1].App!.AppKey);
        Check.Equal(SlotKind.Empty, s.Bottom[2].Kind);
    }

    [Test] static void 保存済みの自動の枠は空きとして読み_アプリを持たない()
    {
        var s = WithBottom(new BottomSlot(SlotKind.Auto, App("x")), Auto, Pin(App("a")), new BottomSlot(SlotKind.Empty, App("y")));
        Check.Equal(SlotKind.Empty, s.Bottom[0].Kind);
        Check.True(s.Bottom[0].App is null);
        Check.Equal(SlotKind.Empty, s.Bottom[1].Kind);
        Check.Equal("a", s.Bottom[2].App!.AppKey);
        Check.Equal(SlotKind.Empty, s.Bottom[3].Kind);
        Check.True(s.Bottom[3].App is null);
        Check.False(s.Bottom.Any(b => b.Kind == SlotKind.Auto));
    }

    [Test] static void 固定でアプリが無い枠は空にする() =>
        Check.Equal(SlotKind.Empty, WithBottom(new BottomSlot(SlotKind.Pinned, null)).Bottom[0].Kind);

    // ── 数値の範囲 ──

    [Test] static void 長押し時間は範囲に収める() =>
        Clamps(v => new AppSettings { HoldMilliseconds = v }, s => s.HoldMilliseconds, Tuning.HoldMinMilliseconds, Tuning.HoldMaxMilliseconds, "長押し");

    [Test] static void 円の大きさは範囲に収める() =>
        Clamps(v => new AppSettings { RingPercent = v }, s => s.RingPercent, Tuning.RingMinPercent, Tuning.RingMaxPercent, "円");

    [Test] static void 中央の大きさは範囲に収める() =>
        Clamps(v => new AppSettings { CentrePercent = v }, s => s.CentrePercent, Tuning.CentreMinPercent, Tuning.CentreMaxPercent, "中央");

    [Test] static void 上の最大枠数は6から8() =>
        Clamps(v => new AppSettings { TopMaxSlots = v }, s => s.TopMaxSlots, 6, 8, "上の枠");

    [Test] static void 数値の補正は他の項目に影響しない()
    {
        var s = new AppSettings { HoldMilliseconds = 1, RingPercent = 9999, Language = UiLanguage.English, DisableInFullscreen = false }.Normalize();
        Check.Equal(100, s.CentrePercent);
        Check.Equal(Tuning.TopMaxSlots, s.TopMaxSlots);
        Check.Equal(UiLanguage.English, s.Language);
        Check.False(s.DisableInFullscreen);
    }

    // ── 列挙 ──

    [Test] static void 定義外の列挙値は既定に戻す()
    {
        var s = new AppSettings { Trigger = (TriggerKey)99, Language = (UiLanguage)(-1), Sort = (BranchSort)7 }.Normalize();
        Check.Equal(TriggerKey.Shift, s.Trigger);
        Check.Equal(UiLanguage.Auto, s.Language);
        Check.Equal(Tuning.DefaultBranchSort, s.Sort);
    }

    [Test] static void テーマの既定はダーク()
    {
        Check.Equal(UiTheme.Dark, new AppSettings().Theme);
        Check.Equal(UiTheme.Dark, new AppSettings().Normalize().Theme);
    }

    [Test] static void 定義外のテーマはダークに戻す()
    {
        Check.Equal(UiTheme.Dark, new AppSettings { Theme = (UiTheme)9 }.Normalize().Theme);
        Check.Equal(UiTheme.Dark, new AppSettings { Theme = (UiTheme)(-1) }.Normalize().Theme);
    }

    [Test] static void 定義済みの列挙値はそのまま残す()
    {
        foreach (var key in Enum.GetValues<TriggerKey>()) Check.Equal(key, new AppSettings { Trigger = key }.Normalize().Trigger);
        foreach (var l in Enum.GetValues<UiLanguage>()) Check.Equal(l, new AppSettings { Language = l }.Normalize().Language);
        foreach (var t in Enum.GetValues<UiTheme>()) Check.Equal(t, new AppSettings { Theme = t }.Normalize().Theme);
        foreach (var o in Enum.GetValues<BranchSort>()) Check.Equal(o, new AppSettings { Sort = o }.Normalize().Sort);
    }

    // ── 固定アプリ ──

    [Test] static void 同じアプリは最初の枠だけ残す_大文字小文字を区別しない()
    {
        var first = App("Chrome");
        var s = WithBottom(Pin(first), Pin(App("other")), Pin(App("chrome", @"C:\Other\c.exe")), Pin(App("CHROME")));
        Check.Equal("Chrome", s.Bottom[0].App!.AppKey);
        Check.Equal(first.LaunchPath, s.Bottom[0].App!.LaunchPath);
        Check.Equal("other", s.Bottom[1].App!.AppKey);
        Check.Equal(SlotKind.Empty, s.Bottom[2].Kind);
        Check.Equal(SlotKind.Empty, s.Bottom[3].Kind);
    }

    [Test] static void 起動できない最初の枠は重複の数に入らない()
    {
        var s = WithBottom(Pin(App("x", @"C:\x.bat")), Pin(App("X")));
        Check.Equal(SlotKind.Empty, s.Bottom[0].Kind);
        Check.Equal("X", s.Bottom[1].App!.AppKey);
    }

    [Test] static void 起動できない形の登録は空にする()
    {
        var bad = new[]
        {
            App("a", @"C:\a.bat"), App("b", @"C:\b.lnk"), App("c", ""), App("d", "   "), App("e", null!) with { LaunchPath = null! },
            App("f", @"C:\f.exe.bat"), App("g", @"C:\g.cmd"), App("h", @"C:\dir\"), App("i", "shell:AppsFolder"),
            new RegisteredApp("", "名前", @"C:\a.exe"), new RegisteredApp("  ", "名前", @"C:\a.exe"),
            new RegisteredApp("k", "", @"C:\a.exe"), new RegisteredApp("k", " ", @"C:\a.exe"),
            new RegisteredApp(null!, "名前", @"C:\a.exe"),
        };
        foreach (var app in bad)
            Check.Equal(SlotKind.Empty, WithBottom(Pin(app)).Bottom[0].Kind, $"{app.AppKey}:{app.LaunchPath}");
    }

    [Test] static void 起動できる形は通す_exeは大文字小文字を問わない()
    {
        Check.Equal("a", WithBottom(Pin(App("a", @"C:\a.exe"))).Bottom[0].App!.AppKey);
        Check.Equal("b", WithBottom(Pin(App("b", @"C:\B.EXE"))).Bottom[0].App!.AppKey);
        Check.Equal("c", WithBottom(Pin(App("c", @"relative\c.Exe"))).Bottom[0].App!.AppKey);
    }

    [Test] static void AppsFolderの指定は通す()
    {
        var path = @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        var s = WithBottom(Pin(App("calc", path)), Pin(App("calc2", path.ToUpperInvariant())));
        Check.Equal(path, s.Bottom[0].App!.LaunchPath);
        Check.Equal(SlotKind.Pinned, s.Bottom[1].Kind);
        Check.True(AppSettings.CanLaunch(App("x", @"shell:AppsFolder\X")));
        Check.False(AppSettings.CanLaunch(App("x", @"shell:Other\x")));
    }

    // ── 除外 ──

    [Test] static void 除外一覧のnullと空キーは捨てる()
    {
        var s = new AppSettings { Excluded = new RegisteredApp[] { null!, App("a"), new("", "n", "p"), new("  ", "n", "p"), new(null!, "n", "p"), App("b") } }.Normalize();
        Check.Sequence(new[] { "a", "b" }, s.Excluded.Select(a => a.AppKey));
    }

    [Test] static void 除外一覧の重複は最初だけ残す_大文字小文字を区別しない()
    {
        var s = new AppSettings { Excluded = new[] { App("Game"), App("x"), App("game", @"C:\z.exe"), App("GAME") } }.Normalize();
        Check.Sequence(new[] { "Game", "x" }, s.Excluded.Select(a => a.AppKey));
        Check.Equal(@"C:\Apps\Game.exe", s.Excluded[0].LaunchPath);
    }

    [Test] static void 除外一覧がnullでも空になる() =>
        Check.Equal(0, new AppSettings { Excluded = null! }.Normalize().Excluded.Count);

    [Test] static void 除外は起動できる形でなくても残す()
    {
        var s = new AppSettings { Excluded = new[] { new RegisteredApp("k", "n", ""), new RegisteredApp("j", "n", null!) } }.Normalize();
        Check.Equal(2, s.Excluded.Count);
    }

    // ── 冪等 ──

    [Test] static void 正規化は何度かけても同じ()
    {
        var messy = new AppSettings
        {
            Version = 1, Trigger = (TriggerKey)42, HoldMilliseconds = -5, RingPercent = 500, CentrePercent = 0, TopMaxSlots = 3,
            Sort = (BranchSort)9, Language = (UiLanguage)77, Theme = (UiTheme)5, DisableInFullscreen = false,
            Bottom = new[] { Pin(App("a")), Pin(App("A")), null!, Auto, Pin(App("b", @"C:\b.txt")), Pin(App("c")), Pin(App("d")) },
            Excluded = new RegisteredApp[] { App("x"), null!, App("X") },
        };
        var once = messy.Normalize();
        var twice = once.Normalize();
        Check.Equal(Print(once), Print(twice));
        Check.Equal(Print(once), Print(twice.Normalize()));
    }

    [Test] static void 正規化は元の設定を書き換えない()
    {
        var original = new AppSettings { HoldMilliseconds = 1, Bottom = new[] { Auto } };
        var before = original.HoldMilliseconds;
        original.Normalize();
        Check.Equal(before, original.HoldMilliseconds);
        Check.Equal(1, original.Bottom.Count);
    }
}
