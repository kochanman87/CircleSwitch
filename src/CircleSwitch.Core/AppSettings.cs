using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>保存先・自動起動・二重起動防止に使う内部の名前。製品名を変えても、これは変えない（設定が消えるため）。</summary>
public static class AppIdentity
{
    public const string Id = "CircleSwitch";

    /// <summary>
    /// 二重起動の判定と合図に使う名前。保存先を分けた起動（--data-dir）は、保存先ごとに別の名前にする
    /// （2026-11-23 レビューの指摘。同じ名前だと試験の起動が本物の設定画面を開き、本物の設定へ書いていた）。
    /// 大文字小文字・末尾の区切りの違いは同じ保存先として扱う。
    /// </summary>
    public static string InstanceName(string? dataDirectory)
    {
        if (string.IsNullOrEmpty(dataDirectory)) return Id;
        var full = System.IO.Path.GetFullPath(dataDirectory)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(full));
        return $"{Id}.Data-{Convert.ToHexString(hash, 0, 8)}";
    }
}

/// <summary>呼び出しキーでの開き方。Both は長押しでも2回押しでも開く。</summary>
public enum KeyOpen { Hold, DoublePress, Both }

/// <summary>
/// Alt 系は 2026-11-26、Win 系は 2026-12-08 のユーザー指示で追加（後ろに足す。保存は名前なので順は影響しない）。
/// </summary>
public enum TriggerKey { Shift, LeftShift, RightShift, Ctrl, LeftCtrl, RightCtrl, Alt, LeftAlt, RightAlt, Win, LeftWin, RightWin }

public enum UiLanguage { Auto, Japanese, English }

/// <summary>設定画面の配色。System は Windows のアプリのモード（ライト／ダーク）に従う。</summary>
public enum UiTheme { Dark, Light, System }

public enum SlotKind
{
    Empty,
    Pinned,
    /// <summary>
    /// 廃止（2026-11-24 ユーザー承認の仕様変更。下半分は登録と空きだけになった）。
    /// 保存済みの JSON を読めなくしないために値だけ残す。読んだら Normalize で「空き」にする。
    /// </summary>
    Auto,
}

/// <param name="App">Kind が Pinned の時だけ持つ。</param>
public sealed record BottomSlot(SlotKind Kind, RegisteredApp? App = null)
{
    public static readonly BottomSlot None = new(SlotKind.Empty);
}

