using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class OpenedTests
{
    private const string Key = @"C:\Windows\System32\notepad.exe";

    private static readonly AppEntry Closed = new(Key, "メモ帳", [], new RegisteredApp(Key, "メモ帳", Key));

    private static AppWindowInfo Window(long handle, int z, string key = Key) => new(handle, key, "メモ帳", $"w{handle}", z);

    [Test] static void 表示中に開いたら起動中になり_登録は残る()
    {
        var opened = AppCatalog.Opened(Closed, [Window(1, 0)], _ => 0)!;
        Check.True(opened.IsRunning);
        Check.Equal(Closed.Registered, opened.Registered);
        Check.False(Closed.IsRunning, "元は変えない");
    }

    [Test] static void 開いた物の照合は大文字小文字を区別しない() =>
        Check.True(AppCatalog.Opened(Closed, [Window(1, 0, @"c:\WINDOWS\system32\NOTEPAD.EXE")], _ => 0) is { IsRunning: true });

    [Test] static void 別のアプリの窓では起動中にしない()
    {
        Check.True(AppCatalog.Opened(Closed, [Window(1, 0, @"C:\Apps\notepad.exe"), Window(2, 1, Key + ".bak")], _ => 0) is null);
        Check.True(AppCatalog.Opened(Closed, [], _ => 0) is null, "窓が出る前");
    }

    [Test] static void 既に起動中なら書き換えない()
    {
        var running = Closed with { Windows = [Window(1, 0)] };
        Check.True(AppCatalog.Opened(running, [Window(1, 0), Window(2, 1)], _ => 0) is null);
    }

    [Test] static void 開いた物の窓の並びは一覧と同じ()
    {
        AppWindowInfo[] windows = [Window(1, 2), Window(2, 0), Window(3, 1), Window(9, 3, @"C:\other.exe")];
        long Used(long handle) => handle == 1 ? 5 : 0;
        var built = AppCatalog.Build(windows, [Closed.Registered!], Used).Registered[0];
        var opened = AppCatalog.Opened(Closed, windows, Used)!;
        Check.Sequence(built.Windows.Select(w => w.Handle), opened.Windows.Select(w => w.Handle));
    }
}
