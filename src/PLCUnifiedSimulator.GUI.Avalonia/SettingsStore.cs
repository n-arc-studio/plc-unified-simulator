using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PLCUnifiedSimulator.GUI.Avalonia;

/// <summary>
/// GUI の永続化設定 (#40)。ApplicationData 配下の JSON に保存する（#28 の永続化設計と揃える）。
/// </summary>
public sealed class GuiSettings
{
    /// <summary>自動リフレッシュの有効/無効。</summary>
    [JsonPropertyName("autoRefreshEnabled")]
    public bool AutoRefreshEnabled { get; set; } = true;

    /// <summary>自動リフレッシュ間隔（ミリ秒）。</summary>
    [JsonPropertyName("autoRefreshIntervalMs")]
    public int AutoRefreshIntervalMs { get; set; } = 2000;

    /// <summary>起動時に選択されているタブ。</summary>
    [JsonPropertyName("selectedTab")]
    public string SelectedTab { get; set; } = "Dashboard";
}

/// <summary>
/// <see cref="GuiSettings"/> を ApplicationData 配下の JSON に読み書きする (#40)。
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>既定の設定ファイルパス（ApplicationData/PLCUnifiedSimulator/gui-settings.json）。</summary>
    public static string DefaultSettingsPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PLCUnifiedSimulator",
        "gui-settings.json");

    private readonly string _path;

    /// <summary>既定パス（ApplicationData 配下）でインスタンスを初期化します。</summary>
    public SettingsStore()
        : this(DefaultSettingsPath)
    {
    }

    /// <summary>指定パスでインスタンスを初期化します（テスト用に注入可能）。</summary>
    /// <param name="path">設定ファイルのパス</param>
    public SettingsStore(string path)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
    }

    /// <summary>設定ファイルのパス。</summary>
    public string SettingsPath => _path;

    /// <summary>設定を読み込む。ファイル不在・破損時は既定値を返し、例外を投げない。</summary>
    public GuiSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new GuiSettings();
            }

            var json = File.ReadAllText(_path);
            var settings = JsonSerializer.Deserialize<GuiSettings>(json, JsonOptions);
            return settings ?? new GuiSettings();
        }
        catch (Exception)
        {
            // 破損・アクセス不能などは既定値で継続し、アプリの起動を妨げない
            return new GuiSettings();
        }
    }

    /// <summary>設定を保存する。親ディレクトリがなければ作成する。</summary>
    public void Save(GuiSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
