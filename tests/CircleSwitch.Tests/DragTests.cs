using System;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class DragTests
{
    private const double Threshold = 10;
    private static readonly RingHit A = new(RingArea.Top, 0), B = new(RingArea.Top, 1), Bottom0 = new(RingArea.Bottom, 0);
    private static readonly ScreenPoint Origin = new(0, 0);

    private static IconDrag Pressed(bool movable = true, RingHit? source = null)
    {
        var drag = new IconDrag();
        drag.Press(source ?? A, movable, Origin, Threshold);
        return drag;
    }

    // ── クリック ──

    [Test] static void 動かさずに離せばクリック()
    {
        var drag = Pressed();
        Check.True(drag.IsPressed);
        Check.Equal(LeftRelease.Click, drag.Release(A, Origin));
        Check.False(drag.IsPressed);
        Check.False(drag.IsDragging);
    }

    [Test] static void 境目の手ぶれで隣の枠に入ってもクリック()
    {
        var drag = Pressed();
        Check.False(drag.Move(B, new ScreenPoint(5, 0)));
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.Click, drag.Release(B, new ScreenPoint(5, 0)));
    }

    [Test] static void 同じ枠の中で遠くへ動かしてもクリック()
    {
        var drag = Pressed();
        Check.False(drag.Move(A, new ScreenPoint(100, 0)));
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.Click, drag.Release(A, new ScreenPoint(100, 0)));
    }

    [Test] static void 動けない物は枠を出て遠くへ動かしてもクリック()
    {
        var drag = Pressed(movable: false);
        Check.False(drag.Move(B, new ScreenPoint(50, 0)));
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.Click, drag.Release(B, new ScreenPoint(50, 0)));
    }

    // ── ドラッグ ──

    [Test] static void 枠を出て一定以上動けばドラッグになり_離すとDrop()
    {
        var drag = Pressed();
        Check.True(drag.Move(B, new ScreenPoint(20, 0)));
        Check.True(drag.IsDragging);
        Check.Equal(A, drag.Source);
        Check.Equal(LeftRelease.Drop, drag.Release(B, new ScreenPoint(20, 0)));
        Check.False(drag.IsPressed);
        Check.False(drag.IsDragging);
    }

    [Test] static void 下の枠や空きへの離しもDrop()
    {
        var drag = Pressed();
        drag.Move(Bottom0, new ScreenPoint(0, 40));
        Check.Equal(LeftRelease.Drop, drag.Release(Bottom0, new ScreenPoint(0, 40)));
    }

    [Test] static void 閾値ちょうどでドラッグになり_1px足りなければならない()
    {
        Check.True(Pressed().Move(B, new ScreenPoint(10, 0)));
        Check.False(Pressed().Move(B, new ScreenPoint(9, 0)));
        Check.True(Pressed().Move(B, new ScreenPoint(6, 8)), "斜め 6-8-10");
        Check.False(Pressed().Move(B, new ScreenPoint(6, 7)));
        Check.True(Pressed().Move(B, new ScreenPoint(-10, 0)), "負の向き");
    }

    [Test] static void ドラッグになったと知らせるのは1回だけ()
    {
        var drag = Pressed();
        Check.True(drag.Move(B, new ScreenPoint(20, 0)));
        Check.False(drag.Move(B, new ScreenPoint(30, 0)));
        Check.True(drag.IsDragging);
    }

    [Test] static void ドラッグ後に元の枠へ戻して離してもクリックにならない()
    {
        var drag = Pressed();
        drag.Move(B, new ScreenPoint(20, 0));
        Check.False(drag.Move(A, Origin));
        Check.True(drag.IsDragging);
        Check.Equal(LeftRelease.None, drag.Release(A, Origin));
        Check.False(drag.IsPressed);
    }

    [Test] static void 動いた知らせが無いまま離しが来ても判定する()
    {
        Check.Equal(LeftRelease.Drop, Pressed().Release(B, new ScreenPoint(20, 0)));
        Check.Equal(LeftRelease.Click, Pressed().Release(B, new ScreenPoint(5, 0)));
        Check.Equal(LeftRelease.Click, Pressed().Release(A, new ScreenPoint(200, 0)));
        Check.Equal(LeftRelease.Click, Pressed(movable: false).Release(B, new ScreenPoint(200, 0)));
    }

    // ── 状態 ──

    [Test] static void 押していなければ離しも動きも無視する()
    {
        var drag = new IconDrag();
        Check.False(drag.Move(B, new ScreenPoint(50, 0)));
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.None, drag.Release(B, new ScreenPoint(50, 0)));
        Check.False(drag.IsPressed);
    }

    [Test] static void 離しの後の2度目の離しはNone()
    {
        var drag = Pressed();
        Check.Equal(LeftRelease.Click, drag.Release(A, Origin));
        Check.Equal(LeftRelease.None, drag.Release(A, Origin));
    }

    [Test] static void Cancelで押下もドラッグも消え_その後の離しはNone()
    {
        var drag = Pressed();
        drag.Move(B, new ScreenPoint(20, 0));
        drag.Cancel();
        Check.False(drag.IsPressed);
        Check.False(drag.IsDragging);
        Check.Equal(LeftRelease.None, drag.Release(B, new ScreenPoint(20, 0)));
    }

    [Test] static void 押し直すと前のドラッグを引きずらない()
    {
        var drag = Pressed();
        drag.Move(B, new ScreenPoint(20, 0));
        drag.Press(B, true, new ScreenPoint(100, 100), Threshold);
        Check.False(drag.IsDragging);
        Check.Equal(B, drag.Source);
        Check.Equal(LeftRelease.Click, drag.Release(B, new ScreenPoint(100, 100)));
    }

    [Test] static void 距離は押した点から測る()
    {
        var drag = new IconDrag();
        drag.Press(A, true, new ScreenPoint(500, 500), Threshold);
        Check.False(drag.Move(B, new ScreenPoint(505, 500)));
        Check.True(drag.Move(B, new ScreenPoint(510, 500)));
    }
}
