using CircleSwitch.Core;

namespace CircleSwitch.Tests;

internal static class UpdateRulesTests
{
    [Test] static void 起動時の確認はインストール版で設定が確認するの時だけ()
    {
        var on = new AppSettings();
        Check.True(on.CheckUpdates, "初期値は確認する");
        Check.True(UpdateRules.CheckAtStartup(on, installed: true));
        Check.False(UpdateRules.CheckAtStartup(on, installed: false));
        Check.False(UpdateRules.CheckAtStartup(on with { CheckUpdates = false }, installed: true));
    }

    [Test] static void 飛ばした版は起動時には知らせず_手動では知らせる()
    {
        var s = new AppSettings { SkippedVersion = "0.2.0" };
        Check.False(UpdateRules.Notify("0.2.0", s, manual: false));
        Check.True(UpdateRules.Notify("0.2.0", s, manual: true));
        Check.True(UpdateRules.Notify("0.2.1", s, manual: false), "次の版は知らせる");
        Check.True(UpdateRules.Notify("0.2.0", new AppSettings(), manual: false));
    }

    [Test] static void 版の表示はコミットの印を落とす()
    {
        Check.Equal("0.1.1", UpdateRules.Display("0.1.1+1b0fa9c38e69677cd91f5189783cecc56ae04c0d"));
        Check.Equal("0.1.1", UpdateRules.Display("0.1.1"));
        Check.Equal("-", UpdateRules.Display(null));
    }

    [Test] static void 保存済みの飛ばした版が無くても空として読む()
    {
        Check.Equal("", new AppSettings { SkippedVersion = null! }.Normalize().SkippedVersion);
    }
}
