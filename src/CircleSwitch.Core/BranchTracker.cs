using System;

namespace CircleSwitch.Core;

/// <summary>
/// どのアプリの外周を開いておくか、だけを決める。
/// 子へ斜めに向かう途中で隣の枠を横切っても、外周が隣に奪われないようにする（試作 v2 の知見）。
/// 何が選ばれるかには使わない。決定は常にカーソルの真下にある物。
/// </summary>
/// <param name="hasBranch">その枠に外周があるか。</param>
public sealed class BranchTracker(Func<RingHit, bool> hasBranch, int graceMilliseconds, int jitterPixels)
{
    // 円の半径に対する割合。これより中心寄りでは横切りではなく選び直し
    private const double AimFrom = 0.55;
    // 動きの向きと外向きとの内積。強い外向きは保持を延長、はっきり内向きなら即切替
    private const double Outward = 0.25, Inward = -0.35;

    private ScreenPoint? _anchor;
    private long _keepUntil;

    public RingHit? Open { get; private set; }

    public void Reset()
    {
        Open = null;
        _anchor = null;
        _keepUntil = 0;
    }

    public RingHit? Update(RingShape ring, ScreenPoint point, long now)
    {
        var previous = _anchor ?? point;
        double mx = point.X - previous.X, my = point.Y - previous.Y, moved = Math.Sqrt(mx * mx + my * my);
        bool moving = moved >= jitterPixels;
        if (moving || _anchor is null) _anchor = point;

        var hit = ring.Hit(point);
        if (hit.Area == RingArea.Outside) return Open; // 子へ向かう途中・行き過ぎても戻れる
        if (hit.Area == RingArea.Centre)
        {
            Open = null;
            return null;
        }

        if (Open is { } open)
        {
            if (hit == open)
            {
                _keepUntil = now + graceMilliseconds;
                return Open;
            }

            if (moving)
            {
                double px = previous.X - ring.Centre.X, py = previous.Y - ring.Centre.Y, from = Math.Sqrt(px * px + py * py);
                if (from < ring.Outer * AimFrom)
                {
                    _keepUntil = now;
                }
                else
                {
                    double direction = (mx * px + my * py) / (moved * from);
                    if (direction > Outward) _keepUntil = now + graceMilliseconds;
                    else if (direction < Inward) _keepUntil = now;
                }
            }
            if (now < _keepUntil) return Open;
        }

        Open = hasBranch(hit) ? hit : null;
        _keepUntil = now + graceMilliseconds;
        return Open;
    }
}
