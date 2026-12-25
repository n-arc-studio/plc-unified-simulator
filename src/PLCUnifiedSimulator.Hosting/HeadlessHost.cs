using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// 設定ファイル（<see cref="HostConfig"/>）から複数シミュレータを起動し、
/// 必要に応じて REST API を公開するヘッドレス運用ホスト (#29)。
/// GUI に依存せず全機能を成立させるための統合エントリポイント。
/// </summary>
public sealed class HeadlessHost : IAsyncDisposable
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private SimulatorApiHost? _api;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="loggerFactory">ロガーファクトリ</param>
    public HeadlessHost(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<HeadlessHost>();
        Manager = new SimulatorManager(loggerFactory);
    }

    /// <summary>管理されているシミュレータマネージャ。</summary>
    public SimulatorManager Manager { get; }

    /// <summary>REST API のベース URL（API 無効時は null）。</summary>
    public string? ApiBaseUrl => _api?.BaseUrl;

    /// <summary>
    /// 設定に従い、全シミュレータと（有効なら）REST API を起動する。
    /// </summary>
    /// <param name="config">ホスト設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartAsync(HostConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        await StartSimulatorsAsync(config, cancellationToken);

        if (config.Api.Enabled)
        {
            _api = new SimulatorApiHost();
            await _api.StartAsync(Manager, config.Api.Port, config.Logging.Level, cancellationToken);
            _logger.LogInformation("REST API を起動しました: {BaseUrl}", _api.BaseUrl);
        }
    }

    /// <summary>全シミュレータと API を停止する。</summary>
    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
            _api = null;
        }

        await Manager.DisposeAsync();
    }

    private async Task StartSimulatorsAsync(HostConfig config, CancellationToken cancellationToken)
    {
        SimulationScenario? topLevelScenario = null;
        var topLevelLoaded = false;
        var topLevelApplied = false;

        foreach (var simulatorConfig in config.Simulators)
        {
            // 個別指定が無く、全体共通シナリオがあり、プロトコルが一致する最初のシミュレータに適用。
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

            await Manager.StartAsync(simulatorConfig, cancellationToken);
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
}
