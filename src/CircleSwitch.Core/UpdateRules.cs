using System;

namespace CircleSwitch.Core;

/// <summary>自動更新の判断（2026-11-26 ユーザー指示。CursorJump の作りを流用）。確認・取得・適用は App の Updates。</summary>
public static class UpdateRules
{
    /// <summary>起動時に確認するか。インストール版で、設定が「確認する」の時だけ。</summary>
    public static bool CheckAtStartup(AppSettings settings, bool installed) => installed && settings.CheckUpdates;

    /// <summary>見つかった版を知らせるか。「この版を飛ばす」を選んだ版は、起動時には知らせない（手動の確認では知らせる）。</summary>
    public static bool Notify(string version, AppSettings settings, bool manual) =>
        manual || !string.Equals(version, settings.SkippedVersion, StringComparison.OrdinalIgnoreCase);

    /// <summary>画面に出す版。ビルドが付ける「+コミット」を落とす（0.1.1+1b0fa9c → 0.1.1）。</summary>
    public static string Display(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational)) return "-";
        int plus = informational.IndexOf('+');
        return plus < 0 ? informational : informational[..plus];
    }
}
