using System;
using System.Collections.Generic;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>HoldDetector の mayShow（全画面・除外アプリの時は表示しない）。</summary>
internal static class HoldMayShowTests
{
    private const int LShift = 0xA0, LCtrl = 0xA2, KeyA = 0x41, Hold = 350;
    private const int Left = 1, Right = 2;

    private sealed class Rig
    {
        private readonly HashSet<int> _down = [];
        public HoldDetector Detector { get; }
        public long Now { get; private set; } = 10_000;
        public List<HoldSignal> Signals { get; } = [];

        public Rig(Func<bool>? mayShow) =>
            Detector = new HoldDetector(
                new HoldOptions(new HashSet<int> { LShift }, Hold, [LShift, LCtrl, Left, Right], new HashSet<int>()),
                _down.Contains, mayShow);

        private void Record(HoldSignal s) { if (s != HoldSignal.None) Signals.Add(s); }

        public Rig Down(int key) { Record(Detector.KeyDown(key, Now)); _down.Add(key); return this; }
        public Rig Up(int key) { Record(Detector.KeyUp(key)); _down.Remove(key); return this; }
        public Rig Wait(int ms) { Now += ms; Record(Detector.Tick(Now)); return this; }
        public HoldSignal RightDown() { var s = Detector.RightDown(true); Record(s); return s; }
        public void Expect(params HoldSignal[] expected) => Check.Sequence(expected, Signals);
    }

    private static readonly Func<bool> Never = () => false;
    private static readonly Func<bool> Always = () => true;

    [Test] static void 表示してよくない時は長押ししても出ない()
    {
        var rig = new Rig(Never).Down(LShift).Wait(Hold).Wait(1000);
        Check.False(rig.Detector.IsShowing);
        rig.Up(LShift).Expect();
    }

    [Test] static void 表示してよくない時の右ボタンはRightPressedにもCancelにもならない()
    {
        var rig = new Rig(Never).Down(LShift).Wait(Hold);
        Check.Equal(HoldSignal.None, rig.RightDown());
        Check.Equal(HoldSignal.None, rig.Detector.RightDown(false));
        Check.False(rig.Detector.IsShowing);
        rig.Up(LShift).Expect();
    }

    [Test] static void 表示してよくない時はキーを離しても決定しない() =>
        new Rig(Never).Down(LShift).Wait(Hold * 3).Up(LShift).Expect();

    [Test] static void 表示してよい時は従来どおり出て_離して決定()
    {
        new Rig(Always).Down(LShift).Wait(Hold).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);
        new Rig(null).Down(LShift).Wait(Hold).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);
    }

    [Test] static void 表示してよい時の右ボタンは従来どおりRightPressed()
    {
        var rig = new Rig(Always).Down(LShift).Wait(Hold);
        Check.Equal(HoldSignal.RightPressed, rig.RightDown());
        Check.True(rig.Detector.IsShowing);
    }

    [Test] static void 判定は出す瞬間に行い_押した時には行わない()
    {
        bool allowed = false;
        var rig = new Rig(() => allowed).Down(LShift);
        allowed = true;
        rig.Wait(Hold).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);

        allowed = true;
        var rig2 = new Rig(() => allowed).Down(LShift);
        allowed = false;
        rig2.Wait(Hold).Up(LShift).Expect();
    }

    [Test] static void 判定は長押し時間に達するまで呼ばれず_表示後は呼ばれない()
    {
        int calls = 0;
        var rig = new Rig(() => { calls++; return true; }).Down(LShift).Wait(Hold - 1);
        Check.Equal(0, calls);
        rig.Wait(1);
        Check.Equal(1, calls);
        rig.Wait(500).Wait(500);
        Check.Equal(1, calls);
    }

    [Test] static void 他のキーで既に出さないと決まっていれば判定を呼ばない()
    {
        int calls = 0;
        new Rig(() => { calls++; return true; }).Down(KeyA).Down(LShift).Wait(Hold).Expect();
        Check.Equal(0, calls);
    }

    [Test] static void 一度止めた押下は途中で許可に変わっても出ない()
    {
        bool allowed = false;
        var rig = new Rig(() => allowed).Down(LShift).Wait(Hold);
        allowed = true;
        rig.Wait(500).Expect();
        Check.False(rig.Detector.IsShowing);
    }

    [Test] static void 止めた後でも次の押下で許可されていれば出る()
    {
        bool allowed = false;
        var rig = new Rig(() => allowed).Down(LShift).Wait(Hold).Up(LShift);
        allowed = true;
        rig.Down(LShift).Wait(Hold).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);
    }
}
