using System.Collections.Concurrent;
using System.Globalization;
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
    private readonly object _statsLock = new();
    private long _lastSampleOps;
    private DateTime _lastSampleAt = DateTime.UtcNow;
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

    /// <summary>
    /// ホスト設定に従い、全シミュレータを起動する (#29, #33)。
    /// 個別のシナリオ指定が無いシミュレータには、プロトコルが一致する最初のものへ
    /// 全体共通シナリオを適用する。
    /// </summary>
    /// <param name="config">ホスト設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartFromConfigAsync(HostConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        SimulationScenario? topLevelScenario = null;
        var topLevelLoaded = false;
        var topLevelApplied = false;

        foreach (var simulatorConfig in config.Simulators)
        {
            if (string.IsNullOrWhiteSpace(simulatorConfig.Scenario)
                && !string.IsNullOrWhiteSpace(config.Scenario)
                && !topLevelApplied)
            {
                topLevelScenario ??= TryLoadScenario(config.Scenario!, out topLevelLoaded);

                if (topLevelScenario is not null
                    && ProtocolMatches(topLevelScenario.Protocol, simulatorConfig.Protocol))
                {
                    simulatorConfig.Scenario = config.Scenario;
                    topLevelApplied = true;
                }
                else if (topLevelLoaded && topLevelScenario is null)
                {
                    _logger.LogWarning("全体共通シナリオを読み込めません: {Path}", config.Scenario);
                }
            }

            await StartAsync(simulatorConfig, cancellationToken).ConfigureAwait(false);
        }
    }

    private SimulationScenario? TryLoadScenario(string path, out bool loaded)
    {
        loaded = true;
        try
        {
            return ScenarioIO.LoadScenario(path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "シナリオを読み込めません: {Path}", path);
            return null;
        }
    }

    private static bool ProtocolMatches(string scenarioProtocol, string simulatorProtocol)
    {
        if (string.IsNullOrWhiteSpace(scenarioProtocol))
        {
            // シナリオにプロトコル指定が無ければ適用対象とみなす。
            return true;
        }

        return string.Equals(
            SimulatorFactory.Normalize(scenarioProtocol),
            SimulatorFactory.Normalize(simulatorProtocol),
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// システム全体の稼働統計を取得する (#33)。
    /// <paramref name="throughputPerSec"/> は前回呼び出しからの差分を秒速に換算した値のため、
    /// 一定間隔で呼び出して時系列として利用する。
    /// </summary>
    public RuntimeStatsDto Stats()
    {
        var infos = _running.Values.Select(static s => s.ToInfo()).ToList();
        var reads = infos.Sum(static i => i.ReadOperations);
        var writes = infos.Sum(static i => i.WriteOperations);
        var total = reads + writes;

        var now = DateTime.UtcNow;
        double perSec;
        lock (_statsLock)
        {
            var elapsed = (now - _lastSampleAt).TotalSeconds;
            perSec = elapsed > 0.2 ? Math.Max(0, total - _lastSampleOps) / elapsed : 0d;
            _lastSampleAt = now;
            _lastSampleOps = total;
        }

        return new RuntimeStatsDto(
            infos.Any(static i => i.Running),
            infos.Count(static i => i.Running),
            infos.Count,
            infos.Sum(static i => i.Connections),
            reads,
            writes,
            Math.Round(perSec, 2),
            now);
    }

    /// <summary>
    /// 指定シミュレータの全デバイス値をスナップショットファイルへ書き出す (#33)。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="path">保存先パス。<c>{timestamp}</c> を含める場合は現在時刻へ展開する</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>実際に書き出した絶対パス。シミュレータが見つからない場合は null</returns>
    /// <exception cref="InvalidOperationException">対象シミュレータがスナップショット非対応の場合</exception>
    public async Task<string?> SnapshotAsync(string id, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!_running.TryGetValue(id, out var entry))
        {
            return null;
        }

        if (entry.Simulator is not PLCSimulatorBase simulator)
        {
            throw new InvalidOperationException($"シミュレータ {id} はスナップショット保存に対応していません");
        }

        var resolved = path.Replace(
            "{timestamp}",
            DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);

        var full = Path.GetFullPath(resolved);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        await simulator.SaveSnapshotAsync(full, $"snapshot-{id}").ConfigureAwait(false);
        _logger.LogInformation("スナップショットを保存しました: {Id} -> {Path}", id, full);

        return full;
    }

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
