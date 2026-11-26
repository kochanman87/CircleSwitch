using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

/// <summary>段階4: 入れ替え・保存の読み書き。下の自動の枠は 2026-11-24 に廃止（上だけを割り当てる）。</summary>
internal static class AllocatorStage4Tests
{
    private static RingHit Top(int n) => new(RingArea.Top, n);
    private static RingHit Bot(int n) => new(RingArea.Bottom, n);

    private static AppEntry App(string key) => new(key, key, [new AppWindowInfo(key.GetHashCode() & 0xFFFF, key, key, "t", key.Length)], null);

    /// <summary>1文字のキーは a が一番新しい（a=1000, b=990…。同順位を作らない）。</summary>
    private static long Newer(AppEntry e) => 1000 - 10 * (e.AppKey[0] - 'a');

    private static IReadOnlyList<AppEntry?> Up(SlotAllocator s, string keys, Func<AppEntry, long>? used = null) =>
        s.Update(keys.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(App).ToArray(), used ?? Newer);

    private static string Keys(IReadOnlyList<AppEntry?> slots) => string.Join(",", slots.Select(e => e?.AppKey ?? "-"));

    private static string Letters(int count) => string.Join(",", Enumerable.Range(0, count).Select(i => ((char)('a' + i)).ToString()));

    // ── 埋める順・枠数（2026-11-25「案 A」: いつも最大数） ──

    [Test] static void 若い番号から埋まり_枠数はいつも最大数()
    {
        var s = new SlotAllocator(8);
        Check.Equal("a,b,c,d,e,f,-,-", Keys(Up(s, Letters(6))));
        Check.Equal("a,b,c,d,e,f,g,-", Keys(Up(s, Letters(7))));
        Check.Equal("a,b,c,d,e,f,g,h", Keys(Up(s, Letters(8))));
        Check.Equal(8, Up(s, Letters(6)).Count, "後ろが空いても減らない");
    }

    [Test] static void 最大数は6_7_8のどれでも超えない()
    {
        foreach (int max in new[] { 6, 7, 8 })
        {
            var top = Up(new SlotAllocator(max), Letters(26));
            Check.Equal(max, top.Count, $"長さ max={max}");
            Check.Equal(max, top.Count(e => e is not null), $"埋まり max={max}");
            Check.Equal(max, Up(new SlotAllocator(max), Letters(3)).Count, $"少なくても最大数 max={max}");
        }
    }

    // ── あふれ ──

    [Test] static void あふれたら一番使っていない枠だけ入れ替わる()
    {
        var s = new SlotAllocator(6);
        Check.Equal("a,b,c,d,e,f", Keys(Up(s, Letters(6))));

        // g(945) は f(950) より古い → 入らない
        long Used(AppEntry e) => e.AppKey == "g" ? 945 : Newer(e);
        Check.Equal("a,b,c,d,e,f", Keys(Up(s, Letters(7), Used)));

        // g(999) は一番古い f(950) より新しい → f の枠だけが変わる
        long Used2(AppEntry e) => e.AppKey == "g" ? 999 : Newer(e);
        Check.Equal("a,b,c,d,e,g", Keys(Up(s, Letters(7), Used2)));
    }

    // ── 設定変更 ──

    [Test] static void 最大数を下げると上の追加枠のアプリは出され_空きが無ければ外れる()
    {
        var s = new SlotAllocator(8);
        Check.Equal("a,b,c,d,e,f,g,h", Keys(Up(s, Letters(8))));
        s.Configure(6);
        var top = Up(s, Letters(8));
        Check.Equal(6, top.Count);
        Check.Equal("a,b,c,d,e,f", Keys(top));
    }

