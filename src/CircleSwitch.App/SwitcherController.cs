using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>入力の合図 → 表示 → 切替・起動。判定そのものは Core に置く。</summary>
internal sealed class SwitcherController : IDisposable
{
    private readonly SettingsKeeper _keeper;
    private readonly bool _readOnly;
    private readonly Action<string> _log;
    private readonly DesktopWindows _desktop = new();
    private readonly RecentWindows _recent = new();
    private readonly SwitcherPopup _popup = new();
    private readonly InputHooks _hooks;
    private readonly CloseSession _closing = new();
    private readonly MinimizeSession _minimizing = new();
    private readonly DispatcherTimer _rightWait;
    private bool _rightHeld, _hideWhenRightReleased;
    private Pick? _rightPressed;
    private Pick? _lastClicked;
    private readonly HashSet<string> _launched = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _opening = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, SlotAllocator> _slots = [];
    private bool _shown;
    private ScreenPoint _origin, _centre;
    private RingContent? _content;
    private Guid? _desktopShown;
    private bool _layoutChanged;

    /// <summary>
    /// 円の並び（上の位置の記憶・下の登録）を変えた。開いている設定画面へ伝える（2026-11-25 ユーザー要望）。
    /// 画面スレッドで、変え終わった後（割り当て・設定とも新しい状態）に出す。円の表示中にも出るので、受け側は描き直しを後回しにする。
    /// 出すのは Store（円のドラッグ・設定画面の絵のドラッグ）と Register（「+」からの登録）。
    /// </summary>
    internal event Action? ArrangementChanged;

