using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// このアプリが入力を作って送る唯一の所。預かったホイールボタンと、戻る・進むボタン（2026-11-26 長押しで開く）の
/// 押しと離しを返すためだけに使う（他へ広げない）。
/// 押しは本物が押された所へ返し、カーソルは今の所へ戻す（1回で送るので間に他の入力が挟まらない。公式仕様）。
/// </summary>
internal static class WheelButtonSender
{
    // 自分で送った印（dwExtraInfo）。フックに戻って来たら何もせず通す
    internal static readonly UIntPtr Mark = new(0x43534D42u);

    private const uint MiddleDown = 0x20, MiddleUp = 0x40, XDown = 0x80, XUp = 0x100, MoveTo = 0x1 | 0x8000 | 0x4000; // MOVE | ABSOLUTE | VIRTUALDESK

    /// <param name="button">Native.VK_MBUTTON か SideButtons.BackKey／ForwardKey。</param>
    internal static void Send(int button, bool down, bool up, ScreenPoint? at)
    {
        if (!down && !up) return;
        var inputs = Build(button, down, up, at, Native.CursorPosition(), VirtualScreen());
        // まとめて送ると間に他の入力が挟まらない（公式仕様）。権限で拒まれても分からないので、届かない相手からは預からない
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    internal static Input[] Build(int button, bool down, bool up, ScreenPoint? at, ScreenPoint cursor, ScreenRect screen)
    {
        var list = new List<Input>();
        bool away = down && at is { } p && p != cursor;
        // 戻る・進むはどちらのボタンかを Data に入れる（XBUTTON1=1、XBUTTON2=2。公式仕様）
        bool side = button is SideButtons.BackKey or SideButtons.ForwardKey;
        uint data = button == SideButtons.ForwardKey ? 2u : 1u;
        if (away) list.Add(Move(at!.Value, screen));
        if (down) list.Add(side ? Of(XDown, data) : Of(MiddleDown));
        if (up) list.Add(side ? Of(XUp, data) : Of(MiddleUp));
        if (away) list.Add(Move(cursor, screen));
        return list.ToArray();
    }

    private static ScreenRect VirtualScreen()
    {
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77);
        return new ScreenRect(x, y, x + GetSystemMetrics(78), y + GetSystemMetrics(79));
    }

    // 全画面群を 0..65535 に写した値。画素の中央を指す（丸めで1px ずらさない）
    private static int Scaled(int value, int from, int length) => (int)(((long)(value - from) * 65536 + 32768) / length);

    private static Input Move(ScreenPoint p, ScreenRect screen)
    {
        var input = Of(MoveTo);
        input.Mouse.X = Scaled(p.X, screen.Left, screen.Right - screen.Left);
        input.Mouse.Y = Scaled(p.Y, screen.Top, screen.Bottom - screen.Top);
        return input;
    }

    private static Input Of(uint flags, uint data = 0) => new() { Type = 0, Mouse = new MouseInput { Flags = flags, Data = data, ExtraInfo = Mark } };

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput { public int X, Y; public uint Data, Flags, Time; public UIntPtr ExtraInfo; }

    // INPUT の共用体で一番大きいのが MOUSEINPUT なので、これだけで正しい大きさになる
    [StructLayout(LayoutKind.Sequential)]
    internal struct Input { public uint Type; public MouseInput Mouse; }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
}
