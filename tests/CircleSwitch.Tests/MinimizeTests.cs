using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class MinimizeSessionTests
{
    private static AppEntry App(string key, params long[] handles) =>
        new(key, key, handles.Select(h => new AppWindowInfo(h, key, key, $"window {h}", 0)).ToArray(), null);

    private static bool Can(AppWindowInfo _) => true;
    private static bool Cannot(AppWindowInfo _) => false;

    [Test] static void 最小化は最後に使った1窓から_押すたびに次へ()
    {
        var app = App("app", 30, 10);
        var s = new MinimizeSession();
        Check.Equal(30L, s.TakeNext(app, Can)!.Handle);
        Check.Equal(10L, s.TakeNext(app, Can)!.Handle);
        Check.True(s.TakeNext(app, Can) is null);
    }

    [Test] static void 既に最小化の窓は飛ばす() =>
        Check.Equal(10L, new MinimizeSession().TakeNext(App("app", 30, 10), w => w.Handle != 30)!.Handle);

    [Test] static void 全部最小化済みでも_離した時に元へ戻さない()
    {
        var app = App("app", 30);
        var s = new MinimizeSession();
        Check.True(s.TakeNext(app, Cannot) is null);
        Check.True(s.WasUsed(app));
    }

    [Test] static void 外周では指した窓だけ()
    {
        var app = App("app", 30, 10, 20);
        var s = new MinimizeSession();
        Check.Equal(10L, s.Take(app, app.Windows[1], Can)!.Handle);
        Check.True(s.WasRequested(app.Windows[1]));
        Check.False(s.WasRequested(app.Windows[0]));
        Check.True(s.Take(app, app.Windows[1], Can) is null, "2度送らない");
    }

    [Test] static void 外周で最小化済みを押しても_離した時に戻さない()
    {
        var app = App("app", 30, 10);
        var s = new MinimizeSession();
        Check.True(s.Take(app, app.Windows[0], Cannot) is null);
        Check.True(s.WasRequested(app.Windows[0]));
    }

    [Test] static void 他のアプリと未起動には影響しない()
    {
        var s = new MinimizeSession();
        s.TakeNext(App("one", 1), Can);
        Check.False(s.WasUsed(App("two", 2)));
        Check.True(s.TakeNext(App("none"), Can) is null);
        Check.False(s.WasUsed(App("none")));
    }

    [Test] static void 左クリックで戻した窓は_もう一度最小化できる()
    {
        var app = App("app", 30, 10);
        var s = new MinimizeSession();
        s.TakeNext(app, Can);
        s.Forget(app.Windows[0]);
        Check.False(s.WasRequested(app.Windows[0]));
        Check.Equal(30L, s.TakeNext(app, Can)!.Handle);
    }

    [Test] static void 次の表示では最小化の記録が消える()
    {
        var app = App("app", 30);
        var s = new MinimizeSession();
        s.TakeNext(app, Can);
        s.Reset();
        Check.False(s.WasUsed(app));
        Check.False(s.WasRequested(app.Windows[0]));
    }
}

internal static class RightButtonGateTests
{
    [Test] static void 表示中は押しも離しも通さない()
    {
        var g = new RightButtonGate();
        Check.True(g.Down(showing: true));
        Check.True(g.Held);
        Check.True(g.Up());
        Check.False(g.Held);
    }

    [Test] static void 表示していなければ押しも離しも通す()
    {
        var g = new RightButtonGate();
        Check.False(g.Down(showing: false));
        Check.False(g.Up());
    }

    [Test] static void 止めた押下が残っていても_次の通した押下の離しは通す()
    {
        var g = new RightButtonGate();
        g.Down(showing: true); // 離しが届かなかった
        Check.False(g.Down(showing: false));
        Check.False(g.Up());
    }

    [Test] static void 止めるのは1回分だけ()
    {
        var g = new RightButtonGate();
        g.Down(showing: true);
        g.Up();
        Check.False(g.Up());
    }
}
