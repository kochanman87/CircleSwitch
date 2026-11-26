using System;
using System.Collections.Generic;
using System.IO;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class WheelPressGateTests
{
    private static readonly ScreenPoint P = new(500, 500);

    private static WheelPressGate Waiting()
    {
        var g = new WheelPressGate();
        g.Down(P, take: true);
        return g;
    }

    [Test] static void 預からない押下は押しも離しも通す()
    {
        var g = new WheelPressGate();
        Check.Equal(new WheelStep(false), g.Down(P, take: false));
        Check.False(g.IsPressed);
        Check.Equal(default, g.Up());
    }

    [Test] static void 短押しは止めて_押しと離しの組で返す()
    {
        var g = new WheelPressGate();
        Check.Equal(new WheelStep(true), g.Down(P, take: true));
        Check.Equal(new WheelStep(true, true, true, P), g.Up());
        Check.False(g.IsPressed);
    }

    [Test] static void 待っている間は何も送らない() =>
        Check.Equal(default, Waiting().Follow(waiting: true, showing: false));

    [Test] static void 長押しは押しも離しも下へ渡さない()
    {
        var g = Waiting();
        Check.Equal(default, g.Follow(waiting: false, showing: true));
        Check.True(g.IsPressed);
        Check.Equal(new WheelStep(true), g.Up());
    }

    [Test] static void 長押しでなくなったら押下をすぐ返し_離しも送る()
    {
        var g = Waiting();
        Check.Equal(new WheelStep(false, true, At: P), g.Follow(waiting: false, showing: false));
        Check.Equal(default, g.Follow(waiting: false, showing: false), "2度送らない");
        Check.Equal(new WheelStep(true, SendUp: true), g.Up());
    }

    [Test] static void 長押しの後に判定が消えても押下は返さない()
    {
        var g = Waiting();
        g.Follow(false, true);
        Check.Equal(default, g.Follow(false, false));
        Check.Equal(new WheelStep(true), g.Up());
    }

    [Test] static void 手ぶれは動いた扱いにしない_幅を超えたら動いた扱い()
    {
        var g = Waiting();
        Check.False(g.MovedAway(new ScreenPoint(508, 492), 8));
        Check.True(g.MovedAway(new ScreenPoint(509, 500), 8));
        Check.True(g.MovedAway(new ScreenPoint(500, 491), 8));
    }

    [Test] static void 長押しになった後は動いても関係ない()
    {
        var g = Waiting();
        g.Follow(false, true);
        Check.False(g.MovedAway(new ScreenPoint(900, 900), 8));
    }

    [Test] static void 待ち中に見失ったら何も送らず_遅れて来た離しは止める()
    {
        var g = Waiting();
        Check.Equal(default, g.Abandon());
        Check.False(g.IsPressed);
        Check.Equal(new WheelStep(true), g.Up());
    }

    [Test] static void 返した押下を見失ったら離しを送り_2度は送らない()
    {
        var g = Waiting();
        g.Follow(false, false);
        Check.Equal(new WheelStep(false, SendUp: true), g.Abandon());
        Check.Equal(default, g.Abandon());
        Check.Equal(new WheelStep(true), g.Up());
    }

    [Test] static void 見失った後の次の押下は普通に扱う()
    {
        var g = Waiting();
        g.Abandon();
        Check.Equal(default, g.Down(P, take: false));
        Check.Equal(default, g.Up());
    }

    [Test] static void 離しを見逃したままの押下は_前の分を先に離す()
    {
        var g = Waiting();
        g.Follow(false, false);
        Check.Equal(new WheelStep(true, SendUp: true), g.Down(P, take: true));
    }

    [Test] static void 一瞬見えないだけでは諦めない()
    {
        var g = Waiting();
        Check.False(g.LostRelease(canSee: false, now: 1000, limit: 500));
        Check.False(g.LostRelease(false, 1499, 500));
        Check.False(g.LostRelease(true, 1500, 500), "見えたら数え直し");
        Check.False(g.LostRelease(false, 1600, 500));
        Check.True(g.LostRelease(false, 2100, 500));
    }


    [Test] static void 次の押下では見えない時間を数え直す()
    {
        var g = Waiting();
        g.LostRelease(false, 0, 500);
        g.Up();
        g.Down(P, take: true);
        Check.False(g.LostRelease(false, 5000, 500));
    }

    [Test] static void どの順でも_止めた押下の離しは止まり_送った押下には離しが付く()
    {
        var random = new Random(20261122);
        for (int round = 0; round < 5000; round++)
        {
            var g = new WheelPressGate();
            int sentHeld = 0;
            bool? pending = null;
            for (int i = 0; i < 25; i++)
            {
                int action = random.Next(5);
                var step = default(WheelStep);
                if (action == 0)
                {
                    step = g.Down(P, random.Next(3) > 0);
                    pending = step.Swallow;
                    if (step.SendUp) sentHeld--;
                    Check.Equal(0, sentHeld, "次の押下の前に片付く");
                    continue;
                }
                if (action == 1)
                {
                    if (pending is not { } swallowed) continue;
                    step = g.Up();
                    Check.Equal(swallowed, step.Swallow, "対の離し");
                    pending = null;
                }
                else step = action == 4 ? g.Abandon() : g.Follow(false, showing: action == 3);

                if (step.SendDown) sentHeld++;
                if (step.SendUp) sentHeld--;
                Check.True(sentHeld is 0 or 1, "送った押しと離しの数");
                if (action == 1) Check.Equal(0, sentHeld, "離した後に押しっぱなしが残らない");
            }
            if (g.Abandon().SendUp) sentHeld--;
            Check.Equal(0, sentHeld, "終了時に押しっぱなしが残らない");
        }
    }
}

