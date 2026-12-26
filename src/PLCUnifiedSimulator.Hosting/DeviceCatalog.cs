using PLCUnifiedSimulator.Protocols.Keyence;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>デバイス種別 1 つ分のカタログ DTO (#33)。</summary>
/// <param name="Type">アドレス表記の接頭辞（例: <c>D</c>）</param>
/// <param name="Code">プロトコル内部のデバイスコード</param>
/// <param name="Name">デバイス名称</param>
/// <param name="IsWord">ワードデバイスか（false のみビットデバイス）</param>
public sealed record DeviceInfoDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("type")] string Type,
    [property: System.Text.Json.Serialization.JsonPropertyName("code")] int Code,
    [property: System.Text.Json.Serialization.JsonPropertyName("name")] string Name,
    [property: System.Text.Json.Serialization.JsonPropertyName("isWord")] bool IsWord);

/// <summary>シリーズ 1 つ分のカタログ DTO (#33)。</summary>
public sealed record SeriesDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("protocol")] string Protocol,
    [property: System.Text.Json.Serialization.JsonPropertyName("name")] string Name,
    [property: System.Text.Json.Serialization.JsonPropertyName("description")] string Description,
    [property: System.Text.Json.Serialization.JsonPropertyName("defaultPort")] int DefaultPort,
    [property: System.Text.Json.Serialization.JsonPropertyName("isBinary")] bool IsBinary,
    [property: System.Text.Json.Serialization.JsonPropertyName("devices")] IReadOnlyList<DeviceInfoDto> Devices);

/// <summary>プロトコルモジュール 1 つ分のカタログ DTO (#33)。</summary>
public sealed record ProtocolDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")] string Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("displayName")] string DisplayName,
    [property: System.Text.Json.Serialization.JsonPropertyName("vendor")] string Vendor,
    [property: System.Text.Json.Serialization.JsonPropertyName("description")] string Description,
    [property: System.Text.Json.Serialization.JsonPropertyName("defaultPort")] int DefaultPort,
    [property: System.Text.Json.Serialization.JsonPropertyName("simulatorAvailable")] bool SimulatorAvailable,
    [property: System.Text.Json.Serialization.JsonPropertyName("transports")] IReadOnlyList<string> Transports,
    [property: System.Text.Json.Serialization.JsonPropertyName("series")] IReadOnlyList<string> Series);

/// <summary>
/// プロトコル / シリーズ / デバイスのカタログ (#33)。
/// 各プロトコルプロジェクトが持つ実際の対応表のみを根拠に構築し、GUI の一覧表示に提供する。
/// </summary>
public static class DeviceCatalog
{
    private static readonly DeviceInfoDto[] ModbusDevices =
    {
        new("0X", 0, "コイル (読取/書込・1ビット)", false),
        new("1X", 1, "ディスクリート入力 (読取専用・1ビット)", false),
        new("3X", 3, "入力レジスタ (読取専用・16ビット)", true),
        new("4X", 4, "保持レジスタ (読取/書込・16ビット)", true),
    };

    /// <summary>対象プロトコル一覧。シミュレータ未実装のモジュールも <c>simulatorAvailable=false</c> で含む。</summary>
    public static IReadOnlyList<ProtocolDto> Protocols() => new[]
    {
        new ProtocolDto(
            "mitsubishi", "Mitsubishi MC", "Mitsubishi Electric",
            "MC プロトコル（3E/4E フレーム、binary/ASCII）による Q / iQ-R / iQ-F / QnA シリーズのシミュレーション",
            5000, true, new[] { "TCP", "UDP" },
            System.Enum.GetNames<MitsubishiPLCSeries>()),
        new ProtocolDto(
            "omron", "Omron FINS", "OMRON",
            "FINS/UDP・FINS/TCP による CS / CJ / CP / NJ / NX シリーズのシミュレーション（メモリ領域指定方式）",
            9600, true, new[] { "TCP", "UDP" },
            new[] { "FINS" }),
        new ProtocolDto(
            "keyence", "Keyence Host Link (SLMP)", "KEYENCE",
            "SLMP（Host Link 上位リンク）コマンドによる KV シリーズのシミュレーション",
            5100, true, new[] { "TCP", "Serial" },
            new[] { "SLMP" }),
        new ProtocolDto(
            "modbus", "Modbus TCP", "Open",
            "Modbus TCP Slave としてのコイル / レジスタ読み書きシミュレーション",
            502, true, new[] { "TCP" },
            new[] { "TCP-Slave" }),
        new ProtocolDto(
            "opcua", "OPC UA Server", "Open",
            "デバイス値を OPC UA ノードとして公開するサーバ機能",
            4840, false, new[] { "opc.tcp" },
            Array.Empty<string>()),
    };

