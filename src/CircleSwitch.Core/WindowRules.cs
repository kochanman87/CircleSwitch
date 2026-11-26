namespace CircleSwitch.Core;

/// <param name="OnCurrentDesktop">Windows が答えなかった時は null。</param>
/// <param name="HasArea">大きさがある、または最小化中。</param>
public sealed record WindowTraits(
    bool Visible,
    bool Cloaked,
    bool? OnCurrentDesktop,
    bool ToolWindow,
    bool AppWindow,
    bool Owned,
    bool NoActivate,
    bool OwnProcess,
    string ClassName,
    bool HasTitle,
    bool HasArea);

/// <summary>
/// 「タスクバーに出る、現在の仮想デスクトップの窓」を選ぶ。
/// https://learn.microsoft.com/windows/win32/shell/taskbar （2026-11-22 確認）:
/// 所有者の無い窓が対象。TOOLWINDOW は出ない。APPWINDOW は強制的に出す。
/// </summary>
public static class WindowRules
{
    public static bool IsSwitchable(WindowTraits w)
    {
        if (!w.Visible || w.OwnProcess) return false;
        if (w.Cloaked) return false; // 他の仮想デスクトップ、休止中のストアアプリの抜け殻
        if (w.OnCurrentDesktop == false) return false;
        if (w.ClassName is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (!w.HasTitle && !w.HasArea) return false;

        return w.AppWindow || (!w.ToolWindow && !w.Owned && !w.NoActivate);
    }
}
