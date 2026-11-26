using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class StoreTests
{
    /// <summary>試験ごとに新しい空の場所を作る（BaseDirectory 配下の store-tests のみ。削除はしない）。</summary>
    private static string NewDir()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "store-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static JsonStore<AppSettings> Store(string? path) =>
        new(path, AppSettings.CurrentVersion, () => new AppSettings { HoldMilliseconds = 777 });

    private static AppSettings Hold(int ms) => new() { HoldMilliseconds = ms };

    private static string Hex(string path) => Convert.ToHexString(File.ReadAllBytes(path));

    private static string Raw(string path, string text)
    {
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
        return Hex(path);
    }

    [Test] static void 保存先がnullなら何も書かず保存成功を返す()
    {
        var dir = NewDir();
        var store = Store(null);
        Check.True(store.Save(Hold(500)));
        Check.Equal(0, Directory.GetFileSystemEntries(dir).Length);
        var loaded = store.Load();
        Check.Equal(777, loaded.HoldMilliseconds);
        Check.Equal(LoadState.Missing, store.State);
    }

    [Test] static void ファイルが無ければ既定値でMissing()
    {
        var store = Store(Path.Combine(NewDir(), "settings.json"));
        Check.Equal(777, store.Load().HoldMilliseconds);
        Check.Equal(LoadState.Missing, store.State);
    }

    [Test] static void 設定を保存して読み直すと同じ中身()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        var settings = new AppSettings
        {
            Trigger = TriggerKey.RightCtrl, HoldMilliseconds = 500, RingPercent = 120, CentrePercent = 90, TopMaxSlots = 7,
            BottomMaxSlots = 9, BottomAngle = BottomAngleMode.Auto,
            Sort = BranchSort.Recent, DisableInFullscreen = false, Language = UiLanguage.Japanese, Theme = UiTheme.Light,
            Bottom = new[]
            {
                new BottomSlot(SlotKind.Pinned, new RegisteredApp("Chrome", "ブラウザ", @"C:\Apps\chrome.exe")),
                new BottomSlot(SlotKind.Auto), BottomSlot.None,
                new BottomSlot(SlotKind.Pinned, new RegisteredApp("calc", "電卓", @"shell:AppsFolder\Calc!App")),
                BottomSlot.None, new BottomSlot(SlotKind.Auto),
            },
            Excluded = new[] { new RegisteredApp("game", "ゲーム", @"C:\g.exe"), new RegisteredApp("tool", "道具", @"C:\t.exe") },
        };
        var store = Store(path);
        Check.True(store.Save(settings));
        Check.Equal(LoadState.Loaded, store.State);
        Check.True(File.ReadAllText(path).Contains("RightCtrl"), "列挙は文字で保存");

        var other = Store(path);
        var loaded = other.Load();
        Check.Equal(LoadState.Loaded, other.State);
        Check.Equal(SettingsTests.Print(settings), SettingsTests.Print(loaded));
    }

    [Test] static void 枠の位置の保存はGuidのキーでも往復できる()
    {
        var path = Path.Combine(NewDir(), "layout.json");
        var g1 = Guid.NewGuid();
        var g2 = Guid.NewGuid();
        var layout = new SavedLayout
        {
            Desktops = new()
            {
                [g1] = ["a", null, "c", null, null, null, null, null, "g", null, null, null, null, null],
                [g2] = new string?[14],
            },
        };
        var store = new JsonStore<SavedLayout>(path, SavedLayout.CurrentVersion, () => new SavedLayout());
        Check.True(store.Save(layout));
        var again = new JsonStore<SavedLayout>(path, SavedLayout.CurrentVersion, () => new SavedLayout());
        var loaded = again.Load();
        Check.Equal(LoadState.Loaded, again.State);
        Check.Equal(2, loaded.Desktops.Count);
        Check.Sequence(layout.Desktops[g1].Select(k => k ?? "-"), loaded.Desktops[g1].Select(k => k ?? "-"));
        Check.Sequence(layout.Desktops[g2].Select(k => k ?? "-"), loaded.Desktops[g2].Select(k => k ?? "-"));
    }

    [Test] static void 初回の保存では_bakを作らず_一時ファイルも残さない()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        Check.True(Store(path).Save(Hold(400)));
        Check.True(File.Exists(path));
        Check.False(File.Exists(path + ".bak"));
        Check.False(File.Exists(path + ".tmp"));
    }

    [Test] static void 上書きすると_bakに1つ前の版が残る()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        var store = Store(path);
        Check.True(store.Save(Hold(400)));
        Check.True(store.Save(Hold(500)));
        Check.Equal(500, Store(path).Load().HoldMilliseconds);
        Check.Equal(400, Store(path + ".bak").Load().HoldMilliseconds);

        Check.True(store.Save(Hold(600)));
        Check.Equal(600, Store(path).Load().HoldMilliseconds);
        Check.Equal(500, Store(path + ".bak").Load().HoldMilliseconds);
        Check.False(File.Exists(path + ".tmp"));
    }

    [Test] static void 保存先のフォルダが無くても作って保存する()
    {
        var path = Path.Combine(NewDir(), "sub", "deeper", "settings.json");
        Check.True(Store(path).Save(Hold(450)));
        Check.Equal(450, Store(path).Load().HoldMilliseconds);
    }

    [Test] static void 壊れたファイルはBrokenで既定値_保存時に同じ内容を別名で残す()
    {
        var dir = NewDir();
        var path = Path.Combine(dir, "settings.json");
        var before = Raw(path, "{ not json");
        var store = Store(path);
        Check.Equal(777, store.Load().HoldMilliseconds);
        Check.Equal(LoadState.Broken, store.State);

        Check.True(store.Save(Hold(420)));
        Check.Equal(LoadState.Loaded, store.State);
        var kept = Directory.GetFiles(dir, "settings.json.broken-*");
        Check.Equal(1, kept.Length);
        Check.Equal(before, Hex(kept[0]));
        Check.Equal(420, Store(path).Load().HoldMilliseconds);

        // 直った後の保存では、もう壊れた物の複製を増やさない
        Check.True(store.Save(Hold(430)));
        Check.Equal(1, Directory.GetFiles(dir, "settings.json.broken-*").Length);
    }

    [Test] static void 壊れた後の保存でも_最後に正常だった控えを別名で残す()
    {
        var dir = NewDir();
        var path = Path.Combine(dir, "settings.json");
        Check.True(Store(path).Save(Hold(400)));
        Check.True(Store(path).Save(Hold(500))); // .bak = 400
        Raw(path, "{ not json");

        var store = Store(path);
        store.Load();
        Check.Equal(LoadState.Broken, store.State);
        Check.True(store.Save(Hold(420)));
        Check.True(store.Save(Hold(430))); // 2回目の入替でも、残した物は消えない

        var kept = Directory.GetFiles(dir, "settings.json.last-good-*");
        Check.Equal(1, kept.Length);
        Check.Equal(400, Store(kept[0]).Load().HoldMilliseconds);
        Check.Equal(1, Directory.GetFiles(dir, "settings.json.broken-*").Length);
        Check.Equal(430, Store(path).Load().HoldMilliseconds);
    }

    [Test] static void 保存先を分けた起動は_本物と違う二重起動の名前を使う()
    {
        Check.Equal(AppIdentity.Id, AppIdentity.InstanceName(null));
        Check.Equal(AppIdentity.Id, AppIdentity.InstanceName(""));
        var a = AppIdentity.InstanceName(@"C:\Temp\cs-test-a");
        Check.True(a != AppIdentity.Id);
        Check.True(a.StartsWith(AppIdentity.Id + ".Data-", StringComparison.Ordinal));
        // 同じ保存先は、大文字小文字・末尾の区切りが違っても同じ名前
        Check.Equal(a, AppIdentity.InstanceName(@"c:\temp\CS-TEST-A\"));
        // 別の保存先は別の名前
        Check.True(a != AppIdentity.InstanceName(@"C:\Temp\cs-test-b"));
    }

    [Test] static void 壊れていない時の保存では_控えの複製を作らない()
    {
        var dir = NewDir();
        var path = Path.Combine(dir, "settings.json");
        var store = Store(path);
        Check.True(store.Save(Hold(400)));
        Check.True(store.Save(Hold(500)));
        Check.True(store.Save(Hold(600)));
        Check.Equal(0, Directory.GetFiles(dir, "settings.json.last-good-*").Length);
    }

    [Test] static void 読めない中身はすべてBroken()
    {
        var bad = new[]
        {
            "", "   ", "null", "[]", "42", "\"text\"", "{",
            "{\"HoldMilliseconds\":\"abc\"}", "{\"Bottom\":5}", "{\"Excluded\":{}}", "{\"DisableInFullscreen\":\"yes\"}",
            "{\"Trigger\":\"Banana\"}", "{\"Language\":\"Klingon\"}", "{\"Sort\":\"Sideways\"}",
            "{\"Version\":\"x\"}", "{\"Version\":1.5}", "{\"Version\":null}",
        };
        foreach (var text in bad)
        {
            var path = Path.Combine(NewDir(), "settings.json");
            Raw(path, text);
            var store = Store(path);
            Check.Equal(777, store.Load().HoldMilliseconds, text);
            Check.Equal(LoadState.Broken, store.State, text);
        }
    }

    [Test] static void 数値の列挙値は読めて_正規化で既定に戻る()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        Raw(path, "{\"Trigger\":99,\"HoldMilliseconds\":5}");
        var store = Store(path);
        var loaded = store.Load();
        Check.Equal(LoadState.Loaded, store.State);
        Check.Equal(TriggerKey.Shift, loaded.Normalize().Trigger);
        Check.Equal(Tuning.HoldMinMilliseconds, loaded.Normalize().HoldMilliseconds);
    }

    [Test] static void テーマを保存して読み直すと同じ値()
    {
        foreach (var theme in Enum.GetValues<UiTheme>())
        {
            var path = Path.Combine(NewDir(), "settings.json");
            Check.True(Store(path).Save(new AppSettings { Theme = theme }));
            Check.True(File.ReadAllText(path).Contains($"\"{theme}\""), $"{theme} は文字で保存");
            var store = Store(path);
            Check.Equal(theme, store.Load().Normalize().Theme);
            Check.Equal(LoadState.Loaded, store.State);
        }
    }

    [Test] static void テーマの無い古いファイルはダークとして読む()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        Raw(path, "{\"Version\":1,\"Language\":\"English\"}");
        var store = Store(path);
        var loaded = store.Load().Normalize();
        Check.Equal(LoadState.Loaded, store.State);
        Check.Equal(UiTheme.Dark, loaded.Theme);
        Check.Equal(UiLanguage.English, loaded.Language);
    }

    [Test] static void 数値で書かれた定義外のテーマは正規化でダーク()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        Raw(path, "{\"Theme\":42}");
        var store = Store(path);
        Check.Equal(UiTheme.Dark, store.Load().Normalize().Theme);
        Check.Equal(LoadState.Loaded, store.State);
    }

    [Test] static void 空のオブジェクトは既定の設定として読める()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        Raw(path, "{}");
        var store = Store(path);
        var loaded = store.Load();
        Check.Equal(LoadState.Loaded, store.State);
        Check.Equal(Tuning.HoldMilliseconds, loaded.HoldMilliseconds);
    }

    [Test] static void 新しい版のファイルは読まず_保存しても上書きしない()
    {
        var dir = NewDir();
        var path = Path.Combine(dir, "settings.json");
        var before = Raw(path, "{\"Version\": 2, \"HoldMilliseconds\": 999, \"Future\": [1,2,3]}");
        var store = Store(path);
        Check.Equal(777, store.Load().HoldMilliseconds);
        Check.Equal(LoadState.TooNew, store.State);

        Check.False(store.Save(Hold(500)));
        Check.False(store.Save(Hold(600)));
        Check.Equal(LoadState.TooNew, store.State);
        Check.Equal(before, Hex(path));
        Check.Equal(1, Directory.GetFileSystemEntries(dir).Length);
    }

    [Test] static void 同じ版や古い版は読める()
    {
        foreach (var version in new[] { AppSettings.CurrentVersion, 0 })
        {
            var path = Path.Combine(NewDir(), "settings.json");
            Raw(path, $"{{\"Version\": {version}, \"HoldMilliseconds\": 640}}");
            var store = Store(path);
            Check.Equal(640, store.Load().HoldMilliseconds);
            Check.Equal(LoadState.Loaded, store.State);
        }
    }

    [Test] static void 読み直すたびに状態を判定し直す()
    {
        var path = Path.Combine(NewDir(), "settings.json");
        var store = Store(path);
        store.Load();
        Check.Equal(LoadState.Missing, store.State);
        Raw(path, "{ broken");
        store.Load();
        Check.Equal(LoadState.Broken, store.State);
        Raw(path, "{\"HoldMilliseconds\": 500}");
        store.Load();
        Check.Equal(LoadState.Loaded, store.State);
    }
}
