namespace CircleSwitch.Core;

/// <summary>すべて物理ピクセル。右端・下端は含まない。</summary>
public readonly record struct ScreenPoint(int X, int Y);

public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(ScreenPoint p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
}