/// <summary>利用者の設定。保存した物は信用せず、読んだら必ず Normalize を通す。</summary>
public sealed record AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public TriggerKey Trigger { get; init; } = TriggerKey.Shift;
    /// <summary>呼び出しキーの長押しの時間。2026-11-23 からキー専用（ホイールの長押しは廃止）。</summary>
    public int HoldMilliseconds { get; init; } = Tuning.HoldMilliseconds;

    /// <summary>
    /// 呼び出しキーでの開き方（2026-12-08 ユーザー指示。画面は「[キー▼] を [− 秒 ＋] [秒長押し▼]」の最後のプルダウン）。
    /// 戻る・進むボタンは関係なく、いつも長押し。初期値は長押し（今までどおり）。既定値ありの追加なので版は上げない。
    /// </summary>
    public KeyOpen KeyOpen { get; init; } = KeyOpen.Hold;

    /// <summary>ホイールボタンでの開き方。「ダブルクリック／使わない」の2択（保存済みの Hold は Normalize で Off）。</summary>
    public WheelOpen Wheel { get; init; } = WheelOpen.Off;

    /// <summary>
    /// ホイールのダブルクリックで2回目を待つ上限。画面には出さず、設定ファイルでだけ変える（2026-11-23 ユーザー指示）。
    /// Windows のダブルクリック時間の方が短ければ、そちらが効く。
    /// </summary>
    public int WheelDoubleClickMilliseconds { get; init; } = Tuning.WheelDoubleClickMilliseconds;

    /// <summary>マウスの戻る・進むボタンの長押しで開く（2026-11-26）。初期値は使わない。既定値ありの追加なので版は上げない。</summary>
    public SideButton Side { get; init; } = SideButton.Off;

    /// <summary>
    /// 長押し（キー・戻る・進む）で開いた円を、離しても残す（2026-11-28 ユーザー指示。画面の文言は「離した時 [閉じる｜残す]」）。
    /// 残した円はダブルクリックで開いた円と同じ閉じ方（アプリの左クリックで切り替えて閉じる、中央・外のクリックで閉じる）。
    /// 初期値は閉じる（今までどおり）。既定値ありの追加なので版は上げない。
    /// 2026-11-29 ユーザー指示でキーボードとマウスに分けた。これはキーボード（呼び出しキーの長押し）の方。
    /// </summary>
    public bool KeepOpen { get; init; }

    /// <summary>
    /// マウス（戻る・進むボタンの長押し）で開いた円を、離しても残す（2026-11-29 ユーザー指示で KeepOpen から分けた）。
    /// 分ける前の設定ファイルには無いので null。その時は KeepOpen を引き継ぐ（Normalize）。
    /// </summary>
    public bool? KeepOpenSide { get; init; }

    /// <summary>その長押しで開いた円を離しても残すか。side: 戻る・進むボタンで開いた。</summary>
    public bool KeepsOpen(bool side) => side ? KeepOpenSide ?? KeepOpen : KeepOpen;

    /// <summary>起動時に新しい版を確認する（2026-11-26 ユーザー指示。CursorJump と同じく初期値は確認する）。インストール版でだけ効く。</summary>
    public bool CheckUpdates { get; init; } = true;

    /// <summary>更新の知らせで「この版を飛ばす」を選んだ版。起動時の確認ではこの版を知らせない（手動の確認では出す）。</summary>
    public string SkippedVersion { get; init; } = "";

    /// <summary>100 が標準の大きさ（Tuning.RingScalePercent を掛ける前の、利用者に見せる値）。</summary>
    public int RingPercent { get; init; } = 100;

    /// <summary>中央（取消）の範囲。100 が標準。円全体の倍率は別に掛かる。</summary>
    public int CentrePercent { get; init; } = 100;

    public int TopMaxSlots { get; init; } = Tuning.TopMaxSlots;

    /// <summary>下の最大枠数（範囲は Tuning.cs）。Bottom はこれより長く持つことがある（下の Normalize の説明）。</summary>
    public int BottomMaxSlots { get; init; } = Tuning.BottomMaxSlots;

    /// <summary>下の角度の決め方。</summary>
    public BottomAngleMode BottomAngle { get; init; } = Tuning.DefaultBottomAngle;

    public BranchSort Sort { get; init; } = Tuning.DefaultBranchSort;
    public bool DisableInFullscreen { get; init; } = true;
    public UiLanguage Language { get; init; } = UiLanguage.Auto;

    /// <summary>設定画面の配色。初期値はダーク（2026-11-24 ユーザー指示）。既定値ありの追加なので版は上げない。</summary>
    public UiTheme Theme { get; init; } = UiTheme.Dark;
    /// <summary>
    /// 下の枠。添字が枠番号。正規化すると常に Tuning.BottomMostSlots 個。
    /// 表示するのは先頭の BottomMaxSlots 個だけ。
    /// </summary>
    public IReadOnlyList<BottomSlot> Bottom { get; init; } = [];

    /// <summary>このアプリが前面の間は円を出さない。</summary>
    public IReadOnlyList<RegisteredApp> Excluded { get; init; } = [];

    public AppSettings Normalize()
    {
        // 暫定（2026-11-24 Claude の判断。ユーザー未確認）: 最大数を減らしても、範囲外の枠の登録は消さずに残す（表示しないだけ）。
        // 最大数を増やせば戻る。そのため保存は常に設定幅の上限の個数で持つ。
        var bottom = new BottomSlot[Tuning.BottomMostSlots];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < bottom.Length; i++)
        {
            bottom[i] = (i < (Bottom?.Count ?? 0) ? Bottom![i] : null) switch
            {
                // 下の「自動」は 2026-11-24 に廃止。保存済みの自動は空きとして読む（入っていたアプリは上へ行く）
                // 同じアプリは最初の枠だけ。起動できる形でない物は登録として扱わない
                { Kind: SlotKind.Pinned, App: { } app } when CanLaunch(app) && used.Add(app.AppKey) => new BottomSlot(SlotKind.Pinned, app),
                _ => BottomSlot.None,
            };
        }

        return this with
        {
            Trigger = Enum.IsDefined(Trigger) ? Trigger : TriggerKey.Shift,
            // 長押し（Hold）は 2026-11-23 に廃止。保存済みの Hold と不明な値は「使わない」として読む
            Wheel = Wheel == WheelOpen.DoubleClick ? WheelOpen.DoubleClick : WheelOpen.Off,
            Side = Enum.IsDefined(Side) ? Side : SideButton.Off,
            KeepOpenSide = KeepOpenSide ?? KeepOpen,
            SkippedVersion = SkippedVersion ?? "",
            Language = Enum.IsDefined(Language) ? Language : UiLanguage.Auto,
            Theme = Enum.IsDefined(Theme) ? Theme : UiTheme.Dark,
            Sort = Enum.IsDefined(Sort) ? Sort : Tuning.DefaultBranchSort,
            KeyOpen = Enum.IsDefined(KeyOpen) ? KeyOpen : KeyOpen.Hold,
            HoldMilliseconds = Math.Clamp(HoldMilliseconds, Tuning.HoldMinMilliseconds, Tuning.HoldMaxMilliseconds),
            WheelDoubleClickMilliseconds = Math.Clamp(WheelDoubleClickMilliseconds,
                Tuning.WheelDoubleClickMinMilliseconds, Tuning.WheelDoubleClickMaxMilliseconds),
            RingPercent = Math.Clamp(RingPercent, Tuning.RingMinPercent, Tuning.RingMaxPercent),
            CentrePercent = Math.Clamp(CentrePercent, Tuning.CentreMinPercent, Tuning.CentreMaxPercent),
            TopMaxSlots = Math.Clamp(TopMaxSlots, SlotAllocator.BaseSlots, SlotAllocator.MostSlots),
            BottomMaxSlots = Math.Clamp(BottomMaxSlots, Tuning.BottomMinSlots, Tuning.BottomMostSlots),
            BottomAngle = Enum.IsDefined(BottomAngle) ? BottomAngle : Tuning.DefaultBottomAngle,
            Bottom = bottom,
            Excluded = (Excluded ?? [])
                .Where(a => !string.IsNullOrWhiteSpace(a?.AppKey))
                .DistinctBy(a => a.AppKey, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
        };
    }

    /// <returns>
    /// その枠へ登録した設定。表示している他の枠に登録済み、表示していない枠、または起動できない物なら null。
    /// 表示していない枠（最大数を減らして隠れた枠）に同じアプリがあれば、そちらは外す（こちらへ移す。暫定）。
    /// </returns>
    public AppSettings? WithPinned(int slot, RegisteredApp app)
    {
        if (slot < 0 || slot >= ShownSlots || !CanLaunch(app)) return null;
        var next = Slots();
        for (int i = 0; i < next.Length; i++)
        {
            if (i == slot || !string.Equals(next[i].App?.AppKey, app.AppKey, StringComparison.OrdinalIgnoreCase)) continue;
            if (i < ShownSlots) return null;
            next[i] = BottomSlot.None;
        }
        next[slot] = new BottomSlot(SlotKind.Pinned, app);
        return this with { Bottom = next };
    }

    /// <returns>その枠を空きにした設定。表示していない枠なら null。</returns>
    public AppSettings? WithUnpinned(int slot)
    {
        if (slot < 0 || slot >= ShownSlots) return null;
        var next = Slots();
        next[slot] = BottomSlot.None;
        return this with { Bottom = next };
    }

    /// <returns>2つの枠の中身を入れ替えた設定。表示していない枠を含むなら null。</returns>
    public AppSettings? WithSwapped(int a, int b)
    {
        if (a < 0 || b < 0 || a >= ShownSlots || b >= ShownSlots) return null;
        var next = Slots();
        (next[a], next[b]) = (next[b], next[a]);
        return this with { Bottom = next };
    }

    /// <summary>表示する下の枠の数（正規化前でも範囲に収める）。</summary>
    public int ShownSlots => Math.Clamp(BottomMaxSlots, Tuning.BottomMinSlots, Tuning.BottomMostSlots);

    /// <summary>表示する枠に登録したアプリ（枠番号順）。</summary>
    public IEnumerable<(int Slot, RegisteredApp App)> ShownPins()
    {
        for (int i = 0; i < Math.Min(ShownSlots, Bottom.Count); i++)
            if (Bottom[i] is { Kind: SlotKind.Pinned, App: { } app }) yield return (i, app);
    }

    private BottomSlot[] Slots() =>
        Enumerable.Range(0, Math.Max(Tuning.BottomMostSlots, Bottom.Count)).Select(i => i < Bottom.Count ? Bottom[i] ?? BottomSlot.None : BottomSlot.None).ToArray();

    public static bool CanLaunch(RegisteredApp app) =>
        !string.IsNullOrWhiteSpace(app.AppKey) && !string.IsNullOrWhiteSpace(app.Name) && app.LaunchPath is { } path
        && (path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
}
