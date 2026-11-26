using System;
using System.Collections.Generic;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class SlotAllocatorTests
{
    private static int StableZ(string key) => key.Aggregate(0, (h, c) => (h * 31 + c) & 0xFFFF);

    private static AppEntry App(string key) =>
        new(key, key, [new AppWindowInfo(StableZ(key) + 1, key, key, "t", StableZ(key))], null);

    private static string Keys(IReadOnlyList<AppEntry?> slots) => string.Join(",", slots.Select(e => e?.AppKey ?? "-"));

    /// <param name="used">キー→使用順（大きいほど新しい）。無ければ 0。</param>
    private static IReadOnlyList<AppEntry?> Up(SlotAllocator a, string keys, Dictionary<string, long>? used = null) =>
        Up(a, keys.Split(',', StringSplitOptions.RemoveEmptyEntries), used);

    private static IReadOnlyList<AppEntry?> Up(SlotAllocator a, IEnumerable<string> keys, Dictionary<string, long>? used = null) =>
        a.Update(keys.Select(App).ToArray(), e => used is not null && used.TryGetValue(e.AppKey, out var v) ? v : 0);

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"{typeof(T).Name} が出ない");
    }

    // 2026-11-25「案 A」: 上はいつも最大数の枠で出す（6枠から広げる・戻す動きは廃止）

    [Test] static void 初めは最大数の枠で全て空()
    {
        foreach (int max in new[] { 6, 7, 8 })
            Check.Equal(string.Join(",", Enumerable.Repeat("-", max)), Keys(Up(new SlotAllocator(max), "")), $"max={max}");
    }

    [Test] static void 空いた一番若い枠に入る() => Check.Equal("a,b,c,-,-,-,-,-", Keys(Up(new SlotAllocator(8), "a,b,c")));

    [Test] static void 最大8でアプリ3つなら8枠で5つ空き()
    {
        var top = Up(new SlotAllocator(8), "a,b,c");
        Check.Equal(8, top.Count, "長さ");
        Check.Equal(5, top.Count(e => e is null), "空き");
    }

    [Test] static void 途中が空いても詰めず_新しいアプリはその穴に入る()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c,d");
        Check.Equal("a,-,c,d,-,-,-,-", Keys(Up(s, "a,c,d")));
        Check.Equal("a,e,c,d,-,-,-,-", Keys(Up(s, "a,c,d,e")));
    }

    [Test] static void 使用順や入力の並びが変わっても枠は動かない()
    {
        var s = new SlotAllocator(8);
        Check.Equal("a,b,c,d,-,-,-,-", Keys(Up(s, "a,b,c,d")));
        Check.Equal("a,b,c,d,-,-,-,-", Keys(Up(s, "a,b,c,d", new() { ["a"] = 1, ["b"] = 2, ["c"] = 3, ["d"] = 4 })));
        Check.Equal("a,b,c,d,-,-,-,-", Keys(Up(s, "d,c,b,a", new() { ["a"] = 4, ["b"] = 3, ["c"] = 2, ["d"] = 1 })));
        Check.Equal("a,b,c,d,-,-,-,-", Keys(Up(s, "b,d,a,c", new() { ["a"] = 9, ["d"] = 9 })));
    }

    [Test] static void 同時に入る時は最近使った物が真上寄り()
    {
        var used = new Dictionary<string, long> { ["a"] = 1, ["b"] = 3, ["c"] = 2 };
        Check.Equal("b,c,a,-,-,-,-,-", Keys(Up(new SlotAllocator(8), "a,b,c", used)));
    }

    [Test] static void キーは大文字小文字を区別しない()
    {
        var s = new SlotAllocator(8);
        Up(s, "A,b");
        Check.Equal("a,b,-,-,-,-,-,-", Keys(Up(s, "B,a")).ToLowerInvariant());
        Check.Equal(3, Up(s, "B,a,C").Count(e => e is not null));
    }

    [Test] static void 起動中の数に関わらず長さは最大数で_既存の番号は動かない()
    {
        var s = new SlotAllocator(8);
        Check.Equal("a,b,c,d,e,f,-,-", Keys(Up(s, "a,b,c,d,e,f")));
        Check.Equal("a,b,c,d,e,f,g,-", Keys(Up(s, "a,b,c,d,e,f,g")));
        Check.Equal("a,b,c,d,e,f,g,h", Keys(Up(s, "a,b,c,d,e,f,g,h")));
    }

    [Test] static void 穴があれば新しいアプリはその穴に入り_既存の番号は動かない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c,d,e,f");
        Check.Equal("a,-,c,d,e,f,-,-", Keys(Up(s, "a,c,d,e,f")));
        Check.Equal("a,g,c,d,e,f,-,-", Keys(Up(s, "a,c,d,e,f,g")));
        Check.Equal("a,g,c,d,e,f,h,-", Keys(Up(s, "a,c,d,e,f,g,h")));
    }

    [Test] static void 後ろの枠が空いても枠数は減らない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c,d,e,f,g");
        Check.Equal("a,b,c,d,e,f,-,-", Keys(Up(s, "a,b,c,d,e,f")));
        Check.Equal("a,-,-,-,-,-,-,-", Keys(Up(s, "a")));
    }

    [Test] static void 七番目や八番目だけに残ったアプリも動かない()
    {
        var s = new SlotAllocator(8);
        Up(s, "a,b,c,d,e,f,g,h");
        Check.Equal("-,b,c,d,e,f,g,-", Keys(Up(s, "b,c,d,e,f,g")));

        var t = new SlotAllocator(8);
        Up(t, "a,b,c,d,e,f,g,h");
        Check.Equal("-,-,-,-,-,-,-,h", Keys(Up(t, "h")));
    }

    [Test] static void 最大数を超えたら未表示が最近使われた時だけ一枠入れ替わる()
    {
        var s = new SlotAllocator(6);
        var used = new Dictionary<string, long> { ["a"] = 10, ["b"] = 20, ["c"] = 30, ["d"] = 40, ["e"] = 50, ["f"] = 60 };
        Up(s, "a,b,c,d,e,f");
        Check.Equal("a,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f", used)));

        used["g"] = 5;
        Check.Equal("a,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f,g", used)));
        used["g"] = 10;
        Check.Equal("a,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f,g", used)));
        used["g"] = 15;
        Check.Equal("g,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f,g", used)));

        used["h"] = 12; // 表示中で一番古い g(15) より古い
        Check.Equal("g,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f,g,h", used)));
        used["h"] = 17;
        Check.Equal("h,b,c,d,e,f", Keys(Up(s, "a,b,c,d,e,f,g,h", used)));
    }

    [Test] static void 最大数を超えた時の入替は表示のたびに起きない()
    {
        foreach (var max in new[] { 6, 8 })
        {
            var keys = Enumerable.Range(0, max + 1).Select(i => $"k{i}").ToArray();
            var s = new SlotAllocator(max);
            var first = Keys(Up(s, keys));
            Check.Equal(max, Up(s, keys).Count(e => e is not null));
            for (int i = 0; i < 5; i++)
            {
                Check.Equal(first, Keys(Up(s, keys)));
                Check.Equal(first, Keys(Up(s, keys.Reverse())));
            }
        }
    }

    [Test] static void 最大数6なら広がらない()
    {
        var s = new SlotAllocator(6);
        Check.Equal(6, Up(s, Enumerable.Range(0, 20).Select(i => $"k{i}")).Count);
        Check.Equal(6, Up(s, "a").Count);
    }

    [Test] static void 最大数7ならいつも七枠()
    {
        var s = new SlotAllocator(7);
        Check.Equal(7, Up(s, "a").Count);
        Check.Equal(7, Up(s, "a,b,c,d,e,f").Count);
        Check.Equal(7, Up(s, Enumerable.Range(0, 20).Select(i => $"k{i}")).Count);
    }

    [Test] static void 最大数8ならいつも八枠()
    {
        var s = new SlotAllocator(8);
        Check.Equal(8, Up(s, "a").Count);
        Check.Equal(8, Up(s, Enumerable.Range(0, 20).Select(i => $"k{i}")).Count);
    }

    [Test] static void 最大数が範囲外なら例外()
    {
        Throws<ArgumentOutOfRangeException>(() => new SlotAllocator(5));
        Throws<ArgumentOutOfRangeException>(() => new SlotAllocator(9));
        Throws<ArgumentOutOfRangeException>(() => new SlotAllocator(0));
    }

    [Test] static void 乱数で開閉を繰り返しても番号は不変で重複も漏れも無い()
    {
        foreach (int max in new[] { 6, 7, 8 })
        {
            var random = new Random(20261122 + max);
            var allocator = new SlotAllocator(max);
            var pool = Enumerable.Range(0, 14).Select(i => $"App{i}").ToArray();
            var open = new HashSet<string>();
            var used = new Dictionary<string, long>();
            var previous = new Dictionary<string, int>();
            int within = 0;

            for (int step = 0; step < 1500; step++)
            {
                var key = pool[random.Next(pool.Length)];
                if (!open.Remove(key)) open.Add(key);
                foreach (var k in open)
                {
                    if (!used.ContainsKey(k) || random.Next(3) == 0) used[k] = random.Next(1000);
                }

                var order = open.OrderBy(_ => random.Next()).ToArray();
                var slots = Up(allocator, order, used);
                var shown = slots.Select((e, i) => (e, i)).Where(x => x.e is not null).ToArray();
                var label = $"max={max} step={step}";

                Check.Equal(shown.Length, shown.Select(x => x.e!.AppKey).Distinct().Count(), label + " 重複");
                Check.True(shown.All(x => open.Contains(x.e!.AppKey)), label + " 閉じたアプリが残る");
                Check.Equal(max, slots.Count, label + " 長さ");

                if (open.Count <= max)
                {
                    within++;
                    Check.Equal(open.Count, shown.Length, label + " 漏れ");
                    foreach (var x in shown)
                    {
                        if (previous.TryGetValue(x.e!.AppKey, out var was)) Check.Equal(was, x.i, label + $" {x.e.AppKey} の番号");
                    }
                }
                previous = shown.ToDictionary(x => x.e!.AppKey, x => x.i);
            }
            Check.True(within > 300, $"max={max} 上限以下の回が少なすぎる: {within}");
        }
    }
}