    /// <param name="readOnly">何も保存しない（見た目の確認用）。</param>
    internal SwitcherController(SettingsKeeper keeper, Action<string> log, Action<Exception> onFatal, bool readOnly = false)
    {
        _keeper = keeper;
        _readOnly = readOnly;
        _popup.Configure(keeper.Current);
        _log = log;
        _hooks = new InputHooks(Dispatcher.CurrentDispatcher, () => _keeper.Current, OnSignal, onFatal, log);
        _popup.Dropped += Drop;
        _popup.Clicked += point => _hooks.Click(point, ClickTargetAt(point));
        _popup.MiddleClicked += Close;
        _rightWait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Tuning.RightReleaseWaitMilliseconds) };
        _rightWait.Tick += (_, _) => Cancel(); // 右ボタンの離しが届かなかった
        _popup.MenuChanged += menu => _hooks.SetMenu(menu);
    }

    internal void Start()
    {
        // 読み取りも描画も初回だけ遅いので、フックを入れる前に本番と同じ道を1回通す
        _popup.Prepare(ReadContent());
        _hooks.Start();
    }

    /// <summary>設定画面の「試す」欄。そこだけホイールボタンを預からない。</summary>
    internal void SetTestArea(ScreenRect? area) => _hooks.SetTestArea(area);

    /// <summary>設定画面からの変更。その場で反映する。出ている円は閉じない（次に出す時に反映）。</summary>
    internal bool Change(AppSettings next)
    {
        if (!_keeper.Save(next)) return false;
        if (!_shown) _popup.Configure(_keeper.Current);
        _hooks.Reload();
        return true;
    }

    /// <summary>「+」の外周から選んだ物を、その枠へ登録する。円は出たまま。</summary>
    private void Register(int slot, AppEntry running)
    {
        if (_content is not { } content) return;
        if (RegisteredApp.FromRunning(running.AppKey, running.Name) is not { } app) return;
        // 表示した後に設定画面で別の物が入っていたら、上書きしない
        if (slot >= _keeper.Current.Bottom.Count || _keeper.Current.Bottom[slot].Kind != SlotKind.Empty
            || _keeper.Current.WithPinned(slot, app) is not { } next) return;
        if (!_keeper.Save(next))
        {
            _log(Strings.SaveFailed);
            return;
        }
        ArrangementChanged?.Invoke();

        bool Other(AppEntry? e) => e is not null && !string.Equals(e.AppKey, running.AppKey, StringComparison.OrdinalIgnoreCase);
        var entry = running with { Registered = app };
        // 登録した物は上から抜く（重複して出さない）。他の枠は動かさない
        var top = content.Top.Select(e => Other(e) ? e : null).ToArray();
        var bottom = content.Bottom.Select(e => Other(e) ? e : null).ToArray();
        bottom[slot] = entry;
        _content = new RingContent(top, bottom, content.Layout.Recount(i => bottom[i] is not null), content.Running.Where(Other).ToArray());
        // 円ごと描き直さない（カーソルの下の外周が消え、続けて押すと「外のクリック」で円が閉じる）
        _popup.Registered(slot, running, entry, _content);
        _lastClicked = new Pick(entry, null);
        _log(Strings.Registered(entry.Name));
    }

    /// <summary>ドラッグで落とした（入れ替え・登録・登録の解除）。円は出たまま。判断は Core の SlotDrop。</summary>
    private void Drop(RingHit from, RingHit to)
    {
        if (!_shown || _content is not { } content) return;
        try
        {
            var action = SlotDrop.Decide(from, to, EntryAt(content, from), EntryAt(content, to));
            if (action == DropAction.None) return;
            var (top, bottom) = SlotDrop.Apply(action, from, to, content.Top, content.Bottom);
            if (!Store(action, from, to, content, top, bottom, _desktopShown)) return;

            // 登録が変わった物は別の実体になる。外周の候補（登録していない起動中の物）も合わせる
            var replaced = new Dictionary<AppEntry, AppEntry>(ReferenceEqualityComparer.Instance);
            foreach (var now in top.Concat(bottom).OfType<AppEntry>())
                if (content.Top.Concat(content.Bottom).FirstOrDefault(e => e is not null && !ReferenceEquals(e, now)
                    && string.Equals(e.AppKey, now.AppKey, StringComparison.OrdinalIgnoreCase)) is { } was) replaced[was] = now;
            var pinnedKeys = bottom.OfType<AppEntry>().Select(e => e.AppKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var wasPinned = content.Bottom.OfType<AppEntry>().Select(e => e.AppKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var running = content.Running.Where(e => !pinnedKeys.Contains(e.AppKey))
                .Concat(top.OfType<AppEntry>().Where(e => wasPinned.Contains(e.AppKey) && !pinnedKeys.Contains(e.AppKey)))
                .ToArray();

            _content = new RingContent(top, bottom, content.Layout.Recount(i => bottom[i] is not null), running);
            // ドラッグを始めた時に外周は閉じているので、円ごと描き直してよい
            _popup.Rearrange(_content, replaced);
            var moved = to.Area == RingArea.Top ? top[to.Slot] : bottom[to.Slot];
            if (moved is not null)
            {
                // 置いた所でそのまま Shift を離しても、切替にしない
                _lastClicked = new Pick(moved, null);
                _log(action == DropAction.Swap ? Strings.Swapped(moved.Name) : action == DropAction.Pin ? Strings.Registered(moved.Name) : Strings.Unpinned(moved.Name));
            }
        }
        catch (Exception e)
        {
            _log(Strings.Error(e.GetType().Name)); // 失敗しても円は閉じない
        }
    }

    /// <summary>
    /// 落とした結果を、下の登録（設定）と上の位置の記憶（この仮想デスクトップの割り当て）へ書く。円の上・設定画面の絵で共通。
    /// 書けなければ false（何も変えていない）。
    /// </summary>
    /// <param name="before">判断に使った写し（当てる前）。</param>
    private bool Store(DropAction action, RingHit from, RingHit to, RingContent before, AppEntry?[] top, AppEntry?[] bottom, Guid? desktop)
    {
        if (!(action == DropAction.Swap && from.Area == RingArea.Top))
        {
            // 表示した後に設定画面で変わっていたら書かない（見た目だけ変えて、次の表示で戻ることが無いように）
            if (SlotDrop.Settle(_keeper.Current, action, from, to, before.Bottom, bottom) is not { } next) return false;
            if (!_keeper.Save(next))
            {
                _log(Strings.SaveFailed);
                return false;
            }
        }

        if (desktop is { } shown && _slots.TryGetValue(shown, out var allocator))
        {
            if (action == DropAction.Swap && from.Area == RingArea.Top) allocator.Swap(from, to);
            else if (action == DropAction.Pin) allocator.Put(from, top[from.Slot]?.AppKey);
            else if (action == DropAction.Unpin) allocator.Put(to, top[to.Slot]?.AppKey);
            RememberLayout(shown, allocator);
        }
        // 下の登録を書いた後に割り当てを変えるので、合図は両方を変え終えてから（先に出すと設定画面が古い上半分を描く）
        ArrangementChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 設定画面の円の絵に出す、今の仮想デスクトップの円の中身（2026-11-25）。
    /// 上は本物と同じ割り当て・最後に使った順で計算するが、割り当ての写しで計算するので位置の記憶は変えない。
    /// 上の長さは最大数（本物と同じ。2026-11-25「案 A」）。窓が1つも無ければ null（どのデスクトップか分からない）。
    /// 設定画面と同じ画面スレッドから呼ぶ。円の表示中に呼んでも、表示中の写し（_content）には触れない。
    /// </summary>
    /// <param name="topMax">上の最大数（設定画面の保存前の値。絵だけに使う）。</param>
    /// <param name="windows">設定画面が最後に読んだ窓の一覧（描き直しのたびに窓を読み直さない）。</param>
    internal RingContent? PeekRing(int topMax, IReadOnlyList<AppWindowInfo> windows)
    {
        var (content, desktop) = Compose(preview: true, Math.Clamp(topMax, SlotAllocator.BaseSlots, SlotAllocator.MostSlots), windows);
        return desktop is null ? null : content;
    }

    /// <summary>
    /// 設定画面の円の絵でのドラッグ（2026-11-25 ユーザー要望）。規則は本物の円と同じ（SlotDrop.DecideOnDiagram）。
    /// 上の位置の記憶は本体の割り当てが持っていて、設定画面が直接書くと手元の値で後から上書きされて消える。
    /// そこで本体が自分の割り当てを変え、円の上のドラッグと同じ経路（Store）で保存する。
    /// 円の表示中は何もしない（表示中の写しと食い違わせない）。設定画面と同じ画面スレッドから呼ぶ。
    /// </summary>
    /// <param name="sourceKey">絵で掴んだアプリ。読み直した並びで同じ所にいなければ何もしない（その間に窓が変わった）。</param>
    /// <returns>何か変えた。</returns>
    internal bool MoveFromSettings(RingHit from, RingHit to, string sourceKey)
    {
        if (_shown) return false;
        try
        {
            // 表示する時と同じ読み方（割り当ての更新と位置の記憶を含む）で、今の並びを作る
            var (content, desktop) = Compose(preview: false, _keeper.Current.TopMaxSlots);
            if (desktop is null) return false;
            var action = SlotDrop.DecideOnDiagram(from, to, content.Top, content.Bottom);
            if (action == DropAction.None
                || !string.Equals(EntryAt(content, from)?.AppKey, sourceKey, StringComparison.OrdinalIgnoreCase)) return false;
            var (top, bottom) = SlotDrop.Apply(action, from, to, content.Top, content.Bottom);
            if (!Store(action, from, to, content, top, bottom, desktop)) return false;
            if ((to.Area == RingArea.Top ? top[to.Slot] : bottom[to.Slot]) is { } moved)
                _log(action == DropAction.Swap ? Strings.Swapped(moved.Name) : action == DropAction.Pin ? Strings.Registered(moved.Name) : Strings.Unpinned(moved.Name));
            return true;
        }
        catch (Exception e)
        {
            _log(Strings.Error(e.GetType().Name));
            return false;
        }
    }

    private static AppEntry? EntryAt(RingContent content, RingHit hit) => hit switch
    {
        { Area: RingArea.Top, Slot: >= 0 } when hit.Slot < content.Top.Count => content.Top[hit.Slot],
        { Area: RingArea.Bottom, Slot: >= 0 } when hit.Slot < content.Bottom.Count => content.Bottom[hit.Slot],
        _ => null,
    };

    private void RememberLayout(Guid desktop, SlotAllocator allocator)
    {
        if (_readOnly || !_keeper.Remember(desktop, allocator.Export()) || _layoutChanged) return;
        _layoutChanged = true;
        // 表示を待たせないよう、手が空いてから書く
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, SaveLayout);
    }

    private void SaveLayout()
    {
        if (!_layoutChanged) return;
        _layoutChanged = false;
        if (!_keeper.SaveLayout()) _log(Strings.SaveFailed);
    }

    private void OnSignal(InputSignal signal)
    {
        if (signal.Note is { } note)
        {
            _log(Strings.Wheel(note, signal.Button));
            return;
        }
        try
        {
            if (signal.Kind == HoldSignal.Show) Show(signal.Point);
            else if (signal.Kind == HoldSignal.Cancel) Cancel();
            else if (signal.Kind == HoldSignal.RightPressed && _shown && !_popup.IsDragging)
            {
                _rightHeld = true;
                _rightPressed = _popup.PickAt(signal.Point);
            }
            else if (signal.Kind == HoldSignal.RightReleased) ReleaseRight(signal.Point);
            else if (signal.Kind == HoldSignal.Commit && _shown && _rightHeld)
            {
                // 右ボタンより先に Shift を離した。切替にせず、右ボタンの離しを待つ
                _hideWhenRightReleased = true;
                _rightWait.Start();
            }
            else if (signal.Kind == HoldSignal.Commit) Commit(signal.Point);
            else if (signal.Kind == HoldSignal.Click) ClickOn(signal.Point);
            else if (signal.Kind == HoldSignal.ClickAndClose) ClickAndClose(signal.Point);
            else if (signal.Kind is HoldSignal.PageNext or HoldSignal.PagePrevious && _shown) _popup.Page(signal.Kind == HoldSignal.PageNext ? 1 : -1);
        }
        catch (Exception e)
        {
            // 操作の失敗では閉じない。出す・終える途中の失敗だけは、壊れた円を残さない
            if (signal.Kind is HoldSignal.Show or HoldSignal.Commit or HoldSignal.Cancel or HoldSignal.ClickAndClose) Hide();
            if (signal.Kind == HoldSignal.Show) _hooks.ShowFailed();
            _log(Strings.Error(e.GetType().Name));
        }
    }

    private void Show(ScreenPoint point)
    {
        var watch = Stopwatch.StartNew();
        _popup.Configure(_keeper.Current);
        var content = ReadContent();
        _content = content;
        long readTime = watch.ElapsedMilliseconds;
        _closing.Reset();
        _minimizing.Reset();
        _lastClicked = null;
        _launched.Clear();
        ForgetRight();
        _shown = true;
        var shape = _popup.ShowAt(content, point);
        _origin = point;
        _centre = shape.Centre;
        _hooks.SetMenu(new MenuShape(shape));
        // 画面端では円が内側へずれる。カーソルも中心へ合わせ、動かさずに離せば取消になるようにする
        if (_centre != _origin && !PhysicalPlacement.MoveCursor(_centre)) _log(Strings.CursorNotMoved);
        int running = content.Top.Concat(content.Bottom).Count(e => e?.IsRunning == true);
        _log(Strings.Shown(running, readTime, watch.ElapsedMilliseconds - readTime));
    }

    private RingContent ReadContent()
    {
        _recent.ForgetClosed();
        var (content, desktop) = Compose(preview: false, _keeper.Current.TopMaxSlots);
        _desktopShown = desktop;
        return content;
    }

    /// <summary>窓を読んで円の中身を作る。</summary>
    /// <param name="preview">
    /// true: 割り当ての写しで計算し、本体の割り当て・位置の記憶を変えない（設定画面の絵用）。
    /// false: 表示する時と同じく、本体の割り当てを更新して位置を覚える。
    /// </param>
    /// <param name="windows">読み済みの窓の一覧。無ければここで読む。</param>
    /// <returns>Desktop は今の仮想デスクトップ。窓が1つも無ければ null。</returns>
    private (RingContent Content, Guid? Desktop) Compose(bool preview, int topMax, IReadOnlyList<AppWindowInfo>? windows = null)
    {
        windows ??= _desktop.Read();
        var settings = _keeper.Current;
        // 表示する枠の登録だけ（最大数を減らして隠れた枠の物は、上に起動中として出る）
        var pins = settings.ShownPins().ToArray();
        var catalog = AppCatalog.Build(windows, pins.Select(p => p.App).ToArray(), _recent.OrderOf);
        var bottom = new AppEntry?[settings.ShownSlots];
        Guid? current = null;

        IReadOnlyList<AppEntry?> top = new AppEntry?[topMax];
        // 窓が1つも無いと、どのデスクトップか分からない（覚えた位置には触れない）
        if (windows.Count > 0)
        {
            var desktop = _desktop.CurrentDesktop(windows);
            if (!_slots.TryGetValue(desktop, out var slots))
            {
                slots = new SlotAllocator(topMax);
                if (_keeper.LayoutOf(desktop) is { } saved) slots.Import(saved);
                if (!preview) _slots[desktop] = slots;
            }
            if (preview) slots = slots.Copy();
            slots.Configure(topMax);
            top = slots.Update(catalog.Running, e => _recent.OrderOf(e.Windows[0].Handle));
            current = desktop;
            if (!preview) RememberLayout(desktop, slots);
        }

        for (int i = 0; i < pins.Length; i++) bottom[pins[i].Slot] = catalog.Registered[i];
        return (new RingContent(top, bottom, BottomLayout.For(settings), catalog.Running), current);
    }

    internal void SaveSnapshot(string file) => _popup.SaveSnapshot(ReadContent(), file);

    /// <summary>README 用。この PC の窓を読まず、見本のアプリを並べた円を透明な背景で画像にする（DemoRing）。</summary>
    internal void SaveDemoSnapshot(string file) => _popup.SaveSnapshot(DemoRing.Content(_keeper.Current), file, transparent: true);

    private static bool Near(ScreenPoint a, ScreenPoint b) =>
        Math.Abs(a.X - b.X) <= Tuning.StillPixels && Math.Abs(a.Y - b.Y) <= Tuning.StillPixels;

    /// <summary>画面端で動かしたカーソルは、何もせず取り消した時だけ元へ戻す。</summary>
    private void RestoreCursor()
    {
        if (_centre == _origin || !Near(Native.CursorPosition(), _centre)) return;
        // ボタンを押している間に動かすと、ドラッグ・範囲選択になる
        if (Native.IsKeyDown(Native.VK_LBUTTON) || Native.IsKeyDown(Native.VK_RBUTTON) || Native.IsKeyDown(Native.VK_MBUTTON)) return;
        PhysicalPlacement.MoveCursor(_origin);
    }

    private void Close(Pick pick)
    {
        var entry = pick.Entry;
        if (!_shown || !entry.IsRunning) return;
        try
        {
            var open = CurrentlyOpen();
            var target = pick.Window is { } window ? _closing.Take(entry, window, open) : _closing.TakeNext(entry, open);
            int remaining = target is null && pick.Window is null ? 0 : _closing.Remaining(entry);
            _popup.MarkClose(entry, target ?? pick.Window, remaining);
            if (target is null) return;

            var result = WindowCloser.Request(new IntPtr(target.Handle));
            _log(result == CloseResult.Requested ? Strings.CloseRequested(entry.Name) : Strings.CloseNotSent(entry.Name, result));
        }
        catch (Exception e)
        {
            _log(Strings.Error(e.GetType().Name)); // 失敗しても円は閉じない
        }
    }

    private void ReleaseRight(ScreenPoint point)
    {
        if (!_shown || !_rightHeld) return;
        var pressed = _rightPressed;
        var now = _popup.PickAt(point);
        bool hide = _hideWhenRightReleased;
        ForgetRight();

        // 押した物と離した物が同じ時だけ（違えば何もしない）
        if (pressed is not null && now is not null && ReferenceEquals(pressed.Entry, now.Entry) && ReferenceEquals(pressed.Window, now.Window))
            Minimize(pressed);
        if (hide) Hide();
    }

    private async void Minimize(Pick pick)
    {
        var (entry, window) = pick;
        if (!entry.IsRunning) return;
        try
        {
            var open = CurrentlyOpen();
            bool Can(AppWindowInfo w) => open(w) && !Native.IsIconic(new IntPtr(w.Handle));
            var target = window is null ? _minimizing.TakeNext(entry, Can) : _minimizing.Take(entry, window, Can);
            if (target is null) return;

            bool done = await WindowMinimizer.MinimizeAsync(new IntPtr(target.Handle));
            if (done && _shown)
            {
                _popup.MarkMinimized(target);
                _popup.RaiseToTop();
            }
            _log(done ? Strings.Minimized(entry.Name) : Strings.MinimizeFailed(entry.Name));
        }
        catch (Exception e)
        {
            // async void なので外へ投げるとアプリごと落ちる
            _log(Strings.Error(e.GetType().Name));
        }
    }

    private void ForgetRight()
    {
        _rightWait.Stop();
        _rightHeld = _hideWhenRightReleased = false;
        _rightPressed = null;
    }

    /// <summary>表示した時から変わっていない窓か。窓の番号は使い回されるので、アプリも一致で確かめる。</summary>
    private Func<AppWindowInfo, bool> CurrentlyOpen()
    {
        var now = _desktop.Read();
        return w => now.Any(n => n.Handle == w.Handle && string.Equals(n.AppKey, w.AppKey, StringComparison.OrdinalIgnoreCase));
    }

    private void Cancel()
    {
        if (!_shown) return;
        Hide();
        RestoreCursor();
        _log(Strings.Cancelled);
    }

    /// <summary>左クリックで押した物。ClickOn と同じ順で調べる（閉じるかの判断は HoldDetector）。</summary>
    private ClickTarget ClickTargetAt(ScreenPoint point) =>
        !_shown || _rightHeld ? ClickTarget.None
        : _popup.CandidateAt(point) is not null ? ClickTarget.Candidate
        : _popup.EmptyPinnedSlotAt(point) is not null ? ClickTarget.AddSlot
        : _popup.PickAt(point) is not null ? ClickTarget.App
        : ClickTarget.None;

    /// <summary>
    /// ダブルクリックで開いた円で、アプリを左クリックした（2026-11-23 ユーザー決定。「閉じる経路を増やさない」の例外）。
    /// 判定器は既に待機へ戻っているので、必ず閉じてから切替・起動する。
    /// クリックの押しと離しはどちらも円の窓が受け取り済み（Clicked は離しで出る）なので、下の窓へは届かない。
    /// </summary>
    private async void ClickAndClose(ScreenPoint point)
    {
        if (!_shown) return;
        try
        {
            var pick = _popup.PickAt(point); // 閉じると形が消えるので先に
            Hide();
            if (pick is null)
            {
                _log(Strings.Cancelled);
                return;
            }
            await SelectAsync(pick, clicked: true);
        }
        catch (Exception e)
        {
            // async void なので外へ投げるとアプリごと落ちる
            _log(Strings.Error(e.GetType().Name));
        }
    }

    /// <summary>左クリック。切替・元に戻す・起動をして、円は出したままにする（ダブルクリックで開いた円のアプリは ClickAndClose）。</summary>
    private async void ClickOn(ScreenPoint point)
    {
        if (!_shown || _rightHeld) return;
        try
        {
            if (_popup.CandidateAt(point) is { } chosen)
            {
                Register(chosen.Slot, chosen.App);
                return;
            }
            if (_popup.EmptyPinnedSlotAt(point) is { } empty)
            {
                _popup.StartAdding(empty);
                return;
            }
            if (_popup.PickAt(point) is not { } pick) return; // 上の空き・何も選べない下半分
            _popup.StopAdding(); // 他のアプリを押したら、登録はやめ
            _lastClicked = pick;
            await SelectAsync(pick, clicked: true);
            if (_shown) _popup.RaiseToTop();
        }
        catch (Exception e)
        {
            // async void なので外へ投げるとアプリごと落ちる
            _log(Strings.Error(e.GetType().Name));
        }
    }

    /// <summary>Shift を離した。閉じて、カーソルの下の物へ切り替える。</summary>
    private async void Commit(ScreenPoint point)
    {
        if (!_shown) return;
        if (_popup.IsDragging)
        {
            // ドラッグの途中で離した。入れ替えも切替もしない
            Hide();
            _log(Strings.Cancelled);
            return;
        }
        try
        {
            // カーソルを中心へ移す前の位置で離された時に、ずれた円の上のアプリを選ばない
            bool beforeMove = _centre != _origin && Near(point, _origin);
            if (!beforeMove && _popup.CandidateAt(point) is { } chosen)
            {
                // 外周の候補の上で離しても決定（円の他の所と同じ）
                Register(chosen.Slot, chosen.App);
                Hide();
                return;
            }
            var pick = beforeMove ? null : _popup.PickAt(point);
            Hide();
            if (pick is null)
            {
                RestoreCursor();
                _log(Strings.Cancelled);
                return;
            }
            // 左クリックで済ませた物の上で離しても、もう一度は動かさない（その間に他へ移った窓も奪わない）
            if (_lastClicked is { } last && ReferenceEquals(last.Entry, pick.Entry) && ReferenceEquals(last.Window, pick.Window)) return;

            // 離した入力が元のアプリへ届いてから切り替える（Shift が押されたまま残るのを防ぐ）。
            await WindowActivator.WaitUntilAsync(
                () => !_hooks.TriggerKeys.Any(Native.IsKeyDown), Tuning.ReleaseWaitMilliseconds);
            await SelectAsync(pick, clicked: false);
        }
        catch (Exception e)
        {
            // async void なので外へ投げるとアプリごと落ちる
            _log(Strings.Error(e.GetType().Name));
        }
    }

    /// <param name="clicked">
    /// 左クリック＝意思のある選択なので、最小化・閉じる操作をした所でも切り替える。
    /// 離しただけなら、それらを切替に化けさせない。
    /// </param>
    private async Task SelectAsync(Pick pick, bool clicked)
    {
        var (entry, window) = pick;
        AppWindowInfo? target = null;

        if (window is not null)
        {
            // 外周で指した窓。閉じる指示済みなら、保存の確認待ちで残っている時だけ見せる
            if (_closing.WasRequested(window)) target = CurrentlyOpen()(window) ? window : null;
            else if (clicked || !_minimizing.WasRequested(window)) target = window;
        }
        else if (_closing.WasUsed(entry))
        {
            // 保存の確認待ちで残っていれば、それを見せる。左クリックなら、残りの窓へも切り替える
            var open = CurrentlyOpen();
            target = _closing.StillOpen(entry, open) ?? (clicked ? entry.Windows.FirstOrDefault(open) : null);
        }
        else if (entry.IsRunning)
        {
            if (clicked || !_minimizing.WasUsed(entry)) target = entry.Windows[0];
        }
        else if (entry.Registered is { } app)
        {
            // 円を出したままなので、続けて押しても二重に起動しない
            if (_launched.Add(entry.AppKey))
            {
                WatchOpened(entry.AppKey);
                bool front = await AppLauncher.LaunchAsync(app, _desktop);
                _log(front ? Strings.Launched(entry.Name) : Strings.LaunchedBehind(entry.Name));
                return;
            }
            target = _desktop.Read().FirstOrDefault(w => string.Equals(w.AppKey, entry.AppKey, StringComparison.OrdinalIgnoreCase));
        }
        if (target is null) return;

        var handle = new IntPtr(target.Handle);
        var result = await WindowActivator.ActivateAsync(handle);
        _log(result == ActivationResult.Done ? Strings.Switched(entry.Name) : Strings.SwitchFailed(entry.Name, result));

        if (!_shown || Native.IsIconic(handle)) return;
        _minimizing.Forget(target);
        _popup.MarkRestored(target);
    }

    /// <summary>
    /// 起動したアプリの窓が出たら、表示中の円を起動中に書き換える（色・最小化・閉じる・切替が全部これで効く）。
    /// 前面化の成否とは別に見る。待つ間に円を出し直していても、その円を書き換える。
    /// </summary>
    private async void WatchOpened(string key)
    {
        if (!_opening.Add(key)) return;
        try
        {
            long end = Environment.TickCount64 + Tuning.OpenWatchMilliseconds;
            while (Environment.TickCount64 < end)
            {
                await Task.Delay(Tuning.WaitStepMilliseconds * 10);
                if (_shown && MarkOpened(key)) return;
            }
        }
        catch (Exception e)
        {
            // async void なので外へ投げるとアプリごと落ちる
            _log(Strings.Error(e.GetType().Name));
        }
        finally
        {
            _opening.Remove(key);
        }
    }

    /// <returns>もう見張らなくてよいか。</returns>
    private bool MarkOpened(string key)
    {
        if (_content is not { } content) return false;
        var bottom = content.Bottom.ToArray();
        int at = Array.FindIndex(bottom, e => e is not null && string.Equals(e.AppKey, key, StringComparison.OrdinalIgnoreCase));
        if (at < 0) return false;
        var old = bottom[at]!;
        if (old.IsRunning) return true; // 出し直した円には、もう起動中として入っている
        if (AppCatalog.Opened(old, _desktop.Read(), _recent.OrderOf) is not { } opened) return false;

        bottom[at] = opened;
        _content = content with { Bottom = bottom };
        // 押した物の照合は同じ実体かどうか。差し替えないと、その上で離した時に二重に切り替える
        if (_lastClicked is { } last && ReferenceEquals(last.Entry, old)) _lastClicked = last with { Entry = opened };
        _popup.MarkOpened(old, opened, _content);
        _popup.RaiseToTop();
        return true;
    }

    private void Hide()
    {
        _shown = false;
        ForgetRight();
        _hooks.SetMenu(null);
        _popup.Dismiss();
    }

    public void Dispose()
    {
        SaveLayout();
        _hooks.Dispose();
        _recent.Dispose();
        _popup.Close();
    }
}
