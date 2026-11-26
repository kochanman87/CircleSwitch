using System;
using System.Collections.Generic;

namespace CircleSwitch.Core;

/// <param name="Note">どう扱われるか（本番と同じ判定）。「使わない」の時は null。</param>
/// <param name="HeldMilliseconds">最後の押下から、結果が出るか離すまで。</param>
/// <param name="MovedPixels">押した所から最も離れた距離（結果が出るまで。縦横の大きい方）。</param>
public readonly record struct WheelTrialResult(WheelNote? Note, int HeldMilliseconds, int MovedPixels);

/// <summary>
/// 設定画面の「ここでホイールを試す」。円は出さず、入力も送らない。
/// 判定は本番の WheelButton と HoldDetector をそのまま使う（試すと本番で答えが食い違わない）。
/// </summary>
public sealed class WheelTrial
{
    private readonly int _button, _moveLimit, _unseenLimit;
    private readonly IReadOnlyCollection<int> _watched;
    private readonly Func<int, bool> _isDown;
    private WheelOpen _mode;
    private int _hold, _window, _moved;
    private HoldDetector _detector = null!;
    private WheelButton _wheel = null!;
    private ScreenPoint _start;
    private long _since, _now;
    private bool _pressed, _open;
    private WheelNote? _note;

    /// <summary>1回分の結果が出た。</summary>
    public event Action<WheelTrialResult>? Finished;

    /// <param name="isDown">試すボタン以外の押下状態。</param>
    public WheelTrial(int button, int moveLimit, int unseenLimit, IReadOnlyCollection<int> watched, Func<int, bool> isDown)
    {
        (_button, _moveLimit, _unseenLimit, _watched, _isDown) = (button, moveLimit, unseenLimit, watched, isDown);
        Configure(WheelOpen.Off, Tuning.HoldMilliseconds, Tuning.WheelDoubleClickMilliseconds);
    }

    /// <summary>押したのを検知していて、まだ結果が出ていない。</summary>
    public bool IsWaiting => _open;

    public void Configure(WheelOpen mode, int holdMilliseconds, int doubleWindow)
    {
        (_mode, _hold, _window) = (mode, holdMilliseconds, doubleWindow);
        Reset();
    }

    private void Reset()
    {
        _pressed = _open = false;
        _note = null;
        _wheel = new WheelButton(_button, _moveLimit, _unseenLimit, _ => { }, n => _note ??= n);
        var triggers = _mode == WheelOpen.Hold ? new HashSet<int> { _button } : new HashSet<int>();
        _detector = new HoldDetector(
            new HoldOptions(triggers, _hold, _watched, new HashSet<int>(), _button),
            key => key == _button ? _wheel.IsPressed : _isDown(key));
    }

    public void Down(ScreenPoint point, long now)
    {
        // ダブルクリックの2回目だけ、前の続き
        if (!(_open && !_pressed && _mode == WheelOpen.DoubleClick)) Reset();
        bool first = !_open;
        _open = _pressed = true;
        _now = _since = now;
        if (first)
        {
            _start = point;
            _moved = 0;
        }
        else Track(point);
        _wheel.Down(_detector, point, now, _mode, _window, static () => null, onMenu: false);
        Settle();
    }

    public void Move(ScreenPoint point, long now)
    {
        if (!_open) return;
        _now = now;
        Track(point);
        _wheel.Move(_detector, point);
        Settle();
    }

    public void Scroll(long now) => Interrupt(WheelNote.Scrolled, now);

    public void OtherInput(long now) => Interrupt(WheelNote.OtherInput, now);

    public void Tick(long now)
    {
        if (!_open) return;
        _now = now;
        _wheel.Tick(_detector, now, static () => true);
        Settle();
    }

    public void Up(long now)
    {
        if (!_pressed) return;
        _pressed = false;
        _now = now;
        _wheel.Up(_detector, now);
        if (!_open) return;
        if (_mode == WheelOpen.Off) Finish();
        else Settle();
    }

    private void Interrupt(WheelNote reason, long now)
    {
        if (!_open) return;
        _now = now;
        _wheel.Interrupt(_detector, reason);
        Settle();
    }

    private void Track(ScreenPoint p) =>
        _moved = Math.Max(_moved, Math.Max(Math.Abs(p.X - _start.X), Math.Abs(p.Y - _start.Y)));

    private void Settle()
    {
        if (_open && _note is not null) Finish();
    }

    private void Finish()
    {
        _open = false;
        Finished?.Invoke(new WheelTrialResult(_note, (int)(_now - _since), _moved));
    }
}
