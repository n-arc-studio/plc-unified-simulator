using System.Text.Json;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// <c>simulator.json</c> を読み込んで <see cref="HostConfig"/> に変換する (#29)。
/// </summary>
public static class ConfigLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// 指定パスの JSON ファイルを読み込む。
    /// </summary>
    /// <param name="path">設定ファイルのパス</param>
    /// <returns>パースされた設定</returns>
    /// <exception cref="FileNotFoundException">ファイルが存在しない場合</exception>
    /// <exception cref="InvalidDataException">JSON が不正な場合</exception>
    public static HostConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"設定ファイルが見つかりません: {path}", path);
        }

        var json = File.ReadAllText(path);
        return Parse(json);
    }

    /// <summary>
    /// JSON 文字列を <see cref="HostConfig"/> に変換する。
    /// </summary>
    /// <param name="json">JSON 文字列</param>
    /// <returns>パースされた設定</returns>
    /// <exception cref="InvalidDataException">JSON が不正な場合</exception>
    public static HostConfig Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<HostConfig>(json, Options)
                ?? throw new InvalidDataException("設定ファイルの内容が不正です（null にデシリアライズされました）。");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"設定ファイルを解析できませんでした: {ex.Message}", ex);
        }
    }
}
