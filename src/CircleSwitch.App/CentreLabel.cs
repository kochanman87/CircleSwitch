using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 中央の名前表示。クリックは常に素通しする。
/// 長押し後の Shift＋クリック（範囲選択）がその場で成立するよう、円の窓とは分ける。
/// </summary>
internal sealed class CentreLabel : Window
{
    private readonly Border _disc;
    private readonly TextBlock _name = new()
    {
        Foreground = RingArt.Ink,
        FontSize = 16, // 倍率75%で12相当
        FontWeight = FontWeights.SemiBold,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxHeight = 64, // 外周の窓の題名は3行まで
    };
    private readonly TextBlock _action = new() { FontSize = 14, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
    private readonly ScaleTransform _scale = new(1, 1);
    private ScreenPoint _centre;
    private double _factor = 1;
    private IntPtr _hwnd;

    internal CentreLabel(double diameter)
    {
        Title = Strings.LabelTitle;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        Width = Height = diameter;

        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        lines.Children.Add(_name);
        lines.Children.Add(_action);
        _disc = new Border
        {
            Width = diameter,
            Height = diameter,
            CornerRadius = new CornerRadius(diameter / 2),
            Background = RingArt.Base,
            BorderThickness = new Thickness(1.5),
            BorderBrush = RingArt.Edge,
            Child = lines,
        };
        _disc.LayoutTransform = _scale;
        Content = _disc;
    }

    internal void Prepare()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE,
            new IntPtr(style | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT));
    }

    internal void SetDiameter(double diameter)
    {
        Width = Height = _disc.Width = _disc.Height = diameter;
        _disc.CornerRadius = new CornerRadius(diameter / 2);
    }

    internal IntPtr Handle => _hwnd;

    internal void Cloak(bool hidden) => Native.SetCloak(_hwnd, hidden);

    internal void Set(string name, string action, Brush colour)
    {
        _name.Text = name;
        _name.Visibility = name.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _action.Text = action;
        _action.Foreground = colour;
        _disc.BorderBrush = colour == RingArt.Danger ? RingArt.Danger : RingArt.Edge;
    }

    /// <param name="factor">倍率100%の DIP 1 が何物理pxか（円と共通）。</param>
    internal void ShowAt(ScreenPoint centre, double factor)
    {
        _centre = centre;
        _factor = factor;
        Realign(); // 見せる前に合わせる
        Show();
        UpdateLayout();
        Realign(); // Show が WPF の覚えている位置・大きさへ戻すことがある
    }

    internal void Realign() => PhysicalPlacement.Centre(this, _hwnd, _scale, _disc.Width, _factor, _centre);
}
