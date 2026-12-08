using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class HookWatchTests
{
    private static HookWatch Watch(uint seen)
    {
        var watch = new HookWatch(graceMilliseconds: 300, misses: 2);
        watch.Seen(seen);
        return watch;
    }

    [Test] static void フックに届いていれば付け直さない()
    {
        var w = Watch(1000);
        w.Seen(2000);
        Check.False(w.Check(lastInput: 2000, now: 3000, () => true), "最後の入力と同じ時に見た");
        Check.False(w.Check(lastInput: 1500, now: 3500, () => true), "見た後に入力が無い");
        Check.False(w.Check(lastInput: 1500, now: 4000, () => true));
    }

    [Test] static void 届いていない入力が続けて見つかったら付け直す()
    {
        var w = Watch(1000);
        Check.False(w.Check(2000, 2500, () => true), "1回目");
        Check.True(w.Check(2000, 3000, () => true), "2回目");
        Check.False(w.Check(2000, 3500, () => true), "付け直した後は、それまでの入力を見たことにする");
        Check.False(w.Check(2000, 4000, () => true));
    }

    [Test] static void 入力の直後はまだ判断しない()
    {
        var w = Watch(1000);
        Check.False(w.Check(2000, 2100, () => true));
        Check.False(w.Check(2000, 2200, () => true));
        Check.False(w.Check(2000, 2300, () => true), "猶予を過ぎて1回目");
        Check.True(w.Check(2000, 2400, () => true));
    }

    [Test] static void 動かし続けていても最初の届いていない入力で気付く()
    {
        var w = Watch(1000);
        Check.False(w.Check(2000, 2010, () => true));
        Check.False(w.Check(2490, 2500, () => true), "1回目");
        Check.True(w.Check(2990, 3000, () => true), "最後の入力は常に新しいが、2000 の入力がまだ来ていない");
    }

    [Test] static void 途中でフックに届いたら数え直す()
    {
        var w = Watch(1000);
        Check.False(w.Check(2000, 2500, () => true), "1回目");
        w.Seen(2600);
        Check.False(w.Check(2600, 3000, () => true));
        Check.False(w.Check(2700, 3200, () => true), "新しい入力の1回目");
        Check.True(w.Check(2700, 3700, () => true));
    }

    [Test] static void 届かない状況の入力は見たことにする()
    {
        var w = Watch(1000);
        int asked = 0;
        Check.False(w.Check(2000, 2500, () => { asked++; return false; }), "管理者の窓が前面");
        Check.False(w.Check(2000, 3000, () => { asked++; return true; }), "前面が戻っても、その入力では付け直さない");
        Check.False(w.Check(2000, 3500, () => { asked++; return true; }));
        Check.Equal(1, asked, "疑いが無い時は調べない");
    }

    [Test] static void 時刻が一周しても差で比べる()
    {
        var w = Watch(uint.MaxValue - 100);
        Check.False(w.Check(uint.MaxValue - 200, 50, () => true), "見た後の入力ではない");
        Check.False(w.Check(100, 500, () => true), "一周後の入力の1回目");
        Check.True(w.Check(100, 1000, () => true));
    }
}
