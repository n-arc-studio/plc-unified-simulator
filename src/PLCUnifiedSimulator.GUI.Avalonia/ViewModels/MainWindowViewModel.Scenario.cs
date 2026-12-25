using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

/// <summary>
/// シナリオファイルの読み込み・保存・スナップショットを GUI から行うためのコマンド (#28)。
/// 操作対象は選択中の実行中シミュレータ、パスは <see cref="ScenarioPath"/> で指定する。
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>
    /// シナリオファイルのパス（読み込み・保存・スナップショットで共用）。
    /// </summary>
    [ObservableProperty]
    private string scenarioPath = "examples/scenario-timer.json";

    /// <summary>
    /// 選択中の実行中シミュレータを取得する。未選択・未取得なら null。
    /// </summary>
    private PLCSimulatorBase? GetSelectedSimulator()
    {
        if (SelectedRunningSimulator == null)
        {
            return null;
        }

        if (SelectedRunningSimulator.IsOmron)
        {
            return _runningOmronSimulator;
        }

        if (SelectedRunningSimulator.Series.HasValue &&
            _runningMitsubishiSimulators.TryGetValue(SelectedRunningSimulator.Series.Value, out var simulator))
        {
            return simulator;
        }

        return null;
    }

    [RelayCommand]
    private async Task LoadScenario()
    {
        var simulator = GetSelectedSimulator();
        if (simulator == null)
        {
            StatusMessage = "シナリオを読み込むシミュレータを選択してください";
            return;
        }

        if (string.IsNullOrWhiteSpace(ScenarioPath))
        {
            StatusMessage = "シナリオファイルパスを入力してください";
            return;
        }

        try
        {
            await simulator.LoadScenarioAsync(ScenarioPath);
            StatusMessage = $"シナリオを読み込みました: {ScenarioPath}";
            LogMessages.Add($"Scenario loaded: {ScenarioPath}");
            await RefreshDeviceValues();
        }
        catch (Exception ex)
        {
            StatusMessage = $"シナリオ読み込みエラー: {ex.Message}";
            LogMessages.Add($"Error loading scenario: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SaveScenario()
    {
        var simulator = GetSelectedSimulator();
        if (simulator == null)
        {
            StatusMessage = "シナリオを保存するシミュレータを選択してください";
            return;
        }

        if (string.IsNullOrWhiteSpace(ScenarioPath))
        {
            StatusMessage = "シナリオファイルパスを入力してください";
            return;
        }

        try
        {
            await simulator.SaveScenarioAsync(ScenarioPath);
            StatusMessage = $"シナリオを保存しました: {ScenarioPath}";
            LogMessages.Add($"Scenario saved: {ScenarioPath}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"シナリオ保存エラー: {ex.Message}";
            LogMessages.Add($"Error saving scenario: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SaveSnapshot()
    {
        var simulator = GetSelectedSimulator();
        if (simulator == null)
        {
            StatusMessage = "スナップショットを保存するシミュレータを選択してください";
            return;
        }

        if (string.IsNullOrWhiteSpace(ScenarioPath))
        {
            StatusMessage = "スナップショットの保存先パスを入力してください";
            return;
        }

        try
        {
            await simulator.SaveSnapshotAsync(ScenarioPath);
            StatusMessage = $"スナップショットを保存しました: {ScenarioPath}";
            LogMessages.Add($"Snapshot saved: {ScenarioPath}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"スナップショット保存エラー: {ex.Message}";
            LogMessages.Add($"Error saving snapshot: {ex.Message}");
        }
    }
}
