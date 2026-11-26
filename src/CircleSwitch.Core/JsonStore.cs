using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircleSwitch.Core;

public enum LoadState
{
    /// <summary>保存先にまだ無い（初回）。</summary>
    Missing,
    Loaded,
    /// <summary>読めない。本体は退避するまで上書きしない。</summary>
    Broken,
    /// <summary>新しい版のアプリが書いた。上書きしない。</summary>
    TooNew,
}

/// <summary>
/// 版番号つきの1ファイル保存。
/// 一時ファイルへ書いてから置き換え、1つ前を .bak に残す。読めなかった物・新しい版の物は失わない。
/// </summary>
/// <param name="path">null なら保存しない（試験・見た目の確認用）。</param>
public sealed class JsonStore<T>(string? path, int version, Func<T> defaults) where T : class
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public LoadState State { get; private set; } = LoadState.Missing;

    public T Load()
    {
        State = LoadState.Missing;
        if (path is null || !File.Exists(path)) return defaults();
        try
        {
            var text = File.ReadAllText(path);
            using (var document = JsonDocument.Parse(text))
            {
                if (document.RootElement.TryGetProperty("Version", out var written) && written.GetInt32() > version)
                {
                    State = LoadState.TooNew;
                    return defaults();
                }
            }
            if (JsonSerializer.Deserialize<T>(text, Options) is { } value)
            {
                State = LoadState.Loaded;
                return value;
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            // 下で Broken として扱う
        }
        State = LoadState.Broken;
        return defaults();
    }

    /// <returns>保存できたか。保存しない設定（path が null）なら true。</returns>
    public bool Save(T value)
    {
        if (path is null) return true;
        if (State == LoadState.TooNew) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            bool exists = File.Exists(path);
            // 読めなかった物は .bak の入替で消えないよう、別名で残す。
            // 最後に正常だった .bak も別名で残す（2026-11-23 レビューの指摘。入替で壊れた物に置き換わり、戻す手段が無くなっていた）
            if (exists && State == LoadState.Broken)
            {
                var stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
                File.Copy(path, $"{path}.broken-{stamp}", overwrite: false);
                if (File.Exists(path + ".bak")) File.Copy(path + ".bak", $"{path}.last-good-{stamp}", overwrite: false);
            }

            var next = path + ".tmp";
            File.WriteAllText(next, JsonSerializer.Serialize(value, Options));
            if (exists) ReplaceWithRetry(next, path, path + ".bak");
            else File.Move(next, path);
            State = LoadState.Loaded;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Windows の ERROR_UNABLE_TO_REMOVE_REPLACED（1175）。</summary>
    private const int UnableToRemoveReplaced = unchecked((int)0x80070497);

    /// <summary>
    /// File.Replace。.bak が既にある時に、まれに 1175 で一時的に断られるので、少し待って同じ置き換えをやり直す。
    /// 2026-11-26 実測（.cache の中で保存を 6,000 回、ビルド・テストを並行）: 7回発生、いずれも .bak がある時の置き換え。
    /// 断られた直後は本体が前の値のまま・.tmp と .bak も残っていて、20ms 後のやり直しが7回とも1回目で成功した。
    /// 何がファイルを掴んでいるかは未確認（ウイルス対策の検査などと推測）。他の種類の失敗はやり直さない（測っていない）。
    /// </summary>
    private static void ReplaceWithRetry(string next, string path, string backup)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Replace(next, path, backup);
                return;
            }
            catch (IOException e) when (e.HResult == UnableToRemoveReplaced && attempt < Tuning.SaveRetryCount)
            {
                System.Threading.Thread.Sleep(Tuning.SaveRetryDelayMilliseconds);
            }
        }
    }
}
