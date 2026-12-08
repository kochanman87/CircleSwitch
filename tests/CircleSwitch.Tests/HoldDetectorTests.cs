using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class HoldDetectorTests
{
    private const int LShift = 0xA0, RShift = 0xA1, LCtrl = 0xA2, RCtrl = 0xA3, LAlt = 0xA4, RAlt = 0xA5;
    private const int LWin = 0x5B, RWin = 0x5C, F13 = 0x7C, KeyA = 0x41, Escape = 0x1B, ImeToggle = 0xF3;
    private const int Left = 1, Right = 2, Middle = 4, X1 = 5, X2 = 6;
    private static readonly int[] Modifiers = [LCtrl, RCtrl, LAlt, RAlt, LWin, RWin];
    private static readonly int[] Buttons = [Left, Right, Middle, X1, X2];
    private const int Hold = 350;

    /// <summary>Windows と同じく、判定の後に押下状態を更新する。</summary>
    private sealed class Rig(params int[] triggers)
    {
        private readonly HashSet<int> _down = [];
        private HoldDetector? _detector;
        public long Now { get; private set; } = 10_000;
        public List<HoldSignal> Signals { get; } = [];

        public HoldDetector Detector => _detector ??= new HoldDetector(
            new HoldOptions(
                new HashSet<int>(triggers.Length > 0 ? triggers : [LShift, RShift]),
                Hold,
                [.. Modifiers, .. Buttons, LShift, RShift],
                new HashSet<int> { ImeToggle }),
            _down.Contains);

        private HoldSignal Record(HoldSignal s)
        {
            if (s != HoldSignal.None) Signals.Add(s);
            return s;
        }

        public Rig Down(int key) { Record(Detector.KeyDown(key, Now)); _down.Add(key); return this; }
        public Rig Up(int key) { Record(Detector.KeyUp(key)); _down.Remove(key); return this; }
        public Rig Press(int button, bool onMenu = false) { Record(Detector.PointerDown(onMenu)); _down.Add(button); return this; }
        public Rig Release(int button) { _down.Remove(button); return this; }
        public Rig Wheel(int pageStep = 0) { Record(Detector.Wheel(pageStep)); return this; }
        // キーで開いた円では、アプリを押しても閉じない（ClickAndClose にならない）
        public Rig Click() { Record(Detector.Click(ClickTarget.App)); return this; }
        public Rig Wait(int ms) { Now += ms; Record(Detector.Tick(Now)); return this; }
        public Rig FakeUp(int key) { Record(Detector.KeyUp(key, synthetic: true)); return this; }
        public Rig FakeDown(int key) { Record(Detector.KeyDown(key, Now, synthetic: true)); return this; }
        /// <summary>フックに届かなかった変化。</summary>
        public Rig UnseenDown(int key) { _down.Add(key); return this; }
        public Rig UnseenUp(int key) { _down.Remove(key); return this; }

        public void Expect(params HoldSignal[] expected) => Check.Sequence(expected, Signals);
    }

    // ── 正例 ──

    [Test] static void 長押しで表示_離して決定() =>
        new Rig().Down(LShift).Wait(Hold).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 右Shiftでも成立() =>
        new Rig().Down(RShift).Wait(Hold).Up(RShift).Expect(HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 自動連打は割込みにしない() =>
        new Rig().Down(LShift).Wait(100).Down(LShift).Wait(250).Down(LShift).Wait(30).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 表示は1回だけ() =>
        new Rig().Down(LShift).Wait(Hold).Wait(100).Wait(1000).Expect(HoldSignal.Show);

    [Test] static void クリックで決定し_その後離しても二重に決定しない() =>
        new Rig().Down(LShift).Wait(Hold).Press(Left, onMenu: true).Click().Release(Left).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Click, HoldSignal.Commit);

    [Test] static void 表の上で押したまま離しても決定は1回() =>
        new Rig().Down(LShift).Wait(Hold).Press(Left, onMenu: true).Up(LShift).Click()
            .Expect(HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 終わったら再び呼び出せる() =>
        new Rig().Down(LShift).Wait(Hold).Up(LShift).Down(LShift).Wait(Hold).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Commit, HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 呼び出しキーは設定で変えられる() =>
        new Rig(F13).Down(F13).Wait(Hold).Up(F13).Expect(HoldSignal.Show, HoldSignal.Commit);

    // ── 負例: 短押し ──

    [Test] static void タップは出さない() => new Rig().Down(LShift).Wait(80).Up(LShift).Wait(Hold).Expect();

    [Test] static void 一ミリ秒足りなければ出さない() => new Rig().Down(LShift).Wait(Hold - 1).Expect();

    [Test] static void 連続タップの時間は合算しない() =>
        new Rig().Down(LShift).Wait(200).Up(LShift).Down(LShift).Wait(200).Up(LShift).Expect();

    [Test] static void 時計が進む前に離せば決定しない() => new Rig().Down(LShift).Up(LShift).Expect();

    [Test] static void 設定したキー以外では出さない() => new Rig(F13).Down(LShift).Wait(Hold).Up(LShift).Expect();

    // ── 負例: 他のキー ──

    [Test] static void 大文字入力では出さない() =>
        new Rig().Down(LShift).Wait(100).Down(KeyA).Up(KeyA).Wait(Hold).Up(LShift).Expect();

    [Test] static void 他キーを離しても再開しない() =>
        new Rig().Down(LShift).Down(KeyA).Up(KeyA).Wait(5000).Expect();

    [Test] static void 先に他キーを押していたら出さない() =>
        new Rig().Down(KeyA).Down(LShift).Wait(Hold).Up(LShift).Expect();

    [Test] static void 先のキーを途中で離しても出さない() =>
        new Rig().Down(KeyA).Down(LShift).Up(KeyA).Wait(Hold).Expect();

    [Test] static void 表示後に他キーを押したら_離しても決定しない() =>
        new Rig().Down(LShift).Wait(Hold).Down(KeyA).Up(KeyA).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);

    [Test] static void 表示中のEscでは閉じず_離した時に取消() =>
        new Rig().Down(LShift).Wait(Hold).Down(Escape).Up(Escape).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);

    [Test] static void 取消の後に再表示しない() =>
        new Rig().Down(LShift).Wait(Hold).Press(Left).Release(Left).Wait(5000).Down(LShift).Wait(5000)
            .Expect(HoldSignal.Show, HoldSignal.Cancel);

    // ── 負例: 他の修飾キー（完全一致） ──

    [Test] static void 全ての修飾キー_後から押しても出さない()
    {
        foreach (var m in Modifiers) new Rig().Down(LShift).Down(m).Wait(Hold).Up(LShift).Expect();
    }

    [Test] static void 全ての修飾キー_先に押していても出さない()
    {
        foreach (var m in Modifiers) new Rig().Down(m).Down(LShift).Wait(Hold).Up(LShift).Expect();
    }

    [Test] static void 全ての修飾キー_押下を見逃していても出さない()
    {
        foreach (var m in Modifiers) new Rig().UnseenDown(m).Down(LShift).Wait(Hold).Expect();
    }

    [Test] static void 待ち中に増えた修飾キーを見逃しても出さない()
    {
        foreach (var m in Modifiers) new Rig().Down(LShift).UnseenDown(m).Wait(Hold).Expect();
    }

    [Test] static void 全ての修飾キー_表示後に押したら_離しても決定しない()
    {
        foreach (var m in Modifiers)
            new Rig().Down(LShift).Wait(Hold).Down(m).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);
    }

    [Test] static void 左右のShift同時押しは出さない() =>
        new Rig().Down(LShift).Down(RShift).Wait(Hold).Up(RShift).Wait(Hold).Up(LShift).Expect();

    [Test] static void 設定キーに修飾キーが加われば出さない()
    {
        foreach (var m in Modifiers) new Rig(F13).Down(m).Down(F13).Wait(Hold).Expect();
        new Rig(F13).Down(LShift).Down(F13).Wait(Hold).Expect();
    }

    // ── 負例: マウス ──

    [Test] static void 全ボタン_範囲選択のクリックでは出さない()
    {
        foreach (var b in Buttons) new Rig().Down(LShift).Press(b).Release(b).Wait(Hold).Up(LShift).Expect();
    }

    [Test] static void 全ボタン_ドラッグ中のShiftでは出さない()
    {
        foreach (var b in Buttons) new Rig().Press(b).Down(LShift).Wait(Hold).Up(LShift).Expect();
    }

    [Test] static void ドラッグを途中で終えても出さない() =>
        new Rig().Press(Left).Down(LShift).Release(Left).Wait(Hold).Expect();

    [Test] static void 表示後に表の外をクリックしたら取消()
    {
        foreach (var b in Buttons)
            new Rig().Down(LShift).Wait(Hold).Press(b).Release(b).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);
    }

    [Test] static void 待ち中は表の位置をクリックしても割込み() =>
        new Rig().Down(LShift).Press(Left, onMenu: true).Wait(Hold).Expect();

    [Test] static void 左クリックでは閉じない_続けて何度でも()
    {
        var rig = new Rig().Down(LShift).Wait(Hold).Press(Left, onMenu: true).Click().Release(Left);
        Check.True(rig.Detector.IsShowing, "1回目");
        rig.Press(Left, onMenu: true).Click().Release(Left);
        Check.True(rig.Detector.IsShowing, "2回目");
        rig.Up(LShift).Expect(HoldSignal.Show, HoldSignal.Click, HoldSignal.Click, HoldSignal.Commit);
    }

    [Test] static void 報告された手順_右で最小化_左で戻す_右でまた最小化でも閉じない()
    {
        var rig = new Rig().Down(LShift).Wait(Hold);
        Check.Equal(HoldSignal.RightPressed, rig.Detector.RightDown(true));
        rig.Press(Left, onMenu: true).Click().Release(Left);
        Check.Equal(HoldSignal.RightPressed, rig.Detector.RightDown(true));
        Check.True(rig.Detector.IsShowing);
        rig.Wait(2000);
        Check.True(rig.Detector.IsShowing, "時間が経っても");
        rig.Up(LShift).Expect(HoldSignal.Show, HoldSignal.Click, HoldSignal.Commit);
    }

    [Test] static void 中央や外の右クリックは閉じる()
    {
        var rig = new Rig().Down(LShift).Wait(Hold);
        Check.Equal(HoldSignal.Cancel, rig.Detector.RightDown(false));
        Check.False(rig.Detector.IsShowing);
    }

    [Test] static void 修飾キー_日本語入力の切替_ホイールでは閉じない()
    {
        foreach (int key in new[] { RShift, LCtrl, LAlt, LWin, ImeToggle })
        {
            var rig = new Rig().Down(LShift).Wait(Hold).Down(key).Up(key).Wheel().Wait(1000);
            Check.True(rig.Detector.IsShowing, $"{key}");
            rig.Expect(HoldSignal.Show);
        }
    }

    // ── 大文字の入力（2026-12-09 ユーザー指示）: 呼び出しキーを押したまま文字などのキーを押したら、すぐ取り消す ──

    [Test] static void 呼び出しキーを押したまま文字キーを押すと_すぐ取り消す()
    {
        foreach (int key in new[] { KeyA, Escape, F13 })
        {
            var rig = new Rig().Down(LShift).Wait(Hold).Down(key);
            Check.False(rig.Detector.IsShowing, $"{key}");
            rig.Up(key).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);
            Check.False(rig.Detector.IsActive, $"{key} 離した後は待機に戻る");
        }
    }

    [Test] static void 文字キーで取り消した後は_押したままでは開き直さない() =>
        new Rig().Down(LShift).Wait(Hold).Down(KeyA).Up(KeyA).Wait(Hold * 3).Down(KeyA).Up(KeyA).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Cancel);

    [Test] static void 文字キーで取り消した後も_離して押し直せば開く() =>
        new Rig().Down(LShift).Wait(Hold).Down(KeyA).Up(KeyA).Up(LShift).Down(LShift).Wait(Hold).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Cancel, HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 修飾キーを押した後でも左クリックでは選べる() =>
        new Rig().Down(LShift).Wait(Hold).Down(LCtrl).Up(LCtrl).Press(Left, onMenu: true).Click().Release(Left).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Click, HoldSignal.Cancel);

    [Test] static void 次に出した時は離して決定に戻る() =>
        new Rig().Down(LShift).Wait(Hold).Down(KeyA).Up(KeyA).Up(LShift).Down(LShift).Wait(Hold).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Cancel, HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 表示していなければクリックで決定しない() => new Rig().Click().Down(LShift).Click().Expect();

    [Test] static void 横スクロールでは出さない() => new Rig().Down(LShift).Wheel().Wait(Hold).Up(LShift).Expect();

    [Test] static void 表示後のホイールでは閉じず_離して決定できる() =>
        new Rig().Down(LShift).Wait(Hold).Wheel().Wheel(0).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Commit);

    [Test] static void 表示中の外周のホイールはページ送りで表示を続け_離すと決定()
    {
        var rig = new Rig().Down(LShift).Wait(Hold).Wheel(1).Wheel(-1);
        Check.True(rig.Detector.IsShowing);
        rig.Up(LShift).Expect(HoldSignal.Show, HoldSignal.PageNext, HoldSignal.PagePrevious, HoldSignal.Commit);
    }

    [Test] static void 待ち中のホイールは向きに関わらず割込み()
    {
        foreach (int step in new[] { 1, -1 }) new Rig().Down(LShift).Wheel(step).Wait(Hold).Up(LShift).Expect();
    }

    // ── 負例: 日本語入力・テンキー・通知の取りこぼし ──

    [Test] static void IME切替は割込み() => new Rig().Down(LShift).Down(ImeToggle).Wait(Hold).Expect();

    [Test] static void IME切替の離しが来なくても次回は出せる() =>
        new Rig().Down(ImeToggle).Down(LShift).Wait(Hold).Expect(HoldSignal.Show);

    [Test] static void テンキーの偽Shiftで決定しない() =>
        new Rig().Down(LShift).Wait(Hold).FakeUp(LShift).FakeDown(LShift).Up(LShift)
            .Expect(HoldSignal.Show, HoldSignal.Cancel);

    [Test] static void テンキーの偽Shiftで出さない() =>
        new Rig().Down(LShift).FakeUp(LShift).FakeDown(LShift).Wait(Hold).Up(LShift).Expect();

    [Test] static void 離しを見逃したら表示しない() => new Rig().Down(LShift).UnseenUp(LShift).Wait(Hold).Expect();

    [Test] static void 表示中に離しを見逃したら取消で_決定しない() =>
        new Rig().Down(LShift).Wait(Hold).UnseenUp(LShift).Wait(15).Up(LShift).Expect(HoldSignal.Show, HoldSignal.Cancel);

    [Test] static void 離しを見逃した後も次の長押しは成立() =>
        new Rig().Down(LShift).Wait(10).UnseenUp(LShift).Down(LShift).Wait(Hold - 1).Wait(1).Expect(HoldSignal.Show);

    [Test] static void 他キーの離しを見逃しても固まらない() =>
        new Rig().Down(KeyA).UnseenUp(KeyA).Down(LShift).Wait(Hold).Expect(HoldSignal.Show);

    [Test] static void 起動前からの押しっぱなしでは出さない() =>
        new Rig().UnseenDown(LShift).Down(LShift).Wait(Hold).Up(LShift).Expect();

    [Test] static void 待機中は時計も離しも何もしない()
    {
        var rig = new Rig().Wait(5000).Up(LShift);
        rig.Expect();
        Check.False(rig.Detector.IsActive);
    }

    [Test] static void 状態の公開値()
    {
        var rig = new Rig().Down(LShift);
        Check.True(rig.Detector.IsActive);
        Check.False(rig.Detector.IsShowing);
        rig.Wait(Hold);
        Check.True(rig.Detector.IsShowing);
        rig.Up(LShift);
        Check.False(rig.Detector.IsActive);
        Check.Equal(2, rig.Signals.Count());
    }
}
