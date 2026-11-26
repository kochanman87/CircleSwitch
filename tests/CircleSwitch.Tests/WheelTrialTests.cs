using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class WheelTrialTests
{
    private const int Middle = 0x04, Left = 0x01, Hold = 350, Window = 350;
    private static readonly ScreenPoint P = new(500, 500), Near = new(503, 498), Far = new(530, 500);

    private sealed class Rig
    {
        public readonly List<WheelTrialResult> Results = [];
        public readonly HashSet<int> Held = [];
        public readonly WheelTrial T;
        public long Now = 1000;

        public Rig(WheelOpen mode)
        {
            T = new WheelTrial(Middle, 8, 500, [Left, Middle], Held.Contains);
            T.Configure(mode, Hold, Window);
            T.Finished += Results.Add;
        }

        public void Down(ScreenPoint? at = null) => T.Down(at ?? P, Now);
        public void Up() => T.Up(Now);

        public void Wait(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 15)
            {
                Now += 15;
                T.Tick(Now);
            }
        }

        public WheelTrialResult Only()
        {
            Check.Equal(1, Results.Count, "結果は1押しに1件");
            return Results[0];
        }
    }

    [Test] static void 試す_長押しは開く()
    {
        var r = new Rig(WheelOpen.Hold);
        r.Down();
        r.T.Move(Near, r.Now);
        r.Wait(Hold + 30);
        r.Up();
        var result = r.Only();
        Check.Equal(WheelNote.Opened, result.Note!.Value);
        Check.True(result.HeldMilliseconds >= Hold);
        Check.Equal(3, result.MovedPixels);
    }

    [Test] static void 試す_短押しは開かない()
    {
        var r = new Rig(WheelOpen.Hold);
        r.Down();
        r.Wait(120);
        r.Up();
        var result = r.Only();
        Check.Equal(WheelNote.Clicked, result.Note!.Value);
        Check.Equal(120, result.HeldMilliseconds);
    }

    [Test] static void 試す_動いたら距離と理由()
    {
        var r = new Rig(WheelOpen.Hold);
        r.Down();
        r.T.Move(Far, r.Now);
        r.Wait(Hold + 30);
        r.Up();
        var result = r.Only();
        Check.Equal(WheelNote.Moved, result.Note!.Value);
        Check.Equal(30, result.MovedPixels);
    }

    [Test] static void 試す_回った_他のボタン()
    {
        var turned = new Rig(WheelOpen.Hold);
        turned.Down();
        turned.T.Scroll(turned.Now);
        Check.Equal(WheelNote.Scrolled, turned.Only().Note!.Value);

        var other = new Rig(WheelOpen.Hold);
        other.Down();
        other.T.OtherInput(other.Now);
        Check.Equal(WheelNote.OtherInput, other.Only().Note!.Value);

        var held = new Rig(WheelOpen.Hold);
        held.Held.Add(Left);
        held.Down();
        Check.Equal(WheelNote.OtherHeld, held.Only().Note!.Value);
    }

    [Test] static void 試す_ダブルクリックは開く()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Wait(90);
        r.Up();
        Check.True(r.T.IsWaiting);
        r.Wait(120);
        r.Down(Near);
        r.Up();
        Check.Equal(WheelNote.Opened, r.Only().Note!.Value);
    }

    [Test] static void 試す_ダブルクリックの2回目が無ければ開かない()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Up();
        r.Wait(Window + 30);
        Check.Equal(WheelNote.Clicked, r.Only().Note!.Value);
        Check.False(r.T.IsWaiting);
    }

    [Test] static void 試す_使わない設定でも押下は検知する()
    {
        var r = new Rig(WheelOpen.Off);
        r.Down();
        Check.True(r.T.IsWaiting);
        r.Wait(180);
        r.Up();
        var result = r.Only();
        Check.True(result.Note is null);
        Check.Equal(180, result.HeldMilliseconds);
    }

    [Test] static void 試す_何度でも続けて試せる()
    {
        foreach (var mode in new[] { WheelOpen.Hold, WheelOpen.DoubleClick })
        {
            var r = new Rig(mode);
            for (int i = 0; i < 5; i++)
            {
                r.Down();
                if (mode == WheelOpen.Hold) r.Wait(Hold + 30);
                r.Up();
                if (mode == WheelOpen.DoubleClick)
                {
                    r.Down();
                    r.Up();
                }
            }
            Check.Equal(5, r.Results.Count(x => x.Note == WheelNote.Opened), mode.ToString());
        }
    }

    [Test] static void 試す_本番の判定と答えが一致する()
    {
        var random = new Random(20261123);
        for (int round = 0; round < 5000; round++)
        {
            int press = random.Next(1, 40) * 15, shift = random.Next(0, 16);
            var to = new ScreenPoint(P.X + shift, P.Y);

            var notes = new List<WheelNote>();
            var wheel = new WheelButton(Middle, 8, 500, _ => { }, notes.Add);
            var detector = new HoldDetector(
                new HoldOptions(new HashSet<int> { Middle }, Hold, [Left, Middle], new HashSet<int>(), Middle),
                key => key == Middle && wheel.IsPressed);
            long now = 1000;
            wheel.Down(detector, P, now, WheelOpen.Hold, Window, () => null, false);
            wheel.Move(detector, to);
            for (int t = 0; t < press; t += 15)
            {
                now += 15;
                wheel.Tick(detector, now, () => true);
            }
            wheel.Up(detector, now);

            var r = new Rig(WheelOpen.Hold);
            r.Down();
            r.T.Move(to, r.Now);
            r.Wait(press);
            r.Up();
            Check.Equal(notes[0], r.Only().Note!.Value, $"押下 {press}ms 移動 {shift}px");
        }
    }
}
