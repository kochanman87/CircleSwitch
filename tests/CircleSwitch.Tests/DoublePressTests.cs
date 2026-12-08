using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>
/// 呼び出しキーの2回押し（2026-12-08 ユーザー指示。AppSettings.KeyOpen）。
/// 判定器の組み方は InputHooks.CreateDetector と同じ（キーは2回押し、戻る・進むはいつも長押し）。
/// </summary>
internal static class DoublePressTests
{
    private const int LShift = 0xA0, RShift = 0xA1, KeyA = 0x41, Back = SideButtons.BackKey;
    private const int Hold = 350;
    private static readonly int Tap = Tuning.DoublePressTapMilliseconds, Gap = Tuning.DoublePressGapMilliseconds;

    private sealed class Rig
    {
        public readonly List<HoldSignal> Signals = [];
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;
        public bool Keep;
        public bool MayShow = true;
        public long Now = 1000;

        public Rig(KeyOpen open, bool keep = false)
        {
            Keep = keep;
            int[] keys = [LShift, RShift];
            var triggers = SideButtons.Triggers(keys, SideButton.Back);
            D = new HoldDetector(
                new HoldOptions(triggers, Hold, [LShift, RShift, Back], new HashSet<int>(),
                    HoldKeys: open == KeyOpen.DoublePress ? triggers.Where(SideButtons.IsButton).ToHashSet() : null,
                    DoubleKeys: open == KeyOpen.Hold ? null : keys.ToHashSet()),
                k => Held.Contains(k),
                () => MayShow,
                key => new AppSettings { KeepOpen = Keep }.KeepsOpen(SideButtons.IsButton(key)));
        }

        private void Report(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
        }

        public void KeyDown(int key)
        {
            Report(D.KeyDown(key, Now));
            Held.Add(key);
        }

        public void KeyUp(int key)
        {
            Report(D.KeyUp(key, now: Now));
            Held.Remove(key);
        }

        public void Wait(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 15)
            {
                Now += 15;
                Report(D.Tick(Now));
            }
        }

        /// <summary>短く押して離す。</summary>
        public Rig Tap(int key = LShift, int length = 90)
        {
            KeyDown(key);
            Wait(length);
            KeyUp(key);
            return this;
        }

        /// <summary>2回押しで開き、2回目をすぐ離す。</summary>
        public Rig OpenTwice()
        {
            Tap();
            Wait(120);
            Tap();
            return this;
        }

        public void PointerDown(bool onMenu) => Report(D.PointerDown(onMenu));

