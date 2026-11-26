using System.Collections.Generic;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class CloseSessionTests
{
    private static AppWindowInfo Window(long handle, string key = "app") => new(handle, key, key, $"window {handle}", 0);
    private static AppEntry App(string key, params long[] handles)
    {
        var windows = new List<AppWindowInfo>();
        foreach (var handle in handles) windows.Add(Window(handle, key));
        return new AppEntry(key, key, windows, null);
    }

    private static bool Open(AppWindowInfo _) => true;
    private static bool Closed(AppWindowInfo _) => false;

    [Test] static void 閉じるのは最後に使った1窓だけ()
    {
        var app = App("app", 30, 10, 20);
        var session = new CloseSession();
        Check.Equal(30L, session.TakeNext(app, Open)!.Handle);
        Check.Equal(2, session.Remaining(app));
    }

    [Test] static void 押すたびに次の1窓へ進む()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        session.TakeNext(app, Open);
        Check.Equal(10L, session.TakeNext(app, Open)!.Handle);
        Check.Equal(0, session.Remaining(app));
    }

    [Test] static void 同じ窓へ2度送らない()
    {
        var app = App("app", 30);
        var session = new CloseSession();
        session.TakeNext(app, Open);
        Check.True(session.TakeNext(app, Open) is null);
    }

    [Test] static void 既に無い窓は飛ばす()
    {
        var app = App("app", 30, 10);
        Check.Equal(10L, new CloseSession().TakeNext(app, w => w.Handle != 30)!.Handle);
    }

    [Test] static void 既に全部無くても切替や起動に化けない()
    {
        var app = App("app", 30);
        var session = new CloseSession();
        Check.True(session.TakeNext(app, Closed) is null);
        Check.True(session.WasUsed(app));
    }

    [Test] static void 他のアプリには影響しない()
    {
        var one = App("one", 1);
        var two = App("two", 2);
        var session = new CloseSession();
        session.TakeNext(one, Open);
        Check.False(session.WasUsed(two));
        Check.Equal(1, session.Remaining(two));
    }

    [Test] static void 未起動の行は閉じる対象にならない()
    {
        var app = App("app");
        var session = new CloseSession();
        Check.True(session.TakeNext(app, Open) is null);
        Check.False(session.WasUsed(app));
    }

    [Test] static void 何もしていなければ使用扱いにならない()
    {
        var app = App("app", 30);
        var session = new CloseSession();
        Check.False(session.WasUsed(app));
        Check.True(session.StillOpen(app, Open) is null);
    }

    [Test] static void 保存確認で残った窓を前に出せる()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        session.TakeNext(app, Open);
        Check.Equal(30L, session.StillOpen(app, Open)!.Handle);
    }

    [Test] static void 閉じ終えたら残りの窓へ切り替えない()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        session.TakeNext(app, Open);
        Check.True(session.StillOpen(app, w => w.Handle != 30) is null);
        Check.True(session.WasUsed(app));
    }

    // ── 外周で指した窓 ──

    [Test] static void Takeは指した窓だけを返し_他の窓は要求しない()
    {
        var app = App("app", 30, 10, 20);
        var session = new CloseSession();
        Check.Equal(10L, session.Take(app, app.Windows[1], Open)!.Handle);
        Check.True(session.WasRequested(app.Windows[1]));
        Check.False(session.WasRequested(app.Windows[0]));
        Check.False(session.WasRequested(app.Windows[2]));
    }

    [Test] static void Takeは同じ窓を2度返さない()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        session.Take(app, app.Windows[0], Open);
        Check.True(session.Take(app, app.Windows[0], Open) is null);
        Check.True(session.WasRequested(app.Windows[0]));
    }

    [Test] static void Takeで既に無い窓はnullでも要求済みになる()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        Check.True(session.Take(app, app.Windows[0], Closed) is null);
        Check.True(session.WasRequested(app.Windows[0]));
        Check.False(session.WasRequested(app.Windows[1]));
    }

    [Test] static void TakeNextはTake済みの窓を飛ばす()
    {
        var app = App("app", 30, 10, 20);
        var session = new CloseSession();
        session.Take(app, app.Windows[1], Open);
        Check.Equal(30L, session.TakeNext(app, Open)!.Handle);
        Check.Equal(20L, session.TakeNext(app, Open)!.Handle);
        Check.True(session.TakeNext(app, Open) is null);
    }

    [Test] static void Resetで外周の要求も消える()
    {
        var app = App("app", 30, 10);
        var session = new CloseSession();
        session.Take(app, app.Windows[0], Open);
        session.Reset();
        Check.False(session.WasRequested(app.Windows[0]));
        Check.Equal(30L, session.Take(app, app.Windows[0], Open)!.Handle);
    }

    [Test] static void 次の表示では記録が消える()
    {
        var app = App("app", 30);
        var session = new CloseSession();
        session.TakeNext(app, Open);
        session.Reset();
        Check.False(session.WasUsed(app));
        Check.Equal(1, session.Remaining(app));
    }
}
