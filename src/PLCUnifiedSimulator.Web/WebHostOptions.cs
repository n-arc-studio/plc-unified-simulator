using PLCUnifiedSimulator.Hosting;

namespace PLCUnifiedSimulator.Web;

/// <summary>
/// Web ホストの起動オプション。コマンドライン引数から構築される (#33)。
/// </summary>
public sealed class WebHostOptions
{
    /// <summary>既定の待ち受けポート。</summary>
    public const int DefaultPort = 5080;

    /// <summary>待ち受けポート。</summary>
    public int Port { get; set; } = DefaultPort;

    /// <summary>待ち受けアドレス。</summary>
    public string Bind { get; set; } = "localhost";

    /// <summary>起動時に読み込む JSON 設定ファイルのパス（省略可）。</summary>
    public string? ConfigPath { get; set; }

    /// <summary>UI 設定の保存先。</summary>
    public string SettingsPath { get; set; } = AppSettingsStore.DefaultPath;

    /// <summary>ログレベル名。</summary>
    public string LogLevel { get; set; } = "Information";

    /// <summary>CLI ブリッジ（<c>POST /api/cli</c>）を有効にするかどうか。</summary>
    public bool EnableCliBridge { get; set; } = true;

    /// <summary>
    /// スナップショット / シナリオでクライアントに許可する基準ディレクトリ (#33)。
    /// <c>--allow-any-path</c> で null（無制限）にできる。
    /// </summary>
    public string? AllowedPathRoot { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>起動完了後に既定のブラウザで UI を開くかどうか。</summary>
    public bool OpenBrowser { get; set; }

    /// <summary>ヘルプ表示が要求されたかどうか。</summary>
    public bool ShowHelp { get; set; }

    /// <summary>設定ストア。</summary>
    public AppSettingsStore SettingsStore => new(SettingsPath);

    /// <summary>
    /// コマンドライン引数を解析する。
    /// </summary>
    /// <param name="args">コマンドライン引数</param>
    /// <returns>解析結果</param>
    /// <exception cref="ArgumentException">未知・不正なオプションが指定された場合</exception>
    public static WebHostOptions Parse(string[] args)
    {
        var o = new WebHostOptions();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port":
                    o.Port = RequireInt(args, i, "--port");
                    i++;
                    break;
                case "--bind":
                    o.Bind = RequireValue(args, i, "--bind");
                    i++;
                    break;
                case "--config":
                    o.ConfigPath = RequireValue(args, i, "--config");
                    i++;
                    break;
                case "--settings":
                    o.SettingsPath = RequireValue(args, i, "--settings");
                    i++;
                    break;
                case "--log-level":
                    o.LogLevel = RequireValue(args, i, "--log-level");
                    i++;
                    break;
                case "--no-cli-bridge":
                    o.EnableCliBridge = false;
                    break;
                case "--path-root":
                    o.AllowedPathRoot = RequireValue(args, i, "--path-root");
                    i++;
                    break;
                case "--allow-any-path":
                    o.AllowedPathRoot = null;
                    break;
                case "--open":
                    o.OpenBrowser = true;
                    break;
                case "--help":
                case "-h":
                    o.ShowHelp = true;
                    break;
                default:
                    throw new ArgumentException($"不明なオプション: {args[i]}");
            }
        }

        if (o.Port is < 1 or > 65535)
        {
            throw new ArgumentException($"ポートが範囲外です: {o.Port}");
        }

        return o;
    }

    private static string RequireValue(string[] args, int index, string name) =>
        index + 1 < args.Length
            ? args[index + 1]
            : throw new ArgumentException($"{name} の値が指定されていません。");

    private static int RequireInt(string[] args, int index, string name)
    {
        var raw = RequireValue(args, index, name);
        return int.TryParse(raw, out var value)
            ? value
            : throw new ArgumentException($"{name} は数値で指定してください: {raw}");
    }
}