        public void Click(ClickTarget target) => Report(D.Click(target));
    }

    [Test] static void 開き方の初期値は長押し()
    {
        Check.Equal(KeyOpen.Hold, new AppSettings().Normalize().KeyOpen);
        Check.Equal(KeyOpen.Hold, new AppSettings { KeyOpen = (KeyOpen)99 }.Normalize().KeyOpen);
    }

    [Test] static void 二回目を押した瞬間に出る()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        r.Wait(120);
        r.KeyDown(LShift);
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
        Check.True(r.D.IsShowing);
    }

    // ── 離した時は長押しの円と同じく設定「キーを離した時」に従う（2026-12-09 ユーザー指示） ──

    [Test] static void 閉じるなら二回目のキーを離すと選んで閉じる()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        r.Wait(120);
        r.KeyDown(LShift);
        r.Wait(600);
        Check.True(r.D.IsShowing, "押している間は出たまま");
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 閉じるなら二回目をすぐ離しても閉じる()
    {
        var r = new Rig(KeyOpen.DoublePress).OpenTwice();
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 残すなら二回目を離しても円は残り_アプリの左クリックで切り替えて閉じる()
    {
        var r = new Rig(KeyOpen.DoublePress, keep: true).OpenTwice();
        Check.True(r.D.IsKept, "長押しの「残す」と同じ円");
        r.Wait(2000);
        Check.True(r.D.IsShowing, "待っても消えない");
        r.Click(ClickTarget.App);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.ClickAndClose }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 残すで二回押しで開いた円は中央か外のクリックで閉じる()
    {
        var r = new Rig(KeyOpen.DoublePress, keep: true).OpenTwice();
        r.PointerDown(onMenu: false);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Cancel }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 残すで二回押しで開いた円は_呼び出しキーの短い押しでは閉じず_もう一度の長押しで閉じる()
    {
        var r = new Rig(KeyOpen.DoublePress, keep: true).OpenTwice();
        r.Wait(100);
        r.Tap();
        r.Wait(100);
        r.Tap();
        Check.True(r.D.IsShowing, "短い押し・2回押しでは閉じない");
        r.KeyDown(LShift);
        r.Wait(Hold + 30);
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Cancel }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 間が空くと開かない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        r.Wait(Gap + 50);
        r.Tap();
        Check.Sequence(new HoldSignal[0], r.Signals);
        Check.False(r.D.IsShowing);
    }

    [Test] static void 間に他のキーを押すと開かない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        r.Tap(KeyA, 30);
        r.Tap();
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 一回目の途中で他のキーを押すと数えない()
    {
        // 大文字の入力（Shift を押したまま A）
        var r = new Rig(KeyOpen.DoublePress);
        r.KeyDown(LShift);
        r.Tap(KeyA, 30);
        r.KeyUp(LShift);
        r.Wait(60);
        r.Tap();
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 間にクリックすると開かない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        Check.True(r.D.IsTapPending, "待機中でもクリックを知らせてもらう");
        r.PointerDown(onMenu: false);
        Check.False(r.D.IsTapPending);
        r.Tap();
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 一回目が長いと数えない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap(length: Tap + 60);
        r.Wait(60);
        r.Tap();
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 左右の違うキーでは開かない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap(LShift);
        r.Wait(60);
        r.Tap(RShift);
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 二回押しだけなら長押しでは開かない()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.KeyDown(LShift);
        r.Wait(Hold * 3);
        r.KeyUp(LShift);
        Check.Sequence(new HoldSignal[0], r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 二回押しだけでも戻るボタンの長押しは開く()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.KeyDown(Back);
        r.Wait(Hold + 30);
        r.KeyUp(Back);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }

    [Test] static void 戻るボタンの二回押しでは開かない()
    {
        var r = new Rig(KeyOpen.Both);
        r.Tap(Back);
        r.Wait(60);
        r.Tap(Back);
        Check.Sequence(new HoldSignal[0], r.Signals);
    }

    [Test] static void 長押しの設定では二回押しで開かない()
    {
        var r = new Rig(KeyOpen.Hold).OpenTwice();
        Check.Sequence(new HoldSignal[0], r.Signals);
        Check.False(r.D.IsTapPending);
    }

    [Test] static void 両方なら長押しでも二回押しでも開く()
    {
        var r = new Rig(KeyOpen.Both);
        r.KeyDown(LShift);
        r.Wait(Hold + 30);
        r.KeyUp(LShift);
        r.Wait(500);
        r.OpenTwice();
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit, HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }

    [Test] static void 長押しで開いて離した直後の一回押しでは開かない()
    {
        // 長押しで選んだ直後に Shift を1回押しても、前の長押しを1回目と数えない
        var r = new Rig(KeyOpen.Both);
        r.KeyDown(LShift);
        r.Wait(Hold + 30);
        r.KeyUp(LShift);
        r.Wait(60);
        r.Tap();
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit }, r.Signals);
        Check.False(r.D.IsActive);
    }

    [Test] static void 出さない状況では二回押しでも開かない()
    {
        var r = new Rig(KeyOpen.DoublePress) { MayShow = false }.OpenTwice();
        Check.Sequence(new HoldSignal[0], r.Signals);
        Check.False(r.D.IsActive);
    }

    // ── 呼び出しキーを押したままの文字キー（2026-12-09）。戻る・進むで開いた円は対象外 ──

    [Test] static void 二回目を押したまま文字キーを押すと取り消す()
    {
        var r = new Rig(KeyOpen.DoublePress);
        r.Tap();
        r.Wait(120);
        r.KeyDown(LShift);
        r.Tap(KeyA, 30);
        Check.False(r.D.IsShowing);
        r.KeyUp(LShift);
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Cancel }, r.Signals);
    }

    [Test] static void 戻るの長押しで開いた円は文字キーでは閉じない()
    {
        var r = new Rig(KeyOpen.Hold);
        r.KeyDown(Back);
        r.Wait(Hold + 30);
        r.Tap(KeyA, 30);
        Check.True(r.D.IsShowing);
        Check.Sequence(new[] { HoldSignal.Show }, r.Signals);
    }

    [Test] static void 閉じた後また二回押しで開ける()
    {
        var r = new Rig(KeyOpen.DoublePress, keep: true).OpenTwice();
        r.PointerDown(onMenu: false);
        r.Wait(500);
        r.OpenTwice();
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Cancel, HoldSignal.Show }, r.Signals);
    }

    [Test] static void 閉じるで選んで閉じた直後の二回押しでもまた開く()
    {
        var r = new Rig(KeyOpen.DoublePress).OpenTwice();
        r.Wait(500);
        r.OpenTwice();
        Check.Sequence(new[] { HoldSignal.Show, HoldSignal.Commit, HoldSignal.Show, HoldSignal.Commit }, r.Signals);
    }
}
