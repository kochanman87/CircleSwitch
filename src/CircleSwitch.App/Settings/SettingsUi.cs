using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// 設定画面の見た目はここだけ。色は全部テーマ（Palette）から取る（2026-11-24 ユーザー指示: ダークとライト）。
/// 部品は3種類（トグル・セグメント・数）と、それを載せる「行」。説明文は付けない。
/// テーマを変えたら Use を呼んでから部品を作り直す（作った部品の色は作った時のまま）。
/// </summary>
internal static class SettingsUi
{
    /// <summary>設定画面の色の組。値の理由: カードと背景の明度差をはっきり付け、文字は背景・カードの両方に対して読める濃さにする。</summary>
    internal sealed class Palette
    {
        internal required bool IsDark { get; init; }
        /// <summary>窓の地・左の項目の地・セグメントのくぼみ。</summary>
        internal required Brush Back { get; init; }
        /// <summary>行・枠の地。</summary>
        internal required Brush Card { get; init; }
        /// <summary>カードの枠線・区切り。</summary>
        internal required Brush Line { get; init; }
        /// <summary>操作部品の枠・スライダーの溝・スクロールのつまみ（線より濃い）。</summary>
        internal required Brush Strong { get; init; }
        /// <summary>ボタン・ドロップダウン・選んだセグメントの地。</summary>
        internal required Brush Fill { get; init; }
        /// <summary>文字を打つ欄の地。</summary>
        internal required Brush Field { get; init; }
        internal required Brush Text { get; init; }
        internal required Brush Sub { get; init; }
        internal required Brush Accent { get; init; }
        internal required Brush AccentBack { get; init; }
        /// <summary>強調色で塗った上の印（トグルのつまみ）。</summary>
        internal required Brush OnAccent { get; init; }
        internal required Brush Hover { get; init; }
        /// <summary>ボタンに乗った時に重ねる薄い影。</summary>
        internal required Brush Shade { get; init; }
        internal required Brush Good { get; init; }
        internal required Brush Warn { get; init; }
        internal required Brush Error { get; init; }
        internal required Brush ErrorBack { get; init; }
    }

    // 2026-11-24 Claude の配色（ユーザー未確認）。ダーク: 背景 #191A1D とカード #2B2E33（＋枠 #41454C）で段差を付ける
    internal static readonly Palette Dark = new()
    {
        IsDark = true,
        Back = Solid(0x19, 0x1A, 0x1D), Card = Solid(0x2B, 0x2E, 0x33), Line = Solid(0x41, 0x45, 0x4C), Strong = Solid(0x5C, 0x61, 0x69),
        Fill = Solid(0x37, 0x3A, 0x40), Field = Solid(0x1F, 0x21, 0x24),
        Text = Solid(0xED, 0xEF, 0xF2), Sub = Solid(0xA9, 0xB0, 0xBA),
        Accent = Solid(0x4C, 0xC9, 0xBB), AccentBack = Solid(0x1A, 0x40, 0x3C), OnAccent = Solid(0x10, 0x1E, 0x1C),
        Hover = Solid(0x34, 0x37, 0x3D), Shade = Faint(0xFF, 0xFF, 0xFF, 0.08),
        Good = Solid(0x7A, 0xD6, 0x9E), Warn = Solid(0xF2, 0xB8, 0x66), Error = Solid(0xFF, 0xA0, 0xA0), ErrorBack = Solid(0x42, 0x24, 0x27),
    };

    // ライト: 背景を少し濃く（#ECEFF3）、枠線も濃く（#D2D9E1）して白いカードと見分ける
    internal static readonly Palette Light = new()
    {
        IsDark = false,
        Back = Solid(0xEC, 0xEF, 0xF3), Card = Solid(0xFF, 0xFF, 0xFF), Line = Solid(0xD2, 0xD9, 0xE1), Strong = Solid(0xA9, 0xB3, 0xBE),
        Fill = Solid(0xFF, 0xFF, 0xFF), Field = Solid(0xFF, 0xFF, 0xFF),
        Text = Solid(0x14, 0x21, 0x31), Sub = Solid(0x4E, 0x5D, 0x6C),
        Accent = Solid(0x0B, 0x6E, 0x69), AccentBack = Solid(0xDC, 0xF2, 0xEF), OnAccent = Solid(0xFF, 0xFF, 0xFF),
        Hover = Solid(0xE0, 0xE6, 0xEC), Shade = Faint(0x0A, 0x14, 0x1E, 0.06),
        Good = Solid(0x1B, 0x6B, 0x3A), Warn = Solid(0x8A, 0x53, 0x00), Error = Solid(0xA1, 0x26, 0x2D), ErrorBack = Solid(0xFC, 0xEB, 0xEC),
    };

