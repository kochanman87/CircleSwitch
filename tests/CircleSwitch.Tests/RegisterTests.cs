using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class RegisterTests
{
    private static RegisteredApp App(string name) => new($@"C:\Apps\{name}.exe", name, $@"C:\Apps\{name}.exe");

    [Test] static void 空きの枠へ登録し_他の枠は変えない()
    {
        var start = new AppSettings { Bottom = [new BottomSlot(SlotKind.Pinned, App("a")), new BottomSlot(SlotKind.Auto)] }.Normalize();
        var next = start.WithPinned(4, App("b"))!;
        Check.Equal("a,-,-,-,b,-", string.Join(",", next.Bottom.Take(6).Select(s => s.App?.Name ?? "-")));
        Check.Equal(SlotKind.Empty, next.Bottom[1].Kind, "保存済みの自動は空きとして読む");
        Check.Equal(SlotKind.Empty, start.Bottom[4].Kind, "元は変えない");
    }

    [Test] static void 他の枠に登録済みなら登録しない_大文字小文字は区別しない()
    {
        var start = new AppSettings().Normalize().WithPinned(0, App("abc"))!;
        Check.True(start.WithPinned(3, App("ABC")) is null);
    }

    [Test] static void 同じ枠の選び直しと_別のアプリへの差し替えはできる()
    {
        var start = new AppSettings().Normalize().WithPinned(0, App("a"))!;
        Check.Equal("a", start.WithPinned(0, App("a"))!.Bottom[0].App!.Name);
        Check.Equal("b", start.WithPinned(0, App("b"))!.Bottom[0].App!.Name);
    }

    [Test] static void 枠の外と_起動できない物は登録しない()
    {
        var start = new AppSettings().Normalize();
        Check.True(start.WithPinned(-1, App("a")) is null);
        Check.True(start.WithPinned(6, App("a")) is null);
        Check.True(start.WithPinned(0, new RegisteredApp("k", "n", @"C:\x.bat")) is null);
    }

    [Test] static void 短い一覧でも設定幅の上限の個数にして登録する() =>
        Check.Equal(Tuning.BottomMostSlots, new AppSettings().WithPinned(5, App("a"))!.Bottom.Count);

    [Test] static void 最大数を超える枠へは登録しない_最大数を増やせば登録できる()
    {
        var four = new AppSettings { BottomMaxSlots = 4 }.Normalize();
        Check.True(four.WithPinned(3, App("a")) is not null);
        Check.True(four.WithPinned(4, App("a")) is null);
        var twelve = new AppSettings { BottomMaxSlots = 12 }.Normalize();
        Check.True(twelve.WithPinned(11, App("a")) is not null);
        Check.True(twelve.WithPinned(12, App("a")) is null);
    }

    [Test] static void 隠れた枠に同じアプリがあれば_表示中の枠への登録で隠れた方を外す()
    {
        var s = new AppSettings { Bottom = Enumerable.Range(0, 8).Select(i => i == 7 ? new BottomSlot(SlotKind.Pinned, App("a")) : BottomSlot.None).ToArray() }.Normalize();
        Check.Equal("a", s.Bottom[7].App!.Name, "既定の最大6では隠れている");
        var next = s.WithPinned(2, App("a"))!;
        Check.Equal("a", next.Bottom[2].App!.Name);
        Check.Equal(SlotKind.Empty, next.Bottom[7].Kind);
    }

    [Test] static void 登録を外す_入れ替える_表示していない枠は扱わない()
    {
        var s = new AppSettings().Normalize().WithPinned(0, App("a"))!.WithPinned(1, App("b"))!;
        Check.Equal(SlotKind.Empty, s.WithUnpinned(0)!.Bottom[0].Kind);
        Check.Equal("b", s.WithUnpinned(0)!.Bottom[1].App!.Name, "他の枠は変えない");
        var swapped = s.WithSwapped(0, 4)!;
        Check.Equal(SlotKind.Empty, swapped.Bottom[0].Kind);
        Check.Equal("a", swapped.Bottom[4].App!.Name);
        Check.True(s.WithUnpinned(6) is null);
        Check.True(s.WithUnpinned(-1) is null);
        Check.True(s.WithSwapped(0, 6) is null);
    }

    [Test] static void 起動中の普通のアプリは_そのexeで登録()
    {
        var app = RegisteredApp.FromRunning(@"C:\Apps\a.EXE", "A")!;
        Check.Equal(@"C:\Apps\a.EXE", app.LaunchPath);
        Check.Equal(@"C:\Apps\a.EXE", app.AppKey);
        Check.Equal("A", app.Name);
    }

    [Test] static void 起動中のストアアプリは_AppsFolder経由で登録()
    {
        var app = RegisteredApp.FromRunning("aumid:Vendor.App_abc!App", "電卓")!;
        Check.Equal(@"shell:AppsFolder\Vendor.App_abc!App", app.LaunchPath);
        Check.Equal("aumid:Vendor.App_abc!App", app.AppKey);
    }

    [Test] static void 起動し直せない物は候補にしない()
    {
        Check.True(RegisteredApp.FromRunning("pid:123", "x") is null);
        Check.True(RegisteredApp.FromRunning("hwnd:456", "x") is null);
        Check.True(RegisteredApp.FromRunning(@"C:\Apps\tool.com", "x") is null);
    }

    [Test] static void 名前が無くても登録できる() =>
        Check.True(RegisteredApp.FromRunning(@"C:\Apps\a.exe", " ") is { Name.Length: > 1 });
}
