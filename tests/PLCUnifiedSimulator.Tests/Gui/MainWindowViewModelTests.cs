using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia.ViewModels;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Gui;

/// <summary>
/// <see cref="MainWindowViewModel"/> のロジックテスト (#15)。
/// ViewModel は Avalonia の UI スレッドに依存しない（<c>Application.Current?.</c> は null 条件で安全にスキップ、
/// 自動リフレッシュは <see cref="System.Timers.Timer"/>）ため、アプリ起動なしで状態遷移・コマンド・
/// デバイス読み書きロジック（シミュレータのメモリを直接操作）を検証できる。
/// </summary>
public class MainWindowViewModelTests : TestBase, IDisposable
{
    // 既存テスト未使用かつ OS の動的ポート範囲（Win:49152〜 / Linux:32768〜）外の固定ポート。
    private const int MitsubishiTestPort = 9100;
    private const int OmronTestPort = 9101;

    private readonly MainWindowViewModel _vm;

    public MainWindowViewModelTests()
    {
        _vm = new MainWindowViewModel();
    }

    public void Dispose()
    {
        // コンストラクタで起動した自動リフレッシュ用タイマーを停止する
        _vm.CloseWindowCommand.Execute(null);
    }

    #region コンストラクタ初期状態

    [Fact]
    public void Constructor_Should_Seed_InitialState()
    {
        _vm.Title.Should().Be("PLC Unified Simulator");
        _vm.SelectedProtocol.Should().Be("Mitsubishi");
        _vm.Protocols.Should().Contain(new[] { "Mitsubishi", "Omron" });
        _vm.StatusMessage.Should().Be("Ready");
        _vm.LogMessages.Should().Contain("Application started");
        _vm.IsRunning.Should().BeFalse();
        _vm.SystemStatus.Should().Be("準備完了");
    }

    [Fact]
    public void Constructor_Should_Load_Available_Series_From_Factories()
    {
        // オムロン FINS が 1 件 + 三菱 MC シリーズが 10 件（#51 で AJ71E71/FX3U_ENET は削除済み）
        _vm.AvailableSeries.Should().ContainSingle(s => s.IsOmron && s.Name == "FINS");
        _vm.AvailableSeries.Count(s => !s.IsOmron).Should().Be(10);
        _vm.AvailableSeries.Should().Contain(s => !s.IsOmron && s.Protocol == "Mitsubishi MC");
    }

    #endregion

    #region ナビゲーション / 自動リフレッシュ

    [Theory]
    [InlineData("Dashboard", 0)]
    [InlineData("Logs", 1)]
    [InlineData("Unknown", 0)]
    public void NavigateToTabCommand_Should_Update_SelectedTab_And_Index(string tab, int expectedIndex)
    {
        _vm.NavigateToTabCommand.Execute(tab);
        _vm.SelectedTab.Should().Be(tab);
        _vm.SelectedTabIndex.Should().Be(expectedIndex);
    }

    [Fact]
    public void ToggleAutoRefreshCommand_Should_Not_Change_Enabled_Flag()
    {
        // ToggleAutoRefresh は IsAutoRefreshEnabled を反転させるのではなく、現在の値に応じて
        // タイマーを開始/停止する（有効/無効の切替自体は UI 側の TwoWay バインドが担う）。
        var before = _vm.IsAutoRefreshEnabled;
        _vm.ToggleAutoRefreshCommand.Execute(null);
        _vm.IsAutoRefreshEnabled.Should().Be(before);
    }

    [Fact]
    public void UpdateAutoRefreshIntervalCommand_Should_Set_Interval()
    {
        _vm.UpdateAutoRefreshIntervalCommand.Execute(3000);
        _vm.AutoRefreshInterval.Should().Be(3000);
    }

    #endregion

    #region コマンドのガード経路（未選択時）

    [Fact]
    public async Task StartSpecificSimulatorCommand_Without_Selection_Should_Set_StatusMessage()
    {
        _vm.SelectedSeries = null;
        await _vm.StartSpecificSimulatorCommand.ExecuteAsync(null);
        _vm.StatusMessage.Should().Be("PLCシリーズを選択してください");
        _vm.RunningSimulators.Should().BeEmpty();
    }

    [Fact]
    public async Task SetTestDataCommand_Without_Selection_Should_Set_StatusMessage()
    {
        _vm.SelectedRunningSimulator = null;
        await _vm.SetTestDataCommand.ExecuteAsync(null);
        _vm.StatusMessage.Should().Be("テストデータを設定するシミュレータを選択してください");
    }

    [Fact]
    public async Task SetDefaultTestDataCommand_Without_Selection_Should_Set_StatusMessage()
    {
        _vm.SelectedRunningSimulator = null;
        await _vm.SetDefaultTestDataCommand.ExecuteAsync(null);
        _vm.StatusMessage.Should().Be("デフォルトテストデータを設定するシミュレータを選択してください");
    }

