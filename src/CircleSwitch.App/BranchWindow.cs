using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CircleSwitch.Core;
using ShapePath = System.Windows.Shapes.Path;

namespace CircleSwitch.App;

/// <summary>
/// 外周リングの窓。円と一緒に「空・透明」のまま同じ中心へ出しておき、中身だけ描き替える
/// （展開のたびに窓を出す・動かす・大きさを変える、をしない＝飛んで来て見えない）。空の所はクリックを通す。
/// </summary>
internal sealed class BranchWindow : Window
{
    private sealed record Cell(AppWindowInfo Window, ShapePath Shape, Image Icon, TextBlock Name, FrameworkElement Mark);

    private const double Outer = Tuning.RingOuterDip;
    private const double Reach = Outer * (1 + BranchLayout.Rows * (BranchLayout.GapRatio + BranchLayout.DepthRatio));
    internal const double Extent = (Reach + 3) * 2;
    private static readonly Point Middle = new(Extent / 2, Extent / 2);

    private readonly Canvas _root = new() { Width = Extent, Height = Extent };
    private readonly Canvas _cells = new() { Width = Extent, Height = Extent };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly ScaleTransform _grow = new(1, 1, Middle.X, Middle.Y);
    private List<Cell> _drawn = [];
    private Brush _accent = RingArt.Auto, _hover = RingArt.AutoHover;
    private int _lit = -1;
    private ScreenPoint _centre;
    private double _factor = 1;
    private IntPtr _hwnd;

    internal Canvas Visual => _root;

    internal BranchWindow()
    {
        Title = Strings.BranchTitle;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = Extent;
        _cells.RenderTransform = _grow;
        _root.Children.Add(_cells);
        _root.LayoutTransform = _scale;
        Content = _root;
    }

    internal void Prepare(HwndSourceHook noActivate)
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(style | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
        HwndSource.FromHwnd(_hwnd)!.AddHook(noActivate);
    }

    internal IntPtr Handle => _hwnd;

    internal void Cloak(bool hidden) => Native.SetCloak(_hwnd, hidden);

    /// <param name="factor">倍率100%の DIP 1 が何物理pxか（円と共通）。</param>
    internal void ShowAt(ScreenPoint centre, double factor)
    {
        _centre = centre;
        _factor = factor;
        Realign();
        Show();
        UpdateLayout();
        Realign();
    }

    internal void Realign() => PhysicalPlacement.Centre(this, _hwnd, _scale, Extent, _factor, _centre);

    internal void Clear()
    {
        _cells.Children.Clear();
        _drawn = [];
        _lit = -1;
    }

