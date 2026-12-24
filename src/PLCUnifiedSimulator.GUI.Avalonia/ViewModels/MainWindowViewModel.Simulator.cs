using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

public partial class MainWindowViewModel
{
    [RelayCommand]
    private async Task StartSpecificSimulator()
    {
        if (SelectedSeries == null)
        {
            StatusMessage = "PLCシリーズを選択してください";
            return;
        }

        try
        {
            StatusMessage = $"{SelectedSeries.Name} シミュレータを開始中...";
            LogMessages.Add($"Starting {SelectedSeries.Name} simulator...");

            if (SelectedSeries.IsOmron)
            {
                await StartOmronSimulatorInternal();
            }
            else if (SelectedSeries.Series.HasValue)
            {
                await StartMitsubishiSimulatorInternal(SelectedSeries.Series.Value);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"エラー: {ex.Message}";
            LogMessages.Add($"Error starting {SelectedSeries.Name} simulator: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task StartAllSimulators()
    {
        StatusMessage = "全てのシミュレータを開始中...";
        LogMessages.Add("Starting all simulators...");

        var startTasks = new List<Task>();

        // 三菱シミュレータ
        var mitsubishiSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        foreach (var (series, _, _) in mitsubishiSeries)
        {
            if (!_runningMitsubishiSimulators.ContainsKey(series))
            {
                startTasks.Add(StartMitsubishiSimulatorInternal(series));
            }
        }

        // オムロンシミュレータ
        if (_runningOmronSimulator == null)
        {
            startTasks.Add(StartOmronSimulatorInternal());
        }

        try
        {
            await Task.WhenAll(startTasks);
            StatusMessage = $"完了: {RunningSimulators.Count} シミュレータが実行中";
            LogMessages.Add($"All simulators started successfully. Running: {RunningSimulators.Count}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"一部のシミュレータ開始に失敗: {ex.Message}";
            LogMessages.Add($"Some simulators failed to start: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task StopSelectedSimulator()
    {
        if (SelectedRunningSimulator == null)
        {
            StatusMessage = "停止するシミュレータを選択してください";
            return;
        }

        try
        {
            StatusMessage = $"{SelectedRunningSimulator.Name} シミュレータを停止中...";
            LogMessages.Add($"Stopping {SelectedRunningSimulator.Name} simulator...");

            if (SelectedRunningSimulator.IsOmron)
            {
                await StopOmronSimulatorInternal();
            }
            else if (SelectedRunningSimulator.Series.HasValue)
            {
                await StopMitsubishiSimulatorInternal(SelectedRunningSimulator.Series.Value);
            }

            StatusMessage = $"{SelectedRunningSimulator.Name} シミュレータを停止しました";
            LogMessages.Add($"{SelectedRunningSimulator.Name} simulator stopped");
        }
        catch (Exception ex)
        {
            StatusMessage = $"エラー: {ex.Message}";
            LogMessages.Add($"Error stopping {SelectedRunningSimulator.Name} simulator: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task StopAllSimulators()
    {
        StatusMessage = "全てのシミュレータを停止中...";
        LogMessages.Add("Stopping all simulators...");

        var stopTasks = new List<Task>();

        foreach (var kvp in _runningMitsubishiSimulators.ToList())
        {
            stopTasks.Add(StopMitsubishiSimulatorInternal(kvp.Key));
        }

        if (_runningOmronSimulator != null)
        {
            stopTasks.Add(StopOmronSimulatorInternal());
        }

        try
        {
            await Task.WhenAll(stopTasks);
            StatusMessage = "全てのシミュレータを停止しました";
            LogMessages.Add("All simulators stopped");
        }
        catch (Exception ex)
        {
            StatusMessage = $"一部のシミュレータ停止に失敗: {ex.Message}";
            LogMessages.Add($"Some simulators failed to stop: {ex.Message}");
        }
    }

    private async Task StartMitsubishiSimulatorInternal(MitsubishiPLCSeries series)
    {
        if (_runningMitsubishiSimulators.ContainsKey(series))
        {
            LogMessages.Add($"{series} simulator is already running");
            return;
        }

        try
        {
            var simulator = new MitsubishiMCSimulator(series, null);
            var seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);

            int port = Port > 0 ? Port : seriesInfo.DefaultPort;

            if (IsTcpEnabled && IsUdpEnabled)
            {
                await simulator.StartBothAsync(port, UdpPort);
            }
            else if (IsUdpEnabled)
            {
                await simulator.StartUdpAsync(UdpPort);
                port = UdpPort;
            }
            else
            {
                await simulator.StartAsync(port);
            }

            _runningMitsubishiSimulators[series] = simulator;

            // 実行中リストに追加
            var runningInfo = new RunningSimulatorInfo
            {
                Name = series.ToString(),
                Description = seriesInfo.Description,
                Port = port,
                Protocol = seriesInfo.IsBinaryProtocol ? "Mitsubishi MC Binary" : "Mitsubishi MC ASCII",
                Status = "Running",
                SupportedDevicesCount = simulator.GetSupportedDevices().Count,
                Series = series,
                IsOmron = false
            };
            RunningSimulators.Add(runningInfo);

            LogMessages.Add($"✓ {series} simulator started on port {port}");

            // デフォルトテストデータを設定
            await SetDefaultTestDataForMitsubishi(simulator, series);

            // システム状態を更新
            UpdateSystemStatus();
        }
        catch (Exception ex)
        {
            LogMessages.Add($"✗ Failed to start {series} simulator: {ex.Message}");
            throw;
        }
    }

    private async Task StartOmronSimulatorInternal()
    {
        if (_runningOmronSimulator != null)
        {
            LogMessages.Add("Omron FINS simulator is already running");
            return;
        }

        try
        {
            var simulator = OmronPLCSimulatorFactory.CreateSimulator(null);
            var simulatorInfo = OmronPLCSimulatorFactory.GetSimulatorInfo();

            int port = Port > 0 ? Port : simulatorInfo.DefaultPort;

            if (IsTcpEnabled && IsUdpEnabled)
            {
                await simulator.StartBothAsync(port, UdpPort);
            }
            else if (IsUdpEnabled)
            {
                await simulator.StartUdpAsync(UdpPort);
                port = UdpPort;
            }
            else
            {
                await simulator.StartAsync(port);
            }

            _runningOmronSimulator = simulator;

            // 実行中リストに追加
            var runningInfo = new RunningSimulatorInfo
            {
                Name = "FINS",
                Description = simulatorInfo.Description,
                Port = port,
                Protocol = "Omron FINS",
                Status = "Running",
                SupportedDevicesCount = simulator.GetSupportedDevices().Count,
                Series = null,
                IsOmron = true
            };
            RunningSimulators.Add(runningInfo);

            LogMessages.Add($"✓ Omron FINS simulator started on port {port}");

            // デフォルトテストデータを設定
            await SetDefaultTestDataForOmron(simulator);

            // システム状態を更新
            UpdateSystemStatus();
        }
        catch (Exception ex)
        {
            LogMessages.Add($"✗ Failed to start Omron FINS simulator: {ex.Message}");
            throw;
        }
    }

    private async Task StopMitsubishiSimulatorInternal(MitsubishiPLCSeries series)
    {
        if (_runningMitsubishiSimulators.TryGetValue(series, out var simulator))
        {
            try
            {
                await simulator.StopAsync();
                _runningMitsubishiSimulators.Remove(series);

                // 実行中リストから削除
                var runningInfo = RunningSimulators.FirstOrDefault(x => x.Series == series);
                if (runningInfo != null)
                {
                    RunningSimulators.Remove(runningInfo);
                }

                LogMessages.Add($"✓ {series} simulator stopped");

                // システム状態を更新
                UpdateSystemStatus();
            }
            catch (Exception ex)
            {
                LogMessages.Add($"✗ Failed to stop {series} simulator: {ex.Message}");
                throw;
            }
        }
    }

    private async Task StopOmronSimulatorInternal()
    {
        if (_runningOmronSimulator != null)
        {
            try
            {
                await _runningOmronSimulator.StopAsync();
                _runningOmronSimulator = null;

                // 実行中リストから削除
                var runningInfo = RunningSimulators.FirstOrDefault(x => x.IsOmron);
                if (runningInfo != null)
                {
                    RunningSimulators.Remove(runningInfo);
                }

                LogMessages.Add("✓ Omron FINS simulator stopped");

                // システム状態を更新
                UpdateSystemStatus();
            }
            catch (Exception ex)
            {
                LogMessages.Add($"✗ Failed to stop Omron FINS simulator: {ex.Message}");
                throw;
            }
        }
    }
}
