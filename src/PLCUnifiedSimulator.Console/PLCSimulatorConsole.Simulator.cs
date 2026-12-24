using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Console;

/// <summary>
/// PLCシミュレータコンソールプログラム（シミュレータ起動・停止系）
/// </summary>
public partial class PLCSimulatorConsole
{
    public static async Task RunMitsubishiSimulatorAsync(int port, string seriesName, IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _logger = serviceProvider.GetRequiredService<ILogger<PLCSimulatorConsole>>();

        _logger.LogInformation("三菱MCプロトコルシミュレータを開始します - ポート: {Port}, シリーズ: {Series}", port, seriesName);

        try
        {
            // シリーズ名の解析
            if (!Enum.TryParse<MitsubishiPLCSeries>(seriesName, out var series))
            {
                _logger.LogError("無効なPLCシリーズ名: {SeriesName}", seriesName);
                System.Console.WriteLine($"エラー: 無効なPLCシリーズ名 '{seriesName}'");
                return;
            }

            // シミュレータの作成と開始
            var simulator = new MitsubishiMCSimulator(series, _logger);
            await simulator.StartAsync(port);
            _runningSimulators[series] = simulator;

            _logger.LogInformation("{Series} シミュレータがポート {Port} で正常に開始されました", series, port);
            System.Console.WriteLine($"✓ {series} シミュレータがポート {port} で開始されました");
            System.Console.WriteLine("Ctrl+C で停止します...");

            // テストデータを設定
            await SetDefaultTestData(simulator, series);

            // 終了待機
            var cancellationTokenSource = new CancellationTokenSource();
            System.Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                cancellationTokenSource.Cancel();
            };

            await Task.Delay(Timeout.Infinite, cancellationTokenSource.Token);
        }
        catch (TaskCanceledException)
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

    public static async Task RunOmronSimulatorAsync(int port, IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _logger = serviceProvider.GetRequiredService<ILogger<PLCSimulatorConsole>>();

        _logger.LogInformation("オムロンFINSプロトコルシミュレータを開始します - ポート: {Port}", port);

        try
        {
            // シミュレータの作成と開始
            var simulator = OmronPLCSimulatorFactory.CreateSimulator(_logger);
            await simulator.StartAsync(port);
            _runningOmronSimulator = simulator;

            _logger.LogInformation("オムロンFINSシミュレータがポート {Port} で正常に開始されました", port);
            System.Console.WriteLine($"✓ オムロンFINSシミュレータがポート {port} で開始されました");
            System.Console.WriteLine("Ctrl+C で停止します...");

            // テストデータを設定
            await SetDefaultTestDataForOmron(simulator);

            // 終了待機
            var cancellationTokenSource = new CancellationTokenSource();
            System.Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                cancellationTokenSource.Cancel();
            };

            await Task.Delay(Timeout.Infinite, cancellationTokenSource.Token);
        }
        catch (TaskCanceledException)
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

    private static async Task StartSpecificSimulatorAsync()
    {
        System.Console.WriteLine();
        System.Console.WriteLine("開始するPLCシリーズを選択:");

        var availableSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        for (int i = 0; i < availableSeries.Count; i++)
        {
            var (series, description, port) = availableSeries[i];
            var isRunning = _runningSimulators.ContainsKey(series) ? "[実行中]" : "[停止中]";
            System.Console.WriteLine($"{i + 1,2}: {series,-35} | Port:{port,5} {isRunning}");
        }

        System.Console.Write($"選択してください (1-{availableSeries.Count}): ");

        if (int.TryParse(System.Console.ReadLine(), out var selection) &&
            selection >= 1 && selection <= availableSeries.Count)
        {
            var selectedSeries = availableSeries[selection - 1];
            await StartSimulatorAsync(selectedSeries.Series);
        }
        else
        {
            System.Console.WriteLine("無効な選択です。");
        }
    }

