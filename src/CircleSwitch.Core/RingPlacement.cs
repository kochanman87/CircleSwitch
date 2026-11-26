using System;

namespace CircleSwitch.Core;

/// <summary>
/// 円の実寸（物理px）と中心。拡大率は「カーソルのある画面」の物だけを使う。
/// 窓の拡大率は使わない：画面境では隣の画面の値になる。
/// </summary>
/// <param name="Factor">倍率100%の DIP 1 が、何物理pxか。円・外周・中央の全部に共通。</param>
public readonly record struct RingPlacement(ScreenPoint Centre, double Factor)
{
    /// <param name="monitorScale">その画面の拡大率（150% なら 1.5）。</param>
    /// <param name="userScale">円の大きさの設定（75% なら 0.75）。</param>
    /// <param name="extent">倍率100%での円の窓の一辺（DIP）。</param>
    public static RingPlacement For(ScreenPoint cursor, ScreenRect work, double monitorScale, double userScale, double extent)
    {
        // 円が画面に入らない時だけ、さらに縮める
        double factor = Math.Min(userScale * monitorScale, Math.Min(work.Width, work.Height) / extent);
        int radius = (int)Math.Ceiling(extent * factor / 2);
        return new RingPlacement(RingShape.Fit(cursor, radius, work), factor);
    }
}