    /// <summary>指定プロトコルのシリーズ一覧（デバイス定義込み）を返す。</summary>
    /// <param name="protocol">プロトコル識別子（<see cref="SimulatorFactory.Normalize"/> に対応）</param>
    /// <exception cref="ArgumentException">未対応プロトコルの場合</exception>
    public static IReadOnlyList<SeriesDto> Series(string protocol)
    {
        ArgumentNullException.ThrowIfNull(protocol);

        switch (SimulatorFactory.Normalize(protocol))
        {
            case "mitsubishi":
                return System.Enum.GetValues<MitsubishiPLCSeries>()
                    .Select(static s =>
                    {
                        var info = MitsubishiPLCSeriesInfo.GetSeriesInfo(s);
                        return new SeriesDto(
                            "mitsubishi",
                            s.ToString(),
                            info.Description,
                            info.DefaultPort,
                            info.IsBinaryProtocol,
                            info.SupportedDevices
                                .Select(static kv => new DeviceInfoDto(kv.Key, kv.Value.Code, kv.Key, kv.Value.IsWordDevice))
                                .OrderBy(static d => d.Type, StringComparer.Ordinal)
                                .ToList());
                    })
                    .ToList();

            case "omron":
                return new[]
                {
                    new SeriesDto(
                        "omron", "FINS", "CS / CJ / CP / NJ / NX 共通（メモリ領域コード指定）", 9600, true,
                        OmronDeviceCatalog.Areas
                            .Select(static a => new DeviceInfoDto(a.Type, a.Code, a.Name, a.IsWordArea))
                            .ToList()),
                };

            case "keyence":
                return new[]
                {
                    new SeriesDto(
                        "keyence", "SLMP", "KV / KV-Nano 対応（SLMP 1E フレーム）", 5100, true,
                        KeyenceSLMPProtocol.SupportedDevices
                            .Select(static kv => new DeviceInfoDto(kv.Key, kv.Value.Code, kv.Key, kv.Value.IsWordDevice))
                            .OrderBy(static d => d.Type, StringComparer.Ordinal)
                            .ToList()),
                };

            case "modbus":
                return new[]
                {
                    new SeriesDto("modbus", "TCP-Slave", "Modbus TCP Slave（ユニット ID 1）", 502, true, ModbusDevices),
                };

            case "opcua":
                // OPC UA サーバはデバイス固有カタログを持たない（計画中）。空一覧で応答する。
                return Array.Empty<SeriesDto>();

            default:
                throw new ArgumentException(
                    $"不明なプロトコルです: {protocol}（サポート: {string.Join(", ", SimulatorFactory.SupportedProtocols)}）",
                    nameof(protocol));
        }
    }

    /// <summary>
    /// 指定プロトコル / シリーズが扱うデバイス一覧を返す。
    /// シリーズ未指定の場合は、そのプロトコルで利用可能な全デバイス（重複除去済み）を返す。
    /// </summary>
    /// <param name="protocol">プロトコル識別子</param>
    /// <param name="series">シリーズ名（Omron / Modbus / Keyence では省略可）</param>
    public static IReadOnlyList<DeviceInfoDto> Devices(string protocol, string? series = null)
    {
        var all = Series(protocol);
        if (all.Count == 0)
        {
            return Array.Empty<DeviceInfoDto>();
        }

        var target = string.IsNullOrWhiteSpace(series)
            ? all
            : all.Where(s => string.Equals(s.Name, series.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        if (target.Count == 0)
        {
            throw new ArgumentException(
                $"プロトコル {protocol} にシリーズ '{series}' は存在しません",
                nameof(series));
        }

        return target
            .SelectMany(static s => s.Devices)
            .GroupBy(static d => d.Type, StringComparer.OrdinalIgnoreCase)
            .Select(static g => g.First())
            .OrderBy(static d => d.Type, StringComparer.Ordinal)
            .ToList();
    }
}
