using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>
/// アプリ設定: 上から「起動の2行」「円の絵と表（枠の数・大きさ・下の枠の幅・同じアプリの窓）」「起動中のアプリの一覧」の3枚のカード。
/// 2026-11-25 ユーザー承認（HTML の試作で確認）で、旧「起動」と旧「円」を1ページにした。
/// 絵の上半分は、本体（SwitcherController.PeekRing）が本物の円と同じ割り当てで計算した並びの写しで描く。
/// 枠の数は本物と同じく設定した最大数（起動中が少なくても空きの○で埋める。2026-11-25「案 A」）。
/// 上の枠が絡むドラッグ（上どうし・上と下の間）は本体に頼む（MoveInRing。2026-11-25 ユーザー要望）。
/// 下半分は枠を選んで一覧から登録する。外すのは、選んだ登録済みの枠に出る「×」。登録済みのアプリは一覧の項目を薄くして示す。
/// </summary>
internal sealed class AppPage(SettingsContext context) : SettingsPage(context)
{
    /// <summary>
    /// 円の絵の一辺 = 大きさ100%の時の直径 × 大きさ（%）＋ 余白。ただし円の列に収まらなければ絵を縮める。
    /// 2026-11-25: 枠を最大（160%）で固定すると、100% の時に円の周りの余白が大きすぎた（ユーザー指摘「余白が美しくない」）。
    /// 2026-11-26: 大きさで表が動く・横並び⇔縦積みが切り替わり続ける（ユーザー報告）→ 表は位置を固定し、円だけ伸縮させる。
    /// </summary>
    private const double DiameterAt100 = 250, DiagramPad = 8;

    /// <summary>円の列と右の表の間。</summary>
    private const double CircleGap = 22;

    private Grid _circleBox = null!;
    private FrameworkElement _table = null!;
    private Border _circleCard = null!;
    private ColumnDefinition _circleColumn = null!;

    /// <summary>登録済みのアプリの項目の濃さ。</summary>
    private const double PinnedOpacity = 0.45;

    /// <summary>表の左の名前の最小の幅、− ＋ の欄の数の幅（4つとも同じにして列を揃える）。</summary>
    private const double CaptionWidth = 96, StepBoxWidth = 48;

    /// <summary>起動の行の高さ・アイコンの列・名前の列。</summary>
    private const double OpenRowHeight = 52, OpenIconColumn = 34, OpenLabelColumn = 96;

    /// <summary>開き方のプルダウンの、字以外の幅（左右の余白と ▼）。見込みの値（2026-12-09）。</summary>
    private const double OpenComboChrome = 44;

    /// <summary>マウスの2行目（戻る・進む）。見出しが無いので詰める。</summary>
    private const double SideRowHeight = 44;

    /// <summary>起動中アプリの項目をドラッグする時の印（中身は一覧の番号）。</summary>
    private const string RunningFormat = "CircleSwitch.RunningApp";

    private static readonly TriggerKey[] Keys = Enum.GetValues<TriggerKey>();

    /// <summary>呼び出しキーでの開き方（2026-12-08）。並びは「秒長押し／2回押し／秒長押しか2回押し」。</summary>
    private static readonly KeyOpen[] Opens = [KeyOpen.Hold, KeyOpen.DoublePress, KeyOpen.Both];

    /// <summary>ホイールの開き方は「使わない／使う（ダブルクリック）」の2択。長押しは廃止。
    /// 「使わない」を左にして、下の戻る・進むの行とそろえる（2026-11-26 ユーザー指示）。</summary>
    private static readonly WheelOpen[] Modes = [WheelOpen.Off, WheelOpen.DoubleClick];

    /// <summary>戻る・進むボタンの長押し（2026-11-26）。並びは「使わない／戻る／進む」。</summary>
    private static readonly SideButton[] Sides = [SideButton.Off, SideButton.Back, SideButton.Forward];

    private static readonly BranchSort[] Sorts = [BranchSort.Name, BranchSort.Recent];
    private static readonly BottomAngleMode[] Angles = [BottomAngleMode.Fixed, BottomAngleMode.Auto];

    private sealed record Row(Button Button, RegisteredApp App);

    private AppSettings? _settings;
    private BottomLayout _layout = BottomLayout.Default;

    /// <summary>選んでいる下の枠。円に出ていない枠（自動角度の空き）や -1 は「選んでいない」で、登録は次の空き枠へ入る。</summary>
    private int _selected = -1;
    private List<RegisteredApp> _running = [];
    private readonly List<Row> _rows = [];

    /// <summary>最後に読んだ窓の一覧（上半分の計算用。更新の時だけ読み直す）。</summary>
    private IReadOnlyList<AppWindowInfo> _windows = [];

