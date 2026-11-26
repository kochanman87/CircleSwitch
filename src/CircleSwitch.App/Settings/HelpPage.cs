using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// ヘルプ: 使い方のアニメーションと、4つの小さなタイル（右クリック・ホイールクリック・ドラッグ・中央か外）。
/// 2026-11-25 ユーザー承認（HTML の試作で確認）で、文章の箇条書きをやめた。動作状況の窓の Strings.HowTo はそのまま。
/// アニメーションは小さな画面の絵の中で ①キーを押す → ②カーソルの所に円 → ③アイコンへ動いて光る → ④離すと円が消えて後ろの窓が前へ、を繰り返す。
/// ページを離れる・最小化・窓を閉じる時は止める（Hidden / Closed）。
/// </summary>
internal sealed class HelpPage(SettingsContext context) : SettingsPage(context)
{
    // 絵の大きさと位置（DIP）。円の中心は手前の窓の上、狙うアイコンは後ろの窓と同じ色
    private const double StageWidth = 480, StageHeight = 210;
    private const double RingX = 300, RingY = 100, RingOuter = 62, RingInner = 26, DotRadius = 44, DotSize = 16;

    /// <summary>狙うアイコンの角度（左上）。</summary>
    private const double TargetDegrees = -135;

    /// <summary>
    /// 1周の段の時刻（秒）。①0.6 で押す ②1.2 で円 ③1.8〜2.6 でアイコンへ、2.6 で光る ④3.6 で離す、5.6 で元へ、6.0 で次の周。
    /// 2026-11-25 の初期値。1段が読める長さとして約1秒ずつ取った（実機の長押しの時間とは無関係）。
    /// </summary>
    private const double Press = 0.6, Appear = 1.2, MoveFrom = 1.8, Arrive = 2.6, Release = 3.6, Reset = 5.6, Loop = 6.0;

    private FrameworkElement _scene = null!;
    private Storyboard _story = null!;
    private TextBlock _cap = null!, _stepHold = null!;
    private bool _running;

    internal override string Title => Strings.PageHelp;

