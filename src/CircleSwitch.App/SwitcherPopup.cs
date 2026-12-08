using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CircleSwitch.Core;
using ShapePath = System.Windows.Shapes.Path;

namespace CircleSwitch.App;

/// <param name="Top">長さ＝今の枠数。null は空き。</param>
/// <param name="Bottom">添字が下の枠番号（長さ＝下の最大数）。null は未登録。</param>
/// <param name="Layout">下の並び（どの枠を何度に出すか）。</param>
/// <param name="Running">下に登録していない起動中のアプリ（枠からあふれた物も含む）。「+」の候補。</param>
internal sealed record RingContent(IReadOnlyList<AppEntry?> Top, IReadOnlyList<AppEntry?> Bottom, BottomLayout Layout, IReadOnlyList<AppEntry> Running);

/// <param name="Window">外周で指した窓。null は、アプリのアイコンの上。</param>
internal sealed record Pick(AppEntry Entry, AppWindowInfo? Window);

/// <summary>
/// 円と外周リング（段階2・3）。フォーカスを奪わない。起動時に1個だけ作り、フックの中からは作らない。
/// 塗ってある環だけがクリックを受ける。透明な中央と外は Windows が下の窓へ通す。
/// </summary>
internal sealed class SwitcherPopup : Window
{
    /// <param name="Auto">上（起動中の自動）の枠か。下は登録と空きだけ（2026-11-24 に下の自動は廃止）。</param>
    /// <param name="Parts">この枠が描いた物。その枠だけ描き直す時に外す。</param>
    private sealed record Tile(RingHit Hit, bool Auto, AppEntry? Entry, ShapePath Shape, Image? Icon, TextBlock? Badge, FrameworkElement? Mark, Brush Accent, Brush HoverFill,
        double Angle, double Width, IReadOnlyList<UIElement> Parts)
    {
        /// <summary>登録0個の自動角度で、何も選べない下半分。</summary>
        public bool Blank => Hit.Area == RingArea.Bottom && Hit.Slot < 0;
    }

    private const double Outer = Tuning.RingOuterDip;
    private const double Extent = (Outer + 3) * 2; // 線の太さぶんの余白
    private static readonly Point Middle = new(Extent / 2, Extent / 2);

    private readonly Canvas _canvas = new() { Width = Extent, Height = Extent };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly CentreLabel _label = new((Tuning.RingInnerDip - 2) * 2);
    private readonly IconStore _icons = new();
    private readonly Dictionary<ImageSource, ImageSource> _grey = [];
    private readonly DispatcherTimer _hover;
    private List<Tile> _tiles = [];
    private RingShape? _shape;
    private Tile? _hovered;
    private RingArea? _hoveredArea;
    private IntPtr _hwnd;
    private Pick? _middlePressed;

    private readonly BranchWindow _outerRing = new();
    private readonly BranchTracker _tracker;
    private readonly HashSet<long> _closed = [];
    private readonly HashSet<long> _minimized = [];
    private Tile? _open;
    private IReadOnlyList<AppWindowInfo> _openWindows = [], _pageWindows = [];
    private BranchLayout? _branch;
    private ScreenRect _work;
    private int _page, _lit = -1;
    private double _userScale = Tuning.RingScalePercent / 100.0, _inner = Tuning.RingInnerDip;
    private BranchSort _sort = Tuning.DefaultBranchSort;
    private RingContent? _content;
    private readonly IconDrag _drag = new();
    private readonly Dictionary<AppEntry, int> _closeLeft = new(ReferenceEqualityComparer.Instance);
    private ScreenPoint _pressedAt;
    private bool _pressedOnIcon;
    private Window? _captured;
    private Image? _ghost;
    private int? _adding;
    private AppEntry? _addOwner;
    private readonly Dictionary<long, AppEntry> _candidates = [];
    /// <summary>「+」の候補から登録し終えた（外周は残すが、もう選べない）。登録した物。</summary>
    private AppEntry? _addDone;
    private readonly HashSet<long> _taken = [];

    internal event Action<ScreenPoint>? Clicked;
    internal event Action<Pick>? MiddleClicked;
    internal event Action<MenuShape>? MenuChanged;
    internal event Action<RingHit, RingHit>? Dropped;

    internal bool IsDragging => _drag.IsDragging;

    internal void Configure(AppSettings settings)
    {
        _userScale = Tuning.RingScalePercent / 100.0 * settings.RingPercent / 100.0;
        _inner = Tuning.RingInnerDip * settings.CentrePercent / 100.0;
        _sort = settings.Sort;
        _label.SetDiameter((_inner - 2) * 2);
    }