    private static async Task StartSimulatorAsync(MitsubishiPLCSeries series)
    {
        if (_runningSimulators.ContainsKey(series))
        {
            _logger?.LogWarning("{Series} シリーズは既に実行中です", series);
            System.Console.WriteLine($"シリーズ {series} は既に実行中です。");
            return;
        }

        try
        {
            _logger?.LogInformation("{Series} シミュレータの開始を開始します", series);
            var simulator = new MitsubishiMCSimulator(series, _logger);
            var seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);

            await simulator.StartAsync(seriesInfo.DefaultPort);
            _runningSimulators[series] = simulator;

            _logger?.LogInformation("{Series} シミュレータがポート {Port} で正常に開始されました", series, seriesInfo.DefaultPort);
            System.Console.WriteLine($"✓ {series} シミュレータが開始されました");
            System.Console.WriteLine($"  ポート: {seriesInfo.DefaultPort}");
            System.Console.WriteLine($"  説明: {seriesInfo.Description}");
            System.Console.WriteLine($"  プロトコル: {(seriesInfo.IsBinaryProtocol ? "バイナリ" : "ASCII")}");

            // テストデータを自動設定
            await SetDefaultTestData(simulator, series);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "{Series} シミュレータの開始に失敗しました", series);
            System.Console.WriteLine($"✗ シミュレータの開始に失敗しました: {ex.Message}");
        }
    }

    private static async Task StartAllSimulatorsAsync()
    {
        System.Console.WriteLine();
        System.Console.WriteLine("全てのPLCシミュレータを開始中...");

        var availableSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        var startTasks = new List<Task>();

        foreach (var (series, _, _) in availableSeries)
        {
            if (!_runningSimulators.ContainsKey(series))
            {
                startTasks.Add(StartSimulatorAsync(series));
            }
        }

        await Task.WhenAll(startTasks);

        System.Console.WriteLine($"完了: {_runningSimulators.Count}/{availableSeries.Count} シミュレータが実行中");
    }

    private static async Task StartOmronSimulatorAsync()
    {
        if (_runningOmronSimulator != null)
        {
            _logger?.LogWarning("オムロンFINSシミュレータは既に実行中です");
            System.Console.WriteLine("オムロンFINSシミュレータは既に実行中です。");
            return;
        }

        try
        {
            _logger?.LogInformation("オムロンFINSシミュレータの開始を開始します");
            var simulator = OmronPLCSimulatorFactory.CreateSimulator(_logger);
            var simulatorInfo = OmronPLCSimulatorFactory.GetSimulatorInfo();

            await simulator.StartAsync(simulatorInfo.DefaultPort);
            _runningOmronSimulator = simulator;

            _logger?.LogInformation("オムロンFINSシミュレータがポート {Port} で正常に開始されました", simulatorInfo.DefaultPort);
            System.Console.WriteLine($"✓ オムロンFINSシミュレータが開始されました");
            System.Console.WriteLine($"  ポート: {simulatorInfo.DefaultPort}");
            System.Console.WriteLine($"  説明: {simulatorInfo.Description}");
            System.Console.WriteLine($"  プロトコル: FINS");

            // テストデータを自動設定
            await SetDefaultTestDataForOmron(simulator);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "オムロンFINSシミュレータの開始に失敗しました");
            System.Console.WriteLine($"✗ オムロンFINSシミュレータの開始に失敗しました: {ex.Message}");
        }
    }

    private static async Task StopSimulatorAsync()
    {
        if (_runningSimulators.Count == 0)
        {
            System.Console.WriteLine("実行中のシミュレータがありません。");
            return;
        }

        System.Console.WriteLine();
        System.Console.WriteLine("停止するシミュレータを選択:");
        System.Console.WriteLine("0: 全て停止");

        var simulatorList = _runningSimulators.ToList();
        for (int i = 0; i < simulatorList.Count; i++)
        {
            System.Console.WriteLine($"{i + 1}: {simulatorList[i].Key}");
        }

        System.Console.Write($"選択してください (0-{simulatorList.Count}): ");

        if (!int.TryParse(System.Console.ReadLine(), out var selection) ||
            selection < 0 || selection > simulatorList.Count)
        {
            System.Console.WriteLine("無効な選択です。");
            return;
        }

        if (selection == 0)
        {
            await StopAllSimulatorsAsync();
        }
        else
        {
            var selectedSimulator = simulatorList[selection - 1];
            await StopSpecificSimulatorAsync(selectedSimulator.Key);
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
                System.Console.WriteLine($"✓ {series} シミュレータを停止しました");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "{Series} シミュレータの停止に失敗しました", series);
                System.Console.WriteLine($"✗ シミュレータの停止に失敗しました: {ex.Message}");
            }
        }
        else
        {
            _logger?.LogWarning("{Series} シミュレータは実行中ではありません", series);
        }
    }

    private static async Task StopAllSimulatorsAsync()
    {
        System.Console.WriteLine("全てのシミュレータを停止中...");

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

        System.Console.WriteLine("✓ 全てのシミュレータを停止しました");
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
                System.Console.WriteLine($"✓ オムロンFINSシミュレータを停止しました");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "オムロンFINSシミュレータの停止に失敗しました");
                System.Console.WriteLine($"✗ オムロンFINSシミュレータの停止に失敗しました: {ex.Message}");
            }
        }
        else
        {
            _logger?.LogWarning("オムロンFINSシミュレータは実行中ではありません");
        }
    }

    private static void ShowRunningSimulators()
    {
        System.Console.WriteLine();
        System.Console.WriteLine("実行中のシミュレータ:");
        System.Console.WriteLine("=" + new string('=', 80));

        var totalCount = _runningSimulators.Count + (_runningOmronSimulator != null ? 1 : 0);

        if (totalCount == 0)
        {
            System.Console.WriteLine("実行中のシミュレータはありません。");
            return;
        }

        foreach (var kvp in _runningSimulators)
        {
            var series = kvp.Key;
            var simulator = kvp.Value;
            var seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);

            System.Console.WriteLine($"シリーズ: {series}");
            System.Console.WriteLine($"  ポート: {seriesInfo.DefaultPort}");
            System.Console.WriteLine($"  説明: {seriesInfo.Description}");
            System.Console.WriteLine($"  プロトコル: {(seriesInfo.IsBinaryProtocol ? "バイナリ" : "ASCII")}");
            System.Console.WriteLine($"  サポートデバイス数: {simulator.GetSupportedDevices().Count}");
            System.Console.WriteLine();
        }

        if (_runningOmronSimulator != null)
        {
            var simulatorInfo = OmronPLCSimulatorFactory.GetSimulatorInfo();
            System.Console.WriteLine($"シリーズ: オムロンFINS");
            System.Console.WriteLine($"  ポート: {simulatorInfo.DefaultPort}");
            System.Console.WriteLine($"  説明: {simulatorInfo.Description}");
            System.Console.WriteLine($"  プロトコル: FINS");
            System.Console.WriteLine($"  サポートデバイス数: {_runningOmronSimulator.GetSupportedDevices().Count}");
            System.Console.WriteLine();
        }

        System.Console.WriteLine($"総実行数: {totalCount} シミュレータ");
    }
}
