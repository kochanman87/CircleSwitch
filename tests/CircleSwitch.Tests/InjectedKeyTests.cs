using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>
/// 他のアプリが作ったキーの押下（低レベルフックの LLKHF_INJECTED）で、離しが来ないまま残った物（2026-12-20）。
/// PowerToys で英数キー（VK 0xF0）を Tab に割り当てると、kbd106 は英数の離しを出さないので、
/// PowerToys は Tab の押下だけを作る。Windows の押下状態（GetAsyncKeyState）でも Tab は押されたままになる。
/// 判定器の組み方は InputHooks.CreateDetector と同じ。
/// </summary>
internal static class InjectedKeyTests
{
    private const int LShift = 0xA0, RShift = 0xA1, Tab = 0x09, KeyA = 0x41, Eisu = 0xF0, Back = SideButtons.BackKey;
    private const int Hold = 350;
    private static readonly int Stale = Tuning.InjectedHeldMilliseconds;

    private sealed class Rig
    {
        public readonly List<HoldSignal> Signals = [];
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;
        public long Now = 1000;

        public Rig(KeyOpen open)
        {
            int[] keys = [LShift, RShift];
            var triggers = SideButtons.Triggers(keys, SideButton.Back);
            D = new HoldDetector(
                new HoldOptions(triggers, Hold, [LShift, RShift, Back], new HashSet<int> { Eisu },
                    LatchButton: 4,
                    HoldKeys: open == KeyOpen.DoublePress ? triggers.Where(SideButtons.IsButton).ToHashSet() : null,
                    DoubleKeys: open == KeyOpen.Hold ? null : keys.ToHashSet()),
                k => Held.Contains(k));
        }

        private void Report(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
        }

        /// <summary>Windows と同じく、判定の後に押下状態を更新する。</summary>
        public Rig KeyDown(int key, bool injected = false)
        {
            Report(D.KeyDown(key, Now, injected: injected));
            Held.Add(key);
            return this;
        }

        public Rig KeyUp(int key)
        {
            Report(D.KeyUp(key, now: Now));
            Held.Remove(key);
            return this;
        }

        public Rig Wait(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 15)
            {
                Now += 15;
                Report(D.Tick(Now));
            }
            return this;
        }

        /// <summary>PowerToys で Tab にした英数キーを押した: 英数は PowerToys が止め、Tab の押下だけが届く（離しは来ない）。</summary>
        public Rig EisuAsTab() => KeyDown(Tab, injected: true);

        public Rig Tap(int key = LShift, int length = 90) => KeyDown(key).Wait(length).KeyUp(key);

        public Rig DoubleShift() => Tap().Wait(120).KeyDown(LShift);
    }

    [Test] static void 英数をTabにしていても_しばらく後のShift2回で出る()
    {
        var r = new Rig(KeyOpen.DoublePress).EisuAsTab().Wait(1000).DoubleShift();
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
    }

    [Test] static void 英数をTabにしていても_しばらく後のShift長押しで出る()
    {
        var r = new Rig(KeyOpen.Hold).EisuAsTab().Wait(1000).KeyDown(LShift).Wait(Hold).KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }

    [Test] static void 英数をTabにしていても_ホイールのダブルクリックで出る()
    {
        var r = new Rig(KeyOpen.Hold).EisuAsTab().Wait(1000);
        Check.Equal(HoldSignal.Show, r.D.Latch(r.Now));
    }

    [Test] static void 英数をTabにしていても_待機中は空いている()
    {
        var r = new Rig(KeyOpen.Hold).EisuAsTab().Wait(Stale + 15);
        Check.True(r.D.IsFree(r.Now));
    }

    [Test] static void 作られた押下の直後のShiftは今までどおり開かない()
    {
        // 押したばかりの間は「他のキーを押している」として扱う（Tab の直後の Shift で誤って開かない）
        var r = new Rig(KeyOpen.Hold).EisuAsTab().Wait(30).KeyDown(LShift).Wait(Hold).KeyUp(LShift);
        Check.Sequence(System.Array.Empty<HoldSignal>(), r.Signals);
        Check.False(new Rig(KeyOpen.Hold).EisuAsTab().D.IsFree(1000));
    }

    [Test] static void 押したままの割り当てキーは作り直される間は押されている扱い()
    {
        // 押したままの割り当てキーは、自動連打のたびに PowerToys が押下を作り直す
        var r = new Rig(KeyOpen.Hold);
        for (int i = 0; i < 40; i++) r.EisuAsTab().Wait(30);
        Check.False(r.D.IsFree(r.Now));
        Check.Equal(HoldSignal.None, r.D.Latch(r.Now));
    }

    [Test] static void 物理キーの離しの見逃しは今までどおり押されている扱い()
    {
        // Windows の押下状態が押されたままなら、作った押下でない限り時間では見切らない
        var r = new Rig(KeyOpen.DoublePress).KeyDown(KeyA).Wait(2000).DoubleShift();
        Check.Sequence(System.Array.Empty<HoldSignal>(), r.Signals);
        Check.False(r.D.IsFree(r.Now));
    }

    [Test] static void 後から本物のTabを押せば作った押下の扱いは消える()
    {
        var r = new Rig(KeyOpen.DoublePress).EisuAsTab().Wait(1000).KeyDown(Tab);
        r.Wait(Stale * 3);
        Check.False(r.D.IsFree(r.Now), "物理の Tab を押している間は押されている");
        r.KeyUp(Tab).Wait(30).DoubleShift();
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
    }
}
