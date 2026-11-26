using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class AppKeysTests
{
    private const string Store = @"C:\Program Files\WindowsApps\Vendor.App_6.1.6.0_x64__abcdefgh12345\app\app.exe";

    private static Func<string, IEnumerable<string>> Folders(params string[] files) => folder => files
        .Where(f => f.StartsWith(folder + @"\", StringComparison.OrdinalIgnoreCase))
        .Select(f => f[(folder.Length + 1)..])
        .Where(rest => rest.Contains('\\'))
        .Select(rest => rest[..rest.IndexOf('\\')])
        .Distinct();

    private static Func<string, bool> Exists(params string[] files) => f => files.Contains(f, StringComparer.OrdinalIgnoreCase);

    private static string? Newest(string pattern, params string[] files) => AppKeys.Newest(pattern, Folders(files), Exists(files));

    // ── 更新しても同じ名前 ──

    [Test] static void ストア系は更新しても同じ()
    {
        var after = Store.Replace("6.1.6.0", "7.0.12.3");
        Check.Equal(AppKeys.Stable(Store), AppKeys.Stable(after));
        Check.Equal(AppKeys.Packaged(Store), AppKeys.Packaged(after));
        Check.Equal("Vendor.App_abcdefgh12345", AppKeys.Packaged(Store)!.Value.Family);
        Check.Equal(@"app\app.exe", AppKeys.Packaged(Store)!.Value.Inside);
    }

    [Test] static void ストア系はCPUの種類が変わっても同じ() =>
        Check.Equal(AppKeys.Stable(Store), AppKeys.Stable(Store.Replace("_x64_", "_arm64_")));

    [Test] static void app版フォルダは更新しても同じ()
    {
        Check.Equal(@"C:\L\Discord\app-*\Discord.exe", AppKeys.Stable(@"C:\L\Discord\app-1.0.9264\Discord.exe"));
        Check.Equal(AppKeys.Stable(@"C:\L\slack\app-4.28.184\slack.exe"), AppKeys.Stable(@"C:\L\slack\app-4.29.149\slack.exe"));
        Check.Equal(AppKeys.Stable(@"C:\L\x\app-2.0.0-beta.1\x.exe"), AppKeys.Stable(@"C:\L\x\app-2.0.0\x.exe"));
    }

    [Test] static void 版番号だけのフォルダは更新しても同じ()
    {
        Check.Equal(@"C:\P\Drive\*\Drive.exe", AppKeys.Stable(@"C:\P\Drive\134.0.1.0\Drive.exe"));
        Check.Equal(AppKeys.Stable(@"C:\P\Drive\134.0.1.0\Drive.exe"), AppKeys.Stable(@"C:\P\Drive\135.0.0.2\Drive.exe"));
    }

    [Test] static void 読み替えは何度しても変わらない()
    {
        foreach (var path in new[] { Store, @"C:\L\D\app-1.2.3\D.exe", @"C:\P\D\1.2.3\D.exe" })
            Check.Equal(AppKeys.Stable(path), AppKeys.Stable(AppKeys.Stable(path)));
        Check.Equal(AppKeys.Packaged(Store), AppKeys.Packaged(AppKeys.Stable(Store)));
    }

    // ── 混ぜない ──

    [Test] static void 普通の場所と_並べて入れる別物は変えない()
    {
        foreach (var path in new[]
        {
            @"C:\WINDOWS\system32\notepad.exe",
            @"C:\Program Files\Blender Foundation\Blender 4.3\blender-launcher.exe",
            @"C:\Program Files\KiCad\8.0\bin\kicad.exe",
            @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe",
            @"C:\Program Files\JetBrains\PyCharm Community Edition 2022.2\bin\pycharm64.exe",
            @"C:\dev\app-release\x.exe",
            @"C:\tools\1.2.3.exe",
            @"E:\repo\bin\Debug\net10.0-windows\x.exe",
        })
            Check.Equal(path, AppKeys.Stable(path));
    }

    [Test] static void 別のアプリは別の名前()
    {
        Check.False(AppKeys.Stable(@"C:\L\Discord\app-1.0.1\Discord.exe") == AppKeys.Stable(@"C:\L\Discord\app-1.0.1\Update.exe"));
        Check.False(AppKeys.Stable(Store) == AppKeys.Stable(Store.Replace("abcdefgh12345", "zzzzzzzz99999")));
        Check.False(AppKeys.Stable(Store) == AppKeys.Stable(Store.Replace("Vendor.App_", "Vendor.App2_")));
    }

    [Test] static void WindowsApps以外は同じ形でもストア扱いしない()
    {
        var path = Store.Replace("WindowsApps", "Other");
        Check.True(AppKeys.Packaged(path) is null);
        Check.Equal(path, AppKeys.Stable(path));
    }

    // ── 起動する実物 ──

    [Test] static void 一番新しい版を数の大小で選ぶ()
    {
        Check.Equal(@"C:\D\app-1.0.10\D.exe", Newest(@"C:\D\app-*\D.exe", @"C:\D\app-1.0.9\D.exe", @"C:\D\app-1.0.10\D.exe"));
        Check.Equal(@"C:\P\10.0.0\P.exe", Newest(@"C:\P\*\P.exe", @"C:\P\9.9.9\P.exe", @"C:\P\10.0.0\P.exe"));
        Check.Equal(@"C:\D\app-2.0.0\D.exe", Newest(@"C:\D\app-*\D.exe", @"C:\D\app-2.0.0-beta.1\D.exe", @"C:\D\app-2.0.0\D.exe"));
    }

    [Test] static void 最新フォルダに実行ファイルが無ければ_ある物の中の最新()
    {
        Check.Equal(@"C:\D\app-1.0.9\D.exe", Newest(@"C:\D\app-*\D.exe", @"C:\D\app-1.0.9\D.exe", @"C:\D\app-1.0.10\installing.tmp"));
    }

    [Test] static void 版でないフォルダは候補にしない()
    {
        Check.True(Newest(@"C:\P\*\P.exe", @"C:\P\backup\P.exe", @"C:\P\8.0\P.exe") is null);
        Check.True(Newest(@"C:\D\app-*\D.exe", @"C:\D\app-old\D.exe") is null);
    }

    [Test] static void 版が2段でも解決する()
    {
        Check.Equal(@"C:\D\app-2.0.0\3.4.5\D.exe",
            Newest(@"C:\D\app-*\*\D.exe", @"C:\D\app-2.0.0\3.4.5\D.exe", @"C:\D\app-1.0.0\9.9.9\D.exe"));
    }

    [Test] static void 無くなっていればnull() => Check.True(Newest(@"C:\D\app-*\D.exe") is null);

    [Test] static void 外側のランチャーを選んでも中身と同じ名前()
    {
        string[] files = [@"C:\L\Discord\Discord.exe", @"C:\L\Discord\Update.exe", @"C:\L\Discord\app-1.0.9\Discord.exe"];
        string Key(string path) => AppKeys.StableOfFile(path, Folders(files), Exists(files));
        Check.Equal(AppKeys.Stable(files[2]), Key(files[0]));
        Check.Equal(files[1], Key(files[1]), "同名の中身が無い物は変えない");
        Check.Equal(AppKeys.Stable(files[2]), Key(files[2]));
        Check.Equal(AppKeys.Stable(files[2]), Key(Key(files[0])), "2度目も同じ");
    }

    // ── マニフェスト ──

    private const string Manifest = """
        <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10">
          <Applications>
            <Application Id="Main" Executable="app/App.exe" />
            <Application Id="Tool" Executable="tool\tool.exe" />
            <Application Id="TwinA" Executable="twin.exe" />
            <Application Id="TwinB" Executable="twin.exe" />
          </Applications>
        </Package>
        """;

    [Test] static void マニフェストから名前と実行ファイルを引く()
    {
        Check.Equal("Main", AppKeys.AppIdIn(Manifest, @"app\app.exe"));
        Check.Equal("Tool", AppKeys.AppIdIn(Manifest, @"tool\tool.exe"));
        Check.Equal(@"app\App.exe", AppKeys.ExecutableIn(Manifest, "main"));
    }

    [Test] static void 決められない物は推測しない()
    {
        Check.True(AppKeys.AppIdIn(Manifest, "twin.exe") is null);
        Check.True(AppKeys.AppIdIn(Manifest, "none.exe") is null);
        Check.True(AppKeys.AppIdIn("<broken", "x.exe") is null);
        Check.True(AppKeys.ExecutableIn(Manifest, "none") is null);
    }

    [Test] static void ストアの鍵を分ける()
    {
        Check.Equal(("Vendor.App_abcdefgh12345", "App"), AppKeys.StoreApp("aumid:Vendor.App_abcdefgh12345!App")!.Value);
        Check.True(AppKeys.StoreApp("aumid:Chrome") is null);
        Check.True(AppKeys.StoreApp(@"C:\a.exe") is null);
    }

    // ── 保存済みの設定 ──

    private static string Map(string path) => path == Store ? "aumid:Vendor.App_abcdefgh12345!App" : AppKeys.Stable(path);

    private static RegisteredApp App(string path, string name) => new(path, name, path);

    [Test] static void 保存済みの登録と除外を読み替える_位置と名前は残す()
    {
        var old = new AppSettings
        {
            Trigger = TriggerKey.RightShift,
            Wheel = WheelOpen.Off,
            Bottom = [BottomSlot.None, new BottomSlot(SlotKind.Pinned, App(Store, "ストア")), new BottomSlot(SlotKind.Auto), new BottomSlot(SlotKind.Pinned, App(@"C:\a.exe", "普通"))],
            Excluded = [App(@"C:\L\D\app-1.2.3\D.exe", "除外")],
        }.Normalize();

        var next = AppKeys.Upgrade(old, Map);
        Check.Equal(new RegisteredApp("aumid:Vendor.App_abcdefgh12345!App", "ストア", @"shell:AppsFolder\Vendor.App_abcdefgh12345!App"), next.Bottom[1].App!);
        Check.Equal(SlotKind.Empty, next.Bottom[2].Kind, "保存済みの自動は空きとして読む（2026-11-24）");
        Check.Equal(old.Bottom[3], next.Bottom[3]);
        Check.Equal(new RegisteredApp(@"C:\L\D\app-*\D.exe", "除外", @"C:\L\D\app-*\D.exe"), next.Excluded[0]);
        Check.Equal(TriggerKey.RightShift, next.Trigger);
        Check.Equal(WheelOpen.Off, next.Wheel);
        Check.Sequence(next.Bottom, AppKeys.Upgrade(next, Map).Bottom);
    }

    [Test] static void 読み替えた登録も起動できる形()
    {
        Check.True(RegisteredApp.FromRunning(@"C:\L\D\app-*\D.exe", "D") is not null);
        Check.True(AppSettings.CanLaunch(new RegisteredApp("k", "n", AppKeys.LaunchPathOf("aumid:F!A"))));
    }

    [Test] static void 一時的な名前と解決済みの名前には触らない()
    {
        foreach (var key in new[] { "pid:12", "hwnd:34", "aumid:F!A" })
            Check.Equal(key, AppKeys.UpgradeKey(key, _ => "changed"));
    }

    [Test] static void 更新の前に登録した物と_更新後の窓が同じ1個になる()
    {
        var key = AppKeys.Stable(@"C:\L\Discord\app-1.0.9264\Discord.exe");
        var windows = new[] { new AppWindowInfo(1, AppKeys.Stable(@"C:\L\Discord\app-1.0.9269\Discord.exe"), "Discord", "t", 0) };
        var catalog = AppCatalog.Build(windows, [new RegisteredApp(key, "Discord", key)], _ => 0);
        Check.True(catalog.Registered[0].IsRunning);
        Check.Equal(0, catalog.Running.Count);
    }
}
