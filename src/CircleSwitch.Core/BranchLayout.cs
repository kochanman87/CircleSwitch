using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>角度は真上0°・時計回り。From &lt; To（360°をまたいでも正規化しない）。半径は物理ピクセル。</summary>
public readonly record struct BranchCell(double Inner, double Outer, double From, double To);

/// <summary>
/// 外周リングの配置と判定（4個×2段）。
/// 円とカーソルは動かさない。画面端では外周の方を、元のアプリに一番近い向きで画面内へ回す。
/// </summary>
/// <param name="Cells">並び順と同じ番号。読む向き（左→右・上→下）に置く。</param>
public sealed record BranchLayout(ScreenPoint Centre, IReadOnlyList<BranchCell> Cells)
{
    public const int PerRow = 4, Rows = 2, PageSize = PerRow * Rows;

    /// <summary>円の半径に対する、隙間と1段の厚み。</summary>
    public const double GapRatio = 0.035, DepthRatio = 0.42;

    public const double StepDegrees = 26;

    public static BranchLayout Create(ScreenPoint centre, double ringOuter, double parentAngle, int count, ScreenRect work)
    {
        if (count is < 1 or > PageSize) throw new ArgumentOutOfRangeException(nameof(count));

        for (int turn = 0; turn <= 180; turn += 2)
        {
            // 同じ量だけ回すなら、画面の中央へ向く方を先に試す
            double a = parentAngle + turn, b = parentAngle - turn;
            if (Inwardness(b, centre, work) > Inwardness(a, centre, work)) (a, b) = (b, a);

            foreach (double angle in turn == 0 ? [parentAngle] : new[] { a, b })
            {
                var layout = At(centre, ringOuter, angle, count);
                if (layout.Fits(work)) return layout;
            }
        }
        return At(centre, ringOuter, parentAngle, count); // 画面が小さすぎる
    }

    /// <returns>当たった番号。どれにも当たらなければ -1。</returns>
    public int Hit(ScreenPoint p)
    {
        double dx = p.X - Centre.X, dy = p.Y - Centre.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        double angle = Math.Atan2(dx, -dy) * 180 / Math.PI;
        for (int i = 0; i < Cells.Count; i++)
        {
            var c = Cells[i];
            if (distance < c.Inner || distance > c.Outer) continue;
            if (Mod(angle - c.From) < c.To - c.From) return i;
        }
        return -1;
    }

    private static BranchLayout At(ScreenPoint centre, double ringOuter, double angle, int count)
    {
        double radians = angle * Math.PI / 180;
        // 角度が増える向きが、画面では右か下なら、そのまま読む向き
        bool forward = Math.Cos(radians) + Math.Sin(radians) >= -1e-9;
        double gap = ringOuter * GapRatio, depth = ringOuter * DepthRatio;

        var cells = new BranchCell[count];
        for (int i = 0; i < count; i++)
        {
            int row = i / PerRow, inRow = Math.Min(PerRow, count - row * PerRow);
            double middle = angle + (forward ? 1 : -1) * (i % PerRow - (inRow - 1) / 2.0) * StepDegrees;
            double inner = ringOuter + gap + row * (depth + gap);
            cells[i] = new BranchCell(inner, inner + depth, middle - StepDegrees / 2, middle + StepDegrees / 2);
        }
        return new BranchLayout(centre, cells);
    }

    private bool Fits(ScreenRect work) => Cells.All(cell =>
    {
        const int samples = 13;
        for (int i = 0; i <= samples; i++)
        {
            double a = (cell.From + (cell.To - cell.From) * i / samples) * Math.PI / 180;
            foreach (double r in new[] { cell.Inner, cell.Outer })
            {
                double x = Centre.X + r * Math.Sin(a), y = Centre.Y - r * Math.Cos(a);
                if (x < work.Left || x > work.Right || y < work.Top || y > work.Bottom) return false;
            }
        }
        return true;
    });

    private static double Inwardness(double angle, ScreenPoint centre, ScreenRect work)
    {
        double x = work.Left + work.Width / 2.0 - centre.X, y = work.Top + work.Height / 2.0 - centre.Y;
        double a = angle * Math.PI / 180;
        return Math.Sin(a) * x - Math.Cos(a) * y;
    }

    private static double Mod(double degrees) => (degrees % 360 + 360) % 360;
}

/// <summary>入力の監視が読む、今見えている物の形（作り直して差し替える。書き換えない）。</summary>
public sealed record MenuShape(RingShape Ring, BranchLayout? Branch = null, int Pages = 1)
{
    public bool TakesClick(ScreenPoint p) => Ring.TakesClick(p) || Branch?.Hit(p) >= 0;

    /// <summary>塗ってある所の上だけ。素通しする所で送ると、下のアプリも一緒にスクロールする。</summary>
    public bool CanPage(ScreenPoint p) => Pages > 1 && TakesClick(p);
}
