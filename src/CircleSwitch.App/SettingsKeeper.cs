using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CircleSwitch.Core;

namespace CircleSwitch.App;

/// <summary>設定と枠の位置の読み書き。入力の監視スレッドからも Current を読むので、差し替えだけで変える。</summary>
internal sealed class SettingsKeeper
{
    private readonly JsonStore<AppSettings> _settings;
    private readonly JsonStore<SavedLayout> _layout;
    private readonly Dictionary<Guid, string?[]> _desktops;
    private volatile AppSettings _current;
    private readonly string? _directory;
    private bool _settingsUpgraded, _layoutUpgraded;

    /// <param name="directory">null なら保存しない。</param>
    /// <param name="pins">試験用。下の枠の代わりに使う。</param>
    internal SettingsKeeper(string? directory, IReadOnlyList<RegisteredApp> pins)
    {
        _settings = new(directory is null ? null : Path.Combine(directory, "settings.json"), AppSettings.CurrentVersion, Defaults);
        _layout = new(directory is null ? null : Path.Combine(directory, "layout.json"), SavedLayout.CurrentVersion, () => new SavedLayout());

        _directory = directory;
        var loaded = _settings.Load();
        if (pins.Count > 0) loaded = loaded with { Bottom = pins.Select(p => new BottomSlot(SlotKind.Pinned, p)).ToArray() };
        var normal = loaded.Normalize();
        var upgraded = AppKeys.Upgrade(normal, AppIdentifier.OfFile);
        _settingsUpgraded = _settings.State == LoadState.Loaded
            && !(normal.Bottom.SequenceEqual(upgraded.Bottom) && normal.Excluded.SequenceEqual(upgraded.Excluded));
        _current = upgraded;

        _desktops = _layout.Load().Desktops ?? [];
        foreach (var keys in _desktops.Values.OfType<string?[]>())
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i] is not { } key) continue;
                var next = AppKeys.UpgradeKey(key, AppIdentifier.OfFile);
                if (next == key) continue;
                keys[i] = next;
                _layoutUpgraded = _layout.State == LoadState.Loaded;
            }
        }
    }

    /// <summary>
    /// 版入りのパスで保存されていた物を、版に依らない鍵で書き直す。元は .before-identity に残す。
    /// 常駐する1個だけが呼ぶ（2個目の起動・見た目の確認では書かない）。
    /// </summary>
    /// <returns>失敗せずに済んだか。</returns>
    internal bool SaveUpgrade()
    {
        if (_directory is null) return true;
        bool ok = true;
        if (_settingsUpgraded) ok &= Keep("settings.json") && _settings.Save(_current);
        if (_layoutUpgraded) ok &= Keep("layout.json") && SaveLayout();
        _settingsUpgraded = _layoutUpgraded = false;
        return ok;

        bool Keep(string name)
        {
            var file = Path.Combine(_directory, name);
            var kept = file + ".before-identity";
            try
            {
                if (!File.Exists(kept)) File.Copy(file, kept, overwrite: false);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false; // 元を残せないなら書き直さない（動作は読み替えた値で続く）
            }
        }
    }

    internal static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppIdentity.Id);

    internal AppSettings Current => _current;
    internal LoadState State => _settings.State;

    internal bool Save(AppSettings next)
    {
        next = next.Normalize();
        if (!_settings.Save(next)) return false;
        _current = next;
        return true;
    }

    internal string?[]? LayoutOf(Guid desktop) => _desktops.GetValueOrDefault(desktop);

    /// <returns>変わっていたか（変わった時だけ SaveLayout する）。</returns>
    internal bool Remember(Guid desktop, string?[] keys)
    {
        if (_desktops.TryGetValue(desktop, out var old) && old is not null && old.SequenceEqual(keys)) return false;
        _desktops[desktop] = keys;
        return true;
    }

    internal bool SaveLayout() => _layout.Save(new SavedLayout { Desktops = _desktops });

    private static AppSettings Defaults()
    {
        // 初回だけ、起動の確認用に Windows 付属の2個を入れておく（設定で変えられる）
        var slots = new List<BottomSlot>();
        Add("notepad.exe", Strings.Notepad);
        Add("mspaint.exe", Strings.Paint);
        return new AppSettings { Bottom = slots };

        void Add(string file, string name)
        {
            var path = Path.Combine(Environment.SystemDirectory, file);
            if (File.Exists(path)) slots.Add(new BottomSlot(SlotKind.Pinned, new RegisteredApp(path, name, path)));
        }
    }
}