    [Test] static void 最大数を7に下げると8番目だけが外れる()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(8));
        s.Configure(7);
        Check.Equal("a,b,c,d,e,f,g", Keys(Up(s, Letters(8))));
    }

    [Test] static void 最大数を下げると範囲外のアプリは範囲内の空きへ若い番号から移る()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(8));
        Check.Equal("a,-,-,d,e,f,g,h", Keys(Up(s, "a,d,e,f,g,h")));
        s.Configure(6);
        // 最近使った順（g が h より新しい）に、若い空きから。範囲内のアプリは動かない
        Check.Equal("a,g,h,d,e,f", Keys(Up(s, "a,d,e,f,g,h")));
        Check.Equal("a,g,h,d,e,f", Keys(Up(s, "a,d,e,f,g,h")), "次の表示でも同じ");
    }

    [Test] static void 最大数を下げて空きが足りなければ入れ替えの規則に従う()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(8));
        Up(s, "a,c,d,e,f,g,h"); // 1番が空く
        s.Configure(6);
        // g(940) が空きへ。h(930) は範囲内で一番古い g より古いので入らない
        Check.Equal("a,g,c,d,e,f", Keys(Up(s, "a,c,d,e,f,g,h")));

        var t = new SlotAllocator(8);
        Up(t, Letters(8));
        Up(t, "a,c,d,e,f,g,h");
        t.Configure(6);
        // h が一番新しい → h が空きへ。g(940) は範囲内で一番古い f(950) より古いので入らない
        Check.Equal("a,h,c,d,e,f", Keys(Up(t, "a,c,d,e,f,g,h", e => e.AppKey == "h" ? 5000 : Newer(e))));

        var u = new SlotAllocator(8);
        Up(u, Letters(8));
        u.Configure(6);
        // g が範囲内のどれより新しい → 一番古い f の枠だけが入れ替わる
        Check.Equal("a,b,c,d,e,g", Keys(Up(u, Letters(8), e => e.AppKey == "g" ? 5000 : Newer(e))));
    }

    [Test] static void 最大数を戻しても元の位置へは戻らない()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(8));
        Up(s, "a,c,d,e,f,g,h");
        s.Configure(6);
        Up(s, "a,c,d,e,f,g,h");
        s.Configure(8);
        // g は移った1番のまま。外れていた h は空きの若い番号（6番）へ
        Check.Equal("a,g,c,d,e,f,h,-", Keys(Up(s, "a,c,d,e,f,g,h")));
    }

    // ── 入れ替え ──

    [Test] static void 上どうしの入れ替えは更新しても戻らない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c");
        s.Swap(Top(0), Top(2));
        Check.Equal("c,b,a,-,-,-,-,-", Keys(Up(s, "a,b,c")));
        Check.Equal("c,b,a,-,-,-,-,-", Keys(Up(s, "c,b,a", e => e.AppKey == "a" ? 1000 : 1)));
        s.Swap(Top(2), Top(0));
        Check.Equal("a,b,c,-,-,-,-,-", Keys(Up(s, "a,b,c")));
    }

    [Test] static void 空き枠との入れ替えは詰め直さず_空いた枠に新しいアプリが入る()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c");
        s.Swap(Top(0), Top(4));
        Check.Equal("-,b,c,-,a,-,-,-", Keys(Up(s, "a,b,c")));
        Check.Equal("-,b,c,-,a,-,-,-", Keys(Up(s, "a,b,c")));
        Check.Equal("d,b,c,-,a,-,-,-", Keys(Up(s, "a,b,c,d")));
    }

    [Test] static void 範囲外や上以外の指定の入れ替えは何も起きない()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(7));
        var before = Keys(Up(s, Letters(7)));
        s.Swap(Top(8), Top(0));
        s.Swap(Top(-1), Top(0));
        s.Swap(Bot(0), Top(0));
        s.Swap(Bot(0), Bot(1));
        s.Swap(new RingHit(RingArea.Centre), Top(0));
        s.Swap(Top(0), new RingHit(RingArea.Outside));
        s.Swap(Top(0), Top(0));
        Check.Equal(before, Keys(Up(s, Letters(7))));
    }

    // ── ドラッグでの登録・解除（Put） ──

    [Test] static void Putで上の枠に置いた物は更新しても動かない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c");
        s.Put(Top(4), "x"); // 下から上へ移した（登録を外した）アプリ
        Check.Equal("a,b,c,-,x,-,-,-", Keys(Up(s, "a,b,c,x")));
    }

    [Test] static void Putでnullを置くと空きになり_次に新しいアプリが入る()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c");
        s.Put(Top(1), null); // 上のアプリを下へ登録した
        Check.Equal("a,-,c,-,-,-,-,-", Keys(Up(s, "a,c")));
        Check.Equal("a,d,c,-,-,-,-,-", Keys(Up(s, "a,c,d")));
    }

    [Test] static void Putは同じアプリを他の上の枠から外す_大文字小文字は区別しない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c");
        s.Put(Top(3), "A");
        var top = Up(s, "a,b,c");
        Check.Equal("-,b,c,a,-,-,-,-", Keys(top));
    }

    [Test] static void Putは上以外と範囲外の指定では何もしない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b");
        foreach (var hit in new[] { Bot(0), Top(8), Top(-1), new RingHit(RingArea.Centre), new RingHit(RingArea.Outside) })
            s.Put(hit, "x");
        Check.Equal("a,b,-,-,-,-,-,-", Keys(Up(s, "a,b")));
    }

    // ── 保存 ──

    [Test] static void Exportは上の8個で_窓番号とプロセス番号の一時的な識別は残さない()
    {
        var s = new SlotAllocator(8);
        long Used(AppEntry e) => e.AppKey switch { "a" => 4, "hwnd:5" => 3, "pid:7" => 2, _ => 1 };
        s.Update(new[] { "a", "hwnd:5", "pid:7", "b" }.Select(App).ToArray(), Used);
        var saved = s.Export();
        Check.Equal(SlotAllocator.MostSlots, saved.Length);
        Check.Sequence(new[] { "a", "-", "-", "b" }, saved.Take(4).Select(k => k ?? "-"));
        Check.True(saved.Skip(4).All(k => k is null));

        saved[0] = "zzz"; // 戻り値は複製
        Check.Equal("a", s.Export()[0]);
    }

    [Test] static void 下の自動があった頃の14個の保存は_上だけ読み_下にいたアプリは上の空きへ入る()
    {
        var saved = new string?[SlotAllocator.LegacySavedLength];
        saved[0] = "a";
        saved[5] = "b";
        saved[8] = "g";  // 旧: 下の自動の枠0
        saved[11] = "h"; // 旧: 下の自動の枠3
        var s = new SlotAllocator(8);
        s.Import(saved);
        var top = Up(s, "a,b,g,h");
        Check.Equal("a,g,h,-,-,b,-,-", Keys(top));
    }

    [Test] static void 旧14個の保存で下にいたアプリは上があふれたら入れ替え規則に従う()
    {
        var saved = new string?[SlotAllocator.LegacySavedLength];
        for (int i = 0; i < 6; i++) saved[i] = ((char)('a' + i)).ToString();
        saved[8] = "g";
        var s = new SlotAllocator(6);
        s.Import(saved);
        // g が一番新しい → 一番古い f の枠と入れ替わる。他は動かない
        Check.Equal("a,b,c,d,e,g", Keys(Up(s, Letters(7), e => e.AppKey == "g" ? 5000 : Newer(e))));

        var t = new SlotAllocator(6);
        t.Import(saved);
        // g が一番古い → 入らない
        Check.Equal("a,b,c,d,e,f", Keys(Up(t, Letters(7), e => e.AppKey == "g" ? 1 : Newer(e))));
    }

    [Test] static void 読み込むと保存した場所に戻る()
    {
        var s = new SlotAllocator(8);
        Up(s, Letters(8));
        s.Swap(Top(0), Top(7));
        var fresh = new SlotAllocator(8);
        fresh.Import(s.Export());
        // 読み込み順や使用順が違っても、保存した場所に戻る
        var top = fresh.Update(Letters(8).Split(',').Reverse().Select(App).ToArray(), e => 7);
        Check.Equal("h,b,c,d,e,f,g,a", Keys(top));
    }

    [Test] static void Importは起動中でないキーと使えない枠のキーを捨てる()
    {
        var saved = new string?[SlotAllocator.MostSlots];
        saved[0] = "gone";   // 起動していない
        saved[1] = "a";
        saved[7] = "b";      // 最大数6では使えない上の枠
        var s = new SlotAllocator(6);
        s.Import(saved);
        var top = Up(s, "a,b,c");
        Check.Equal("b,a,c,-,-,-", Keys(top));
    }

    [Test] static void Importは長さが8か14でなければ無視する()
    {
        foreach (int length in new[] { 0, 1, 7, 9, 13, 15, 20 })
        {
            var s = new SlotAllocator(8);
            var saved = new string?[length];
            if (length > 5) saved[5] = "b";
            s.Import(saved);
            Check.Equal("a,b,-,-,-,-,-,-", Keys(Up(s, "a,b")), $"長さ{length}");
        }
        foreach (int length in new[] { SlotAllocator.MostSlots, SlotAllocator.LegacySavedLength })
        {
            var s = new SlotAllocator(8);
            var saved = new string?[length];
            saved[5] = "b";
            s.Import(saved);
            Check.Equal("a,-,-,-,-,b,-,-", Keys(Up(s, "a,b")), $"長さ{length}");
        }
    }

    [Test] static void Importに同じキーが重なっていたら最初の枠だけ残す()
    {
        var saved = new string?[SlotAllocator.MostSlots];
        saved[3] = "a";
        saved[5] = "a";
        saved[6] = "A"; // 大文字小文字違いも同じアプリ
        var s = new SlotAllocator(8);
        s.Import(saved);
        var top = Up(s, "a,b");
        Check.Equal("b,-,-,a,-,-,-,-", Keys(top));
        Check.Equal(1, top.Count(e => e?.AppKey == "a"));
        Check.Equal("a", top[3]!.AppKey);
    }

    [Test] static void SavedLayoutは既定で空で版は現在()
    {
        var layout = new SavedLayout();
        Check.Equal(SavedLayout.CurrentVersion, layout.Version);
        Check.Equal(0, layout.Desktops.Count);
    }

    // ── 乱数 ──

    private sealed class Rng(uint seed)
    {
        private uint _s = seed;
        public int Next(int n) { _s = _s * 1664525u + 1013904223u; return (int)((_s >> 8) % (uint)n); }
    }

    [Test] static void 乱数で設定変更と入れ替えとPutを混ぜても最大数を超えず重複も無い()
    {
        foreach (uint seed in new uint[] { 1, 2, 3, 4 })
        {
            var rng = new Rng(seed);
            var s = new SlotAllocator(8);
            int max = 8;
            var used = new long[24];
            long clock = 0;
            IReadOnlyList<AppEntry?> top = [];
            AppEntry[] running = [];

            for (int step = 0; step < 400; step++)
            {
                if (rng.Next(5) == 0)
                {
                    max = 6 + rng.Next(3);
                    s.Configure(max);
                }
                RingHit Hit() => rng.Next(4) == 0 ? Bot(rng.Next(7)) : Top(rng.Next(9));
                if (rng.Next(4) == 0) s.Swap(Hit(), Hit());
                if (rng.Next(4) == 0) s.Put(Hit(), rng.Next(3) == 0 ? null : $"k{rng.Next(24)}");
                for (int i = 0; i < used.Length; i++) if (rng.Next(6) == 0) used[i] = ++clock;
                int density = rng.Next(25);
                running = Enumerable.Range(0, 24).Where(_ => rng.Next(24) < density).Select(i => App($"k{i}")).ToArray();
                top = s.Update(running, e => used[int.Parse(e.AppKey[1..])]);

                string label = $"seed={seed} step={step}";
                Check.Equal(max, top.Count, $"{label} 長さ");
                var placed = top.Where(e => e is not null).Select(e => e!.AppKey).ToArray();
                Check.Equal(placed.Length, placed.Distinct(StringComparer.OrdinalIgnoreCase).Count(), $"{label} 重複");
                Check.True(placed.All(k => running.Any(r => r.AppKey == k)), $"{label} 起動していない物");
                if (running.Length <= top.Count)
                    Check.Equal(running.Length, placed.Length, $"{label} 入れるのに入っていない");
            }

            // 保存→読込で、同じ状態から同じ結果になる
            var restored = new SlotAllocator(max);
            restored.Import(s.Export());
            long Used(AppEntry e) => used[int.Parse(e.AppKey[1..])];
            Check.Equal(Keys(s.Update(running, Used)), Keys(restored.Update(running, Used)), $"seed={seed} 保存の往復");
        }
    }
}
