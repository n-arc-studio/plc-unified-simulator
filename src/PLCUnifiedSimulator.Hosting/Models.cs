using System.Text.Json.Serialization;
using PLCUnifiedSimulator.Core;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// 起動中のシミュレータの内部保持 (#29)。
/// </summary>
internal sealed class RunningSimulator
{
    public RunningSimulator(string id, SimulatorConfig config, IPLCSimulator simulator)
    {
        Id = id;
        Config = config;
        Simulator = simulator;
        StartedAt = DateTime.UtcNow;
    }

    public string Id { get; }

    public SimulatorConfig Config { get; }

    public IPLCSimulator Simulator { get; }

    /// <summary>起動時刻 (UTC)。アップタイム算出に使用する (#33)。</summary>
    public DateTime StartedAt { get; }

    public RunningSimulatorInfo ToInfo()
    {
        // 接続数・操作カウントは PLCSimulatorBase 側で保持している (#33)。
        var stats = Simulator as PLCUnifiedSimulator.Simulators.PLCSimulatorBase;
        var uptime = Simulator.IsRunning
            ? (long)(DateTime.UtcNow - StartedAt).TotalSeconds
            : 0L;

        return new RunningSimulatorInfo(
            Id,
            Config.Protocol,
            Config.Series,
            Config.Tcp,
            Config.Udp,
            Simulator.IsRunning,
            uptime,
            stats?.ActiveConnections ?? 0,
            stats?.ReadOperations ?? 0L,
            stats?.WriteOperations ?? 0L);
    }
}

/// <summary>起動中シミュレータの一覧用 DTO (#29)。統計項目は #33 で追加。</summary>
public sealed record RunningSimulatorInfo(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("series")] string? Series,
    [property: JsonPropertyName("tcp")] int? Tcp,
    [property: JsonPropertyName("udp")] int? Udp,
    [property: JsonPropertyName("running")] bool Running,
    [property: JsonPropertyName("uptimeSec")] long UptimeSec = 0,
    [property: JsonPropertyName("connections")] int Connections = 0,
    [property: JsonPropertyName("readOperations")] long ReadOperations = 0,
    [property: JsonPropertyName("writeOperations")] long WriteOperations = 0);

/// <summary>システム全体の稼働統計 DTO (#33)。</summary>
/// <param name="ThroughputPerSec">直近のサンプリング間隔あたりの平均デバイス操作数/秒。</param>
public sealed record RuntimeStatsDto(
    [property: JsonPropertyName("systemOnline")] bool SystemOnline,
    [property: JsonPropertyName("runningCount")] int RunningCount,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("connections")] int Connections,
    [property: JsonPropertyName("readOperations")] long ReadOperations,
    [property: JsonPropertyName("writeOperations")] long WriteOperations,
    [property: JsonPropertyName("throughputPerSec")] double ThroughputPerSec,
    [property: JsonPropertyName("sampledAt")] DateTime SampledAt);

/// <summary>適用中シナリオの一覧用 DTO (#29)。</summary>
public sealed record ScenarioInfo(
    [property: JsonPropertyName("simulatorId")] string SimulatorId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("deviceCount")] int DeviceCount);

/// <summary>デバイス値の読み取り結果 DTO (#29)。</summary>
public sealed record DeviceSnapshot(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("address")] int Address,
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("bytes")] int[] Bytes,
    [property: JsonPropertyName("word")] int? Word,
    [property: JsonPropertyName("bit")] bool? Bit)
{
    /// <summary>
    /// シミュレータから取得したバイト列から DTO を生成する。
    /// ワード値（UInt16）とビット値（先頭バイト）を便宜上併記する。
    /// </summary>
    public static DeviceSnapshot From(string id, string type, int address, int size, byte[]? bytes)
    {
        bytes ??= Array.Empty<byte>();

        int? word = bytes.Length >= 2 ? BitConverter.ToUInt16(bytes, 0) : null;
        bool? bit = bytes.Length >= 1 ? bytes[0] != 0 : null;

        var byteValues = new int[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            byteValues[i] = bytes[i];
        }

        return new DeviceSnapshot(id, type, address, size, byteValues, word, bit);
    }
}

/// <summary>デバイス値の設定要求 DTO (#29)。word / bit / bytes のいずれか 1 つを指定する。</summary>
public sealed class DeviceWriteRequest
{
    /// <summary>ワード値（0〜65535）。</summary>
    [JsonPropertyName("word")]
    public int? Word { get; set; }

    /// <summary>ビット値。</summary>
    [JsonPropertyName("bit")]
    public bool? Bit { get; set; }

    /// <summary>生バイト列（0〜255 の配列）。</summary>
    [JsonPropertyName("bytes")]
    public int[]? Bytes { get; set; }

    /// <summary>
    /// 指定された値をバイト列へ変換する。いずれも未指定の場合は null を返す。
    /// </summary>
    public byte[]? ToBytes()
    {
        if (Bytes is { Length: > 0 })
        {
            var bytes = new byte[Bytes.Length];
            for (var i = 0; i < Bytes.Length; i++)
            {
                bytes[i] = (byte)Bytes[i];
            }

            return bytes;
        }

        if (Word.HasValue)
        {
            return BitConverter.GetBytes((ushort)Word.Value);
        }

        if (Bit.HasValue)
        {
            return new byte[] { (byte)(Bit.Value ? 1 : 0), 0x00 };
        }

        return null;
    }
}

/// <summary>シナリオ適用要求 DTO (#29)。</summary>
public sealed class ScenarioApplyRequest
{
    /// <summary>対象のシミュレータ ID。</summary>
    [JsonPropertyName("simulatorId")]
    public string SimulatorId { get; set; } = string.Empty;

    /// <summary>適用するシナリオファイルのパス。</summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}

/// <summary>スナップショット保存要求 DTO (#33)。</summary>
public sealed class SnapshotRequest
{
    /// <summary>
    /// 保存先パス。<c>{timestamp}</c> を含めると現在時刻（yyyyMMdd-HHmmss）へ展開される。
    /// 例: <c>out/snapshot-{timestamp}.json</c>
    /// </summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}
