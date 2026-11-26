using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CircleSwitch.Core;
using ShapePath = System.Windows.Shapes.Path;

namespace CircleSwitch.App;

/// <summary>設定画面の中の円の絵。形・色・角度は本物の円（RingArt、RingShape）と同じ物を使う。</summary>
internal sealed class RingDiagram : Canvas
{
    private readonly IconStore _icons;
    private readonly bool _pickable;
    private double _middle;

    /// <summary>下の枠が押された（pickable の時だけ）。</summary>
    internal event Action<int>? SlotClicked;

    /// <summary>ドラッグしてきた物を枠に落とせるか（pickable の時だけ）。無ければ落とせない。</summary>
    internal Func<IDataObject, bool>? CanDrop { get; set; }

    /// <summary>落とせる物が枠に落とされた。</summary>
    internal event Action<int, IDataObject>? SlotDropped;

    /// <summary>絵の中で、登録済みの枠を別の下の枠へドラッグした（元, 先）。2026-11-24 ユーザー要望。</summary>
    internal event Action<int, int>? SlotsSwapped;

    /// <summary>
    /// 上の枠が絡むドラッグ（上どうし・上と下の間）を落とせるか（元, 先）。無ければ落とせない。2026-11-25 ユーザー要望。
    /// 落とせない所には印を出さない。下どうしはこれを使わない（SlotsSwapped）。
    /// </summary>
    internal Func<RingHit, RingHit, bool>? CanMove { get; set; }

    /// <summary>上の枠が絡むドラッグで、落とせる所へ落とした（元, 先）。</summary>
    internal event Action<RingHit, RingHit>? Moved;

    /// <summary>選んでいる登録済みの枠の「×」が押された（pickable の時だけ）。</summary>
    internal event Action<int>? UnpinClicked;

    // 絵の中のドラッグは OLE を使わず自前で扱う（掴んだアイコンをカーソルに付いて来させるため。2026-11-24 ユーザー要望）
    // 枠は RingHit で表す（上は青い上半分、下はオレンジの下半分）。上は 2026-11-25 から動かせる
    private Point? _pressAt;
    private RingHit? _pressSlot;
    private bool _suppressClick;
    private RingHit? _dragFrom, _dragOver;
    private Image? _ghost;
    private readonly Dictionary<RingHit, Image> _images = [];
    private readonly Dictionary<RingHit, Action<bool>> _marks = [];

    internal RingDiagram(IconStore icons, double size, bool pickable)
    {
        (_icons, _pickable, _middle) = (icons, pickable, size / 2);
        Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        if (!pickable) return;

        PreviewMouseMove += (_, e) =>
        {
            if (_dragFrom is not null) { MoveDrag(e.GetPosition(this)); return; }
            if (_pressAt is not { } start || _pressSlot is not { } pressed || e.LeftButton != MouseButtonState.Pressed) return;
            var now = e.GetPosition(this);
            if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            StartDrag(pressed, now);
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            _pressAt = null;
            if (_dragFrom is not { } from) return;
            e.Handled = true;
            var over = _dragOver;
            EndDrag();
            if (over is not { } to) return; // 印の出ている（落とせる）所だけが _dragOver に入る
            // 描き直しでボタンが消えるので、入力の処理を抜けてから反映する
            if (from.Area == RingArea.Bottom && to.Area == RingArea.Bottom) Dispatcher.BeginInvoke(() => SlotsSwapped?.Invoke(from.Slot, to.Slot));
            else Dispatcher.BeginInvoke(() => Moved?.Invoke(from, to));
        };
        // 窓の切替などで捕捉が外れたら、何もせずやめる
        // ボタンが押下で取った捕捉を、ドラッグの開始で奪う時にも（子から）この合図が上がってくるので、自分の分だけを見る
        LostMouseCapture += (_, e) => { if (_dragFrom is not null && ReferenceEquals(e.OriginalSource, this)) EndDrag(); };
        PreviewKeyDown += (_, e) => { if (_dragFrom is not null && e.Key == Key.Escape) { e.Handled = true; EndDrag(); } };
    }

