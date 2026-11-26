using System;
using System.Collections.Generic;
using System.Linq;

namespace CircleSwitch.Core;

/// <summary>
/// 起動中アプリの枠割当（上半分だけ）。仮想デスクトップ1つにつき1個持つ。
/// - 上はいつも設定の最大数（6／7／8）の枠で出す。起動中が少なくても空きで幅を取る（2026-11-25 ユーザー決定「案 A」。
///   それまでの「6枠が基本、7個目で最大数まで広げ、追加枠が空いたら6枠へ戻す」を置き換えた）。
/// - 空いた一番若い枠（真上寄り）に入り、閉じるか入れ替えるまで動かない。詰め直さない。
/// - 最大数は超えない。あふれたら、一番使っていない枠だけを入れ替える（より最近使ったアプリの時に限る）。
/// - 最大数を減らしたら、範囲外の枠にいたアプリは範囲内の空き（若い番号から）へ移す。空きが無ければ上の入れ替えの規則に従う。
///   範囲外の位置は忘れる（最大数を戻しても元の位置へは戻さない）。
/// - 下の「自動」の枠は 2026-11-24 に廃止（下は登録と空きだけ）。そこに入っていたアプリは上へ入る（あふれたら上の入れ替え）。
/// </summary>
public sealed class SlotAllocator
{
    /// <summary>上の最大数として選べる範囲（6〜8）。</summary>
    public const int BaseSlots = 6, MostSlots = 8;

    /// <summary>下の自動の枠があった頃（2026-11-24 まで）の保存の長さ。上8＋下6。読む時は上の8個だけ使う。</summary>
    public const int LegacySavedLength = MostSlots + 6;

    private readonly string?[] _keys = new string?[MostSlots];
    private int _max;

    public SlotAllocator(int max) => Configure(max);

    public void Configure(int max)
    {
        if (max is < BaseSlots or > MostSlots) throw new ArgumentOutOfRangeException(nameof(max));
        _max = max;
    }

    /// <returns>長さ＝最大数（いつも）。null は空き。</returns>
    public IReadOnlyList<AppEntry?> Update(IReadOnlyList<AppEntry> running, Func<AppEntry, long> lastUsed)
    {
        var byKey = running.ToDictionary(e => e.AppKey, StringComparer.OrdinalIgnoreCase);
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < MostSlots; i++)
        {
            if (_keys[i] is not { } key) continue;
            // 範囲外（最大数を減らした）の枠のアプリは、ここで外れて下の「入る物」に回る
            if (i >= _max || !byKey.ContainsKey(key) || !placed.Add(key)) _keys[i] = null;
        }

        var order = Enumerable.Range(0, _max).ToArray();

        var waiting = running
            .Where(e => !placed.Contains(e.AppKey))
            .OrderByDescending(lastUsed)
            .ThenBy(Front)
            .ThenBy(e => e.AppKey, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in waiting.ToArray())
        {
            int at = Array.FindIndex(order, i => _keys[i] is null);
            if (at < 0)
            {
                at = Enumerable.Range(0, order.Length)
                    .OrderBy(n => lastUsed(byKey[_keys[order[n]]!]))
                    .ThenByDescending(n => Front(byKey[_keys[order[n]]!]))
                    .First();
                // 使っていないアプリ同士で、表示のたびに入れ替わらないようにする
                if (lastUsed(entry) <= lastUsed(byKey[_keys[order[at]]!])) continue;
            }
            _keys[order[at]] = entry.AppKey;
        }

        return Enumerable.Range(0, _max).Select(i => _keys[i] is { } key ? byKey[key] : null).ToArray();
    }

    /// <summary>ドラッグでの上どうしの入れ替え。上以外の指定は何もしない。</summary>
    public void Swap(RingHit a, RingHit b)
    {
        int i = IndexOf(a), j = IndexOf(b);
        if (i >= 0 && j >= 0) (_keys[i], _keys[j]) = (_keys[j], _keys[i]);
    }

    /// <summary>
    /// ドラッグで上の枠の中身を決める（下との間の登録・登録の解除）。null は空き。
    /// 同じアプリが他の上の枠にあれば、そちらは空ける（重ねない）。
    /// </summary>
    public void Put(RingHit top, string? key)
    {
        int at = IndexOf(top);
        if (at < 0) return;
        if (key is not null)
            for (int i = 0; i < MostSlots; i++)
                if (i != at && string.Equals(_keys[i], key, StringComparison.OrdinalIgnoreCase)) _keys[i] = null;
        _keys[at] = key;
    }

    /// <summary>
    /// 同じ中身の別の割り当て。写しで Update しても、元（本物の位置の記憶）は変わらない。
    /// 設定画面の円の絵に、本物と同じ並びを見せるため（2026-11-25）。
    /// </summary>
    public SlotAllocator Copy()
    {
        var copy = new SlotAllocator(_max);
        _keys.CopyTo(copy._keys, 0);
        return copy;
    }

    /// <summary>保存用。再起動で別物になる一時的な識別（窓番号・プロセス番号）は残さない。</summary>
    public string?[] Export() =>
        _keys.Select(k => k is null || k.StartsWith("hwnd:", StringComparison.Ordinal) || k.StartsWith("pid:", StringComparison.Ordinal) ? null : k).ToArray();

    /// <param name="saved">長さ8（今）か14（下の自動があった頃。後ろの下6個は捨てる）。他の長さは無視する。</param>
    public void Import(IReadOnlyList<string?> saved)
    {
        if (saved.Count != MostSlots && saved.Count != LegacySavedLength) return;
        for (int i = 0; i < MostSlots; i++) _keys[i] = saved[i];
    }

    private static int IndexOf(RingHit hit) => hit.Area == RingArea.Top && hit.Slot is >= 0 and < MostSlots ? hit.Slot : -1;

    private static int Front(AppEntry entry) => entry.Windows.Count == 0 ? int.MaxValue : entry.Windows.Min(w => w.ZOrder);
}

/// <summary>仮想デスクトップごとの枠の位置（再起動しても同じ場所に出す）。</summary>
public sealed record SavedLayout
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public Dictionary<Guid, string?[]> Desktops { get; init; } = [];
}