    /// <param name="toDip">物理ピクセルの半径を、倍率100%の DIP へ直す係数。</param>
    internal void Draw(BranchLayout layout, IReadOnlyList<AppWindowInfo> windows, AppEntry entry, Func<AppWindowInfo, ImageSource> iconOf,
        Brush accent, Brush hover, double toDip, Func<AppWindowInfo, bool> closed, Func<AppWindowInfo, bool> minimized, bool animate)
    {
        Clear();
        _accent = accent;
        _hover = hover;

        for (int i = 0; i < layout.Cells.Count; i++)
        {
            var cell = layout.Cells[i];
            var window = windows[i];
            double inner = cell.Inner * toDip, outer = cell.Outer * toDip, angle = (cell.From + cell.To) / 2;

            // 下地ごと塗る。透明な隙間があるとクリックが下へ抜ける
            _cells.Children.Add(new ShapePath { Data = RingArt.Sector(Middle, inner, outer, cell.From, cell.To), Fill = RingArt.Base });
            var shape = new ShapePath { Data = RingArt.Sector(Middle, inner + 1.5, outer - 1.5, cell.From + 0.5, cell.To - 0.5) };
            _cells.Children.Add(shape);

            var image = new Image { Source = iconOf(window), Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            string label = BranchList.Label(window.Title, entry.Name);
            var name = new TextBlock
            {
                Text = label,
                Foreground = RingArt.Ink,
                FontSize = 14, // 倍率75%で10.5相当。全文は中央に出す
                LineHeight = 17,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = 34,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            AutomationProperties.SetAutomationId(name, $"window:{window.Handle}");
            AutomationProperties.SetName(name, label);

            // 文字は回さないので、横向きの段（上下）ほど幅を使える。2段目は弧が長い
            double radians = angle * Math.PI / 180;
            double arc = (inner + outer) / 2 * BranchLayout.StepDegrees * Math.PI / 180;
            double width = 70 + Math.Abs(Math.Cos(radians)) * Math.Max(0, arc - 86);
            var box = new StackPanel { Width = width };
            var mark = RingArt.MinimizedMark(15);
            mark.HorizontalAlignment = HorizontalAlignment.Right;
            mark.VerticalAlignment = VerticalAlignment.Bottom;
            var picture = new Grid { Width = 32, Height = 26, HorizontalAlignment = HorizontalAlignment.Center };
            picture.Children.Add(image);
            picture.Children.Add(mark);
            box.Children.Add(picture);
            box.Children.Add(name);
            box.Measure(new Size(width, double.PositiveInfinity));

            var at = RingArt.At(Middle, (inner + outer) / 2, angle);
            Canvas.SetLeft(box, at.X - width / 2);
            Canvas.SetTop(box, at.Y - box.DesiredSize.Height / 2);
            _cells.Children.Add(box);

            var made = new Cell(window, shape, image, name, mark);
            _drawn.Add(made);
            Paint(made, lit: false);
            if (minimized(window)) ShowMinimized(made);
            if (closed(window)) Dim(made);
        }

        if (animate && SystemParameters.ClientAreaAnimation) Grow();
    }

    private void Grow()
    {
        var time = TimeSpan.FromMilliseconds(Tuning.BranchAnimationMilliseconds);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        // 0 からにすると、現れた直後のクリックが下へ抜ける
        _cells.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, time) { EasingFunction = ease });
        var grow = new DoubleAnimation(0.95, 1, time) { EasingFunction = ease };
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    internal void Light(int index)
    {
        if (index == _lit) return;
        if (_lit >= 0 && _lit < _drawn.Count) Paint(_drawn[_lit], lit: false);
        if (index >= 0 && index < _drawn.Count) Paint(_drawn[index], lit: true);
        _lit = index;
    }

    internal void MarkClosed(Func<AppWindowInfo, bool> closed)
    {
        foreach (var cell in _drawn)
            if (closed(cell.Window)) Dim(cell);
    }

    internal void MarkMinimized(Func<AppWindowInfo, bool> minimized, Func<AppWindowInfo, bool> closed)
    {
        foreach (var cell in _drawn)
        {
            if (closed(cell.Window)) continue;
            if (minimized(cell.Window)) ShowMinimized(cell);
            else ShowNormal(cell);
        }
    }

    private static void ShowMinimized(Cell cell)
    {
        cell.Icon.Opacity = 0.6;
        cell.Mark.Visibility = Visibility.Visible;
        AutomationProperties.SetHelpText(cell.Name, Strings.MinimizedState);
    }

    private static void ShowNormal(Cell cell)
    {
        cell.Icon.Opacity = 1;
        cell.Mark.Visibility = Visibility.Hidden;
        AutomationProperties.SetHelpText(cell.Name, "");
    }

    private void Paint(Cell cell, bool lit)
    {
        cell.Shape.Fill = lit ? _hover : RingArt.Tile;
        cell.Shape.Stroke = _accent;
        cell.Shape.StrokeThickness = lit ? 2.8 : 1.1;
    }

    private static void Dim(Cell cell)
    {
        cell.Icon.Opacity = 0.25;
        cell.Mark.Visibility = Visibility.Hidden;
        cell.Name.Foreground = RingArt.Muted;
        AutomationProperties.SetHelpText(cell.Name, Strings.AllCloseRequested);
    }
}