internal static class WheelHoldDetectorTests
{
    private const int Middle = 0x04, LShift = 0xA0, KeyA = 0x41, Hold = 350;

    private sealed class Rig
    {
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;

        public Rig() => D = new HoldDetector(
            new HoldOptions(new HashSet<int> { LShift, Middle }, Hold, [LShift, Middle], new HashSet<int>()), Held.Contains);

        public void Down(int key, long now)
        {
            D.KeyDown(key, now);
            Held.Add(key);
        }
    }

    [Test] static void ホイールの長押しで出て_離すと決定()
    {
        var r = new Rig();
        r.Down(Middle, 0);
        Check.True(r.D.IsWaiting);
        Check.Equal(HoldSignal.Show, r.D.Tick(Hold));
        Check.Equal(HoldSignal.Commit, r.D.KeyUp(Middle));
    }

    [Test] static void 修飾キーと一緒なら候補にしない()
    {
        var r = new Rig();
        r.Held.Add(LShift);
        r.Down(Middle, 0);
        Check.False(r.D.IsWaiting);
    }

    [Test] static void 待ちの間の他キーとボタンで候補から外れる()
    {
        var key = new Rig();
        key.Down(Middle, 0);
        key.Down(KeyA, 10);
        Check.False(key.D.IsWaiting);

        var button = new Rig();
        button.Down(Middle, 0);
        button.D.PointerDown(false);
        Check.False(button.D.IsWaiting);
    }

    [Test] static void ホイールの待ちの間にShiftを押しても_どちらでも出ない()
    {
        var r = new Rig();
        r.Down(Middle, 0);
        r.Down(LShift, 10);
        Check.Equal(HoldSignal.None, r.D.Tick(Hold + 20));
    }

    [Test] static void 見失ったら表示中は取消_待ち中は何もしない()
    {
        var shown = new Rig();
        shown.Down(Middle, 0);
        shown.D.Tick(Hold);
        Check.Equal(HoldSignal.Cancel, shown.D.Lose());
        Check.False(shown.D.IsActive);

        var waiting = new Rig();
        waiting.Down(Middle, 0);
        Check.Equal(HoldSignal.None, waiting.D.Lose());
        Check.False(waiting.D.IsActive);
    }
}

internal static class WheelHoldSettingTests
{
    private static JsonStore<AppSettings> Store(string file) => new(file, AppSettings.CurrentVersion, () => new AppSettings());

    private static string NewFile() => Path.Combine(AppContext.BaseDirectory, "store-tests", Guid.NewGuid().ToString("N"), "settings.json");

    // 2026-11-23: ホイールの長押しを廃止し、初期値は「使わない」に変わった
    [Test] static void ホイールの項目が無い古い設定では使わない_他の値は残る()
    {
        var file = NewFile();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"Version":1,"Trigger":"RightShift","HoldMilliseconds":500}""");
        var s = Store(file).Load();
        Check.Equal(WheelOpen.Off, s.Wheel);
        Check.Equal(TriggerKey.RightShift, s.Trigger);
        Check.Equal(500, s.HoldMilliseconds);
    }

    [Test] static void オフは保存されて残る()
    {
        var file = NewFile();
        Store(file).Save(new AppSettings { Wheel = WheelOpen.Off });
        Check.Equal(WheelOpen.Off, Store(file).Load().Normalize().Wheel);
    }
}