    [Fact]
    public async Task StopSelectedSimulatorCommand_Without_Selection_Should_Set_StatusMessage()
    {
        _vm.SelectedRunningSimulator = null;
        await _vm.StopSelectedSimulatorCommand.ExecuteAsync(null);
        _vm.StatusMessage.Should().Be("停止するシミュレータを選択してください");
    }

    #endregion

    #region ログ統計 / フィルタ / プレビュー

    [Fact]
    public void Adding_Error_Log_Should_Increment_ErrorCount_And_Classify()
    {
        _vm.LogMessages.Add("Error: something failed");
        _vm.ErrorLogCount.Should().Be(1);
        _vm.LogEntries.Should().Contain(e => e.Message == "Error: something failed" && e.LogLevel == "Error");
    }

    [Fact]
    public void Adding_Warning_Log_Should_Increment_WarningCount()
    {
        _vm.LogMessages.Add("Warning: careful");
        _vm.WarningLogCount.Should().Be(1);
    }

    [Fact]
    public void RecentLogMessages_Should_Keep_Last_Five()
    {
        for (var i = 0; i < 10; i++)
        {
            _vm.LogMessages.Add($"msg {i}");
        }

        // コンストラクタの "Application started" + msg0..msg9 = 11 件のうち末尾 5 件
        _vm.RecentLogMessages.Should().HaveCount(5);
        _vm.RecentLogMessages.First().Should().Be("msg 5");
        _vm.RecentLogMessages.Last().Should().Be("msg 9");
    }

    [Fact]
    public void LogFilterText_Should_Filter_FilteredLogMessages()
    {
        _vm.LogMessages.Add("Error: disk full");
        _vm.LogMessages.Add("Info: started ok");

        _vm.LogFilterText = "Error";

        _vm.FilteredLogMessages.Should().NotBeEmpty();
        _vm.FilteredLogMessages.Should().OnlyContain(e => e.Message.Contains("Error"));
    }

    [Fact]
    public async Task ClearLogsCommand_Should_Clear_And_Set_Status()
    {
        _vm.LogMessages.Add("some log");
        await _vm.ClearLogsCommand.ExecuteAsync(null);
        _vm.LogMessages.Should().BeEmpty();
        _vm.StatusMessage.Should().Be("ログをクリアしました");
    }

    #endregion

    #region デバイス読み書きロジック（実シミュレータ起動・メモリ直接操作）

    [Fact]
    public async Task SetTestData_And_RefreshDeviceValues_Should_Work_For_Mitsubishi_Simulator()
    {
        _vm.IsTcpEnabled = true;
        _vm.IsUdpEnabled = false;
        _vm.Port = MitsubishiTestPort;
        _vm.IsAutoRefreshEnabled = false;

        _vm.SelectedSeries = _vm.AvailableSeries.First(s =>
            !s.IsOmron && s.Series == MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await _vm.StartSpecificSimulatorCommand.ExecuteAsync(null);

        try
        {
            _vm.RunningSimulators.Should().HaveCount(1);
            _vm.SelectedRunningSimulator = _vm.RunningSimulators[0];
            _vm.SystemStatus.Should().Contain("1台");

            // 表示対象は D100-D109 範囲。D105 に書き込んでから表示更新する。
            _vm.DeviceType = "D";
            _vm.DeviceAddress = 105;
            _vm.DeviceValue = 4321;
            await _vm.SetTestDataCommand.ExecuteAsync(null);
            _vm.StatusMessage.Should().Contain("テストデータ設定完了");

            await _vm.RefreshDeviceValuesCommand.ExecuteAsync(null);
            _vm.DeviceValues.Should().Contain(v => v.DeviceAddress == "D105" && v.Value == "4321");
        }
        finally
        {
            await _vm.StopAllSimulatorsCommand.ExecuteAsync(null);
            _vm.RunningSimulators.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task SetTestData_And_RefreshDeviceValues_Should_Work_For_Omron_Simulator()
    {
        _vm.IsTcpEnabled = true;
        _vm.IsUdpEnabled = false;
        _vm.Port = OmronTestPort;
        _vm.IsAutoRefreshEnabled = false;

        _vm.SelectedSeries = _vm.AvailableSeries.First(s => s.IsOmron);
        await _vm.StartSpecificSimulatorCommand.ExecuteAsync(null);

        try
        {
            _vm.RunningSimulators.Should().HaveCount(1);
            _vm.SelectedRunningSimulator = _vm.RunningSimulators[0];

            // 表示対象は DM100-DM109 範囲。DM105 に書き込んでから表示更新する。
            _vm.DeviceType = "DM";
            _vm.DeviceAddress = 105;
            _vm.DeviceValue = 4321;
            await _vm.SetTestDataCommand.ExecuteAsync(null);
            _vm.StatusMessage.Should().Contain("テストデータ設定完了");

            await _vm.RefreshDeviceValuesCommand.ExecuteAsync(null);
            _vm.DeviceValues.Should().Contain(v => v.DeviceAddress == "DM105" && v.Value == "4321");
        }
        finally
        {
            await _vm.StopAllSimulatorsCommand.ExecuteAsync(null);
            _vm.RunningSimulators.Should().BeEmpty();
        }
    }

    #endregion
}
