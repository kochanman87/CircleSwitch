using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>
/// マウスの戻る・進むボタンの長押しで開く（2026-11-26 ユーザー指示「一回作ってみて」）。
/// 長押しの判定はキーと同じ HoldDetector（時間もキーボードと同じ HoldMilliseconds）、
/// 預かりと返しはホイールの長押し（2026-11-23 廃止）と同じ WheelButton の Hold を使う。
/// 短く押した時は、離した時に押しと離しを作って返す（ブラウザーの戻る・進むはそのまま効く）。
/// </summary>
public enum SideButton { Off, Back, Forward }

public static class SideButtons
{
    /// <summary>Windows の仮想キー（XBUTTON1＝戻る、XBUTTON2＝進む）。</summary>
    public const int BackKey = 0x05, ForwardKey = 0x06;

    /// <summary>戻る・進むボタンか（キーボードのキーではない）。</summary>
    public static bool IsButton(int key) => key is BackKey or ForwardKey;

    /// <summary>長押しで開くボタンの仮想キー。使わないなら null。</summary>
    public static int? KeyOf(SideButton setting) => setting switch
    {
        SideButton.Back => BackKey,
        SideButton.Forward => ForwardKey,
        _ => null,
    };

    /// <summary>そのボタンを押した時の扱い。設定したボタンだけ長押しの候補（Hold）、他は素通し（Off）。</summary>
    public static WheelOpen ModeFor(SideButton setting, int key) => KeyOf(setting) == key ? WheelOpen.Hold : WheelOpen.Off;

    /// <summary>長押しで開く物の全部（呼び出しキー＋設定したボタン）。</summary>
    public static HashSet<int> Triggers(IEnumerable<int> keys, SideButton setting) =>
        KeyOf(setting) is { } button ? [.. keys.Append(button)] : [.. keys];
}