    internal override FrameworkElement Build()
    {
        var page = new StackPanel();
        _story = new Storyboard { Duration = TimeSpan.FromSeconds(Loop), RepeatBehavior = RepeatBehavior.Forever };

        var stage = BuildStage();
        var steps = BuildCaptions();
        var inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        inner.Children.Add(stage);
        inner.Children.Add(steps);
        _scene = inner;
        var card = SettingsUi.Panel(inner);
        card.Padding = new Thickness(16, 16, 16, 12);
        page.Children.Add(card);

        var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 12, 0, 0) };
        tiles.Children.Add(Tile(SettingsUi.GlyphMinimize, Strings.HelpRightClick, Strings.HelpMinimize, 0));
        tiles.Children.Add(Tile(SettingsUi.GlyphWindowClose, Strings.HelpWheelClick, Strings.HelpClose, 1));
        tiles.Children.Add(Tile(SettingsUi.GlyphSwap, Strings.HelpDrag, Strings.HelpSwap, 2));
        tiles.Children.Add(Tile(SettingsUi.GlyphUndo, Strings.HelpCentreOutside, Strings.HelpCancel, 3));
        page.Children.Add(tiles);
        return page;
    }

    /// <summary>小さな画面の絵（後ろの窓・手前の窓・円・カーソル・キーキャップ）。</summary>
    private Border BuildStage()
    {
        var canvas = new Canvas { Width = StageWidth, Height = StageHeight, ClipToBounds = true };

        // 後ろの窓（切り替わる先。青）と手前の窓（緑）。離した時に、後ろの窓の写しを手前に出す
        canvas.Children.Add(Window(40, 24, 200, 130, RingArt.Auto));
        canvas.Children.Add(Window(170, 48, 230, 140, SettingsUi.Good));
        var front = Window(40, 24, 200, 130, RingArt.Auto);
        front.Opacity = 0;
        canvas.Children.Add(front);
        Key(front, UIElement.OpacityProperty, (0, 0, false), (Release + 0.1, 0, false), (Release + 0.3, 1, true), (Reset - 0.3, 1, false), (Reset, 0, true));

        // 円（カーソルの所に出る）。8個の点のうち左上が狙うアプリ（後ろの窓と同じ色）
        double size = RingOuter * 2;
        var ring = new Canvas { Width = size, Height = size, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
        var middle = new Point(RingOuter, RingOuter);
        ring.Children.Add(new Path { Data = RingArt.Donut(middle, RingInner, RingOuter), Fill = RingArt.Base, Stroke = RingArt.Edge, StrokeThickness = 1 });
        Brush[] colours = [RingArt.Auto, SettingsUi.Warn, SettingsUi.Good, SettingsUi.Error, RingArt.Pinned, SettingsUi.Text, SettingsUi.Sub, SettingsUi.Strong]; // 狙う色（青）は1つだけ
        Ellipse glow = null!;
        for (int i = 0; i < colours.Length; i++)
        {
            double degrees = TargetDegrees + i * 45, rad = degrees * Math.PI / 180;
            var at = new Point(middle.X + DotRadius * Math.Cos(rad), middle.Y + DotRadius * Math.Sin(rad));
            var dot = new Border { Width = DotSize, Height = DotSize, CornerRadius = new CornerRadius(4), Background = colours[i] };
            Canvas.SetLeft(dot, at.X - DotSize / 2);
            Canvas.SetTop(dot, at.Y - DotSize / 2);
            if (i == 0)
            {
                glow = new Ellipse { Width = DotSize + 14, Height = DotSize + 14, Stroke = SettingsUi.Accent, StrokeThickness = 2.5, Fill = SettingsUi.AccentBack, Opacity = 0 };
                Canvas.SetLeft(glow, at.X - glow.Width / 2);
                Canvas.SetTop(glow, at.Y - glow.Height / 2);
                ring.Children.Add(glow);
            }
            ring.Children.Add(dot);
        }
        Canvas.SetLeft(ring, RingX - RingOuter);
        Canvas.SetTop(ring, RingY - RingOuter);
        canvas.Children.Add(ring);
        Key(ring, UIElement.OpacityProperty, (0, 0, false), (Appear, 0, false), (Appear + 0.2, 1, true), (Release, 1, false), (Release + 0.25, 0, true));
        foreach (var axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            Key(ring, new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, axis),
                (0, 0.85, false), (Appear, 0.85, false), (Appear + 0.2, 1, true), (Release, 1, false), (Release + 0.25, 0.85, true));
        Key(glow, UIElement.OpacityProperty, (0, 0, false), (Arrive, 0, false), (Arrive + 0.15, 1, true), (Release, 1, false), (Release + 0.1, 0, true));

        // カーソル（先端が点）。円の中心から狙うアイコンへ動く
        var cursor = new Path
        {
            Data = Geometry.Parse("M0,0 L0,17 L4.5,13 L7.5,19.5 L10.2,18.3 L7.3,12 L12.5,12 Z"),
            Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = new TranslateTransform(RingX, RingY),
        };
        Panel.SetZIndex(cursor, 10);
        canvas.Children.Add(cursor);
        double rad0 = TargetDegrees * Math.PI / 180;
        double toX = RingX + DotRadius * Math.Cos(rad0), toY = RingY + DotRadius * Math.Sin(rad0);
        Key(cursor, new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.XProperty),
            (0, RingX, false), (MoveFrom, RingX, false), (Arrive, toX, true), (Reset, toX, false), (Reset + 0.01, RingX, false));
        Key(cursor, new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.YProperty),
            (0, RingY, false), (MoveFrom, RingY, false), (Arrive, toY, true), (Reset, toY, false), (Reset + 0.01, RingY, false));

        // キーキャップ（左下）。押している間は沈んで強調色
        _cap = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = SettingsUi.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var pressed = new Border { CornerRadius = new CornerRadius(6), Background = SettingsUi.AccentBack, BorderBrush = SettingsUi.Accent, BorderThickness = new Thickness(1.5), Opacity = 0 };
        var face = new Grid();
        face.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = SettingsUi.Fill, BorderBrush = SettingsUi.Strong, BorderThickness = new Thickness(1, 1, 1, 3) });
        face.Children.Add(pressed);
        face.Children.Add(_cap);
        var key = new Border { Child = face, Width = 76, Height = 36, RenderTransform = new TranslateTransform() };
        Canvas.SetLeft(key, 16);
        Canvas.SetTop(key, StageHeight - 36 - 12);
        Panel.SetZIndex(key, 11);
        canvas.Children.Add(key);
        Key(pressed, UIElement.OpacityProperty, (0, 0, false), (Press, 1, false), (Release, 0, false));
        Key(key, new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.YProperty), (0, 0, false), (Press, 2, false), (Release, 0, false));

        var screen = new Border
        {
            Child = canvas, CornerRadius = new CornerRadius(8), Background = SettingsUi.Back, BorderBrush = SettingsUi.Line,
            BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(screen, Strings.HelpStepAim);
        return screen;
    }

    /// <summary>絵の中の窓（題名の帯の色で見分ける）。</summary>
    private static Border Window(double left, double top, double width, double height, Brush bar)
    {
        var body = new DockPanel();
        var title = new Border { Height = 14, Background = bar, CornerRadius = new CornerRadius(5, 5, 0, 0) };
        DockPanel.SetDock(title, Dock.Top);
        body.Children.Add(title);
        body.Children.Add(new Border());
        var window = new Border
        {
            Child = body, Width = width, Height = height, CornerRadius = new CornerRadius(6), Background = SettingsUi.Card,
            BorderBrush = SettingsUi.Strong, BorderThickness = new Thickness(1),
        };
        Canvas.SetLeft(window, left);
        Canvas.SetTop(window, top);
        return window;
    }

    /// <summary>各段の字幕（同じ所に重ね、その段の間だけ見せる）。</summary>
    private Grid BuildCaptions()
    {
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 0), Height = 22 };
        _stepHold = Caption(grid);
        var aim = Caption(grid);
        aim.Text = Strings.HelpStepAim;
        var release = Caption(grid);
        release.Text = Strings.HelpStepRelease;
        Key(_stepHold, UIElement.OpacityProperty, (0, 1, false), (MoveFrom, 0, false));
        Key(aim, UIElement.OpacityProperty, (0, 0, false), (MoveFrom, 1, false), (Release, 0, false));
        Key(release, UIElement.OpacityProperty, (0, 0, false), (Release, 1, false), (Reset, 0, false));
        return grid;
    }

    private static TextBlock Caption(Grid grid)
    {
        var text = new TextBlock { FontSize = 14, Foreground = SettingsUi.Text, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0 };
        grid.Children.Add(text);
        return text;
    }

    /// <summary>小さなタイル（アイコン＋操作＋結果の2語）。</summary>
    private static Border Tile(string glyph, string action, string result, int column)
    {
        var icon = SettingsUi.Icon(glyph, 18);
        icon.Foreground = SettingsUi.Accent;
        icon.Margin = new Thickness(0, 0, 0, 6);
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(icon);
        stack.Children.Add(new TextBlock { Text = action, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = SettingsUi.Text, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        stack.Children.Add(new TextBlock { Text = result, FontSize = 12, Foreground = SettingsUi.Sub, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var tile = SettingsUi.Panel(stack);
        tile.Padding = new Thickness(6, 12, 6, 10);
        tile.Margin = new Thickness(column == 0 ? 0 : 5, 0, column == 3 ? 0 : 5, 0);
        AutomationProperties.SetName(tile, $"{action} {result}");
        return tile;
    }

    /// <summary>1つの値のキーフレーム。ease が true の区間はなめらかに、false は時刻で切り替える。</summary>
    private void Key(DependencyObject target, DependencyProperty property, params (double At, double Value, bool Ease)[] frames) =>
        Key(target, new PropertyPath(property), frames);

    private void Key(DependencyObject target, PropertyPath path, params (double At, double Value, bool Ease)[] frames)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        foreach (var (at, value, ease) in frames)
        {
            var time = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(at));
            animation.KeyFrames.Add(ease
                ? new EasingDoubleKeyFrame(value, time, new QuadraticEase { EasingMode = EasingMode.EaseInOut })
                : new DiscreteDoubleKeyFrame(value, time));
        }
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, path);
        _story.Children.Add(animation);
    }

    internal override void Load(AppSettings settings)
    {
        string key = Strings.KeyCap(settings.Trigger);
        _cap.Text = key;
        _stepHold.Text = Strings.HelpStepHold(key);
    }

    internal override void Shown()
    {
        if (_running) return;
        _running = true;
        _story.Begin(_scene, isControllable: true);
    }

    internal override void Hidden()
    {
        if (!_running) return;
        _running = false;
        _story.Stop(_scene);
    }

    internal override void Closed() => Hidden();
}
