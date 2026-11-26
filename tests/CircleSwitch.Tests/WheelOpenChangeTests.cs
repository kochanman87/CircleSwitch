using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>
/// 2026-11-23 の仕様変更: ホイール長押しの廃止、ダブルクリックの待ちの設定化、
/// ダブルクリックで開いた円はアプリの左クリックで閉じる。
/// </summary>
internal static class WheelOpenChangeTests
{
    private const int Middle = 0x04, Left = 0x01, Right = 0x02, LShift = 0xA0;
    private const int Hold = 350, Window = 350;
    private static readonly ScreenPoint P = new(500, 500), Near = new(506, 497);

    /// <summary>試験ごとに新しい空の場所（StoreTests と同じ store-tests 配下。削除はしない）。</summary>
    private static string NewFile()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "store-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "settings.json");
    }

    // ── 設定 ──

    [Test] static void ホイールの開き方の既定は使わない()
    {
        Check.Equal(WheelOpen.Off, new AppSettings().Wheel);
        Check.Equal(WheelOpen.Off, new AppSettings().Normalize().Wheel);
    }

    [Test] static void 保存済みの長押しは使わないとして読む()
    {
        Check.Equal(WheelOpen.Off, new AppSettings { Wheel = WheelOpen.Hold }.Normalize().Wheel);
        Check.Equal(WheelOpen.Off, new AppSettings { Wheel = (WheelOpen)42 }.Normalize().Wheel, "不明な値");
    }

    [Test] static void ダブルクリックと使わないはそのまま残る()
    {
        Check.Equal(WheelOpen.DoubleClick, new AppSettings { Wheel = WheelOpen.DoubleClick }.Normalize().Wheel);
        Check.Equal(WheelOpen.Off, new AppSettings { Wheel = WheelOpen.Off }.Normalize().Wheel);
    }

    [Test] static void 古い設定ファイルの長押しも読めて使わないになる()
    {
        var path = NewFile();
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("{\"Version\":1,\"Wheel\":\"Hold\",\"HoldMilliseconds\":400}"));
        var store = new JsonStore<AppSettings>(path, AppSettings.CurrentVersion, () => new AppSettings { HoldMilliseconds = 777 });
        var loaded = store.Load();
        Check.Equal(LoadState.Loaded, store.State);
        Check.Equal(400, loaded.HoldMilliseconds, "キーの長押し時間は残る");
        Check.Equal(WheelOpen.Off, loaded.Normalize().Wheel);
        Check.Equal(Tuning.WheelDoubleClickMilliseconds, loaded.Normalize().WheelDoubleClickMilliseconds, "項目が無ければ既定");
    }

    [Test] static void ダブルクリックの待ちの既定はTuningの値()
    {
        Check.Equal(Tuning.WheelDoubleClickMilliseconds, new AppSettings().WheelDoubleClickMilliseconds);
        Check.Equal(Tuning.WheelDoubleClickMilliseconds, new AppSettings().Normalize().WheelDoubleClickMilliseconds);
        Check.True(Tuning.WheelDoubleClickMilliseconds >= Tuning.WheelDoubleClickMinMilliseconds
            && Tuning.WheelDoubleClickMilliseconds <= Tuning.WheelDoubleClickMaxMilliseconds, "既定が範囲内");
    }

    [Test] static void ダブルクリックの待ちは範囲に収まる()
    {
        int min = Tuning.WheelDoubleClickMinMilliseconds, max = Tuning.WheelDoubleClickMaxMilliseconds;
        static int Of(int v) => new AppSettings { WheelDoubleClickMilliseconds = v }.Normalize().WheelDoubleClickMilliseconds;
        Check.Equal(min, Of(int.MinValue));
        Check.Equal(min, Of(0));
        Check.Equal(min, Of(min - 1));
        Check.Equal(min, Of(min));
        Check.Equal(min + 1, Of(min + 1));
        Check.Equal(500, Of(500));
        Check.Equal(max - 1, Of(max - 1));
        Check.Equal(max, Of(max));
        Check.Equal(max, Of(max + 1));
        Check.Equal(max, Of(int.MaxValue));
    }

    [Test] static void ダブルクリックの待ちは保存して読み直しても残る()
    {
        var store = new JsonStore<AppSettings>(NewFile(), AppSettings.CurrentVersion, () => new AppSettings());
        Check.True(store.Save(new AppSettings { WheelDoubleClickMilliseconds = 480 }));
        Check.Equal(480, store.Load().WheelDoubleClickMilliseconds);
    }

    // ── 円を閉じるか ──

    /// <summary>WheelButtonTests と同じ順で呼ぶ。</summary>
    private sealed class Rig
    {
        public readonly List<HoldSignal> Signals = [];
        public readonly HashSet<int> Held = [];
        public readonly HoldDetector D;
        public readonly WheelButton W;
        public long Now = 1000;
        public bool OnMenu;

        public Rig()
        {
            W = new WheelButton(Middle, 8, 500, Send, _ => { });
            D = new HoldDetector(
                new HoldOptions(new HashSet<int> { LShift }, Hold, [LShift, Middle, Left, Right], new HashSet<int>(), Middle),
                k => Held.Contains(k) || (k == Middle && W!.IsPressed));
        }

        private void Send(WheelStep step)
        {
            if (step.SendDown) Held.Add(Middle);
            if (step.SendUp) Held.Remove(Middle);
        }

        private void Report(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
        }

        public bool WheelDown(ScreenPoint at)
        {
            var r = W.Down(D, at, Now, WheelOpen.DoubleClick, Window, () => null, OnMenu);
            Report(r.Signal);
            if (r.Swallow) return true;
            if (D.IsActive) Report(D.PointerDown(OnMenu));
            Held.Add(Middle);
            return false;
        }

        public bool WheelUp()
        {
            var r = W.Up(D, Now);
            Report(r.Signal);
            if (!r.Swallow) Held.Remove(Middle);
            return r.Swallow;
        }

        public void Wait(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 15)
            {
                Now += 15;
                Report(W.Tick(D, Now, () => true));
            }
        }

        public Rig OpenByDoubleClick()
        {
            WheelDown(P);
            Wait(90);
            WheelUp();
            Wait(120);
            WheelDown(Near);
            Wait(90);
            WheelUp();
            Check.True(D.IsLatched, "ダブルクリックで開いた");
            Signals.Clear();
            return this;
        }

        public Rig OpenByKey()
        {
            Report(D.KeyDown(LShift, Now));
            Held.Add(LShift);
            Wait(Hold + 30);
            Check.True(D.IsShowing && !D.IsLatched, "キーで開いた");
            Signals.Clear();
            return this;
        }

        /// <summary>円の上の左クリック（押しは円が受け取り、離しで Clicked が出る）。</summary>
        public HoldSignal LeftClick(ClickTarget target)
        {
            Report(D.PointerDown(onMenu: true));
            var s = D.Click(target);
            Report(s);
            return s;
        }
    }

    [Test] static void ダブルクリックで開いた円でアプリを左クリックすると閉じる()
    {
        var r = new Rig().OpenByDoubleClick();
        Check.True(r.D.ClosesOnClick(ClickTarget.App));
        Check.Equal(HoldSignal.ClickAndClose, r.LeftClick(ClickTarget.App));
        Check.False(r.D.IsActive, "閉じた後に何も残らない（右クリックを止め続けない）");
        Check.Sequence(new[] { HoldSignal.ClickAndClose }, r.Signals);
    }

    [Test] static void 閉じた後は次のダブルクリックでまた開ける()
    {
        var r = new Rig().OpenByDoubleClick();
        r.LeftClick(ClickTarget.App);
        r.Wait(Window + 30);
        r.OpenByDoubleClick();
        Check.True(r.D.IsLatched);
    }

    [Test] static void 閉じた後の右クリックは表示中扱いにならない()
    {
        var r = new Rig().OpenByDoubleClick();
        r.LeftClick(ClickTarget.App);
        Check.False(r.D.IsShowing, "表示中でなければ RightButtonGate は止めない");
        Check.Equal(HoldSignal.None, r.D.RightDown(onMenu: true));
    }

    [Test] static void キーで開いた円ではアプリを左クリックしても閉じない()
    {
        var r = new Rig().OpenByKey();
        Check.False(r.D.ClosesOnClick(ClickTarget.App));
        Check.Equal(HoldSignal.Click, r.LeftClick(ClickTarget.App));
        Check.True(r.D.IsShowing);
        // 離すと従来どおり決定の合図（二重の切替は画面側の照合で防ぐ）
        Check.Equal(HoldSignal.Commit, r.D.KeyUp(LShift));
    }

    [Test] static void ダブルクリックで開いた円でもアプリ以外の左クリックでは閉じない()
    {
        foreach (var target in new[] { ClickTarget.None, ClickTarget.Candidate, ClickTarget.AddSlot })
        {
            var r = new Rig().OpenByDoubleClick();
            Check.False(r.D.ClosesOnClick(target), target.ToString());
            Check.Equal(HoldSignal.Click, r.LeftClick(target), target.ToString());
            Check.True(r.D.IsLatched, target.ToString());
        }
    }

    [Test] static void ダブルクリックで開いた円でも右クリックでは閉じない()
    {
        var r = new Rig().OpenByDoubleClick();
        Check.Equal(HoldSignal.RightPressed, r.D.RightDown(onMenu: true));
        Check.True(r.D.IsLatched);
    }

    [Test] static void ダブルクリックで開いた円でもアイコンのホイールクリックでは閉じない()
    {
        var r = new Rig().OpenByDoubleClick();
        r.Wait(Window + 30);
        r.OnMenu = true;
        Check.False(r.WheelDown(P), "円が受け取る");
        Check.False(r.WheelUp());
        Check.True(r.D.IsLatched);
        Check.Equal(0, r.Signals.Count);
    }

    [Test] static void ダブルクリックで開いた円でもドラッグでは閉じない()
    {
        var r = new Rig().OpenByDoubleClick();
        // 押しは円が受け取る。動かして離すとドラッグ（Clicked は出ないので Click も呼ばれない）
        r.D.PointerDown(onMenu: true);
        var drag = new IconDrag();
        var from = new RingHit(RingArea.Top, 0);
        var to = new RingHit(RingArea.Top, 1);
        var away = new ScreenPoint(P.X + 40, P.Y);
        drag.Press(from, movable: true, P, threshold: 10);
        drag.Move(to, away);
        Check.Equal(LeftRelease.Drop, drag.Release(to, away));
        Check.True(r.D.IsLatched);
    }

    [Test] static void 表示していなければアプリのクリックでも何もしない()
    {
        var r = new Rig();
        Check.False(r.D.ClosesOnClick(ClickTarget.App));
        Check.Equal(HoldSignal.None, r.D.Click(ClickTarget.App));
        Check.False(r.D.IsActive);
    }
}