    internal SwitcherPopup()
    {
        Title = Strings.PopupTitle;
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
        Content = _canvas;
        _canvas.LayoutTransform = _scale;

        _tracker = new BranchTracker(
            hit => BranchList.HasBranch(_tiles.Find(t => t.Hit == hit)?.Entry),
            Tuning.BranchGraceMilliseconds, Tuning.BranchJitterPixels);
        TakeClicks(this);
        TakeClicks(_outerRing);

        _hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Tuning.PollMilliseconds * 2) };
        _hover.Tick += (_, _) => Follow(Native.CursorPosition());
        Closed += (_, _) =>
        {
            _label.Close();
            _outerRing.Close();
        };
    }

    private void TakeClicks(Window window)
    {
        window.PreviewMouseLeftButtonDown += (_, _) => PressLeft(window, Native.CursorPosition());
        window.PreviewMouseMove += (_, _) =>
        {
            if (_drag.IsPressed) MoveLeft(Native.CursorPosition());
        };
        window.PreviewMouseLeftButtonUp += (_, _) => ReleaseLeft(Native.CursorPosition());
        // 他の窓に奪われた。離しは届かないので、何もしなかったことにする
        window.LostMouseCapture += (_, _) =>
        {
            if (_captured == window && !window.IsMouseCaptured) CancelLeft();
        };

        // 押した物と離した物が同じ時だけ。連打の2回目は数えない（2窓目を誤って閉じない）
        window.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
                _middlePressed = e.ClickCount == 1 && !_drag.IsPressed ? PickAt(Native.CursorPosition()) : null;
        };
        window.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            var pressed = _middlePressed;
            _middlePressed = null;
            if (pressed is null || PickAt(Native.CursorPosition()) is not { } now) return;
            if (ReferenceEquals(pressed.Entry, now.Entry) && ReferenceEquals(pressed.Window, now.Window)) MiddleClicked?.Invoke(pressed);
        };
    }

    internal void Prepare(RingContent sample)
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(style | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnMessage);
        _label.Prepare();
        _outerRing.Prepare(OnMessage);

        // 初回の描画とアイコン読込が遅いので、入力の監視を始める前に画面外で1回描く
        Fill(sample);
        var away = new ScreenPoint(-32000, -32000);
        double factor = _userScale * PhysicalPlacement.ScaleAt(Native.CursorPosition()); // 本番と同じ大きさで描く
        PhysicalPlacement.Centre(this, _hwnd, _scale, Extent, factor, away);
        Show();
        _label.ShowAt(away, factor);
        _outerRing.ShowAt(away, factor);
        UpdateLayout();
        Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Dismiss();
    }

    private static IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != Native.WM_MOUSEACTIVATE) return IntPtr.Zero;
        handled = true;
        return new IntPtr(Native.MA_NOACTIVATE);
    }

    /// <returns>物理ピクセルでの円。中心は画面端では内側へずれる。</returns>
    internal RingShape ShowAt(RingContent content, ScreenPoint cursor)
    {
        CancelLeft();
        Fill(content);
        ResetBranch();
        _closed.Clear();
        _closeLeft.Clear();

        var work = Native.WorkAreaAt(cursor);
        _work = work;
        var (centre, factor) = RingPlacement.For(cursor, work, PhysicalPlacement.ScaleAt(cursor), _userScale, Extent);
        _shape = new RingShape(centre, _inner * factor, Outer * factor, content.Top.Count) { Bottom = content.Layout };
        Highlight(centre);

        // 見せる前に位置決めと描画を終える。見えてから動かすと、ずれた位置から飛んで来るように見える。
        Native.SetCloak(_hwnd, true);
        _label.Cloak(true);
        _outerRing.Cloak(true);

        PhysicalPlacement.Centre(this, _hwnd, _scale, Extent, factor, centre);
        Show();
        UpdateLayout();
        PhysicalPlacement.Centre(this, _hwnd, _scale, Extent, factor, centre);
        _label.ShowAt(centre, factor);
        _outerRing.ShowAt(centre, factor);

        // 描画が済んでから見せる。ここで Invoke して待つと、離した合図が割り込んで消えない円が残るので待たない。
        var shape = _shape;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!ReferenceEquals(shape, _shape)) return; // その前に閉じられた
            // 画面をまたいだ拡大率の変更通知で、大きさが変えられていることがある。見せる直前に合わせ直す
            PhysicalPlacement.Centre(this, _hwnd, _scale, Extent, factor, centre);
            _label.Realign();
            _outerRing.Realign();
            Native.SetCloak(_hwnd, false);
            _label.Cloak(false);
            _outerRing.Cloak(false);
        });

        _hover.Start();
        return _shape;
    }

    internal Pick? PickAt(ScreenPoint point)
    {
        // 登録の候補は窓ではない。右クリックの最小化・ホイールクリックの閉じるに渡さない
        if (_adding is not null && _branch?.Hit(point) >= 0) return null;
        if (_open?.Entry is { } parent && _branch is { } branch)
        {
            int child = branch.Hit(point);
            if (child >= 0) return new Pick(parent, _pageWindows[child]);
        }
        return TileAt(point)?.Entry is { } entry ? new Pick(entry, null) : null;
    }

    internal int? AddingSlot => _adding;

    internal int? EmptyPinnedSlotAt(ScreenPoint point) =>
        TileAt(point) is { Entry: null, Auto: false, Blank: false } tile && !(_branch?.Hit(point) >= 0) ? tile.Hit.Slot : null;

    internal (int Slot, AppEntry App)? CandidateAt(ScreenPoint point)
    {
        if (_adding is not { } slot || _addDone is not null || _branch is not { } branch) return null;
        int child = branch.Hit(point);
        return child >= 0 ? (slot, _candidates[_pageWindows[child].Handle]) : null;
    }

    /// <summary>「+」の外周に、登録できる起動中のアプリを並べる。</summary>
    internal void StartAdding(int slot)
    {
        if (_shape is null || _content is not { } content || _adding == slot) return;
        if (_tiles.Find(t => t.Hit == new RingHit(RingArea.Bottom, slot)) is not { } tile) return;
        ResetBranch();

        var items = new List<AppWindowInfo>();
        foreach (var app in content.Running
            .Where(a => RegisteredApp.FromRunning(a.AppKey, a.Name) is not null)
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            long id = -(items.Count + 1); // 本物の窓の番号と混ざらない印
            _candidates[id] = app;
            items.Add(new AppWindowInfo(id, app.AppKey, app.Name, app.Name, 0));
        }
        _adding = slot;
        _addOwner = new AppEntry("add:", "", items, null);
        _open = tile;
        _openWindows = items;
        DrawBranch(animate: true);
        Highlight(Native.CursorPosition());
    }

    internal void StopAdding()
    {
        if (_adding is null || _shape is null) return;
        ResetBranch();
        _hoveredArea = null; // 中央の文字を更新させる
        MenuChanged?.Invoke(new MenuShape(_shape));
    }

    /// <summary>
    /// 「+」の候補から登録した。登録した枠と、そのアプリがいた上の枠だけを書き換える。
    /// 円ごと描き直さない（開いている外周が消え、その上で押すと「外のクリック」になって円が閉じる）。
    /// 候補の外周は同じ並びのまま残し（登録した物は薄くする）、もう選べなくする。カーソルが円へ戻ったら閉じる。
    /// </summary>
    /// <param name="old">候補だった実体（上の枠・閉じる指示の印の照合用）。</param>
    internal void Registered(int slot, AppEntry old, AppEntry entry, RingContent content)
    {
        _content = content;
        foreach (var tile in _tiles.ToArray())
        {
            if (tile.Hit == new RingHit(RingArea.Bottom, slot)) Replace(tile, entry);
            else if (tile.Entry is { } e && string.Equals(e.AppKey, entry.AppKey, StringComparison.OrdinalIgnoreCase)) Replace(tile, null);
        }
        if (_closeLeft.Remove(old, out int left)) MarkClose(entry, null, left);
        if (_adding == slot)
        {
            _addDone = entry;
            foreach (var (id, candidate) in _candidates)
                if (ReferenceEquals(candidate, old)) _taken.Add(id);
            _outerRing.MarkClosed(BranchClosed);
        }
        _hoveredArea = null; // 中央の文字を更新させる
        Highlight(Native.CursorPosition());
    }

    /// <summary>1枠だけ描き直す。他の枠・外周には触れない。</summary>
    private void Replace(Tile old, AppEntry? entry)
    {
        foreach (var part in old.Parts) _canvas.Children.Remove(part);
        var next = BuildTile(old.Hit, entry, old.Angle, old.Width);
        _tiles[_tiles.IndexOf(old)] = next;
        if (ReferenceEquals(_hovered, old)) _hovered = null; // 次の Highlight で塗り直す
        if (ReferenceEquals(_open, old)) _open = next;
    }

    /// <summary>
    /// 表示中に起動したアプリ。その枠だけを起動中の見た目へ書き換える。
    /// 円ごと描き直さない（開いている外周が消え、その上で押すと「外のクリック」になって円が閉じる）。
    /// </summary>
    internal void MarkOpened(AppEntry old, AppEntry opened, RingContent content)
    {
        _content = content;
        int index = _tiles.FindIndex(t => ReferenceEquals(t.Entry, old));
        if (index < 0 || _tiles[index] is not { Icon: { } icon } tile) return;

        icon.Source = _icons.For(opened);
        icon.Opacity = 1;
        AutomationProperties.SetHelpText(icon, StateText(opened));
        var at = new Point(Canvas.GetLeft(icon) + icon.Width / 2, Canvas.GetTop(icon) + icon.Height / 2);
        int first = _canvas.Children.Count;
        var (mark, badge) = AddRunningMarks(opened, at, icon.Width, tile.Accent);
        var added = new List<UIElement>();
        for (int i = first; i < _canvas.Children.Count; i++) added.Add(_canvas.Children[i]);

        var next = tile with { Entry = opened, Mark = mark, Badge = badge, Parts = [.. tile.Parts, .. added] };
        _tiles[index] = next;
        if (ReferenceEquals(_hovered, tile)) _hovered = next;
        if (ReferenceEquals(_open, tile)) _open = next;
        ShowMinimized(next);
        _hoveredArea = null; // 中央の文字を「起動」から書き換えさせる
    }

    private void Follow(ScreenPoint point)
    {
        if (_shape is null) return;
        if (_drag.IsPressed)
        {
            // 押している間は外周の開き先を変えない
            MoveLeft(point);
            if (!_drag.IsDragging) Highlight(point);
            return;
        }
        if (_adding is not null)
        {
            // 選ぶまで候補を出しておく（斜めに向かう途中で、隣の外周に奪われない）。
            // 登録し終えた後は、カーソルが円の上（中央を含む）へ戻ったら閉じて普段どおりに戻す
            bool back = _addDone is not null && !(_branch?.Hit(point) >= 0) && _shape.Hit(point).Area != RingArea.Outside;
            if (!back)
            {
                Highlight(point);
                return;
            }
            StopAdding();
        }
        var open = _tracker.Update(_shape, point, Environment.TickCount64);
        if (open != _open?.Hit) OpenBranch(open is { } hit ? _tiles.Find(t => t.Hit == hit) : null);
        Highlight(point);
    }

    private void ResetBranch()
    {
        _tracker.Reset();
        _outerRing.Clear();
        _open = null;
        _adding = null;
        _addOwner = null;
        _addDone = null;
        _taken.Clear();
        _candidates.Clear();
        _branch = null;
        _openWindows = _pageWindows = [];
        _page = 0;
        _lit = -1;
    }

    private void OpenBranch(Tile? tile)
    {
        _open = tile;
        _page = 0;
        _openWindows = tile?.Entry is { } entry ? BranchList.Order(entry, _sort) : [];
        DrawBranch(animate: true);
    }

    internal void Page(int step)
    {
        if (_open is null) return;
        int next = BranchList.StepPage(_page, step, _openWindows.Count);
        if (next == _page) return;
        _page = next;
        DrawBranch(animate: false);
        Highlight(Native.CursorPosition());
    }

    private void DrawBranch(bool animate)
    {
        if (_shape is null) return;
        _lit = -1;
        _hoveredArea = null; // 中央の文字を更新させる

        var owner = _adding is null ? _open?.Entry : _addOwner;
        if (_open is not { } tile || owner is not { } entry || _openWindows.Count == 0)
        {
            _branch = null;
            _pageWindows = [];
            _outerRing.Clear();
        }
        else
        {
            double angle = tile.Angle;
            _pageWindows = BranchList.Page(_openWindows, _page);
            _branch = BranchLayout.Create(_shape.Centre, _shape.Outer, angle, _pageWindows.Count, _work);
            _outerRing.Draw(_branch, _pageWindows, entry, w => _icons.For(_candidates.GetValueOrDefault(w.Handle) ?? entry), tile.Accent, tile.HoverFill, Outer / _shape.Outer, BranchClosed, IsMinimized, animate);
        }
        MenuChanged?.Invoke(new MenuShape(_shape, _branch, BranchList.PageCount(_openWindows.Count)));
    }

    private bool IsClosed(AppWindowInfo window) => _closed.Contains(window.Handle);

    /// <summary>外周で薄くする物。「+」の外周では、登録し終えた候補（閉じる指示と同じ印）。</summary>
    private bool BranchClosed(AppWindowInfo window) =>
        _adding is null ? IsClosed(window) : _taken.Contains(window.Handle);

    private Tile? TileAt(ScreenPoint point)
    {
        if (_shape is null) return null;
        var hit = _shape.Hit(point);
        return _tiles.Find(t => t.Hit == hit);
    }

    private bool IsMinimized(AppWindowInfo window) => _minimized.Contains(window.Handle);

    /// <summary>閉じる指示をしていない窓が、全部最小化か。</summary>
    private bool IsAllMinimized(AppEntry entry)
    {
        int left = 0;
        foreach (var window in entry.Windows)
        {
            if (IsClosed(window)) continue;
            if (!IsMinimized(window)) return false;
            left++;
        }
        return left > 0;
    }

    private void ShowMinimized(Tile tile)
    {
        if (tile is not { Entry: { } entry, Icon: { } icon, Mark: { } mark } || !entry.IsRunning) return;
        bool all = IsAllMinimized(entry);
        mark.Visibility = all ? Visibility.Visible : Visibility.Hidden;
        if (icon.Opacity < 0.5) return; // 閉じる指示済みの表示を優先
        icon.Opacity = all ? 0.7 : 1;
        if (all) AutomationProperties.SetHelpText(icon, Strings.MinimizedState);
        else if (AutomationProperties.GetHelpText(icon) == Strings.MinimizedState)
            AutomationProperties.SetHelpText(icon, entry.Windows.Count > 1 ? Strings.WindowCount(entry.Windows.Count) : "");
    }

    internal void MarkMinimized(AppWindowInfo window)
    {
        _minimized.Add(window.Handle);
        RefreshMinimized();
    }

    internal void MarkRestored(AppWindowInfo window)
    {
        if (_minimized.Remove(window.Handle)) RefreshMinimized();
    }

    private void RefreshMinimized()
    {
        foreach (var tile in _tiles) ShowMinimized(tile);
        _outerRing.MarkMinimized(IsMinimized, BranchClosed);
        _hoveredArea = null; // 中央の文字を更新させる
    }

    /// <summary>円を出したまま他の窓を前へ出しても、その下に隠れないようにする。フォーカスは奪わない。</summary>
    internal void RaiseToTop()
    {
        foreach (var handle in new[] { _outerRing.Handle, _hwnd, _label.Handle })
            Native.SetWindowPos(handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>枠を消さず・詰めずに書き換える。位置が動くと、次のクリックで隣のアプリを閉じてしまう。</summary>
    internal void MarkClose(AppEntry entry, AppWindowInfo? window, int remaining)
    {
        if (window is not null) _closed.Add(window.Handle);
        _closeLeft[entry] = remaining;
        _outerRing.MarkClosed(BranchClosed);
        if (_tiles.Find(t => ReferenceEquals(t.Entry, entry)) is not { Icon: { } icon } tile) return;
        AutomationProperties.SetHelpText(icon, remaining > 0 ? Strings.Remaining(remaining) : Strings.AllCloseRequested);
        if (remaining == 0)
        {
            icon.Opacity = 0.25;
            if (tile.Mark is { } mark) mark.Visibility = Visibility.Hidden;
        }
        if (tile.Badge is { } badge)
        {
            badge.Text = $"{remaining}";
            ((UIElement)badge.Parent).Visibility = remaining > 0 ? Visibility.Visible : Visibility.Hidden;
        }
        _hoveredArea = null; // 中央の文字を更新させる
    }

    private void PressLeft(Window window, ScreenPoint point)
    {
        if (_shape is null) return;
        var hit = _shape.Hit(point);
        bool onBranch = _branch?.Hit(point) >= 0;
        _pressedAt = point;
        _pressedOnIcon = !onBranch && TileAt(point)?.Entry is not null;
        _drag.Press(hit, _pressedOnIcon, point, Tuning.DragDip * _shape.Outer / Outer);
        // 中央や外へ動かしても離しを受け取る。下のアプリへ抜けさせない
        if (window.CaptureMouse()) _captured = window;
    }

    private void MoveLeft(ScreenPoint point)
    {
        if (_shape is null) return;
        var hit = _shape.Hit(point);
        if (_drag.Move(hit, point)) BeginDrag();
        if (_drag.IsDragging) ShowDrag(hit, point);
    }

    private void ReleaseLeft(ScreenPoint point)
    {
        if (_shape is null || !_drag.IsPressed) return;
        var from = _drag.Source;
        bool wasDragging = _drag.IsDragging;
        var hit = _shape.Hit(point);
        var result = _drag.Release(hit, point);
        ReleaseCapture();
        if (wasDragging) EndDrag();

        // アイコンのクリックは、手ぶれで隣へ出ても押した方
        if (result == LeftRelease.Click) Clicked?.Invoke(_pressedOnIcon ? _pressedAt : point);
        else if (result == LeftRelease.Drop && DropAt(from, hit) != DropAction.None)
            Dropped?.Invoke(from, hit);
    }

    /// <summary>そこへ落としたら何が起きるか（判断は Core）。</summary>
    private DropAction DropAt(RingHit from, RingHit to) =>
        SlotDrop.Decide(from, to, _tiles.Find(t => t.Hit == from)?.Entry, _tiles.Find(t => t.Hit == to)?.Entry);

    private void CancelLeft()
    {
        bool wasDragging = _drag.IsDragging;
        _drag.Cancel();
        ReleaseCapture();
        if (wasDragging) EndDrag();
    }

    private void ReleaseCapture()
    {
        var window = _captured;
        _captured = null;
        window?.ReleaseMouseCapture();
    }

    private void BeginDrag()
    {
        if (_shape is null || _tiles.Find(t => t.Hit == _drag.Source) is not { Icon: { } icon }) return;
        _middlePressed = null;
        ResetBranch();
        MenuChanged?.Invoke(new MenuShape(_shape));
        _ghost = new Image { Source = icon.Source, Width = icon.Width, Height = icon.Height, IsHitTestVisible = false };
        _canvas.Children.Add(_ghost);
        icon.Visibility = Visibility.Hidden;
    }

    private void ShowDrag(RingHit hit, ScreenPoint point)
    {
        if (_shape is null || _ghost is null) return;
        double factor = _shape.Outer / Outer;
        Canvas.SetLeft(_ghost, Middle.X + (point.X - _shape.Centre.X) / factor - _ghost.Width / 2);
        Canvas.SetTop(_ghost, Middle.Y + (point.Y - _shape.Centre.Y) / factor - _ghost.Height / 2);

        var target = _tiles.Find(t => t.Hit == hit);
        if (_hovered is { } old && !ReferenceEquals(old, target)) Paint(old, hover: false);
        _hovered = target;
        _hoveredArea = null;

        var source = _tiles.Find(t => t.Hit == _drag.Source);
        bool onSource = hit == _drag.Source;
        var action = target is null ? DropAction.None : DropAt(_drag.Source, hit);
        bool can = action != DropAction.None;
        if (target is not null)
        {
            Paint(target, hover: false);
            if (can)
            {
                target.Shape.Stroke = target.Accent;
                target.Shape.StrokeThickness = 2.5;
            }
        }
        string text = action switch
        {
            DropAction.Pin when target?.Entry is null => Strings.DragPin,
            DropAction.Unpin when target?.Entry is null => Strings.DragUnpin,
            DropAction.None => target is null || onSource ? Strings.DragCancel : Strings.DragBlocked,
            _ => Strings.DragSwap,
        };
        _label.Set(source?.Entry?.Name ?? "", text, can ? target!.Accent : RingArt.Muted);
    }

    private void EndDrag()
    {
        if (_ghost is { } ghost) _canvas.Children.Remove(ghost);
        _ghost = null;
        foreach (var tile in _tiles)
        {
            if (tile.Icon is { } icon) icon.Visibility = Visibility.Visible;
            Paint(tile, hover: false);
        }
        _hovered = null;
        _hoveredArea = null;
    }

    /// <summary>
    /// ドラッグで落とした後の描き直し（外周はドラッグを始めた時に閉じている）。
    /// この表示中に付いた印（最小化・閉じる指示）は引き継ぐ。下の並びが変われば当たり判定も変える。
    /// </summary>
    /// <param name="replaced">登録が変わって別の実体になった物（古い → 新しい）。閉じる指示の印を移す。</param>
    internal void Rearrange(RingContent content, IReadOnlyDictionary<AppEntry, AppEntry> replaced)
    {
        var minimized = new HashSet<long>(_minimized);
        var closeLeft = _closeLeft.ToArray();
        ResetBranch();
        _closeLeft.Clear();
        if (_shape is not null) _shape = _shape with { Bottom = content.Layout };
        Fill(content);
        _minimized.Clear();
        _minimized.UnionWith(minimized);
        foreach (var (entry, left) in closeLeft) MarkClose(replaced.GetValueOrDefault(entry, entry), null, left);
        RefreshMinimized();
        if (_shape is null) return;
        MenuChanged?.Invoke(new MenuShape(_shape));
        Highlight(Native.CursorPosition());
    }

    internal void Dismiss()
    {
        _middlePressed = null;
        _hover.Stop();
        CancelLeft();
        ResetBranch();
        _outerRing.Hide();
        _shape = null;
        _hovered = null;
        _hoveredArea = null;
        _label.Hide();
        Hide();
    }

    /// <summary>入力を使わない見た目の確認用。画面には出さない。</summary>
    /// <param name="transparent">背景を塗らない（README の画像用。--demo）。</param>
    internal void SaveSnapshot(RingContent content, string file, bool transparent = false)
    {
        Fill(content);
        // 窓が複数あるアプリがあれば、その外周も描く
        var first = _tiles.Find(t => BranchList.HasBranch(t.Entry)) ?? _tiles.Find(t => t.Entry is not null);
        if (first is not null) Paint(first, hover: true);
        bool branched = first is not null && BranchList.HasBranch(first.Entry);
        if (branched)
        {
            var centre = new ScreenPoint(2000, 2000);
            double angle = first!.Angle;
            var page = BranchList.Page(BranchList.Order(first.Entry!, _sort), 0);
            var layout = BranchLayout.Create(centre, Outer, angle, page.Count, new ScreenRect(0, 0, 4000, 4000));
            _outerRing.Draw(layout, page, first.Entry!, _ => _icons.For(first.Entry!), first.Accent, first.HoverFill, 1, IsClosed, IsMinimized, animate: false);
        }
        _outerRing.Visual.Measure(new Size(BranchWindow.Extent, BranchWindow.Extent));
        _outerRing.Visual.Arrange(new Rect(0, 0, BranchWindow.Extent, BranchWindow.Extent));
        _outerRing.Visual.UpdateLayout();
        double all = branched ? BranchWindow.Extent : Extent, shift = (all - Extent) / 2;
        _canvas.Measure(new Size(Extent, Extent));
        _canvas.Arrange(new Rect(0, 0, Extent, Extent));
        _canvas.UpdateLayout();

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            if (!transparent) dc.DrawRectangle(Brushes.DimGray, null, new Rect(0, 0, all, all));
            if (branched)
            {
                // VisualBrush は描いてある範囲だけを写すので、窓全体の座標で切り出す
                dc.DrawRectangle(new VisualBrush(_outerRing.Visual) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, all, all) }, null, new Rect(0, 0, all, all));
            }
            dc.PushTransform(new TranslateTransform(shift, shift));
            dc.DrawRectangle(new VisualBrush(_canvas) { Stretch = Stretch.None }, null, new Rect(0, 0, Extent, Extent));
            dc.DrawEllipse(RingArt.Base, new Pen(RingArt.Edge, 1.5), Middle, _inner - 2, _inner - 2);
            if (first?.Entry is { } entry)
            {
                var text = new FormattedText(entry.Name, System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 16, RingArt.Ink, 1.0)
                {
                    MaxTextWidth = (_inner - 16) * 2,
                    MaxLineCount = 2,
                    TextAlignment = TextAlignment.Center,
                };
                dc.DrawText(text, new Point(Middle.X - (_inner - 16), Middle.Y - text.Height / 2));
            }
        }
        int pixels = (int)(all * 2 * _userScale);
        var bitmap = new RenderTargetBitmap(pixels, pixels, 192 * _userScale, 192 * _userScale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        png.Save(stream);
    }

    private void Highlight(ScreenPoint point)
    {
        if (_shape is null) return;
        var hit = _shape.Hit(point);
        int child = _branch?.Hit(point) ?? -1;
        // 光るのは、今離したら選ばれる物だけ（子の上では、その親も）
        var tile = child >= 0 ? _open : _tiles.Find(t => t.Hit == hit);
        if (ReferenceEquals(tile, _hovered) && hit.Area == _hoveredArea && child == _lit) return;

        _outerRing.Light(child);
        _lit = child;
        if (_hovered is { } old) Paint(old, hover: false);
        if (tile is not null) Paint(tile, hover: true);
        _hovered = tile;
        _hoveredArea = hit.Area;

        int pages = tile is not null && ReferenceEquals(tile, _open) ? BranchList.PageCount(_openWindows.Count) : 1;
        string position = pages > 1 ? "  " + Strings.Page(_page, pages) : "";

        if (_adding is not null && child >= 0 && _addDone is { } done)
        {
            _label.Set(done.Name, Strings.AddDone, RingArt.Pinned);
        }
        else if (_adding is not null && child >= 0)
        {
            _label.Set(_pageWindows[child].Title, Strings.AddHere + position, RingArt.Pinned);
        }
        else if (child >= 0 && tile?.Entry is { } owner)
        {
            var window = _pageWindows[child];
            bool closed = IsClosed(window);
            _label.Set(BranchList.Label(window.Title, owner.Name),
                (closed ? Strings.AllCloseRequested : IsMinimized(window) ? Strings.MinimizedState : Strings.ActionSwitch) + position,
                closed ? RingArt.Muted : tile.Accent);
        }
        else if (tile is null) _label.Set("", Strings.Cancelled, RingArt.Danger);
        else if (tile.Blank) _label.Set("", Strings.RegisterInSettings, RingArt.Muted);
        else if (tile is { Entry: null, Auto: false })
        {
            string action = _adding != tile.Hit.Slot ? Strings.AddClick
                : _openWindows.Count > 0 ? Strings.AddChoose : Strings.AddNoCandidates;
            _label.Set("", action + position, RingArt.Pinned);
        }
        else if (tile.Entry is not { } entry) _label.Set("", Strings.EmptySlot, RingArt.Muted);
        else if (tile.Icon is { } icon && icon.Opacity < 0.5) _label.Set(entry.Name, Strings.AllCloseRequested, RingArt.Muted);
        else
        {
            string action = (!entry.IsRunning ? Strings.ActionLaunch : IsAllMinimized(entry) ? Strings.MinimizedState : Strings.ActionSwitch) + position;
            // 窓が1つなら外周が出ないので、その窓の題名（ファイル名）を大きく、アプリ名を下の行へ（2026-12-08 ユーザー指示）
            string title = entry.Windows.Count == 1 ? BranchList.Label(entry.Windows[0].Title, entry.Name) : entry.Name;
            if (title == entry.Name) _label.Set(entry.Name, action, tile.Accent);
            else _label.Set(title, Strings.AppAndAction(entry.Name, action), tile.Accent);
        }
    }

    private static void Paint(Tile tile, bool hover)
    {
        bool empty = tile.Entry is null && (tile.Auto || tile.Blank);
        tile.Shape.Fill = hover && tile.Entry is not null ? tile.HoverFill : empty ? RingArt.EmptyTile : RingArt.Tile;
        // 「+」も押せると分かるよう縁だけ光らせる（面は塗らない）。何も選べない下半分は光らせない
        bool outline = hover && (tile.Entry is not null || !(tile.Auto || tile.Blank));
        tile.Shape.Stroke = outline ? tile.Accent : empty ? RingArt.EmptyEdge : RingArt.Edge;
        tile.Shape.StrokeThickness = outline ? 2.5 : 1.2;
    }

    private void Fill(RingContent content)
    {
        _canvas.Children.Clear();
        _content = content;
        _ghost = null;
        _tiles = [];
        _minimized.Clear();
        _hovered = null;
        _hoveredArea = null;

        // 隙間からクリックが抜けないよう、環の全面に下地を塗る
        _canvas.Children.Add(new ShapePath { Data = RingArt.Donut(Middle, _inner, Outer), Fill = RingArt.Base });

        int count = content.Top.Count;
        for (int i = 0; i < count; i++)
            _tiles.Add(BuildTile(new RingHit(RingArea.Top, i), content.Top[i], RingShape.TopAngle(i, count), RingShape.TopWidth(count)));
        var layout = content.Layout;
        if (layout.IsBlank) _tiles.Add(BuildTile(new RingHit(RingArea.Bottom, -1), null, layout.AngleOf(-1), layout.Width));
        foreach (int slot in layout.Slots)
            _tiles.Add(BuildTile(new RingHit(RingArea.Bottom, slot), content.Bottom.ElementAtOrDefault(slot), layout.AngleOf(slot), layout.Width));
    }

    /// <summary>1枠を描いて返す（_tiles へは呼ぶ側が入れる）。</summary>
    private Tile BuildTile(RingHit hit, AppEntry? entry, double angle, double width)
    {
        int first = _canvas.Children.Count;
        bool auto = hit.Area == RingArea.Top;
        bool blank = hit.Area == RingArea.Bottom && hit.Slot < 0;
        var accent = auto ? RingArt.Auto : RingArt.Pinned;
        double from = angle - width / 2 + 0.8, to = angle + width / 2 - 0.8;

        var shape = new ShapePath { Data = RingArt.Sector(Middle, _inner + 3, Outer - 1, from, to) };
        if ((auto || blank) && entry is null) shape.StrokeDashArray = [4, 4];
        _canvas.Children.Add(shape);
        if (!(auto || blank) || entry is not null)
            _canvas.Children.Add(new ShapePath { Data = RingArt.Sector(Middle, Outer - 5, Outer - 1, from, to), Fill = accent });

        var at = RingArt.At(Middle, Outer * 0.73, angle);
        Image? icon = null;
        FrameworkElement? mark = null;
        TextBlock? badge = null;

        if (entry is null && blank)
        {
            // 何も選べない下半分。押しても何もしない（取消にもしない）。中央に「設定画面から登録」と出す
        }
        else if (entry is null)
        {
            FrameworkElement mark0 = auto
                ? new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Stroke = RingArt.EmptyEdge, StrokeThickness = 1.5 }
                : new TextBlock { Text = "+", FontSize = 22, Width = 22, Height = 30, TextAlignment = TextAlignment.Center, Foreground = RingArt.Muted };
            Put(mark0, at);
        }
        else
        {
            // 枠に収まる大きさまで縮める（2026-11-25。設定画面の絵 RingDiagram と同じ計算）
            double size = RingShape.IconSize(width < 25 ? Tuning.IconSmallDip : Tuning.IconDip, Outer * 0.73, _inner + 3, Outer - 5, width);
            var source = _icons.For(entry);
            if (!entry.IsRunning)
            {
                if (!_grey.TryGetValue(source, out var grey)) _grey[source] = grey = RingArt.Grey(source);
                source = grey;
            }
            icon = new Image { Source = source, Width = size, Height = size, Opacity = entry.IsRunning ? 1 : 0.55 };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);

            // 自動試験と読み上げのための目印
            AutomationProperties.SetAutomationId(icon, "app:" + Path.GetFileNameWithoutExtension(entry.AppKey));
            AutomationProperties.SetName(icon, entry.Name);
            AutomationProperties.SetHelpText(icon, StateText(entry));
            Put(icon, at);
            (mark, badge) = AddRunningMarks(entry, at, size, accent);
        }

        var parts = new List<UIElement>();
        for (int i = first; i < _canvas.Children.Count; i++) parts.Add(_canvas.Children[i]);
        var tile = new Tile(hit, auto, entry, shape, icon, badge, mark, accent, auto ? RingArt.AutoHover : RingArt.PinnedHover, angle, width, parts);
        Paint(tile, hover: false);
        ShowMinimized(tile);
        return tile;
    }

    private static string StateText(AppEntry entry) => entry.Windows.Count switch
    {
        0 => Strings.NotRunning,
        1 => "",
        var n => Strings.WindowCount(n),
    };

    /// <summary>起動中のアプリの印（最小化・窓の個数）。</summary>
    private (FrameworkElement? Mark, TextBlock? Badge) AddRunningMarks(AppEntry entry, Point at, double size, Brush accent)
    {
        if (!entry.IsRunning) return (null, null);
        var mark = RingArt.MinimizedMark(22);
        Put(mark, new Point(at.X + size * 0.4, at.Y + size * 0.4));
        foreach (var window in entry.Windows)
            if (window.Minimized) _minimized.Add(window.Handle);

        if (entry.Windows.Count < 2) return (mark, null);
        var badge = new TextBlock { Text = $"{entry.Windows.Count}", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = RingArt.Dark, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = accent, Child = badge };
        Put(dot, new Point(at.X + size * 0.4, at.Y - size * 0.4));
        return (mark, badge);
    }

    private void Put(FrameworkElement element, Point centre)
    {
        Canvas.SetLeft(element, centre.X - element.Width / 2);
        Canvas.SetTop(element, centre.Y - element.Height / 2);
        _canvas.Children.Add(element);
    }
}
