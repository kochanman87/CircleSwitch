using System;
using System.Threading.Tasks;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 最小化。2026-11-22 に試験用の窓で実測した2段構え:
/// - ShowWindowAsync: 普通の窓なら、最小化ボタンの無い窓・確認画面を開いている窓もできる。管理者の窓（代用）には拒否される。
/// - 拒否されたら SC_MINIMIZE: 管理者の窓（代用）にも届く。ただし確認画面を開いている管理者の窓だけはできない。
/// 元に戻す方（WindowActivator）も同じ2段構え。
/// </summary>
internal static class WindowMinimizer
{
    internal static async Task<bool> MinimizeAsync(IntPtr window)
    {
        if (!Native.IsWindow(window)) return false;

        // 前面でない窓では、今使っている窓からフォーカスを動かさない
        int command = Native.GetForegroundWindow() == window ? Native.SW_MINIMIZE : Native.SW_SHOWMINNOACTIVE;
        if (!Native.ShowWindowAsync(window, command))
            Native.PostMessage(window, Native.WM_SYSCOMMAND, new IntPtr(Native.SC_MINIMIZE), IntPtr.Zero);

        // 送れた ≠ できた。実際に最小化されたかで答える
        await WindowActivator.WaitUntilAsync(() => Native.IsIconic(window), Tuning.ActivationWaitMilliseconds);
        return Native.IsIconic(window);
    }
}
