using System;
using System.Threading.Tasks;
using CircleSwitch.Core;

namespace CircleSwitch.App;

internal enum ActivationResult { Done, Gone, NotResponding, Refused }

/// <summary>
/// 窓を前面へ。CursorJump の WindowActivator を流用し、最小化の解除・確認画面・応答なしの扱い・成否の確認を追加。
/// 窓を閉じる・保存する操作はしない（閉じるのは WindowCloser だけ）。
/// </summary>
internal static class WindowActivator
{
    internal static async Task<ActivationResult> ActivateAsync(IntPtr window)
    {
        if (!Native.IsWindow(window)) return ActivationResult.Gone;
        if (Native.IsHungAppWindow(window)) return ActivationResult.NotResponding;

        if (Native.IsIconic(window))
        {
            // 相手が固まっても待たされない非同期版。最大化していた窓は最大化に戻る。
            // 管理者の窓には拒否されるので、その時は × と同じ送り方で戻す（WindowMinimizer 参照）
            if (!Native.ShowWindowAsync(window, Native.SW_RESTORE))
                Native.PostMessage(window, Native.WM_SYSCOMMAND, new IntPtr(Native.SC_RESTORE), IntPtr.Zero);
            await WaitUntilAsync(() => !Native.IsIconic(window), Tuning.ActivationWaitMilliseconds);
            if (Native.IsIconic(window)) return ActivationResult.Refused;
        }

        // 確認画面が開いていれば、そちらが操作対象
        var popup = Native.GetLastActivePopup(window);
        var target = popup != IntPtr.Zero && Native.IsWindowVisible(popup) ? popup : window;

        if (!IsInFront(window, target))
        {
            Native.SetForegroundWindow(target);
            if (!IsInFront(window, target)) ForceForeground(target);
        }

        await WaitUntilAsync(() => IsInFront(window, target), Tuning.ActivationWaitMilliseconds);
        return IsInFront(window, target) ? ActivationResult.Done : ActivationResult.Refused;
    }

    private static bool IsInFront(IntPtr window, IntPtr target)
    {
        var front = Native.GetForegroundWindow();
        return front != IntPtr.Zero
            && (front == target || front == window || Native.GetAncestor(front, Native.GA_ROOTOWNER) == window);
    }

    private static void ForceForeground(IntPtr target)
    {
        var front = Native.GetForegroundWindow();
        // 固まったアプリへ入力をつなぐと、こちらも固まる
        if (Native.IsHungAppWindow(target) || (front != IntPtr.Zero && Native.IsHungAppWindow(front))) return;

        uint self = Native.GetCurrentThreadId();
        uint frontThread = front == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(front, out _);
        uint targetThread = Native.GetWindowThreadProcessId(target, out _);
        bool attachedFront = false, attachedTarget = false;
        try
        {
            if (frontThread != 0 && frontThread != self)
                attachedFront = Native.AttachThreadInput(self, frontThread, true);
            if (targetThread != 0 && targetThread != self && targetThread != frontThread)
                attachedTarget = Native.AttachThreadInput(self, targetThread, true);
            Native.SetForegroundWindow(target);
        }
        finally
        {
            if (attachedFront) Native.AttachThreadInput(self, frontThread, false);
            if (attachedTarget) Native.AttachThreadInput(self, targetThread, false);
        }
    }

    internal static async Task WaitUntilAsync(Func<bool> condition, int limitMilliseconds)
    {
        long end = Environment.TickCount64 + limitMilliseconds;
        while (!condition() && Environment.TickCount64 < end) await Task.Delay(Tuning.WaitStepMilliseconds);
    }
}