    private static Palette _p = Dark;

    /// <summary>今のテーマ。</summary>
    internal static Palette Theme => _p;
    internal static bool IsDark => _p.IsDark;

    internal static Brush Back => _p.Back;
    internal static Brush Card => _p.Card;
    internal static Brush Line => _p.Line;
    internal static Brush Strong => _p.Strong;
    internal static Brush Fill => _p.Fill;
    internal static Brush Field => _p.Field;
    internal static Brush Text => _p.Text;
    internal static Brush Sub => _p.Sub;
    internal static Brush Accent => _p.Accent;
    internal static Brush AccentBack => _p.AccentBack;
    internal static Brush Hover => _p.Hover;
    internal static Brush Good => _p.Good;
    internal static Brush Warn => _p.Warn;
    internal static Brush Error => _p.Error;
    internal static Brush ErrorBack => _p.ErrorBack;

    /// <summary>テーマを決める。System は Windows のアプリのモードを読む（書かない）。部品を作る前に呼ぶ。</summary>
    internal static void Use(UiTheme theme)
    {
        var next = theme switch
        {
            UiTheme.Light => Light,
            UiTheme.System => WindowsUsesLight() ? Light : Dark,
            _ => Dark,
        };
        if (ReferenceEquals(next, _p)) return;
        _p = next;
        _rounded = _toggle = null; // 色を焼き込んだテンプレートは作り直す
        _focus = null;
        _styles = null;
    }

