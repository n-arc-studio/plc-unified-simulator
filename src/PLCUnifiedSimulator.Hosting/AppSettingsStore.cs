using System.Text.Json;
using System.Text.Json.Serialization;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// GUI から編集するアプリケーション設定 (#33)。
/// <c>settings.json</c> に永続化し、再起動時も維持する。
/// </summary>
public sealed class UiSettings
{
    /// <summary>デバイスモニタの自動更新を有効にするか。</summary>
    [JsonPropertyName("autoRefresh")]
    public bool AutoRefresh { get; set; } = true;

    /// <summary>自動更新の間隔（ミリ秒）。</summary>
    [JsonPropertyName("refreshIntervalMs")]
    public int RefreshIntervalMs { get; set; } = 2000;

    /// <summary>ログリングバッファの保持件数上限。</summary>
    [JsonPropertyName("logBufferLimit")]
    public int LogBufferLimit { get; set; } = 5000;

    /// <summary>起動時に前回のシミュレータ構成を復元するか。</summary>
    [JsonPropertyName("restoreOnStartup")]
    public bool RestoreOnStartup { get; set; } = true;

    /// <summary>REST API のベース URL。SPA と同一オリジンで配信する場合は相対パスで十分。</summary>
    [JsonPropertyName("restApiBaseUrl")]
    public string RestApiBaseUrl { get; set; } = "/api";

    /// <summary>SignalR ハブの URL。</summary>
    [JsonPropertyName("hubUrl")]
    public string HubUrl { get; set; } = "/hubs/live";

    /// <summary>最低ログレベル（Trace / Debug / Information / Warning / Error / Critical / None）。</summary>
    [JsonPropertyName("logLevel")]
    public string LogLevel { get; set; } = "Information";

    /// <summary>有効なプロトコルモジュールの ID 一覧。</summary>
    [JsonPropertyName("enabledProtocols")]
    public List<string> EnabledProtocols { get; set; } = new() { "mitsubishi", "omron" };

    /// <summary>現在の設定のディープコピーを返す。</summary>
    public UiSettings Clone() => new()
    {
        AutoRefresh = AutoRefresh,
        RefreshIntervalMs = RefreshIntervalMs,
        LogBufferLimit = LogBufferLimit,
        RestoreOnStartup = RestoreOnStartup,
        RestApiBaseUrl = RestApiBaseUrl,
        HubUrl = HubUrl,
        LogLevel = LogLevel,
        EnabledProtocols = new List<string>(EnabledProtocols),
    };
}

/// <summary>
/// <see cref="UiSettings"/> を JSON ファイルへ永続化するストア (#33)。
/// 書き込みは一時ファイル + 差し替えによるアトミック置換を行い、途中落ちでも設定を壊さない。
/// </summary>
public sealed class AppSettingsStore
{
    /// <summary>設定ファイルの既定の保存先（<c>~/.plc-simulator/settings.json</c>）。</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".plc-simulator",
        "settings.json");

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _path;
    private readonly object _sync = new();
    private UiSettings _current;

    /// <summary>
    /// 新しいインスタンスを初期化する。ファイルが存在しない場合は既定値で作成する。
    /// </summary>
    /// <param name="path">設定ファイルのパス</param>
    public AppSettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        _current = ReadFromDisk() ?? new UiSettings();
    }

    /// <summary>設定ファイルの絶対パス。</summary>
    public string FilePath => _path;

    /// <summary>現在の設定のスナップショットを取得する。</summary>
    public UiSettings Get()
    {
        lock (_sync)
        {
            return _current.Clone();
        }
    }

    /// <summary>
    /// 設定を置換し、即座へ永続化する。
    /// </summary>
    /// <param name="settings">新しい設定</param>
    /// <returns>永続化された設定</returns>
    /// <exception cref="ArgumentOutOfRangeException">更新間隔またはログ上限が 1 未満の場合</exception>
    public UiSettings Set(UiSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.RefreshIntervalMs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "更新間隔は 1ms 以上を指定してください");
        }

        if (settings.LogBufferLimit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "ログバッファ上限は 1 以上を指定してください");
        }

        lock (_sync)
        {
            _current = settings.Clone();
            WriteToDisk(_current);
            return _current.Clone();
        }
    }

    /// <summary>設定を既定値へ戻し、永続化する。</summary>
    public UiSettings Reset() => Set(new UiSettings());

    private UiSettings? ReadFromDisk()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize<UiSettings>(json, SerializerOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // 破損設定でプロセスごと起動失敗させないため、既定値へフォールバックする。
            return null;
        }
    }

    private void WriteToDisk(UiSettings settings)
    {
        var dir = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(dir);

        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, SerializerOptions));
        File.Move(temp, _path, overwrite: true);
    }
}
