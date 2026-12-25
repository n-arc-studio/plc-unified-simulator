using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Console;

/// <summary>
/// PLCシミュレータのヘッドレスランナー (#34)。
/// <c>mitsubishi</c> / <c>omron</c> コマンドでシミュレータを起動し、Ctrl+C まで実行する。
/// 対話メニューは廃止済みで、デバイス値の読み書きは <see cref="CliClient"/> の非対話コマンドで行う。
/// </summary>
public partial class PLCSimulatorConsole
{
    private static readonly Dictionary<MitsubishiPLCSeries, MitsubishiMCSimulator> _runningSimulators = new();
    private static OmronFINSSimulator? _runningOmronSimulator;
    private static ILogger? _logger;

    /// <summary>三菱MCプロトコルのシミュレータを起動し、Ctrl+C まで実行する。</summary>
    /// <param name="scenarioPath">適用するシナリオファイルのパス（省略可、#28）</param>
    /// <param name="snapshotOutPath">停止時にスナップショットを保存するパス（省略可、#28）</param>
    public static async Task RunMitsubishiSimulatorAsync(int port, string seriesName, IServiceProvider serviceProvider, string? scenarioPath = null, string? snapshotOutPath = null)
    {
        _logger = serviceProvider.GetRequiredService<ILogger<PLCSimulatorConsole>>();

        try
        {
            // シナリオ指定があれば先に読み込み、シリーズ指定があれば採用 (#28)
            SimulationScenario? scenario = null;
            if (scenarioPath != null)
            {
                scenario = ScenarioIO.LoadScenario(scenarioPath);
                if (!string.IsNullOrEmpty(scenario.Series))
                {
                    seriesName = scenario.Series;
                }
            }

            _logger.LogInformation("三菱MCプロトコルシミュレータを開始します - ポート: {Port}, シリーズ: {Series}", port, seriesName);

            // シリーズ名の解析
            if (!Enum.TryParse<MitsubishiPLCSeries>(seriesName, out var series))
            {
                _logger.LogError("無効なPLCシリーズ名: {SeriesName}", seriesName);
                System.Console.WriteLine($"エラー: 無効なPLCシリーズ名 '{seriesName}'");
                return;
            }

            // シミュレータの作成と開始
            var simulator = new MitsubishiMCSimulator(series, _logger);

            // シナリオ適用（指定時はデフォルトテストデータではなくシナリオの値を優先）
            if (scenario != null)
            {
                ScenarioIO.ApplyScenario(simulator, scenario);
                _logger.LogInformation("シナリオ '{Name}' を適用しました ({Count} デバイス)", scenario.Name, scenario.Devices.Count);
            }

            await simulator.StartAsync(port);
            _runningSimulators[series] = simulator;

            _logger.LogInformation("{Series} シミュレータがポート {Port} で正常に開始されました", series, port);
            System.Console.WriteLine($"✓ {series} シミュレータがポート {port} で開始されました");
            System.Console.WriteLine("Ctrl+C で停止します...");

            // テストデータを設定（シナリオ指定時はスキップ）
            if (scenario == null)
            {
                await SetDefaultTestData(simulator, series);
            }

            // 終了待機
            await WaitForCancellationAsync();

            // 停止時にスナップショットを保存 (#28)
            if (snapshotOutPath != null)
            {
                await simulator.SaveSnapshotAsync(snapshotOutPath);
                System.Console.WriteLine($"✓ スナップショットを保存しました: {snapshotOutPath}");
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("シミュレータがユーザーによって停止されました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "三菱MCプロトコルシミュレータの実行中にエラーが発生しました");
            System.Console.WriteLine($"エラーが発生しました: {ex.Message}");
        }
        finally
        {
            await StopAllSimulatorsAsync();
        }
    }

    /// <summary>オムロンFINSプロトコルのシミュレータを起動し、Ctrl+C まで実行する。</summary>
    /// <param name="scenarioPath">適用するシナリオファイルのパス（省略可、#28）</param>
    /// <param name="snapshotOutPath">停止時にスナップショットを保存するパス（省略可、#28）</param>
    public static async Task RunOmronSimulatorAsync(int port, IServiceProvider serviceProvider, string? scenarioPath = null, string? snapshotOutPath = null)
    {
        _logger = serviceProvider.GetRequiredService<ILogger<PLCSimulatorConsole>>();

        _logger.LogInformation("オムロンFINSプロトコルシミュレータを開始します - ポート: {Port}", port);

        try
        {
            // シナリオ指定があれば読み込み (#28)
            SimulationScenario? scenario = scenarioPath != null ? ScenarioIO.LoadScenario(scenarioPath) : null;

            // シミュレータの作成と開始
            var simulator = OmronPLCSimulatorFactory.CreateSimulator(_logger);

            if (scenario != null)
            {
                ScenarioIO.ApplyScenario(simulator, scenario);
                _logger.LogInformation("シナリオ '{Name}' を適用しました ({Count} デバイス)", scenario.Name, scenario.Devices.Count);
            }

            await simulator.StartAsync(port);
            _runningOmronSimulator = simulator;

            _logger.LogInformation("オムロンFINSシミュレータがポート {Port} で正常に開始されました", port);
            System.Console.WriteLine($"✓ オムロンFINSシミュレータがポート {port} で開始されました");
            System.Console.WriteLine("Ctrl+C で停止します...");

            // テストデータを設定（シナリオ指定時はスキップ）
            if (scenario == null)
            {
                await SetDefaultTestDataForOmron(simulator);
            }

            // 終了待機
            await WaitForCancellationAsync();

            // 停止時にスナップショットを保存 (#28)
            if (snapshotOutPath != null)
            {
                await simulator.SaveSnapshotAsync(snapshotOutPath);
                System.Console.WriteLine($"✓ スナップショットを保存しました: {snapshotOutPath}");
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("シミュレータがユーザーによって停止されました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "オムロンFINSプロトコルシミュレータの実行中にエラーが発生しました");
            System.Console.WriteLine($"エラーが発生しました: {ex.Message}");
        }
        finally
        {
            await StopAllSimulatorsAsync();
        }
    }

    /// <summary>Ctrl+C (CancelKeyPress) まで非同期で待機する。</summary>
    private static async Task WaitForCancellationAsync()
    {
        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        System.Console.CancelKeyPress += handler;
        try
        {
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C による正常終了
        }
        finally
        {
            System.Console.CancelKeyPress -= handler;
        }
    }

    private static async Task StopSpecificSimulatorAsync(MitsubishiPLCSeries series)
    {
        if (_runningSimulators.TryGetValue(series, out var simulator))
        {
            try
            {
                _logger?.LogInformation("{Series} シミュレータの停止を開始します", series);
                await simulator.StopAsync();
                _runningSimulators.Remove(series);
                _logger?.LogInformation("{Series} シミュレータが正常に停止されました", series);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "{Series} シミュレータの停止に失敗しました", series);
            }
        }
    }

    private static async Task StopOmronSimulatorAsync()
    {
        if (_runningOmronSimulator != null)
        {
            try
            {
                _logger?.LogInformation("オムロンFINSシミュレータの停止を開始します");
                await _runningOmronSimulator.StopAsync();
                _runningOmronSimulator = null;
                _logger?.LogInformation("オムロンFINSシミュレータが正常に停止されました");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "オムロンFINSシミュレータの停止に失敗しました");
            }
        }
    }

    private static async Task StopAllSimulatorsAsync()
    {
        var stopTasks = new List<Task>();
        foreach (var kvp in _runningSimulators.ToList())
        {
            stopTasks.Add(StopSpecificSimulatorAsync(kvp.Key));
        }

        if (_runningOmronSimulator != null)
        {
            stopTasks.Add(StopOmronSimulatorAsync());
        }

        await Task.WhenAll(stopTasks);
    }
}
