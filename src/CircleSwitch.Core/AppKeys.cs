using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CircleSwitch.Core;

/// <param name="Family">版を含まないパッケージ名（Name_PublisherId）。</param>
/// <param name="Inside">パッケージの中での実行ファイルの場所。</param>
public readonly record struct PackagedFile(string Family, string Inside);

/// <summary>
/// 更新で導入場所が変わっても同じアプリと分かる名前（アプリの鍵）。
/// - ストア系: aumid:Family!AppId（導入場所に依らない。公式仕様）
/// - app-1.2.3 フォルダ（Discord、Slack 等）と、3つ組以上の版番号だけのフォルダ（Google Drive 等）: 版の所を * に置換
/// - それ以外: 実行ファイルのパスのまま
/// 「Blender 4.3」「8.0」「v1.0」はまとめない（並べて入れる別物のため）。
/// * はファイル名に使えない文字なので、本物のパスと混ざらない。
/// </summary>
public static partial class AppKeys
{
    public const string Store = "aumid:";
    public const string StoreLaunch = @"shell:AppsFolder\";
    private const string AppFolder = "app-*", NumberFolder = "*", PackageRoot = "WindowsApps";

    [GeneratedRegex(@"^app-\d+(\.\d+)+(-[0-9A-Za-z.]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex AppVersion();

    [GeneratedRegex(@"^\d+(\.\d+){2,}$")]
    private static partial Regex NumberVersion();

    /// <summary>Name_版_Architecture_ResourceId_PublisherId。版は * に置換済みでもよい。</summary>
    [GeneratedRegex(@"^(?<name>[^_]+)_(\d+(\.\d+){3}_[^_]+|\*)_(?<resource>[^_]*)_(?<publisher>[0-9a-z]{13})$", RegexOptions.IgnoreCase)]
    private static partial Regex PackageFolder();

    /// <summary>パスの読み替えだけ。ファイルには触らないので、入力の監視の中からも呼べる。</summary>
    public static string Stable(string path)
    {
        var parts = path.Split('\\');
        // 先頭（ドライブ）と末尾（実行ファイル名）は変えない
        for (int i = 1; i < parts.Length - 1; i++)
        {
            if (parts[i - 1].Equals(PackageRoot, StringComparison.OrdinalIgnoreCase))
            {
                if (PackageFolder().Match(parts[i]) is { Success: true } m)
                    parts[i] = $"{m.Groups["name"].Value}_*_{m.Groups["resource"].Value}_{m.Groups["publisher"].Value}";
            }
            else if (AppVersion().IsMatch(parts[i])) parts[i] = AppFolder;
            else if (NumberVersion().IsMatch(parts[i])) parts[i] = NumberFolder;
        }
        return string.Join('\\', parts);
    }

    /// <summary>WindowsApps の中のファイルなら、そのパッケージ。版は読まない。</summary>
    public static PackagedFile? Packaged(string path)
    {
        var parts = path.Split('\\');
        for (int i = 1; i < parts.Length - 1; i++)
        {
            if (!parts[i - 1].Equals(PackageRoot, StringComparison.OrdinalIgnoreCase)) continue;
            if (PackageFolder().Match(parts[i]) is { Success: true } m)
                return new PackagedFile($"{m.Groups["name"].Value}_{m.Groups["publisher"].Value}", string.Join('\\', parts[(i + 1)..]));
        }
        return null;
    }

    /// <summary>aumid:Family!AppId を分ける。形が違えば null。</summary>
    public static (string Family, string AppId)? StoreApp(string key)
    {
        if (!key.StartsWith(Store, StringComparison.Ordinal)) return null;
        var id = key[Store.Length..];
        int at = id.IndexOf('!');
        return at > 0 && at < id.Length - 1 ? (id[..at], id[(at + 1)..]) : null;
    }

    /// <summary>マニフェストから、その実行ファイルの AppId。1つに決まらなければ null。</summary>
    public static string? AppIdIn(string manifest, string inside)
    {
        var ids = Applications(manifest)
            .Where(a => SameFile(a.Executable, inside))
            .Select(a => a.Id)
            .ToArray();
        return ids.Length == 1 ? ids[0] : null;
    }

    /// <summary>マニフェストから、その AppId の実行ファイル。</summary>
    public static string? ExecutableIn(string manifest, string appId) =>
        Applications(manifest).FirstOrDefault(a => string.Equals(a.Id, appId, StringComparison.OrdinalIgnoreCase)).Executable?.Replace('/', '\\');

    private static IReadOnlyList<(string Id, string? Executable)> Applications(string manifest)
    {
        try
        {
            return XDocument.Parse(manifest).Descendants()
                .Where(e => e.Name.LocalName == "Application" && e.Attribute("Id") is not null)
                .Select(e => (e.Attribute("Id")!.Value, e.Attribute("Executable")?.Value))
                .ToArray();
        }
        catch (XmlException)
        {
            return [];
        }
    }

    private static bool SameFile(string? a, string b) =>
        a is not null && string.Equals(a.Replace('/', '\\'), b.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// * の入った鍵を、今ある一番新しい版の実際のパスへ（パッケージの * は扱わない）。無ければ null。
    /// 古い版のフォルダが残っていても（更新直後は残る）、実行ファイルのある最新を選ぶ。
    /// </summary>
    public static string? Newest(string pattern, Func<string, IEnumerable<string>> foldersIn, Func<string, bool> fileExists)
    {
        var parts = pattern.Split('\\');
        int at = Array.FindIndex(parts, p => p is AppFolder or NumberFolder);
        if (at < 0) return !pattern.Contains('*') && fileExists(pattern) ? pattern : null;
        if (at == 0) return null;

        bool app = parts[at] == AppFolder;
        var versions = foldersIn(string.Join('\\', parts[..at]))
            .Where(name => app ? AppVersion().IsMatch(name) : NumberVersion().IsMatch(name))
            .Order(Comparer<string>.Create(CompareVersions))
            .Reverse();
        foreach (var name in versions)
        {
            var next = parts.ToArray();
            next[at] = name;
            if (Newest(string.Join('\\', next), foldersIn, fileExists) is { } found) return found;
        }
        return null;
    }

    /// <summary>外側のランチャー（Discord\Discord.exe）を選んでも、動いている app-版 の中の物と同じ鍵にする。</summary>
    public static string StableOfFile(string path, Func<string, IEnumerable<string>> foldersIn, Func<string, bool> fileExists)
    {
        int cut = path.LastIndexOf('\\');
        if (cut > 0 && !path.Contains('*'))
        {
            string folder = path[..cut], file = path[(cut + 1)..];
            if (foldersIn(folder).Any(name => AppVersion().IsMatch(name) && fileExists($@"{folder}\{name}\{file}")))
                return $@"{Stable(path)[..^file.Length]}{AppFolder}\{file}";
        }
        return Stable(path);
    }

    private static int CompareVersions(string a, string b)
    {
        var x = Numbers(a);
        var y = Numbers(b);
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int order = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (order != 0) return order;
        }
        // 1.2.0 は 1.2.0-beta より新しい
        int release = (!HasSuffix(a)).CompareTo(!HasSuffix(b));
        return release != 0 ? release : string.CompareOrdinal(a, b);
    }

    private static string VersionText(string folder) =>
        folder.StartsWith("app-", StringComparison.OrdinalIgnoreCase) ? folder["app-".Length..] : folder;

    private static bool HasSuffix(string folder) => VersionText(folder).Contains('-');

    private static long[] Numbers(string folder) =>
        VersionText(folder).Split('-')[0].Split('.').Select(p => long.TryParse(p, out var n) ? n : 0).ToArray();

    /// <summary>保存済みの設定を、版に依らない鍵へ直す。</summary>
    /// <param name="keyOfFile">実行ファイルのパス → 鍵。</param>
    public static AppSettings Upgrade(AppSettings settings, Func<string, string> keyOfFile)
    {
        RegisteredApp App(RegisteredApp app)
        {
            var key = UpgradeKey(app.AppKey, keyOfFile);
            return key == app.AppKey ? app : app with { AppKey = key, LaunchPath = LaunchPathOf(key) };
        }

        return (settings with
        {
            Bottom = settings.Bottom.Select(s => s.App is { } app ? s with { App = App(app) } : s).ToArray(),
            Excluded = settings.Excluded.Select(App).ToArray(),
        }).Normalize();
    }

    public static string UpgradeKey(string key, Func<string, string> keyOfFile) =>
        key.StartsWith(Store, StringComparison.Ordinal) || key.StartsWith("pid:", StringComparison.Ordinal) || key.StartsWith("hwnd:", StringComparison.Ordinal)
            ? key
            : keyOfFile(key);

    public static string LaunchPathOf(string key) =>
        key.StartsWith(Store, StringComparison.Ordinal) ? StoreLaunch + key[Store.Length..] : key;
}
