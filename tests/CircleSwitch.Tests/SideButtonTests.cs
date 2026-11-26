using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>戻る・進むボタンの長押し（2026-11-26）。InputHooks と同じ組み合わせ: 呼び出しキー＋設定したボタンを1つの判定器で見る。</summary>
internal static class SideButtonTests
{
    private const int Back = SideButtons.BackKey, Forward = SideButtons.ForwardKey, LShift = 0xA0, Left = 0x01, KeyA = 0x41;
    private const int Hold = 350;
    private static readonly ScreenPoint P = new(500, 500);

    private sealed class Rig
    {
        public readonly List<HoldSignal> Signals = [];
        public readonly List<string> Sent = [];
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;
        public readonly WheelButton B;
        public readonly SideButton Setting;
        public long Now = 1000;

        public Rig(SideButton setting, int button = Back)
        {
            Setting = setting;
            B = new WheelButton(button, 8, 500, Send, _ => { });
            D = new HoldDetector(
                new HoldOptions(SideButtons.Triggers([LShift], setting), Hold, [LShift, Left, Back, Forward], new HashSet<int>()),
                k => Held.Contains(k) || (k == button && B!.IsPressed));
            Button = button;
        }

        public int Button { get; }

        private void Send(WheelStep step)
        {
            if (!step.SendDown && !step.SendUp) return;
            Sent.Add((step.SendDown ? "D" : "") + (step.SendUp ? "U" : ""));
            if (step.SendDown) Held.Add(Button);
            if (step.SendUp) Held.Remove(Button);
        }

        private void Report(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
        }

        public bool Down()
        {
            var r = B.Down(D, P, Now, SideButtons.ModeFor(Setting, Button), 0, () => null, false);
            Report(r.Signal);
            if (!r.Swallow) Held.Add(Button);
            return r.Swallow;
        }

        public bool Up()
        {
            var r = B.Up(D, Now);
            Report(r.Signal);
            if (!r.Swallow) Held.Remove(Button);
            return r.Swallow;
        }

        public void KeyDown(int key)
        {
            Report(D.KeyDown(key, Now));
            B.Interrupt(D, WheelNote.OtherInput);
            Held.Add(key);
        }

        public void KeyUp(int key)
        {
            Report(D.KeyUp(key));
            Held.Remove(key);
        }

        public void Wait(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 15)
            {
                Now += 15;
                Report(B.Tick(D, Now, () => true));
            }
        }
    }

    [Test] static void 設定したボタンだけが長押しの対象()
    {
        Check.Equal<int?>(null, SideButtons.KeyOf(SideButton.Off));
        Check.Equal(WheelOpen.Hold, SideButtons.ModeFor(SideButton.Back, Back));
        Check.Equal(WheelOpen.Off, SideButtons.ModeFor(SideButton.Back, Forward));
        Check.Equal(WheelOpen.Hold, SideButtons.ModeFor(SideButton.Forward, Forward));
        Check.Equal(WheelOpen.Off, SideButtons.ModeFor(SideButton.Off, Back));
        Check.Sequence(new[] { LShift }, SideButtons.Triggers([LShift], SideButton.Off).OrderBy(k => k));
        Check.Sequence(new[] { Forward, LShift }, SideButtons.Triggers([LShift], SideButton.Forward).OrderBy(k => k));
    }

    [Test] static void 戻るの長押しで開き_離すと決定_下へ何も渡さない()
    {
        var r = new Rig(SideButton.Back);
        Check.True(r.Down());
        r.Wait(Hold + 30);
        Check.True(r.Up());
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.Equal(0, r.Sent.Count);
        Check.False(r.D.IsActive);
    }

    [Test] static void 進むの長押しでも開く()
    {
        var r = new Rig(SideButton.Forward, Forward);
        Check.True(r.Down());
        r.Wait(Hold + 30);
        Check.True(r.Up());
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }

    [Test] static void 短く押すと_離した時に戻るのクリックを返す()
    {
        var r = new Rig(SideButton.Back);
        Check.True(r.Down());
        r.Wait(120);
        Check.True(r.Up());
        Check.Sequence(new[] { "DU" }, r.Sent);
        Check.Equal(0, r.Signals.Count);
        Check.False(r.Held.Contains(Back), "押しっぱなしを残さない");
    }

    [Test] static void 設定していないボタンは預からず_開かない()
    {
        foreach (var setting in new[] { SideButton.Off, SideButton.Forward })
        {
            var r = new Rig(setting);
            Check.False(r.Down());
            r.Wait(Hold + 100);
            Check.False(r.Up());
            Check.Equal(0, r.Signals.Count);
            Check.Equal(0, r.Sent.Count);
        }
    }

    [Test] static void 押している途中に他のキーで_押しを返し開かない()
    {
        var r = new Rig(SideButton.Back);
        r.Down();
        r.Wait(60);
        r.KeyDown(KeyA);
        Check.Sequence(new[] { "D" }, r.Sent);
        r.Wait(Hold + 100);
        r.KeyUp(KeyA);
        Check.True(r.Up());
        Check.Sequence(new[] { "D", "U" }, r.Sent);
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void 呼び出しキーの長押しは今までどおり()
    {
        var r = new Rig(SideButton.Back);
        r.KeyDown(LShift);
        r.Wait(Hold + 30);
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.Equal(0, r.Sent.Count);
    }

    [Test] static void 他のボタンを押したままでは預からない()
    {
        var r = new Rig(SideButton.Back);
        r.Held.Add(Left);
        Check.False(r.Down());
        r.Wait(Hold + 100);
        Check.Equal(0, r.Signals.Count);
        Check.False(r.D.IsActive);
    }

    [Test] static void 保存済みの不明な値は使わない()
    {
        Check.Equal(SideButton.Off, new AppSettings { Side = (SideButton)99 }.Normalize().Side);
        Check.Equal(SideButton.Off, new AppSettings().Normalize().Side);
    }
}
