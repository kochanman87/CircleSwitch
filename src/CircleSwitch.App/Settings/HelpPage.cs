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
/// 「離した時: 残す」の時は ①押す → ②円 → ③離しても円は残る → ④アイコンへ動いて光る → ⑤クリックで円が消えて後ろの窓が前へ
/// （2026-11-28 ユーザー指示: 今の設定どおりに見せる）。設定が変わったら動きを組み直す（Load）。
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

    /// <summary>
    /// 「残す」の時の1周（秒）。①0.6 で押す ②1.2 で円 ③2.0 で離す（円は残る）④2.6〜3.4 でアイコンへ、3.4 で光る
    /// ⑤4.2 でクリック、6.2 で元へ、6.6 で次の周。2026-11-28 の初期値。上と同じく1段を約1秒とし、離す段を足した。
    /// </summary>
    private const double KeptUp = 2.0, KeptMoveFrom = 2.6, KeptArrive = 3.4, KeptClick = 4.2, KeptReset = 6.2, KeptLoop = 6.6;

    /// <summary>
    /// 「2回押し」の時（2026-12-08 ユーザー指示）。0.6 で押して 0.2 秒で離し、1.0 で2回目を押す（その時に円）。
    /// その後は長押しと同じで「離した時」に従う（2026-12-09）。押す間隔は目で2回と分かる長さで、実機の判定の時間とは無関係。
    /// </summary>
    private const double TapLength = 0.2, SecondPress = 1.0;

    /// <summary>アニメーションの流れ。設定の「開き方」（2回押しか）と「離した時」（残すか）で決まる。</summary>
    private readonly record struct Motion(bool Twice, bool Kept);

    private FrameworkElement _scene = null!;
    private Storyboard _story = null!;
    private TextBlock _cap = null!, _stepHold = null!, _stepAim = null!, _stepRelease = null!, _stepKept = null!, _stepClick = null!;
    private FrameworkElement _front = null!, _ring = null!, _glow = null!, _cursor = null!, _pressed = null!, _key = null!, _ripple = null!;
    private Point _target;
    private bool _running;

    /// <summary>今組んである動き。null はまだ組んでいない。</summary>
    private Motion? _motion;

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

        page.Children.Add(SettingsUi.Group(Strings.HelpSeeAlso));
        page.Children.Add(BuildCursorJump());
        return page;
    }

    // 2026-11-28 ユーザー指示: ヘルプの一番下に CursorJump の案内。ボタンは2つとも普通のグレー（2026-11-29 ユーザー指示）。
    // URL は CursorJump の CLAUDE.md で公開してよいとされている物だけ（リポジトリと BOOTH の商品）
    private const string CursorJumpGitHub = "https://github.com/kochanman87/CursorJump";
    private const string CursorJumpBooth = "https://kochanman87.booth.pm/items/8344258";

    /// <summary>「CursorJump　同じ作者のアプリ」と、BOOTH・GitHub を開くボタンの1枚のカード。</summary>
    private Border BuildCursorJump()
    {
        var words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var icon = SettingsUi.Icon(SettingsUi.GlyphMouse, 16);
        icon.Foreground = SettingsUi.Text;
        icon.Margin = new Thickness(0, 0, 12, 0);
        words.Children.Add(icon);
        words.Children.Add(new TextBlock { Text = "CursorJump", FontWeight = FontWeights.SemiBold, Foreground = SettingsUi.Text, VerticalAlignment = VerticalAlignment.Center });
        words.Children.Add(new TextBlock { Text = Strings.HelpSameAuthor, FontSize = 12, Foreground = SettingsUi.Sub, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        var booth = SettingsUi.Button(Strings.HelpOpenBooth, "cursorJumpBooth", () => OpenUrl(CursorJumpBooth));
        var github = SettingsUi.Button(Strings.HelpOpenGitHub, "cursorJumpGitHub", () => OpenUrl(CursorJumpGitHub));
        booth.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(github); // 左に GitHub、右に BOOTH（2026-11-29 ユーザー指示）
        buttons.Children.Add(booth);

        var card = SettingsUi.Panel(SettingsUi.CardRow(words, buttons, "CursorJump"));
        card.Padding = new Thickness(16, 0, 14, 0);
        AutomationProperties.SetAutomationId(card, "cursorJump");
        return card;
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
        _front = front;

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
        _ring = ring;
        _glow = glow;

        // カーソル（先端が点）。円の中心から狙うアイコンへ動く
        var cursor = new Path
        {
            Data = Geometry.Parse("M0,0 L0,17 L4.5,13 L7.5,19.5 L10.2,18.3 L7.3,12 L12.5,12 Z"),
            Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = new TranslateTransform(RingX, RingY),
        };
        Panel.SetZIndex(cursor, 10);
        canvas.Children.Add(cursor);
        _cursor = cursor;
        double rad0 = TargetDegrees * Math.PI / 180;
        _target = new Point(RingX + DotRadius * Math.Cos(rad0), RingY + DotRadius * Math.Sin(rad0));

        // クリックの波紋（「残す」の時だけ動かす）。狙うアイコンの所で広がって消える
        const double RippleSize = 34;
        var ripple = new Ellipse
        {
            Width = RippleSize, Height = RippleSize, Stroke = SettingsUi.Accent, StrokeThickness = 2, Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1), IsHitTestVisible = false,
        };
        Canvas.SetLeft(ripple, _target.X - RippleSize / 2);
        Canvas.SetTop(ripple, _target.Y - RippleSize / 2);
        Panel.SetZIndex(ripple, 9);
        canvas.Children.Add(ripple);
        _ripple = ripple;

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
        _pressed = pressed;
        _key = key;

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
        _stepAim = Caption(grid);
        _stepAim.Text = Strings.HelpStepAim;
        _stepRelease = Caption(grid);
        _stepRelease.Text = Strings.HelpStepRelease;
        _stepKept = Caption(grid);
        _stepKept.Text = Strings.HelpStepKept;
        _stepClick = Caption(grid);
        _stepClick.Text = Strings.HelpStepClick;
        return grid;
    }

    /// <summary>動きを組む。使わない部品は見えないままにする（字幕・波紋は初めから透明）。</summary>
    private void Animate(Motion motion)
    {
        bool kept = motion.Kept, twice = motion.Twice;
        _story.Children.Clear();
        var x = new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.XProperty);
        var y = new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, TranslateTransform.YProperty);
        var scales = new[]
        {
            new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, ScaleTransform.ScaleXProperty),
            new PropertyPath("(0).(1)", UIElement.RenderTransformProperty, ScaleTransform.ScaleYProperty),
        };

        // キーを離す時刻・円が消える時刻（離す、または、クリック）・アイコンへ動く時刻・元へ戻す時刻
        // 2回押しで残す時は2回目をすぐ離す。閉じる時は2回目を押したまま狙って離す（長押しと同じ）
        double up = kept ? (twice ? SecondPress + TapLength : KeptUp) : Release, close = kept ? KeptClick : Release;
        double moveFrom = kept ? KeptMoveFrom : MoveFrom, arrive = kept ? KeptArrive : Arrive, reset = kept ? KeptReset : Reset;
        double appear = twice ? SecondPress : Appear;
        _story.Duration = TimeSpan.FromSeconds(kept ? KeptLoop : Loop);

        if (twice)
        {
            Key(_pressed, UIElement.OpacityProperty, (0, 0, false), (Press, 1, false), (Press + TapLength, 0, false), (SecondPress, 1, false), (up, 0, false));
            Key(_key, y, (0, 0, false), (Press, 2, false), (Press + TapLength, 0, false), (SecondPress, 2, false), (up, 0, false));
        }
        else
        {
            Key(_pressed, UIElement.OpacityProperty, (0, 0, false), (Press, 1, false), (up, 0, false));
            Key(_key, y, (0, 0, false), (Press, 2, false), (up, 0, false));
        }

        Key(_ring, UIElement.OpacityProperty, (0, 0, false), (appear, 0, false), (appear + 0.2, 1, true), (close, 1, false), (close + 0.25, 0, true));
        foreach (var scale in scales)
            Key(_ring, scale, (0, 0.85, false), (appear, 0.85, false), (appear + 0.2, 1, true), (close, 1, false), (close + 0.25, 0.85, true));
        Key(_glow, UIElement.OpacityProperty, (0, 0, false), (arrive, 0, false), (arrive + 0.15, 1, true), (close, 1, false), (close + 0.1, 0, true));
        Key(_front, UIElement.OpacityProperty, (0, 0, false), (close + 0.1, 0, false), (close + 0.3, 1, true), (reset - 0.3, 1, false), (reset, 0, true));

        Key(_cursor, x, (0, RingX, false), (moveFrom, RingX, false), (arrive, _target.X, true), (reset, _target.X, false), (reset + 0.01, RingX, false));
        Key(_cursor, y, (0, RingY, false), (moveFrom, RingY, false), (arrive, _target.Y, true), (reset, _target.Y, false), (reset + 0.01, RingY, false));

        if (kept)
        {
            Key(_ripple, UIElement.OpacityProperty, (0, 0, false), (close, 1, false), (close + 0.45, 0, true));
            foreach (var scale in scales)
                Key(_ripple, scale, (0, 0.4, false), (close, 0.4, false), (close + 0.45, 1.5, true));
            Key(_stepHold, UIElement.OpacityProperty, (0, 1, false), (up, 0, false));
            Key(_stepKept, UIElement.OpacityProperty, (0, 0, false), (up, 1, false), (arrive, 0, false));
            Key(_stepClick, UIElement.OpacityProperty, (0, 0, false), (arrive, 1, false), (reset, 0, false));
        }
        else
        {
            Key(_stepHold, UIElement.OpacityProperty, (0, 1, false), (moveFrom, 0, false));
            Key(_stepAim, UIElement.OpacityProperty, (0, 0, false), (moveFrom, 1, false), (Release, 0, false));
            Key(_stepRelease, UIElement.OpacityProperty, (0, 0, false), (Release, 1, false), (reset, 0, false));
        }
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
        _stepHold.Text = settings.KeyOpen switch
        {
            KeyOpen.DoublePress => Strings.HelpStepTwice(key),
            KeyOpen.Both => Strings.HelpStepHoldOrTwice(key),
            _ => Strings.HelpStepHold(key),
        };
        // 「両方」は長押しの流れで見せる（字幕で2回押しもできると伝える）
        var motion = new Motion(Twice: settings.KeyOpen == KeyOpen.DoublePress, Kept: settings.KeepOpen);
        if (_motion == motion) return;
        // 動いている間は中身を変えられないので、止めて組み直し、見えていれば最初から流す
        bool running = _running;
        if (running) _story.Stop(_scene);
        _motion = motion;
        Animate(motion);
        if (running) _story.Begin(_scene, isControllable: true);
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