    /// <summary>絵の一辺を変える（円の大きさを絵に出す）。次の Draw から効く。</summary>
    internal void Resize(double size)
    {
        if (_dragFrom is not null) EndDrag();
        Width = Height = size;
        _middle = size / 2;
    }

    private void StartDrag(RingHit from, Point at)
    {
        if (!_images.TryGetValue(from, out var image)) return;
        _pressAt = null;
        _dragFrom = from;
        _suppressClick = true; // 押下がクリック（選択）にならないように
        image.Opacity = 0.3;
        _ghost = new Image { Source = image.Source, Width = image.Width, Height = image.Height, Opacity = 0.9, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(_ghost, BitmapScalingMode.HighQuality);
        SetZIndex(_ghost, 1000);
        Children.Add(_ghost);
        CaptureMouse();
        Cursor = Cursors.Hand;
        MoveDrag(at);
    }

    private void MoveDrag(Point at)
    {
        if (_ghost is null) return;
        SetLeft(_ghost, at.X - _ghost.Width / 2);
        SetTop(_ghost, at.Y - _ghost.Height / 2);
        var over = SlotAt(at);
        if (_dragFrom is not { } from || over is not { } to || to == from || !Allowed(from, to)) over = null;
        if (over == _dragOver) return;
        if (_dragOver is { } old && _marks.TryGetValue(old, out var off)) off(false);
        _dragOver = over;
        if (over is { } now && _marks.TryGetValue(now, out var on)) on(true);
    }

    /// <summary>下どうしは今まで通り（下の枠ならどこへでも）。上が絡む物は CanMove に聞く。</summary>
    private bool Allowed(RingHit from, RingHit to) =>
        from.Area == RingArea.Bottom && to.Area == RingArea.Bottom || CanMove?.Invoke(from, to) == true;

    /// <summary>絵の中でドラッグしている（描き直すとやめてしまうので、外からの描き直しは終わるまで待つ）。</summary>
    internal bool IsDragging => _dragFrom is not null;

    /// <summary>絵の中のドラッグが終わった（落とした・やめた）。</summary>
    internal event Action? DragEnded;

    private void EndDrag()
    {
        var from = _dragFrom;
        _dragFrom = null;
        if (from is not null) Dispatcher.BeginInvoke(() => DragEnded?.Invoke()); // 描き直しの途中から呼ばない
        if (_dragOver is { } over && _marks.TryGetValue(over, out var off)) off(false);
        _dragOver = null;
        if (from is { } source && _images.TryGetValue(source, out var image)) image.Opacity = 1;
        if (_ghost is not null) Children.Remove(_ghost);
        _ghost = null;
        Cursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    /// <summary>その点の下の枠（下はボタン、上は扇形）。無ければ null。</summary>
    private RingHit? SlotAt(Point at)
    {
        for (var hit = InputHitTest(at) as DependencyObject; hit is not null; hit = VisualTreeHelper.GetParent(hit))
        {
            if (hit is Button { Tag: int slot }) return new RingHit(RingArea.Bottom, slot);
            if (hit is ShapePath { Tag: RingHit top }) return top;
        }
        return null;
    }

    /// <param name="layout">下の並び（実際の円と同じ BottomLayout.For(設定)）。</param>
    /// <param name="top">上の枠（長さ＝枠数、null は空き）。本物の円と同じ割り当てで作った物を渡す。押しても何もしないが、pickable ならドラッグできる。</param>
    /// <param name="scale">この絵いっぱいを1とした大きさ。</param>
    /// <param name="selected">選択中の下の枠。無ければ -1。</param>
    internal void Draw(IReadOnlyList<BottomSlot> bottom, BottomLayout layout, int centrePercent, IReadOnlyList<AppEntry?> top, double scale, int selected)
    {
        // 描き直してもキーボードの位置を失わない
        int focused = -1;
        foreach (var child in Children)
            if (child is Button { IsKeyboardFocused: true, Tag: int slot }) focused = slot;
        if (_dragFrom is not null) EndDrag();
        Children.Clear();
        _images.Clear();
        _marks.Clear();

        var centre = new Point(_middle, _middle);
        double outer = (_middle - 2) * scale, unit = outer / Tuning.RingOuterDip;
        double inner = Tuning.RingInnerDip * centrePercent / 100.0 * unit;
        Children.Add(new ShapePath { Data = RingArt.Donut(centre, inner, outer), Fill = RingArt.Base, IsHitTestVisible = false });
        double disc = Math.Max(0, inner - 2 * unit);
        Children.Add(new ShapePath
        {
            Data = new EllipseGeometry(centre, disc, disc), Fill = RingArt.Base,
            Stroke = RingArt.Edge, StrokeThickness = 1, IsHitTestVisible = false,
        });

        int topCount = top.Count;
        double topWidth = RingShape.TopWidth(topCount);
        for (int i = 0; i < topCount; i++)
        {
            double angle = RingShape.TopAngle(i, topCount), from = angle - topWidth / 2 + 0.8, to = angle + topWidth / 2 - 0.8;
            var tile = new ShapePath
            {
                Data = RingArt.Sector(centre, inner + 3 * unit, outer - 1, from, to), Fill = RingArt.Tile,
                Stroke = RingArt.Edge, StrokeThickness = 1, IsHitTestVisible = false,
            };
            Children.Add(tile);
            if (_pickable) TopTarget(new RingHit(RingArea.Top, i), tile, top[i] is not null);
            Children.Add(new ShapePath { Data = RingArt.Sector(centre, outer - 5 * unit, outer - 1, from, to), Fill = RingArt.Auto, IsHitTestVisible = false });
            var at = RingArt.At(centre, Tuning.RingOuterDip * 0.73 * unit, angle);
            if (top[i] is { } entry)
            {
                // 大きさの決め方は本物の円（SwitcherPopup.BuildTile）と同じ
                double topSize = RingShape.IconSize((topWidth < 25 ? Tuning.IconSmallDip : Tuning.IconDip) * unit,
                    Tuning.RingOuterDip * 0.73 * unit, inner + 3 * unit, outer - 5 * unit, topWidth);
                _images[new RingHit(RingArea.Top, i)] = PutRunning(entry, at, topSize, unit);
                continue;
            }
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 18 * unit, Height = 18 * unit, Stroke = RingArt.EmptyEdge, StrokeThickness = 1.2, IsHitTestVisible = false,
            };
            Put(dot, at);
        }

        // 登録が無い自動角度: 下半分を、何も選べない1つの領域として描く（本物の円と同じ）
        if (layout.IsBlank) DrawBlank(centre, inner, outer, unit, layout);

        foreach (int i in layout.Slots)
        {
            var slot = i < bottom.Count ? bottom[i] : BottomSlot.None;
            double angle = layout.AngleOf(i), from = angle - layout.Width / 2 + 0.8, to = angle + layout.Width / 2 - 0.8;
            bool chosen = i == selected;
            var sector = new ShapePath
            {
                Data = RingArt.Sector(centre, inner + 3 * unit, outer - 1, from, to),
                Fill = chosen ? RingArt.PinnedHover : RingArt.Tile,
                Stroke = chosen ? RingArt.Pinned : RingArt.Edge,
                StrokeThickness = chosen ? 3 : 1,
            };
            if (_pickable) Children.Add(SlotButton(i, slot, sector));
            else
            {
                sector.IsHitTestVisible = false;
                Children.Add(sector);
            }
            Children.Add(new ShapePath { Data = RingArt.Sector(centre, outer - 5 * unit, outer - 1, from, to), Fill = RingArt.Pinned, IsHitTestVisible = false });

            var at = RingArt.At(centre, Tuning.RingOuterDip * 0.73 * unit, angle);
            if (slot is { Kind: SlotKind.Pinned, App: { } app })
            {
                // 枠に収まる大きさまで縮める（本物の円 SwitcherPopup と同じ計算）
                double size = RingShape.IconSize((layout.Width < 25 ? Tuning.IconSmallDip : Tuning.IconDip) * unit,
                    Tuning.RingOuterDip * 0.73 * unit, inner + 3 * unit, outer - 5 * unit, layout.Width);
                var image = new Image
                {
                    Source = _icons.For(new AppEntry(app.AppKey, app.Name, [], app)), Width = size, Height = size, IsHitTestVisible = false,
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                Put(image, at);
                _images[new RingHit(RingArea.Bottom, i)] = image;
                if (_pickable && chosen) PutUnpin(i, app.Name, new Point(at.X + size * 0.6, at.Y - size * 0.6));
            }
            else
            {
                var mark = new TextBlock
                {
                    Text = "+", FontSize = 20, Foreground = chosen ? RingArt.Pinned : RingArt.Muted,
                    Width = 40, Height = 28, TextAlignment = TextAlignment.Center, IsHitTestVisible = false,
                };
                Put(mark, at);
            }
        }

        if (focused < 0) return;
        foreach (var child in Children)
            if (child is Button { Tag: int slot } button && slot == focused) Dispatcher.BeginInvoke(() => Keyboard.Focus(button));
    }

    /// <summary>
    /// 上の枠の扇形を、ドラッグの元・落とし先にする（押しても何もしない）。元になれるのはアプリの入った枠だけ。
    /// 落とせるかは Allowed（CanMove）が決め、落とせる時だけ印を出す。
    /// </summary>
    private void TopTarget(RingHit hit, ShapePath tile, bool occupied)
    {
        tile.IsHitTestVisible = true;
        tile.Tag = hit;
        if (occupied) tile.Cursor = Cursors.Hand;
        tile.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _suppressClick = false;
            _pressAt = occupied ? e.GetPosition(this) : null;
            _pressSlot = occupied ? hit : null;
        };
        var (stroke, thickness, fill) = (tile.Stroke, tile.StrokeThickness, tile.Fill);
        _marks[hit] = on =>
        {
            tile.Stroke = on ? SettingsUi.Accent : stroke!;
            tile.StrokeThickness = on ? 4 : thickness;
            tile.Fill = on ? SettingsUi.AccentBack : fill!;
        };
    }

    /// <summary>上の枠の起動中のアプリ（アイコンと、窓が2つ以上なら個数の印。本物の円と同じ位置・色）。押せない。</summary>
    /// <returns>アイコン（ドラッグで掴む絵に使う）。</returns>
    private Image PutRunning(AppEntry entry, Point at, double size, double unit)
    {
        var image = new Image { Source = _icons.For(entry), Width = size, Height = size, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(image, entry.Name);
        Put(image, at);
        if (entry.Windows.Count < 2) return image;
        // 本物は直径 24・文字 15。絵では縮むので、読める大きさを下限にする
        double badge = Math.Max(24 * unit, 14);
        var count = new TextBlock
        {
            Text = $"{entry.Windows.Count}", FontSize = Math.Max(15 * unit, 9), FontWeight = FontWeights.Bold, Foreground = RingArt.Dark,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        Put(new Border
        {
            Width = badge, Height = badge, CornerRadius = new CornerRadius(badge / 2), Background = RingArt.Auto, Child = count, IsHitTestVisible = false,
        }, new Point(at.X + size * 0.4, at.Y - size * 0.4));
        return image;
    }

    private void DrawBlank(Point centre, double inner, double outer, double unit, BottomLayout layout)
    {
        double angle = layout.AngleOf(-1), from = angle - layout.Width / 2 + 0.8, to = angle + layout.Width / 2 - 0.8;
        Children.Add(new ShapePath
        {
            Data = RingArt.Sector(centre, inner + 3 * unit, outer - 1, from, to), Fill = RingArt.Tile,
            Stroke = RingArt.Edge, StrokeThickness = 1, StrokeDashArray = [4, 4], IsHitTestVisible = false,
        });
        Put(new TextBlock
        {
            Text = _pickable ? Strings.AddFromList : Strings.RegisterInSettings, FontSize = 11, Foreground = RingArt.Muted,
            Width = 100, Height = 32, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false,
        }, RingArt.At(centre, Tuning.RingOuterDip * 0.73 * unit, angle));
    }

    private Button SlotButton(int index, BottomSlot slot, ShapePath sector)
    {
        var button = new Button
        {
            Content = sector, Tag = index, Width = Width, Height = Height, Cursor = Cursors.Hand,
            // 背景を持たないので、扇形の所だけが押せる
            Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
        };
        AutomationProperties.SetAutomationId(button, $"slot{index + 1}");
        AutomationProperties.SetName(button, Strings.SlotTitle(index + 1, slot));
        button.Click += (_, _) =>
        {
            // ドラッグで終わった押下は、クリック（選択）にしない
            if (_suppressClick) { _suppressClick = false; return; }
            SlotClicked?.Invoke(index);
        };

        // 登録済みの枠は、絵の中で別の下の枠へドラッグして入れ替えられる（空きへ落とせば移動）。動きは Canvas 側（StartDrag）
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _suppressClick = false;
            _pressAt = slot.Kind == SlotKind.Pinned ? e.GetPosition(this) : null;
            _pressSlot = slot.Kind == SlotKind.Pinned ? new RingHit(RingArea.Bottom, index) : null;
        };

        // 落とせる枠を強調する（描き直さず、この扇形の色だけ変える）
        var (stroke, thickness, fill) = (sector.Stroke, sector.StrokeThickness, sector.Fill);
        void Mark(bool on)
        {
            sector.Stroke = on ? SettingsUi.Accent : stroke!;
            sector.StrokeThickness = on ? 4 : thickness;
            sector.Fill = on ? SettingsUi.AccentBack : fill!;
        }
        _marks[new RingHit(RingArea.Bottom, index)] = Mark;
        void Over(DragEventArgs e)
        {
            bool ok = CanDrop?.Invoke(e.Data) == true;
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true; // 受け付けない物は、外側の「選んでいる枠へ」にも渡さない
            Mark(ok);
        }
        button.AllowDrop = true;
        button.DragEnter += (_, e) => Over(e);
        button.DragOver += (_, e) => Over(e);
        button.DragLeave += (_, _) => Mark(false);
        button.Drop += (_, e) =>
        {
            Mark(false);
            e.Handled = true;
            if (CanDrop?.Invoke(e.Data) == true) SlotDropped?.Invoke(index, e.Data);
        };
        return button;
    }

    /// <summary>選んでいる登録済みの枠に出す小さな「×」。押すと登録を外す。</summary>
    private void PutUnpin(int index, string name, Point at)
    {
        var button = SettingsUi.IconButton(SettingsUi.GlyphClose, Strings.RemoveApp(name), $"unpin{index + 1}", () => UnpinClicked?.Invoke(index), 18);
        button.Background = SettingsUi.Card;
        button.BorderBrush = SettingsUi.Line;
        button.Template = Round;
        ((TextBlock)button.Content).FontSize = 8;
        SetZIndex(button, 100); // 隣の枠のボタンより上
        Put(button, at);
    }

    /// <summary>丸いボタン（×用）。</summary>
    private static readonly ControlTemplate Round = MakeRound();

    private static ControlTemplate MakeRound()
    {
        var circle = new FrameworkElementFactory(typeof(Border));
        circle.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        circle.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        circle.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        circle.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.BorderBrush)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        circle.AppendChild(content);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = circle };
        template.Seal();
        return template;
    }

    private void Put(FrameworkElement element, Point at)
    {
        SetLeft(element, at.X - element.Width / 2);
        SetTop(element, at.Y - element.Height / 2);
        Children.Add(element);
    }
}
