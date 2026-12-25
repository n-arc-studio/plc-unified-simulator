using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// 起動中のシミュレータ群を管理する (#29)。
/// 起動・停止・一覧・デバイス読み書き・シナリオ適用を、GUI に依存せず提供する。
/// </summary>
public sealed class SimulatorManager : IAsyncDisposable
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, RunningSimulator> _running = new();
    private readonly ConcurrentDictionary<string, SimulationScenario> _appliedScenarios = new();
    private int _counter;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="loggerFactory">ロガーファクトリ</param>
    public SimulatorManager(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<SimulatorManager>();
    }

    /// <summary>起動中のシミュレータ一覧を取得する。</summary>
    public IReadOnlyList<RunningSimulatorInfo> List() =>
        _running.Values
            .Select(static s => s.ToInfo())
            .OrderBy(static i => i.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// 設定に基づきシミュレータを 1 つ起動する。
    /// </summary>
    /// <param name="config">シミュレータ設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>起動したシミュレータの情報（ID を含む）</returns>
    public async Task<RunningSimulatorInfo> StartAsync(SimulatorConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        var simulator = SimulatorFactory.Create(config, _loggerFactory);
        await StartTransportAsync(simulator, config, cancellationToken);

        var id = GenerateId(config.Protocol);
        var entry = new RunningSimulator(id, config, simulator);
        _running[id] = entry;

        if (!string.IsNullOrWhiteSpace(config.Scenario))
        {
            ApplyScenarioTo(id, config.Scenario!);
        }

        _logger.LogInformation(
            "シミュレータを開始しました: {Id} ({Protocol}) TCP={Tcp} UDP={Udp}",
            id, config.Protocol, config.Tcp, config.Udp);

        return entry.ToInfo();
    }

    /// <summary>
    /// 指定 ID のシミュレータを停止・破棄する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <returns>停止できた場合 true、見つからなかった場合 false</returns>
    public async Task<bool> StopAsync(string id)
    {
        if (!_running.TryRemove(id, out var entry))
        {
            return false;
        }

        await entry.Simulator.StopAsync();
        _appliedScenarios.TryRemove(id, out _);
        _logger.LogInformation("シミュレータを停止しました: {Id}", id);
        return true;
    }

    /// <summary>
    /// デバイス値を読み取る。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="type">デバイスタイプ（例: "D"）</param>
    /// <param name="address">アドレス番号</param>
    /// <param name="size">アクセスサイズ（ワード単位）</param>
    /// <returns>読み取り結果。シミュレータが見つからない場合は null</returns>
    public DeviceSnapshot? Read(string id, string type, int address, int size = 1)
    {
        if (!_running.TryGetValue(id, out var entry))
        {
            return null;
        }

        var bytes = entry.Simulator.GetDeviceValue(new PLCAddress(type, address, size));
        return DeviceSnapshot.From(id, type, address, size, bytes);
    }

    /// <summary>
    /// デバイス値を設定する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="type">デバイスタイプ</param>
    /// <param name="address">アドレス番号</param>
    /// <param name="value">設定するバイト列</param>
    /// <param name="size">アクセスサイズ（ワード単位）</param>
    /// <returns>設定できた場合 true、シミュレータが見つからない場合 false</returns>
    public bool Write(string id, string type, int address, byte[] value, int size = 1)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!_running.TryGetValue(id, out var entry))
        {
            return false;
        }

        entry.Simulator.SetDeviceValue(new PLCAddress(type, address, size), value);
        return true;
    }

    /// <summary>
    /// シナリオファイルを読み込み、指定シミュレータへ適用する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="path">シナリオファイルのパス</param>
    /// <exception cref="KeyNotFoundException">シミュレータが見つからない場合</exception>
    public void ApplyScenarioTo(string id, string path)
    {
        if (!_running.TryGetValue(id, out var entry))
        {
            throw new KeyNotFoundException($"シミュレータが見つかりません: {id}");
        }

        var scenario = ScenarioIO.LoadScenario(path);
        ScenarioIO.ApplyScenario(entry.Simulator, scenario);
        _appliedScenarios[id] = scenario;

        _logger.LogInformation(
            "シナリオ '{Name}' を適用しました: {Id}（{Count} デバイス）",
            scenario.Name, id, scenario.Devices.Count);
    }

    /// <summary>適用中のシナリオ一覧を取得する。</summary>
    public IReadOnlyList<ScenarioInfo> ListScenarios() =>
        _appliedScenarios
            .Select(static kv => new ScenarioInfo(
                kv.Key,
                kv.Value.Name,
                kv.Value.Protocol,
                kv.Value.Devices.Count))
            .OrderBy(static s => s.SimulatorId, StringComparer.Ordinal)
            .ToList();

    /// <summary>全シミュレータを停止する。</summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var entry in _running.Values)
        {
            try
            {
                await entry.Simulator.StopAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "シミュレータ {Id} の停止中にエラー", entry.Id);
            }
        }

        _running.Clear();
        _appliedScenarios.Clear();
    }

    private static async Task StartTransportAsync(IPLCSimulator simulator, SimulatorConfig config, CancellationToken cancellationToken)
    {
        if (config.Tcp.HasValue && config.Udp.HasValue && config.Udp.Value > 0)
        {
            await simulator.StartBothAsync(config.Tcp.Value, config.Udp.Value, cancellationToken);
        }
        else if (config.Tcp.HasValue)
        {
            await simulator.StartAsync(config.Tcp.Value, cancellationToken);
        }
        else if (config.Udp.HasValue)
        {
            await simulator.StartUdpAsync(config.Udp.Value, cancellationToken);
        }
        else
        {
            // ポート未指定 → OS に払い出しを依頼（テストで競合回避）。
            await simulator.StartAsync(0, cancellationToken);
        }
    }

    private string GenerateId(string protocol)
    {
        var index = Interlocked.Increment(ref _counter) - 1;
        return $"{SimulatorFactory.Normalize(protocol)}-{index}";
    }
}
