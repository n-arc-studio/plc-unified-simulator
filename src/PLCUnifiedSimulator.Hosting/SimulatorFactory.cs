using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// <see cref="SimulatorConfig"/> のプロトコル識別子から対応する <see cref="IPLCSimulator"/> を生成する (#29)。
/// </summary>
public static class SimulatorFactory
{
    /// <summary>サポートされているプロトコル識別子（正規形）。</summary>
    public static readonly string[] SupportedProtocols = { "mitsubishi", "omron", "modbus", "keyence" };

    /// <summary>
    /// 設定に基づきシミュレータを生成する。
    /// </summary>
    /// <param name="config">シミュレータ設定</param>
    /// <param name="loggerFactory">ロガーファクトリ（省略可）</param>
    /// <returns>生成されたシミュレータ</returns>
    /// <exception cref="ArgumentException">不明なプロトコル、または無効なシリーズ名の場合</exception>
    public static IPLCSimulator Create(SimulatorConfig config, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var logger = loggerFactory?.CreateLogger($"Simulator.{config.Protocol}");

        return Normalize(config.Protocol) switch
        {
            "mitsubishi" => CreateMitsubishi(config, logger),
            "omron" => new OmronFINSSimulator(logger),
            "modbus" => new ModbusSimulator(logger),
            "keyence" => new KeyenceSLMPSimulator(logger),
            _ => throw new ArgumentException(
                $"不明なプロトコルです: {config.Protocol}（サポート: {string.Join(", ", SupportedProtocols)}）",
                nameof(config)),
        };
    }

    /// <summary>
    /// プロトコル識別子を正規化する（大文字小文字・別名を吸収）。
    /// </summary>
    public static string Normalize(string protocol)
    {
        return protocol.Trim().ToLowerInvariant() switch
        {
            "mitsubishi" or "mc" or "melsec" => "mitsubishi",
            "omron" or "fins" => "omron",
            "modbus" or "modbus-tcp" or "modbustcp" => "modbus",
            "keyence" or "kv" or "slmp" => "keyence",
            var other => other,
        };
    }

    private static MitsubishiMCSimulator CreateMitsubishi(SimulatorConfig config, ILogger? logger)
    {
        var series = string.IsNullOrWhiteSpace(config.Series)
            ? MitsubishiPLCSeries.QJ71E71_Binary_Station1
            : ParseSeries(config.Series!);

        return MitsubishiPLCSimulatorFactory.CreateSimulator(series, logger);
    }

    private static MitsubishiPLCSeries ParseSeries(string seriesName)
    {
        if (Enum.TryParse<MitsubishiPLCSeries>(seriesName, ignoreCase: true, out var series))
        {
            return series;
        }

        throw new ArgumentException(
            $"無効な三菱シリーズ名です: {seriesName}",
            nameof(SimulatorConfig.Series));
    }
}