    /// <summary>最後に描いた時に本体からもらった円の中身の写し（上の長さ＝本物の今の上の枠数）。ドラッグの判断に使う。</summary>
    private RingContent? _peek;

    /// <summary>行をドラッグした直後の、離した時のクリックを登録に使わない。</summary>
    private bool _dragged;

    /// <summary>起動中の一覧の項目をドラッグ中（DoDragDrop の中。その間も画面スレッドの後回しの処理は動く）。</summary>
    private bool _listDragging;

    private ComboBox _trigger = null!, _open = null!;
    private TextBlock _holdBefore = null!;
    private StepField _hold = null!;
    private SettingsUi.Segments _wheel = null!, _side = null!, _release = null!, _releaseSide = null!;
    private RingDiagram _ring = null!;
    private UniformGrid _list = null!;
    private StepField _topMax = null!, _bottomMax = null!, _ringSize = null!, _centreSize = null!;
    private SettingsUi.Segments _angle = null!, _sort = null!;
    private FrameworkElement _root = null!;
    private bool _loadingFields;

    internal override string Title => Strings.PageApp;

    internal override FrameworkElement Build()
    {
        var page = new StackPanel { AllowDrop = true, Background = Brushes.Transparent }; // 枠以外へ落とすと、選んでいる枠へ登録
        page.DragEnter += OverPage;
        page.DragOver += OverPage;
        page.Drop += (_, e) =>
        {
            e.Handled = true;
            if (CanDrop(e.Data)) DropOn(Target(), e.Data);
        };

        page.Children.Add(BuildOpening());

        // 円の列（幅は窓の幅だけで決まり、大きさでは変わらない）を左、表を右に並べ、まとめてカードの中央に置く。
        // 表は上揃えで、大きさを変えても位置が動かない（− ＋ を続けて押せる）
        _circleBox = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        _circleColumn = new ColumnDefinition { Width = new GridLength(MaxSide) };
        _circleBox.ColumnDefinitions.Add(_circleColumn);
        _circleBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ring = BuildRing();
        ring.VerticalAlignment = VerticalAlignment.Center; // 表より小さい時は表の高さの中央
        _circleBox.Children.Add(ring);
        _table = BuildTable();
        _table.VerticalAlignment = VerticalAlignment.Top;
        _table.HorizontalAlignment = HorizontalAlignment.Left;
        _table.Margin = new Thickness(CircleGap, 0, 0, 0);
        Grid.SetColumn(_table, 1);
        _circleBox.Children.Add(_table);
        _circleCard = SettingsUi.Panel(_circleBox);
        _circleCard.Padding = new Thickness(14, 12, 14, 12);
        _circleCard.Margin = new Thickness(0, 12, 0, 0);
        _circleCard.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged && PlaceCircle()) Redraw();
        };
        page.Children.Add(_circleCard);
        PlaceCircle();

        page.Children.Add(BuildRunning());
        return _root = page;
    }

    // ---- カード1: 起動 ----

    /// <summary>キーボード（呼び出しキーと長押しの時間）とマウス（ホイールのダブルクリック）の2行。中身は旧「起動」ページのまま。</summary>
    private Border BuildOpening()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(OpenIconColumn) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(OpenLabelColumn) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(OpenRowHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(OpenRowHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SideRowHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(OpenRowHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SideRowHeight) });

        // 1行目: キーボード「[キー▼] を [− 秒 ＋] 秒長押し」
        AddHeading(grid, 0, SettingsUi.GlyphKeyboard, Strings.KeyboardLabel);
        _trigger = SettingsUi.Combo("trigger", 180, index =>
        {
            if (Context.IsLoading()) return;
            var key = Keys[index];
            if (key == Context.Current().Trigger) return;
            Context.Apply(s => s with { Trigger = key });
        }, Keys.Select(Strings.TriggerName).ToArray());
        AutomationProperties.SetName(_trigger, Strings.TriggerLabel);
        _hold = new StepField(Context, "hold", Tuning.HoldMinMilliseconds, Tuning.HoldMaxMilliseconds, 50, 1000, "",
            s => s.HoldMilliseconds, (s, v) => s with { HoldMilliseconds = v });
        _hold.SetSpokenName(Strings.HoldLabel);
        // 最後の「秒長押し」はプルダウンで、2回押しを選べる（2026-12-08 ユーザー指示）。2回押しだけの時は秒の欄を隠す
        _open = SettingsUi.Combo("keyOpen", 0, index =>
        {
            if (Context.IsLoading()) return;
            var open = Opens[index];
            if (open == Context.Current().KeyOpen) return;
            Context.Apply(s => s with { KeyOpen = open });
        }, Opens.Select(Strings.KeyOpenName).ToArray());
        AutomationProperties.SetName(_open, Strings.KeyOpenLabel);
        // 幅は一番長い項目に合わせて固定する（選ぶたびに行の長さが変わらないように）。字の大きさが決まる表示時に測る
        _open.Loaded += (_, _) =>
        {
            double widest = Opens.Max(o =>
            {
                var text = new TextBlock { Text = Strings.KeyOpenName(o), FontSize = _open.FontSize, FontFamily = _open.FontFamily };
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return text.DesiredSize.Width;
            });
            _open.MinWidth = Math.Ceiling(widest) + OpenComboChrome;
        };
        _holdBefore = Words(Strings.HoldBefore);
        var keyboard = Line();
        keyboard.Children.Add(_trigger);
        keyboard.Children.Add(_holdBefore);
        keyboard.Children.Add(_hold);
        keyboard.Children.Add(_open);
        PlaceOpening(grid, keyboard, 0);

        var rule = new Border { Height = 1, Background = SettingsUi.Line, Margin = new Thickness(0, 2, 0, 2) };
        Grid.SetRow(rule, 1);
        Grid.SetColumnSpan(rule, 3);
        grid.Children.Add(rule);

        // マウスの2行は、文言の列の幅をそろえて選択肢の左端を合わせる（2026-11-26 ユーザー指示）
        Grid.SetIsSharedSizeScope(grid, true);

        // 2行目: マウス「ホイールボタンのダブルクリック [使わない｜使う]」
        AddHeading(grid, 2, SettingsUi.GlyphMouse, Strings.MouseLabel);
        _wheel = new SettingsUi.Segments("wheel", index =>
        {
            var mode = Modes[index];
            if (Context.IsLoading() || mode == Context.Current().Wheel) return;
            Context.Apply(s => s with { Wheel = mode });
        }, Strings.WheelDontUse, Strings.WheelUse);
        AutomationProperties.SetName(_wheel, Strings.WheelDoubleClickLabel);
        PlaceOpening(grid, MouseLine(Strings.WheelDoubleClickLabel, _wheel), 2);

        // 3行目（マウスの続き）: 「戻る・進むボタンの長押し [使わない｜戻る｜進む]」。長押しの時間はキーボードと同じ
        _side = new SettingsUi.Segments("side", index =>
        {
            var side = Sides[index];
            if (Context.IsLoading() || side == Context.Current().Side) return;
            Context.Apply(s => s with { Side = side });
        }, Strings.SideOff, Strings.SideBack, Strings.SideForward);
        AutomationProperties.SetName(_side, Strings.SideHoldLabel);
        PlaceOpening(grid, MouseLine(Strings.SideHoldLabel, _side), 3);

        var rule2 = new Border { Height = 1, Background = SettingsUi.Line, Margin = new Thickness(0, 2, 0, 2) };
        Grid.SetRow(rule2, 4);
        Grid.SetColumnSpan(rule2, 3);
        grid.Children.Add(rule2);

        // 4・5行目: 動作「キーを離した時 [閉じる｜残す]」「戻る・進むを離した時 [閉じる｜残す]」
        // （2026-11-28 ユーザー決定の案A を、2026-11-29 ユーザー指示でキーボードとマウスの2行に分けた）。
        // 文言の列はマウスの2行と同じ幅で、選択肢の左端をそろえる
        AddHeading(grid, 5, SettingsUi.GlyphRelease, Strings.ActionLabel);
        _release = new SettingsUi.Segments("release", index =>
        {
            bool keep = index == 1;
            if (Context.IsLoading() || keep == Context.Current().KeepOpen) return;
            Context.Apply(s => s with { KeepOpen = keep });
        }, Strings.ReleaseClose, Strings.ReleaseKeep);
        AutomationProperties.SetName(_release, Strings.ReleaseKeyLabel);
        PlaceOpening(grid, MouseLine(Strings.ReleaseKeyLabel, _release), 5);

        _releaseSide = new SettingsUi.Segments("releaseSide", index =>
        {
            bool keep = index == 1;
            if (Context.IsLoading() || keep == Context.Current().KeepsOpen(side: true)) return;
            Context.Apply(s => s with { KeepOpenSide = keep });
        }, Strings.ReleaseClose, Strings.ReleaseKeep);
        AutomationProperties.SetName(_releaseSide, Strings.ReleaseSideLabel);
        PlaceOpening(grid, MouseLine(Strings.ReleaseSideLabel, _releaseSide), 6);

        var panel = SettingsUi.Panel(grid);
        panel.Padding = new Thickness(14, 4, 14, 4);
        return panel;
    }

    /// <summary>マウスの1行。文言の列は2行で同じ幅（SharedSizeGroup）なので、選択肢の左端がそろう。</summary>
    private static Grid MouseLine(string label, UIElement choices)
    {
        var line = new Grid { VerticalAlignment = VerticalAlignment.Center };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "MouseLabel" });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(Words(label, 0, 12));
        Grid.SetColumn(choices, 1);
        line.Children.Add(choices);
        return line;
    }

    private static StackPanel Line() => new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private static void AddHeading(Grid grid, int row, string glyph, string text)
    {
        var icon = SettingsUi.Icon(glyph, 18);
        icon.Foreground = SettingsUi.Sub;
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        var label = new TextBlock
        {
            Text = text, FontWeight = FontWeights.SemiBold, Foreground = SettingsUi.Text,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetRow(icon, row);
        Grid.SetRow(label, row);
        Grid.SetColumn(label, 1);
        grid.Children.Add(icon);
        grid.Children.Add(label);
    }

    private static void PlaceOpening(Grid grid, UIElement content, int row)
    {
        Grid.SetRow(content, row);
        Grid.SetColumn(content, 2);
        grid.Children.Add(content);
    }

    private static TextBlock Words(string text, double left = 8, double right = 8) => new()
    {
        Text = text, Foreground = SettingsUi.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left, 0, right, 0),
    };

    // ---- カード2: 円の絵と表 ----

    /// <summary>一番大きい（最大の％の）円の絵の一辺。円の列の幅の上限。</summary>
    private static double MaxSide => DiameterAt100 * Tuning.RingMaxPercent / 100.0 + DiagramPad;

    /// <summary>今の大きさの円の絵の一辺（円の列に収まるかは見ない）。</summary>
    private double WantedSide => DiameterAt100 * (_ringSize?.Value ?? 100) / 100.0 + DiagramPad;

    /// <summary>
    /// 円の列の幅（最大の円の一辺か、カードから表を除いた残りの狭い方）を決め、円の絵をその幅に収まる大きさにする。
    /// 列の幅はカードの幅だけで決まり、大きさの％では変わらない（表が動かない）。
    /// 絵の大きさが変わった時は true（次の Draw から効く）。
    /// </summary>
    private bool PlaceCircle()
    {
        if (_circleCard is null || _table is null || _ring is null) return false;
        _table.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double inner = _circleCard.ActualWidth - _circleCard.Padding.Left - _circleCard.Padding.Right - 2;
        double column = inner > 0 ? Math.Clamp(inner - _table.DesiredSize.Width, 1, MaxSide) : MaxSide;
        if (Math.Abs(_circleColumn.Width.Value - column) > 0.5) _circleColumn.Width = new GridLength(column);
        double side = Math.Min(WantedSide, column);
        if (Math.Abs(_ring.Width - side) <= 0.5) return false;
        _ring.Resize(side);
        return true;
    }

    private RingDiagram BuildRing()
    {
        _ring = new RingDiagram(Context.Icons, DiameterAt100 + DiagramPad, pickable: true);
        _ring.SlotClicked += Clicked;
        _ring.UnpinClicked += Unpin;
        _ring.CanDrop = CanDrop;
        _ring.SlotsSwapped += (from, to) =>
        {
            // 絵の中のドラッグで入れ替え（空きへ落とせば移動）。2026-11-24 ユーザー要望
            if (Context.IsLoading() || Context.Current().WithSwapped(from, to) is null) return;
            if (!IsAutoAngle) _selected = to;
            else if (_selected == from) _selected = to;
            else if (_selected == to) _selected = from;
            Context.Apply(s => s.WithSwapped(from, to) ?? s);
        };
        // 上の枠が絡むドラッグ。判断は本物の円と同じ SlotDrop（本物に出ない下の枠は不可）
        _ring.CanMove = (from, to) => !Context.IsLoading() && _peek is { } ring
            && SlotDrop.DecideOnDiagram(from, to, ring.Top, ring.Bottom) != DropAction.None;
        _ring.Moved += Move;
        _ring.DragEnded += Context.DragEnded;
        _ring.SlotDropped += (slot, data) =>
        {
            // 自動角度では、登録済みの枠へ落としても差し替えず、次の空き枠へ追加する（2026-11-24 ユーザー指摘）
            if (IsAutoAngle)
            {
                DropOn(Target(), data);
                return;
            }
            _selected = slot; // 落とした枠を選んだ状態にする
            DropOn(slot, data);
            Redraw();
        };
        return _ring;
    }

    /// <summary>
    /// 絵の中で上の枠が絡むドラッグ（上どうし・上と下の間）。上の位置の記憶は本体の物なので、本体に頼む。
    /// 下の登録が変われば、頼んだ口（SettingsWindow.MoveInRing）が全ページを読み直す。
    /// 本体は窓を読み直して判断するので、こちらも窓を読み直して描き直す（絵を本体の新しい並びに揃える）。
    /// </summary>
    private void Move(RingHit from, RingHit to)
    {
        if (Context.IsLoading() || _peek is not { } ring) return;
        var source = from.Area == RingArea.Top ? (from.Slot < ring.Top.Count ? ring.Top[from.Slot] : null)
            : from.Slot >= 0 && from.Slot < ring.Bottom.Count ? ring.Bottom[from.Slot] : null;
        if (source is null) return;
        Context.Flush(); // 保存前の数の欄（上・下の最大数）を、本体の判断と揃える
        if (Context.MoveInRing(from, to, source.AppKey) && to.Area == RingArea.Bottom && !IsAutoAngle) _selected = to.Slot;
        Refresh();
    }

    /// <summary>円の絵の下の表（3列: 小さな灰色の名前｜操作｜操作）。− ＋ の欄は4つとも同じ幅で、2行の列が揃う。</summary>
    private Grid BuildTable()
    {
        // 枠の数: 上（青い弧）と下（オレンジの弧）
        _topMax = new StepField(Context, "topMax", SlotAllocator.BaseSlots, SlotAllocator.MostSlots, 1, 1, "",
            s => s.TopMaxSlots, (s, v) => s with { TopMaxSlots = v });
        _topMax.SetIcon(SettingsUi.HalfArc(upper: true, RingArt.Auto), Strings.TopMaxLabel);
        _topMax.Compact(StepBoxWidth);
        _topMax.Preview += _ => Redraw();

        _bottomMax = new StepField(Context, "bottomMax", Tuning.BottomMinSlots, Tuning.BottomMostSlots, 1, 1, "",
            s => s.ShownSlots, (s, v) => s with { BottomMaxSlots = v });
        _bottomMax.SetIcon(SettingsUi.HalfArc(upper: false, RingArt.Pinned), Strings.BottomMaxLabel);
        _bottomMax.Compact(StepBoxWidth);
        _bottomMax.Preview += _ => Redraw();

        // 大きさ: 円と中央。保存前でも絵に出す
        _ringSize = new StepField(Context, "ringPercent", Tuning.RingMinPercent, Tuning.RingMaxPercent, 5, 1, "%",
            s => s.RingPercent, (s, v) => s with { RingPercent = v }, unitInBox: true);
        _ringSize.SetIcon(SettingsUi.RingIcon(SettingsUi.Sub), Strings.RingPercentLabel);
        _ringSize.Compact(StepBoxWidth);
        _ringSize.Preview += _ => Redraw();

        _centreSize = new StepField(Context, "centrePercent", Tuning.CentreMinPercent, Tuning.CentreMaxPercent, 5, 1, "%",
            s => s.CentrePercent, (s, v) => s with { CentrePercent = v }, unitInBox: true);
        _centreSize.SetIcon(SettingsUi.CentreIcon(SettingsUi.Sub), Strings.CentrePercentLabel);
        _centreSize.Compact(StepBoxWidth);
        _centreSize.Preview += _ => Redraw();

        _angle = new SettingsUi.Segments("bottomAngle", index =>
        {
            var mode = Angles[index];
            if (Context.IsLoading() || mode == Context.Current().BottomAngle) return;
            Context.Apply(s => s with { BottomAngle = mode });
        }, (SettingsUi.DividedHalf(5), Strings.BottomAngleFixed), (SettingsUi.DividedHalf(2), Strings.BottomAngleAuto));
        AutomationProperties.SetName(_angle, Strings.BottomAngleLabel);

        _sort = new SettingsUi.Segments("sort", index =>
        {
            var sort = Sorts[index];
            if (Context.IsLoading() || sort == Context.Current().Sort) return;
            Context.Apply(s => s with { Sort = sort });
        }, (SettingsUi.Icon(SettingsUi.GlyphSortName, 15), Strings.SortName), (SettingsUi.Icon(SettingsUi.GlyphRecent, 15), Strings.SortRecent));
        AutomationProperties.SetName(_sort, Strings.SortLabel);

        var rows = new Grid();
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = CaptionWidth });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // 円の右に置くので1列（枠の数・大きさは上下2段。どちらの物かは欄の左の絵と吹き出しで分かる）
        AddRow(rows, Strings.SlotCountLabel, _topMax, null);
        AddRow(rows, "", _bottomMax, null);
        AddRow(rows, Strings.SizeLabel, _ringSize, null);
        AddRow(rows, "", _centreSize, null);
        AddRow(rows, Strings.BottomAngleLabel, _angle, null);
        AddRow(rows, Strings.SortLabel, _sort, null);
        return rows;
    }

    /// <param name="second">無ければ first が2列にまたがる。</param>
    private static void AddRow(Grid rows, string name, FrameworkElement first, FrameworkElement? second)
    {
        int row = rows.RowDefinitions.Count;
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        double top = row == 0 ? 0 : 8;
        var caption = SettingsUi.Caption(name);
        caption.TextWrapping = TextWrapping.NoWrap;
        caption.Margin = new Thickness(0, top, 14, 0);
        Grid.SetRow(caption, row);
        rows.Children.Add(caption);
        Put(first, 1, second is null ? 2 : 1, new Thickness(0, top, 0, 0));
        if (second is not null) Put(second, 2, 1, new Thickness(18, top, 0, 0));

        void Put(FrameworkElement control, int column, int span, Thickness margin)
        {
            control.HorizontalAlignment = HorizontalAlignment.Left;
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = margin;
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column);
            Grid.SetColumnSpan(control, span);
            rows.Children.Add(control);
        }
    }

    // ---- カード3: 起動中のアプリ ----

    private StackPanel BuildRunning()
    {
        var refresh = SettingsUi.IconButton(SettingsUi.GlyphRefresh, Strings.RefreshList, "refreshList", Refresh, 28);
        var file = SettingsUi.IconButton(SettingsUi.GlyphOpenFile, Strings.BrowseFile, "pickFile", PickFile, 28);
        file.Margin = new Thickness(2, 0, 0, 0);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        tools.Children.Add(refresh);
        tools.Children.Add(file);
        var label = SettingsUi.Group(Strings.RunningApps);
        label.Margin = new Thickness(2, 0, 8, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        var labelRow = new DockPanel { Margin = new Thickness(0, 16, 0, 6) };
        DockPanel.SetDock(tools, Dock.Right);
        labelRow.Children.Add(tools);
        labelRow.Children.Add(label);

        _list = new UniformGrid { Columns = 2 };
        var scroll = new ScrollViewer { Content = _list, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };        var listBox = SettingsUi.Panel(scroll);
        listBox.Padding = new Thickness(4);

        var section = new StackPanel();
        section.Children.Add(labelRow);
        section.Children.Add(listBox);
        return section;
    }

    // ---- 読み込みと描画 ----

    /// <summary>保存しない。窓を出す前にも、他のページの変更でも呼ばれるので、窓の一覧は読まない。</summary>
    internal override void Load(AppSettings settings)
    {
        _loadingFields = true; // 各欄の読み込みごとには描かず、最後に1回だけ描く
        _settings = settings;
        if (_selected >= settings.ShownSlots) _selected = -1; // 最大数を減らして隠れた枠
        // 固定角度は初めから空き枠を選んでおく。自動角度は選ばない（登録は次の空き枠へ入る）
        if (_selected < 0 && settings.BottomAngle == BottomAngleMode.Fixed)
            _selected = Math.Max(NextEmpty(settings), 0);
        _trigger.SelectedIndex = Array.IndexOf(Keys, settings.Trigger);
        _hold.Load(settings);
        _open.SelectedIndex = Array.IndexOf(Opens, settings.KeyOpen);
        bool doubleOnly = settings.KeyOpen == KeyOpen.DoublePress;
        _hold.Visibility = doubleOnly ? Visibility.Collapsed : Visibility.Visible;
        // 「を」の直後なら Words の余白があるので足さない（英語の2回押しは「を」に当たる語が無い）
        bool afterWords = doubleOnly && Strings.KeyOpenBefore(settings.KeyOpen).Length > 0;
        _open.Margin = new Thickness(afterWords ? 0 : 8, 0, 0, 0);
        _holdBefore.Text = Strings.KeyOpenBefore(settings.KeyOpen);
        _holdBefore.Visibility = _holdBefore.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _wheel.Choose(Array.IndexOf(Modes, settings.Wheel));
        _side.Choose(Array.IndexOf(Sides, settings.Side));
        _release.Choose(settings.KeepOpen ? 1 : 0);
        _releaseSide.Choose(settings.KeepsOpen(side: true) ? 1 : 0);
        _topMax.Load(settings);
        _bottomMax.Load(settings);
        _ringSize.Load(settings);
        _centreSize.Load(settings);
        _angle.Choose(Array.IndexOf(Angles, settings.BottomAngle));
        _sort.Choose(Array.IndexOf(Sorts, settings.Sort));
        _loadingFields = false;
        Redraw();
    }

    internal override void Shown() => Refresh();

    /// <summary>窓が前面に戻った。起動中のアプリを読み直して一覧と絵の上半分を描き直す（数の欄は Load しないので、入力途中の値は残る）。</summary>
    internal override void Returned() => Refresh();

    /// <summary>絵の中、または起動中の一覧の項目をドラッグしている。</summary>
    internal override bool Busy => _ring.IsDragging || _listDragging;

    /// <summary>表示している枠のうち、登録が無い一番若い枠。無ければ -1。</summary>
    private static int NextEmpty(AppSettings s) =>
        Enumerable.Range(0, s.ShownSlots).FirstOrDefault(i => !(i < s.Bottom.Count && s.Bottom[i].Kind == SlotKind.Pinned), -1);

    private bool IsAutoAngle => _settings?.BottomAngle == BottomAngleMode.Auto;

    /// <summary>
    /// 登録先の枠。空きが無ければ -1。
    /// 固定角度: 選んでいる枠が円に出ていればそれ、無ければ次の空き枠。
    /// 自動角度: 常に次の空き枠（登録済みの枠を差し替えない。2026-11-24 ユーザー指摘）。選択は「×」で外す対象にだけ使う。
    /// </summary>
    private int Target() =>
        _settings is not { } s ? -1
        : !IsAutoAngle && _layout.Shows(_selected) ? _selected
        : NextEmpty(s);

    /// <summary>円の枠が押された。自動角度では、選んでいる枠をもう一度押すと選択を外す（次の空き枠へ追加できるように）。</summary>
    private void Clicked(int slot)
    {
        if (slot < 0 || slot >= (_settings?.ShownSlots ?? Tuning.BottomMaxSlots)) return;
        bool toggle = _settings?.BottomAngle == BottomAngleMode.Auto && slot == _selected;
        _selected = toggle ? -1 : slot;
        Redraw();
        Refresh();
    }

    private BottomSlot SlotAt(int i) => _settings is { } s && i >= 0 && i < s.Bottom.Count ? s.Bottom[i] : BottomSlot.None;

    /// <summary>
    /// 絵と一覧の印を、今の設定・選択・保存前の値に合わせる。窓の一覧は読み直さない。
    /// 数の欄の値は各欄の表示中の値（保存前を含む）から読む。別の項目の保存で Load が走っても、手を止める前の値を絵から消さない。
    /// </summary>
    private void Redraw()
    {
        if (_loadingFields || _settings is not { } s) return;
        int bottomCount = _bottomMax.Value, topCount = Math.Clamp(_topMax.Value, SlotAllocator.BaseSlots, SlotAllocator.MostSlots);
        // 下の枠の数は保存前でも絵に出す（並びは本物と同じ BottomLayout.For で作る）
        var shown = s.ShownSlots == bottomCount ? s : s with { BottomMaxSlots = bottomCount };
        _layout = BottomLayout.For(shown);
        // 絵の枠を今の大きさ（円の列に収まる範囲）に合わせ、円はその枠いっぱいに描く
        PlaceCircle();
        _ring.Draw(shown.Bottom, _layout, _centreSize.Value, Top(topCount), 1, _layout.Shows(_selected) ? _selected : -1);
        foreach (var row in _rows)
        {
            bool pinned = Enumerable.Range(0, s.ShownSlots)
                .Any(i => string.Equals(SlotAt(i).App?.AppKey, row.App.AppKey, StringComparison.OrdinalIgnoreCase));
            row.Button.Opacity = pinned ? PinnedOpacity : 1;
            AutomationProperties.SetItemStatus(row.Button, pinned ? Strings.Pinned : ""); // 薄さだけに頼らない
        }
    }

    /// <summary>
    /// 絵の上半分（長さ＝設定した上の枠の最大数。本物と同じ）。
    /// 並びは本体（SwitcherController.PeekRing）が、本物の割り当て・最後に使った順で、最後に読んだ窓の一覧から計算した写し。
    /// 本体の位置の記憶は変わらない。窓が無い（どのデスクトップか分からない）時は全部空き。
    /// </summary>
    private IReadOnlyList<AppEntry?> Top(int count)
    {
        _peek = _windows.Count > 0 ? Context.PeekRing(count, _windows) : null;
        return _peek?.Top ?? new AppEntry?[count];
    }

    /// <summary>起動中のアプリを読み直して一覧と絵の上半分を作る。</summary>
    private void Refresh()
    {
        _windows = Context.Desktop.Read();
        var running = _windows
            .GroupBy(w => w.AppKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => RegisteredApp.FromRunning(g.Key, g.First().AppName))
            .OfType<RegisteredApp>()
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // 顔ぶれが同じなら一覧は作り直さない（窓が前面に戻るたびに読むので、キーボードの位置を失わせない）
        if (_rows.Count > 0 && running.Count == _running.Count
            && running.Zip(_running).All(p => string.Equals(p.First.AppKey, p.Second.AppKey, StringComparison.OrdinalIgnoreCase) && p.First.Name == p.Second.Name))
        {
            Redraw();
            return;
        }
        _running = running;

        _list.Children.Clear();
        _rows.Clear();
        if (_running.Count == 0) _list.Children.Add(new TextBlock { Text = Strings.PickerNone, Foreground = SettingsUi.Sub, Margin = new Thickness(6) });
        for (int i = 0; i < _running.Count; i++)
        {
            var app = _running[i];
            var icon = new Image { Source = Context.Icons.For(new AppEntry(app.AppKey, app.Name, [], app)), Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0) };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var name = new TextBlock { Text = app.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(name, 1);
            content.Children.Add(icon);
            content.Children.Add(name);

            var button = SettingsUi.Choice(content, "running:" + i, () =>
            {
                if (_dragged)
                {
                    _dragged = false;
                    return;
                }
                Register(app);
            });
            MakeDraggable(button, i);
            button.Margin = new Thickness(0, 0, 3, 3);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button, app.Name);
            _list.Children.Add(button);
            _rows.Add(new Row(button, app));
        }
        Redraw();
    }

    // ---- 登録 ----

    /// <summary>選んだ枠（無ければ次の空き枠）へ登録する。他の枠にある物は保存せず知らせる。</summary>
    private void Register(RegisteredApp app) => Register(app, Target());

    /// <param name="slot">登録先。-1 は空きが無いこと（知らせる）。</param>
    private void Register(RegisteredApp app, int slot)
    {
        if (!AppSettings.CanLaunch(app)) return;
        if (slot < 0)
        {
            Context.ShowMessage(Strings.NoFreeSlot(Context.Current().ShownSlots));
            return;
        }
        var now = Context.Current();
        if (now.WithPinned(slot, app) is null)
        {
            Context.ShowMessage(Strings.DuplicateApp(app.Name));
            return;
        }
        // 保存の後は全ページが読み直される（押したボタンはもう触らない）
        Context.Apply(s => s.WithPinned(slot, app) ?? s);
    }

    private void PickFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Strings.ExeOrLinkFilter, CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(_root)) != true) return;
        RegisterFile(dialog.FileName, Target(), announce: false);
    }

    /// <summary>.exe か .lnk のファイルを登録する。.lnk はリンク先の .exe を読み取ってから、.exe と同じ経路で。</summary>
    /// <param name="announce">.exe が登録できない時にも知らせる（ドロップ。ファイル選択は従来どおり黙る）。</param>
    private void RegisterFile(string path, int slot, bool announce)
    {
        string? exe = path;
        if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            exe = ShortcutReader.ExeOf(path);
            if (exe is null)
            {
                Context.ShowMessage(Strings.LinkNotApp(Path.GetFileName(path)));
                return;
            }
        }
        var app = AppIdentifier.RegistrationOfFile(exe, Context.Desktop);
        if (!AppSettings.CanLaunch(app))
        {
            if (announce) Context.ShowMessage(Strings.LinkNotApp(Path.GetFileName(path)));
            return;
        }
        Register(app, slot);
    }

    // ---- ドラッグ＆ドロップ ----

    /// <summary>落とせるのは、1個の .exe／.lnk、または起動中アプリの項目。複数やほかの種類は受け付けない。</summary>
    private bool CanDrop(IDataObject data) => RunningOf(data) is not null || FileOf(data) is not null;

    private static string? FileOf(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop)) return null;
        if (data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files) return null;
        string ext = Path.GetExtension(files[0]);
        bool kind = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase);
        return kind && File.Exists(files[0]) ? files[0] : null;
    }

    private RegisteredApp? RunningOf(IDataObject data) =>
        data.GetDataPresent(RunningFormat) && data.GetData(RunningFormat) is string text
        && int.TryParse(text, out int i) && i >= 0 && i < _running.Count
            ? _running[i]
            : null;

    private void DropOn(int slot, IDataObject data)
    {
        if (RunningOf(data) is { } app) Register(app, slot);
        else if (FileOf(data) is { } path) RegisterFile(path, slot, announce: true);
    }

    private void OverPage(object sender, DragEventArgs e)
    {
        e.Effects = CanDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>項目のクリックは登録のまま。手ぶれと取り違えないよう、ドラッグと見なす距離を超えた時だけ始める。</summary>
    private void MakeDraggable(Button button, int index)
    {
        Point? start = null;
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragged = false;
            start = e.GetPosition(button);
        };
        button.PreviewMouseLeftButtonUp += (_, _) => start = null;
        button.PreviewKeyDown += (_, _) => _dragged = false; // キーでの決定は、ドラッグの後でも効く
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || start is not { } from)
            {
                start = null;
                return;
            }
            var now = e.GetPosition(button);
            if (Math.Abs(now.X - from.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(now.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            _dragged = true;
            _listDragging = true;
            try { DragDrop.DoDragDrop(button, new DataObject(RunningFormat, index.ToString()), DragDropEffects.Copy); }
            finally { _listDragging = false; }
            Context.DragEnded();
        };
    }

    /// <summary>絵の「×」で、その枠の登録を外して空きに戻す（円に出ていない枠は何もしない）。</summary>
    private void Unpin(int slot)
    {
        if (Context.IsLoading() || !_layout.Shows(slot)) return;
        Context.Apply(s => s.WithUnpinned(slot) ?? s);
    }
}
