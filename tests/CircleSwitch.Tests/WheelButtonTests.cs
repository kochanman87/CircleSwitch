using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class WheelButtonTests
{
    private const int Middle = 0x04, Left = 0x01, Right = 0x02, LShift = 0xA0, KeyA = 0x41, ImeOn = 0x16;
    private const int Hold = 350, Window = 350;
    private static readonly ScreenPoint P = new(500, 500), Near = new(506, 497), Far = new(530, 500);

    /// <summary>InputHooks と同じ順で判定器を呼ぶ。Windows の押下状態は、止めなかった入力と送った入力だけが変える。</summary>
    private sealed class Rig
    {
        public readonly List<HoldSignal> Signals = [];
        public readonly List<WheelStep> Sent = [];
        public readonly List<WheelNote> Notes = [];
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;
        public readonly WheelButton W;
        public WheelOpen Mode;
        public WheelNote? Blocked;
        public bool CanSee = true, OnMenu;
        public long Now = 1000;

        public Rig(WheelOpen mode)
        {
            Mode = mode;
            W = new WheelButton(Middle, 8, 500, Send, Notes.Add);
            var keys = mode == WheelOpen.Hold ? new HashSet<int> { LShift, Middle } : new HashSet<int> { LShift };
            D = new HoldDetector(
                new HoldOptions(keys, Hold, [LShift, Middle, Left, Right], new HashSet<int> { ImeOn }, Middle),
                k => Held.Contains(k) || (k == Middle && W!.IsPressed));
        }

        private void Send(WheelStep step)
        {
            if (!step.SendDown && !step.SendUp) return;
            Sent.Add(step);
            if (step.SendDown) Held.Add(Middle);
            if (step.SendUp) Held.Remove(Middle);
        }

        private void Report(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
        }

        public bool Down(ScreenPoint? at = null)
        {
            var r = W.Down(D, at ?? P, Now, Mode, Window, () => Blocked, OnMenu);
            Report(r.Signal);
            if (r.Swallow) return true;
            if (D.IsActive) Report(D.PointerDown(OnMenu));
            Held.Add(Middle);
            return false;
        }

        public bool Up()
        {
            var r = W.Up(D, Now);
            Report(r.Signal);
            if (!r.Swallow) Held.Remove(Middle);
            return r.Swallow;
        }

        public void Move(ScreenPoint at) => W.Move(D, at);

        public void Press(int button)
        {
            W.Interrupt(D, WheelNote.OtherInput);
            if (D.IsActive) Report(D.PointerDown(OnMenu));
            Held.Add(button);
        }

        public void Scroll()
        {
            W.Interrupt(D, WheelNote.Scrolled);
            if (D.IsActive) Report(D.Wheel());
        }

        public void KeyDown(int key)
        {
            Report(D.KeyDown(key, Now));
            W.Interrupt(D, WheelNote.OtherInput);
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
                Report(W.Tick(D, Now, () => CanSee));
            }
        }

        public string Text => string.Join(",", Sent.Select(s => (s.SendDown ? "D" : "") + (s.SendUp ? "U" : "")));

        public bool DoubleClick()
        {
            Down();
            Wait(90);
            Up();
            Wait(120);
            bool swallowed = Down(Near);
            Wait(90);
            return Up() && swallowed;
        }
    }

    // ── 長押し ──

    [Test] static void 長押しで開き_離すと決定_下へ何も渡さない()
    {
        var r = new Rig(WheelOpen.Hold);
        Check.True(r.Down());
        r.Wait(Hold + 30);
        Check.True(r.Up());
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.Equal("", r.Text);
        Check.Sequence(new[] { WheelNote.Opened }, r.Notes);
    }

    [Test] static void 短押しは押した場所へ返す()
    {
        var r = new Rig(WheelOpen.Hold);
        r.Down();
        r.Wait(90);
        Check.True(r.Up());
        Check.Equal("DU", r.Text);
        Check.Equal(P, r.Sent[0].At!.Value);
        Check.Sequence(new[] { WheelNote.Clicked }, r.Notes);
    }

    [Test] static void 速く動かしても_押しは元の場所へ返し_理由が残る()
    {
        var r = new Rig(WheelOpen.Hold);
        r.Down();
        r.Move(new ScreenPoint(700, 500));
        Check.Equal("D", r.Text);
        Check.Equal(P, r.Sent[0].At!.Value);
        Check.Sequence(new[] { WheelNote.Moved }, r.Notes);
        r.Up();
        Check.Equal("D,U", r.Text);
    }

    [Test] static void 開かない理由が残る_回った_他のキー_他のボタン()
    {
        var turned = new Rig(WheelOpen.Hold);
        turned.Down();
        turned.Scroll();
        Check.Sequence(new[] { WheelNote.Scrolled }, turned.Notes);

        var key = new Rig(WheelOpen.Hold);
        key.Down();
        key.KeyDown(KeyA);
        Check.Sequence(new[] { WheelNote.OtherInput }, key.Notes);

        var held = new Rig(WheelOpen.Hold);
        held.Held.Add(Left);
        Check.False(held.Down());
        Check.Sequence(new[] { WheelNote.OtherHeld }, held.Notes);
    }

    [Test] static void 預かれない理由がそのまま残る()
    {
        foreach (var reason in new[] { WheelNote.CannotReach, WheelNote.Suppressed })
            foreach (var mode in new[] { WheelOpen.Hold, WheelOpen.DoubleClick })
            {
                var r = new Rig(mode) { Blocked = reason };
                Check.False(r.Down());
                Check.Sequence(new[] { reason }, r.Notes);
            }
    }

    [Test] static void 使わないなら一切預からず_記録もしない()
    {
        var r = new Rig(WheelOpen.Off);
        Check.False(r.Down());
        r.Wait(Hold + 30);
        Check.False(r.Up());
        Check.Equal(0, r.Notes.Count + r.Signals.Count + r.Sent.Count);
    }

    // ── ダブルクリック ──

    [Test] static void ダブルクリックで開き_離しても閉じない()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        Check.True(r.DoubleClick());
        r.Wait(5000);
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
        Check.True(r.D.IsLatched);
        Check.Equal("", r.Text);
    }

    [Test] static void 単クリックは待ってから_押した場所へ1回返す()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Wait(90);
        Check.True(r.Up());
        r.Wait(300);
        Check.Equal("", r.Text, "待ちの間は送らない");
        r.Wait(90);
        Check.Equal("DU", r.Text);
        Check.Equal(P, r.Sent[0].At!.Value);
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void 待ちの間に動いたら_元の場所へすぐ返す()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Up();
        r.Move(Far);
        Check.Equal("DU", r.Text);
        Check.Equal(P, r.Sent[0].At!.Value);
    }

    [Test] static void 待ちの間の左クリックとキーと回転では開かず_すぐ返す()
    {
        foreach (int kind in new[] { 0, 1, 2 })
        {
            var r = new Rig(WheelOpen.DoubleClick);
            r.Down();
            r.Up();
            if (kind == 0) r.Press(Left);
            else if (kind == 1) r.KeyDown(KeyA);
            else r.Scroll();
            Check.Equal("DU", r.Text);
            Check.Equal(0, r.Signals.Count);
        }
    }

    [Test] static void ダブルクリック方式でも押したままならドラッグとして返す()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Wait(Window + 30);
        Check.Equal("D", r.Text);
        r.Up();
        Check.Equal("D,U", r.Text);
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void 遅い2回目は別のクリック()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Up();
        r.Wait(Window + 30);
        Check.True(r.Down());
        r.Up();
        r.Wait(Window + 30);
        Check.Equal("DU,DU", r.Text);
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void 離れた所の2回目は別のクリック()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.Down();
        r.Up();
        Check.True(r.Down(Far));
        r.Up();
        r.Wait(Window + 30);
        Check.Sequence(new[] { P, Far }, r.Sent.Select(s => s.At!.Value));
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void 開いた円の外のホイールクリックは取消_下へ渡さない()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.DoubleClick();
        Check.True(r.Down());
        Check.True(r.Up());
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Cancel }, r.Signals);
        Check.Equal("", r.Text);
        Check.False(r.D.IsActive);
    }

    [Test] static void 開いた円の上のホイールクリックは円が受け取る()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.DoubleClick();
        r.OnMenu = true;
        Check.False(r.Down());
        Check.False(r.Up());
        Check.True(r.D.IsLatched);
    }

    [Test] static void 開いた円はアプリ以外の左クリックでは閉じず_外のクリックで閉じる()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.DoubleClick();
        r.OnMenu = true;
        r.Press(Left);
        Check.Equal(HoldSignal.Click, r.D.Click(ClickTarget.None));
        Check.True(r.D.IsLatched);
        r.Held.Clear();
        r.OnMenu = false;
        r.Press(Left);
        Check.Equal(HoldSignal.Cancel, r.Signals[^1]);
        Check.False(r.D.IsActive, "外のクリックの後に何も残らない");
    }

    [Test] static void 開いた円はキーでもShiftの上げ下げでも閉じない()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.DoubleClick();
        r.KeyDown(KeyA);
        r.KeyUp(KeyA);
        r.KeyDown(LShift);
        r.Wait(500);
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
        Check.True(r.D.IsLatched);
    }

    [Test] static void ダブルクリック方式でもShift長押しは従来どおり()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.KeyDown(LShift);
        r.Wait(Hold + 30);
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }

    [Test] static void 入力が見えないのが続けば取消_一瞬なら残す()
    {
        var r = new Rig(WheelOpen.DoubleClick);
        r.DoubleClick();
        r.CanSee = false;
        r.Wait(300);
        r.CanSee = true;
        r.Wait(30);
        Check.True(r.D.IsLatched);
        r.CanSee = false;
        r.Wait(540);
        Check.Equal(HoldSignal.Cancel, r.Signals[^1]);
    }

    // ── 「開かなくなる」状態が無いこと ──

    [Test] static void どんな操作の後でも_手を離せば次は必ず開く()
    {
        int[] keys = [LShift, KeyA, ImeOn];
        ScreenPoint[] points = [P, Near, Far];
        var random = new Random(20261122);

        for (int round = 0; round < 20000; round++)
        {
            var mode = round % 2 == 0 ? WheelOpen.Hold : WheelOpen.DoubleClick;
            var r = new Rig(mode);
            bool middle = false;
            var buttons = new HashSet<int>();
            var held = new HashSet<int>();
            var trail = new List<string>();

            for (int i = 0; i < 18; i++)
            {
                int action = random.Next(12);
                int key = keys[random.Next(keys.Length)];
                int button = random.Next(2) == 0 ? Left : Right;
                var point = points[random.Next(points.Length)];
                r.OnMenu = random.Next(3) == 0;
                r.Blocked = random.Next(8) == 0 ? WheelNote.Suppressed : null;
                r.CanSee = random.Next(8) != 0;
                trail.Add($"{action}:{key:X}:{button}:{point.X}:{r.OnMenu}");

                switch (action)
                {
                    case 0 or 1:
                        // 押しの連続＝離しの見逃し。フックに見えなかった離しも Windows には届いている（飛ばされた入力は素通りする）
                        if (middle) r.Held.Remove(Middle);
                        r.Down(point);
                        middle = true;
                        break;
                    case 2 or 3:
                        if (middle) r.Up();
                        middle = false;
                        break;
                    case 4: r.Move(point); break;
                    case 5: r.KeyDown(key); held.Add(key); break;
                    case 6:
                        if (held.Remove(key)) r.KeyUp(key);
                        break;
                    case 7: r.Press(button); buttons.Add(button); break;
                    case 8:
                        if (buttons.Remove(button)) r.Held.Remove(button);
                        break;
                    case 9: r.Scroll(); break;
                    default: r.Wait(random.Next(1, 40) * 15); break;
                }
            }

            // 全部離して、外を1回クリックして、待つ
            r.Blocked = null;
            r.CanSee = true;
            r.OnMenu = false;
            if (middle) r.Up();
            foreach (var key in held) r.KeyUp(key);
            r.Press(Left);
            r.Held.Remove(Left);
            r.Held.Remove(Right);
            r.Wait(1200);

            string where = $"round={round} {mode} {string.Join(" ", trail)}";
            Check.False(r.Held.Contains(Middle), "ホイールが押しっぱなしで残る: " + where);
            Check.False(r.D.IsActive, "判定が残る: " + where);
            Check.False(r.W.NeedsClock, "預かりが残る: " + where);

            r.Signals.Clear();
            if (mode == WheelOpen.Hold)
            {
                r.Down();
                r.Wait(Hold + 30);
            }
            else r.DoubleClick();
            Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
        }
    }
}