    /// <summary>Windows の「アプリのモード」がライトか。読めなければライト（Windows の初期値）。</summary>
    private static bool WindowsUsesLight()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return true;
        }
    }

    /// <summary>Windows 標準のアイコン字形（新しい Windows は Segoe Fluent Icons、無ければ Segoe MDL2 Assets）。画像は同梱しない。</summary>
    internal static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // 2026-11-24 この PC（Segoe MDL2 Assets）で描いて形を確認した字形
    internal const string GlyphKeyboard = "", GlyphApps = "",
        GlyphSetting = "", GlyphHelp = "", GlyphRefresh = "", GlyphClose = "", GlyphAdd = "",
        GlyphRight = "", GlyphDown = "", GlyphMouse = "";

    // 2026-11-25 この PC（Segoe MDL2 Assets）で描いて形を確認: E84A は「↓abc」の並べ替え、E823 は時計
    internal const string GlyphSortName = "", GlyphRecent = "";

    // 2026-11-25 追加（Segoe MDL2 Assets の字形）: E8E5 ファイルを開く、E921 最小化、E8BB 閉じる（×）、E8AB 入れ替え、E7A7 元に戻す
    internal const string GlyphOpenFile = "", GlyphMinimize = "", GlyphWindowClose = "",
        GlyphSwap = "", GlyphUndo = "";

    /// <summary>設定の「動作（離した時）」の行。指で触る手（Segoe MDL2 Assets の E815。2026-11-28 に候補を描いて選んだ）。</summary>
    internal const string GlyphRelease = "";

    private const double RowMinHeight = 52;

    private static SolidColorBrush Solid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Faint(byte r, byte g, byte b, double opacity)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b)) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private static string Hex(Brush brush) => ((SolidColorBrush)brush).Color.ToString();

    // ---- 文字 ----

    /// <summary>ページの上の大きめの見出し。</summary>
    /// <summary>
    /// 左の項目の上に出す、アプリのアイコン・名前・版（2026-11-28 ユーザー指示: CursorJump の設定画面のように）。
    /// タイトルバーの題名とアイコンは消したまま（2026-11-26 ユーザー指示、Native.HideCaption）。
    /// アイコンは常駐のアイコンと同じ埋め込みの .ico から読む。読めなければ名前と版だけ。
    /// </summary>
    internal static FrameworkElement Brand(string name, string version)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 18) };
        if (AppImage() is { } image)
        {
            var picture = new Image { Source = image, Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            row.Children.Add(picture);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis });
        if (version.Length > 0) words.Children.Add(new TextBlock { Text = version, FontSize = 11, Foreground = Sub });
        row.Children.Add(words);
        AutomationProperties.SetAutomationId(row, "brand");
        AutomationProperties.SetName(row, version.Length > 0 ? $"{name} {version}" : name);
        return row;
    }

    /// <summary>.ico の中から、200% の画面でもぼけない大きさ（64px 以上で最小）の絵。無ければ一番大きい絵。</summary>
    private static System.Windows.Media.Imaging.BitmapSource? AppImage()
    {
        try
        {
            using var stream = typeof(SettingsUi).Assembly.GetManifestResourceStream("CircleSwitch.ico");
            if (stream is null) return null;
            var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            var frames = decoder.Frames.OrderBy(f => f.PixelWidth).ToArray();
            if (frames.Length == 0) return null;
            var frame = frames.FirstOrDefault(f => f.PixelWidth >= 64) ?? frames[^1];
            frame.Freeze();
            return frame;
        }
        catch (Exception e) when (e is System.IO.IOException or NotSupportedException or System.IO.FileFormatException or ArgumentException)
        {
            return null;
        }
    }

    internal static TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 0, 0, 16),
    };

    /// <summary>行の群を分ける小さな灰色の見出し。</summary>
    internal static TextBlock Group(string text) => new()
    {
        Text = text, FontWeight = FontWeights.SemiBold, Foreground = Sub, Margin = new Thickness(2, 18, 0, 6), TextWrapping = TextWrapping.Wrap,
    };


    internal static TextBlock Icon(string glyph, double size = 16) => new()
    {
        Text = glyph, FontFamily = IconFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>詰めた行の左の名前（小さな灰色）。</summary>
    internal static TextBlock Caption(string text) => new()
    {
        Text = text, FontSize = 12, Foreground = Sub, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    };

    // ---- 小さな絵（字形に無い物を自前で描く。18px 前後） ----

    /// <summary>円の上半分か下半分の縁の弧。色は円の縁と同じ物を渡す（上 RingArt.Auto、下 RingArt.Pinned）。</summary>
    internal static FrameworkElement HalfArc(bool upper, Brush brush)
    {
        // 上: 左端から右端へ上側を回る。下: 下側を回る
        double y = upper ? 13 : 5;
        var figure = new PathFigure { StartPoint = new Point(2, y) };
        figure.Segments.Add(new ArcSegment(new Point(16, y), new Size(7, 7), 0, false, upper ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true));
        return Drawn(new PathGeometry([figure]), brush, 2.6, 18, 18);
    }

    /// <summary>円の大きさの印（太い輪）。</summary>
    internal static FrameworkElement RingIcon(Brush brush) => Drawn(new EllipseGeometry(new Point(9, 9), 6.5, 6.5), brush, 3, 18, 18);

    /// <summary>中央の大きさの印（細い丸の中に点）。</summary>
    internal static FrameworkElement CentreIcon(Brush brush)
    {
        // 外の丸は線だけ、中の点は塗る
        var both = new Grid { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(Drawn(new EllipseGeometry(new Point(9, 9), 7, 7), brush, 1.3, 18, 18));
        both.Children.Add(new System.Windows.Shapes.Path { Data = new EllipseGeometry(new Point(9, 9), 2.4, 2.4), Fill = brush });
        return both;
    }

    /// <summary>
    /// 仕切りの入った下半円の帯（下の枠の幅の切り替え用）。parts 個に分ける。
    /// 色はボタンの文字色に合わせる（選んだ項目は強調色になる）。
    /// </summary>
    internal static FrameworkElement DividedHalf(int parts)
    {
        const double cx = 11, cy = 3, outer = 9, inner = 4.5;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(cx - outer, cy), false, true);
            g.ArcTo(new Point(cx + outer, cy), new Size(outer, outer), 0, false, SweepDirection.Counterclockwise, true, false);
            g.LineTo(new Point(cx + inner, cy), true, false);
            g.ArcTo(new Point(cx - inner, cy), new Size(inner, inner), 0, false, SweepDirection.Clockwise, true, false);
            for (int i = 1; i < parts; i++)
            {
                double a = Math.PI * i / parts;
                g.BeginFigure(new Point(cx - inner * Math.Cos(a), cy + inner * Math.Sin(a)), false, false);
                g.LineTo(new Point(cx - outer * Math.Cos(a), cy + outer * Math.Sin(a)), true, false);
            }
        }
        geometry.Freeze();
        var shape = new System.Windows.Shapes.Path
        {
            Data = geometry, StrokeThickness = 1.3, Width = 22, Height = 14, VerticalAlignment = VerticalAlignment.Center,
            StrokeLineJoin = PenLineJoin.Round, SnapsToDevicePixels = false,
        };
        shape.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
            new Binding(nameof(Control.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
        return shape;
    }

    private static FrameworkElement Drawn(Geometry geometry, Brush brush, double thickness, double width, double height) =>
        new System.Windows.Shapes.Path
        {
            Data = geometry, Stroke = brush, StrokeThickness = thickness, Width = width, Height = height,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center,
        };

    // ---- 枠 ----

    /// <summary>角丸の白い枠。行や一覧を載せる。</summary>
    internal static Border Panel(UIElement child) => new()
    {
        Child = child, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12), Background = Card,
    };

    /// <summary>
    /// 1枚のカードに、名前と操作の行を区切り線で並べる（全般のページ。2026-11-25 ユーザー承認の構成）。
    /// 操作の読み上げ名は名前と同じにする。
    /// </summary>
    internal static Border CardRows(params (string Name, FrameworkElement Control)[] rows)
    {
        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) stack.Children.Add(Separator());
            stack.Children.Add(CardRow(new TextBlock { Text = rows[i].Name }, rows[i].Control, rows[i].Name));
        }
        var card = Panel(stack);
        card.Padding = new Thickness(16, 0, 14, 0);
        return card;
    }

    /// <summary>カードの中の1行（区切り線なし）。左に名前（か名前の代わりの物）、右に操作。</summary>
    internal static Grid CardRow(FrameworkElement left, FrameworkElement control, string name)
    {
        if (left is TextBlock words)
        {
            words.Foreground = Text;
            words.TextWrapping = TextWrapping.Wrap;
        }
        left.VerticalAlignment = VerticalAlignment.Center;
        left.Margin = new Thickness(0, 0, 16, 0);
        control.VerticalAlignment = VerticalAlignment.Center;
        if (string.IsNullOrEmpty(AutomationProperties.GetName(control))) AutomationProperties.SetName(control, name);
        var grid = new Grid { MinHeight = RowMinHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(control, 1);
        grid.Children.Add(left);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>カードの中の行の区切り線。</summary>
    internal static Border Separator() => new() { Height = 1, Background = Line };

    // ---- ボタン ----

    internal static Button Button(string text, string id, Action click)
    {
        var button = new Button
        {
            Content = text, Padding = new Thickness(12, 5, 12, 5), MinHeight = 30, Foreground = Text,
            Background = Fill, BorderBrush = Line, BorderThickness = new Thickness(1), Template = Rounded(),
            FocusVisualStyle = FocusRing(),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>アイコンだけのボタン。文字が無いので、読み上げ名と吹き出しを必ず付ける。</summary>
    internal static Button IconButton(string glyph, string name, string id, Action click, double size = 30)
    {
        var button = Button("", id, click);
        button.Content = Icon(glyph, size * 0.45);
        button.Width = button.Height = size;
        button.MinHeight = 0;
        button.Padding = new Thickness(0);
        button.Background = Brushes.Transparent;
        button.BorderBrush = Brushes.Transparent;
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>アイコン＋文字のボタン（「＋ 追加」など）。</summary>
    internal static Button IconTextButton(string glyph, string text, string id, Action click)
    {
        var button = Button("", id, click);
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icon(glyph, 12);
        icon.Margin = new Thickness(0, 0, 8, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        button.Content = content;
        AutomationProperties.SetName(button, text);
        return button;
    }

    /// <summary>一覧の1行など、選ばれている物が分かるボタン。</summary>
    internal static Button Choice(object content, string id, Action click)
    {
        var button = new Button
        {
            Content = content, Padding = new Thickness(10, 6, 10, 6), Template = Rounded(), BorderThickness = new Thickness(1),
            FocusVisualStyle = FocusRing(),
            HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        SetChosen(button, false);
        return button;
    }

    internal static void SetChosen(Button button, bool chosen)
    {
        button.Background = chosen ? AccentBack : Brushes.Transparent;
        button.BorderBrush = chosen ? Accent : Brushes.Transparent;
        button.Foreground = chosen ? Accent : Text;
        // 色だけに頼らない。読み上げにも伝える
        AutomationProperties.SetItemStatus(button, chosen ? Strings.InUse : "");
    }

    /// <summary>左の項目（アイコン＋名前）。選ばれている物は薄い背景と左の短い線で示す。</summary>
    internal sealed class NavButton : Button
    {
        private readonly Border _bar;

        internal NavButton(string glyph, string text, string id, Action click)
        {
            _bar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = Accent, VerticalAlignment = VerticalAlignment.Center };
            var icon = Icon(glyph);
            icon.Width = 20;
            icon.Margin = new Thickness(9, 0, 12, 0);
            var words = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(_bar);
            content.Children.Add(icon);
            content.Children.Add(words);
            Content = content;
            Template = Rounded();
            FocusVisualStyle = FocusRing();
            Padding = new Thickness(0, 9, 8, 9);
            Margin = new Thickness(0, 0, 0, 2);
            Foreground = Text;
            BorderThickness = new Thickness(0);
            HorizontalContentAlignment = HorizontalAlignment.Left;
            VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(this, id);
            AutomationProperties.SetName(this, text);
            Click += (_, _) => click();
            Chosen = false;
        }

        internal bool Chosen
        {
            set
            {
                Background = value ? Hover : Brushes.Transparent;
                _bar.Visibility = value ? Visibility.Visible : Visibility.Hidden;
                FontWeight = value ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(this, value ? Strings.InUse : "");
            }
        }
    }

    // ---- 操作の部品 ----

    internal static ComboBox Combo(string id, double width, Action<int> changed, params string[] items)
    {
        // 見た目は Styles() の ComboBox（窓の資源から自動で当たる。開いた一覧も同じテーマ）
        var combo = new ComboBox { MinWidth = width, MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = FocusRing() };
        foreach (var item in items) combo.Items.Add(item);
        AutomationProperties.SetAutomationId(combo, id);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) changed(combo.SelectedIndex);
        };
        return combo;
    }

    /// <summary>
    /// オン/オフ（Windows 11 風のスイッチ。左に「オン/オフ」の文字）。
    /// 保存は Click だけ（利用者の操作。コードで IsChecked を変えても来ない）。
    /// </summary>
    internal static CheckBox Toggle(string id, Action<bool> clicked)
    {
        var toggle = new CheckBox { Template = ToggleTemplate(), Foreground = Text, Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = FocusRing() };
        AutomationProperties.SetAutomationId(toggle, id);
        void Word() => toggle.Content = toggle.IsChecked == true ? Strings.On : Strings.Off;
        toggle.Checked += (_, _) => Word();
        toggle.Unchecked += (_, _) => Word();
        Word();
        toggle.Click += (_, _) => clicked(toggle.IsChecked == true);
        return toggle;
    }

    /// <summary>2〜3択の横並びの切り替え。</summary>
    internal sealed class Segments : Border
    {
        private readonly Button[] _items;

        internal Segments(string id, Action<int> chosen, params string[] items)
            : this(id, chosen, Array.ConvertAll(items, text => ((object)text, (string?)null)))
        {
        }

        /// <summary>アイコンだけの切り替え。文字が無いので、各項目に読み上げ名と吹き出しを付ける。</summary>
        internal Segments(string id, Action<int> chosen, params (FrameworkElement Icon, string Name)[] items)
            : this(id, chosen, Array.ConvertAll(items, item => ((object)item.Icon, (string?)item.Name)))
        {
        }

        private Segments(string id, Action<int> chosen, (object Content, string? Name)[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            _items = new Button[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                int index = i;
                bool icon = items[i].Name is not null;
                var button = new Button
                {
                    Content = items[i].Content, Template = Rounded(), Padding = icon ? new Thickness(8, 3, 8, 3) : new Thickness(12, 4, 12, 4),
                    MinHeight = 26, FocusVisualStyle = FocusRing(),
                    BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                };
                if (items[i].Name is { } name)
                {
                    button.ToolTip = name;
                    AutomationProperties.SetName(button, name);
                }
                AutomationProperties.SetAutomationId(button, id + "-" + i);
                button.Click += (_, _) => chosen(index);
                row.Children.Add(button);
                _items[i] = button;
            }
            Child = row;
            Background = Back;
            BorderBrush = Line;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(6);
            Padding = new Thickness(2);
            AutomationProperties.SetAutomationId(this, id);
            Choose(-1);
        }

        /// <summary>表示だけ。保存しない。</summary>
        internal void Choose(int index)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                bool on = i == index;
                _items[i].Background = on ? Fill : Brushes.Transparent;
                _items[i].Foreground = on ? Accent : Sub;
                _items[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(_items[i], on ? Strings.InUse : "");
            }
        }
    }

    // ---- テンプレート ----

    private static ControlTemplate? _rounded, _toggle;
    private static Style? _focus;
    private static string? _styles;

    /// <summary>角丸のボタン。上に乗ると少し濃くする。</summary>
    private static ControlTemplate Rounded()
    {
        if (_rounded is not null) return _rounded;
        var border = new FrameworkElementFactory(typeof(Border), "Frame");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetBinding(Border.BackgroundProperty, Of(nameof(Control.Background)));
        border.SetBinding(Border.BorderBrushProperty, Of(nameof(Control.BorderBrush)));
        border.SetBinding(Border.BorderThicknessProperty, Of(nameof(Control.BorderThickness)));
        border.SetBinding(Border.PaddingProperty, Of(nameof(Control.Padding)));

        var shade = new FrameworkElementFactory(typeof(Border), "Shade");
        shade.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        shade.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        shade.SetValue(UIElement.IsHitTestVisibleProperty, false);

        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetBinding(FrameworkElement.HorizontalAlignmentProperty, Of(nameof(Control.HorizontalContentAlignment)));
        content.SetBinding(FrameworkElement.VerticalAlignmentProperty, Of(nameof(Control.VerticalContentAlignment)));
        border.AppendChild(content);

        var root = new FrameworkElementFactory(typeof(Grid));
        root.AppendChild(border);
        root.AppendChild(shade);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, _p.Shade, "Shade"));
        template.Triggers.Add(over);
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "Frame"));
        template.Triggers.Add(off);
        template.Seal();
        return _rounded = template;

        static Binding Of(string path) => new(path) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) };
    }

    private const string XamlNs = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private static ControlTemplate ToggleTemplate() => _toggle ??= (ControlTemplate)XamlReader.Parse($"""
        <ControlTemplate TargetType="CheckBox" {XamlNs}>
          <StackPanel Orientation="Horizontal" Background="Transparent">
            <ContentPresenter VerticalAlignment="Center" Margin="0,0,12,0"/>
            <Grid Width="40" Height="20" VerticalAlignment="Center">
              <Border x:Name="Track" CornerRadius="10" BorderThickness="1" BorderBrush="{Hex(Sub)}" Background="Transparent"/>
              <Ellipse x:Name="Knob" Width="12" Height="12" Fill="{Hex(Sub)}" HorizontalAlignment="Left" Margin="4,0,0,0"/>
            </Grid>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="{Hex(Accent)}"/>
              <Setter TargetName="Track" Property="BorderBrush" Value="{Hex(Accent)}"/>
              <Setter TargetName="Knob" Property="Fill" Value="{Hex(_p.OnAccent)}"/>
              <Setter TargetName="Knob" Property="HorizontalAlignment" Value="Right"/>
              <Setter TargetName="Knob" Property="Margin" Value="0,0,4,0"/>
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="Knob" Property="Width" Value="14"/>
              <Setter TargetName="Knob" Property="Height" Value="14"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    /// <summary>キーで選んでいる印（強調色の枠）。標準の黒い点線はダークで見えないため。</summary>
    internal static Style FocusRing() => _focus ??= (Style)XamlReader.Parse($"""
        <Style {XamlNs}>
          <Setter Property="Control.Template">
            <Setter.Value>
              <ControlTemplate>
                <Rectangle Margin="-2" RadiusX="6" RadiusY="6" Stroke="{Hex(Accent)}" StrokeThickness="2" SnapsToDevicePixels="True"/>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);

    /// <summary>
    /// 窓に置く資源（標準部品のテーマ）。ドロップダウンと開いた一覧・スクロールバー・文字の欄・吹き出し・一覧（ListBox）。
    /// 標準の見た目は白地・固定色なので、ダークで白く浮かないよう形ごと差し替える。窓ごとに新しく作って渡す。
    /// </summary>
    internal static ResourceDictionary Styles() => (ResourceDictionary)XamlReader.Parse(_styles ??= StylesXaml());

    private const string L = "{", R = "}";

    private static string StylesXaml() => $"""
        <ResourceDictionary {XamlNs}>
          <ControlTemplate x:Key="Blank" TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>

          <ControlTemplate x:Key="ThumbBar" TargetType="Thumb">
            <Border x:Name="Bar" CornerRadius="3" Background="{Hex(Strong)}" Margin="2"/>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bar" Property="Background" Value="{Hex(Sub)}"/></Trigger>
              <Trigger Property="IsDragging" Value="True"><Setter TargetName="Bar" Property="Background" Value="{Hex(Sub)}"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>

          <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="10"/>
            <Setter Property="MinWidth" Value="10"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ScrollBar">
                  <Grid Background="Transparent">
                    <Track x:Name="PART_Track" IsDirectionReversed="True">
                      <Track.DecreaseRepeatButton><RepeatButton Command="{L}x:Static ScrollBar.PageUpCommand{R}" Template="{L}StaticResource Blank{R}" Focusable="False"/></Track.DecreaseRepeatButton>
                      <Track.IncreaseRepeatButton><RepeatButton Command="{L}x:Static ScrollBar.PageDownCommand{R}" Template="{L}StaticResource Blank{R}" Focusable="False"/></Track.IncreaseRepeatButton>
                      <Track.Thumb><Thumb x:Name="Knob" Template="{L}StaticResource ThumbBar{R}"/></Track.Thumb>
                    </Track>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="Maximum" Value="0"><Setter TargetName="Knob" Property="Visibility" Value="Hidden"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
            <Style.Triggers>
              <Trigger Property="Orientation" Value="Horizontal">
                <Setter Property="Width" Value="Auto"/>
                <Setter Property="MinWidth" Value="0"/>
                <Setter Property="Height" Value="10"/>
                <Setter Property="MinHeight" Value="10"/>
                <Setter Property="Template">
                  <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                      <Grid Background="Transparent">
                        <Track x:Name="PART_Track">
                          <Track.DecreaseRepeatButton><RepeatButton Command="{L}x:Static ScrollBar.PageLeftCommand{R}" Template="{L}StaticResource Blank{R}" Focusable="False"/></Track.DecreaseRepeatButton>
                          <Track.IncreaseRepeatButton><RepeatButton Command="{L}x:Static ScrollBar.PageRightCommand{R}" Template="{L}StaticResource Blank{R}" Focusable="False"/></Track.IncreaseRepeatButton>
                          <Track.Thumb><Thumb Template="{L}StaticResource ThumbBar{R}"/></Track.Thumb>
                        </Track>
                      </Grid>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
              </Trigger>
            </Style.Triggers>
          </Style>

          <Style TargetType="ComboBox">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Background" Value="{Hex(Fill)}"/>
            <Setter Property="BorderBrush" Value="{Hex(Line)}"/>
            <Setter Property="SnapsToDevicePixels" Value="True"/>
            <Setter Property="ScrollViewer.HorizontalScrollBarVisibility" Value="Disabled"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBox">
                  <Grid>
                    <ToggleButton Focusable="False" ClickMode="Press"
                        IsChecked="{L}Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={L}RelativeSource TemplatedParent{R}{R}">
                      <ToggleButton.Template>
                        <ControlTemplate TargetType="ToggleButton">
                          <Border x:Name="Box" CornerRadius="5" BorderThickness="1" Background="{Hex(Fill)}" BorderBrush="{Hex(Line)}">
                            <TextBlock Text="{GlyphDown}" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="10" Foreground="{Hex(Sub)}"
                                HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,11,0"/>
                          </Border>
                          <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Box" Property="Background" Value="{Hex(Hover)}"/></Trigger>
                            <Trigger Property="IsChecked" Value="True"><Setter TargetName="Box" Property="BorderBrush" Value="{Hex(Accent)}"/></Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter IsHitTestVisible="False" Margin="11,0,32,0" VerticalAlignment="Center" HorizontalAlignment="Left"
                        Content="{L}TemplateBinding SelectionBoxItem{R}" ContentTemplate="{L}TemplateBinding SelectionBoxItemTemplate{R}"
                        ContentTemplateSelector="{L}TemplateBinding ItemTemplateSelector{R}"/>
                    <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" Focusable="False" PopupAnimation="Fade"
                        IsOpen="{L}Binding IsDropDownOpen, RelativeSource={L}RelativeSource TemplatedParent{R}{R}">
                      <Border Background="{Hex(Card)}" BorderBrush="{Hex(Strong)}" BorderThickness="1" CornerRadius="6" Padding="3" Margin="0,3,0,0"
                          MinWidth="{L}Binding ActualWidth, RelativeSource={L}RelativeSource TemplatedParent{R}{R}"
                          MaxHeight="{L}TemplateBinding MaxDropDownHeight{R}">
                        <ScrollViewer SnapsToDevicePixels="True">
                          <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                        </ScrollViewer>
                      </Border>
                    </Popup>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>

          <Style TargetType="ComboBoxItem">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBoxItem">
                  <Border x:Name="Item" CornerRadius="4" Padding="9,6" Background="Transparent">
                    <ContentPresenter/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsSelected" Value="True">
                      <Setter TargetName="Item" Property="Background" Value="{Hex(AccentBack)}"/>
                      <Setter Property="Foreground" Value="{Hex(Accent)}"/>
                    </Trigger>
                    <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="Item" Property="Background" Value="{Hex(Hover)}"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>

          <Style TargetType="TextBox">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Background" Value="{Hex(Field)}"/>
            <Setter Property="BorderBrush" Value="{Hex(Line)}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="CaretBrush" Value="{Hex(Text)}"/>
            <Setter Property="SelectionBrush" Value="{Hex(Accent)}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="TextBox">
                  <Border x:Name="Frame" CornerRadius="4" Background="{L}TemplateBinding Background{R}"
                      BorderBrush="{L}TemplateBinding BorderBrush{R}" BorderThickness="{L}TemplateBinding BorderThickness{R}">
                    <ScrollViewer x:Name="PART_ContentHost" Margin="{L}TemplateBinding Padding{R}" Focusable="False"
                        HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Hidden"
                        VerticalAlignment="{L}TemplateBinding VerticalContentAlignment{R}"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Frame" Property="BorderBrush" Value="{Hex(Accent)}"/></Trigger>
                    <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>

          <Style TargetType="ToolTip">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ToolTip">
                  <Border Background="{Hex(Card)}" BorderBrush="{Hex(Strong)}" BorderThickness="1" CornerRadius="4" Padding="8,4">
                    <ContentPresenter/>
                  </Border>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>

          <Style TargetType="ListBox">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Background" Value="{Hex(Card)}"/>
            <Setter Property="BorderBrush" Value="{Hex(Line)}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ListBox">
                  <Border CornerRadius="6" Padding="3" Background="{L}TemplateBinding Background{R}"
                      BorderBrush="{L}TemplateBinding BorderBrush{R}" BorderThickness="1">
                    <ScrollViewer Focusable="False"><ItemsPresenter/></ScrollViewer>
                  </Border>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>

          <Style TargetType="ListBoxItem">
            <Setter Property="Foreground" Value="{Hex(Text)}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ListBoxItem">
                  <Border x:Name="Item" CornerRadius="4" Padding="8,5" Margin="0,0,0,1" Background="Transparent">
                    <ContentPresenter/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Item" Property="Background" Value="{Hex(Hover)}"/></Trigger>
                    <Trigger Property="IsSelected" Value="True">
                      <Setter TargetName="Item" Property="Background" Value="{Hex(AccentBack)}"/>
                      <Setter Property="Foreground" Value="{Hex(Accent)}"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """;
}
