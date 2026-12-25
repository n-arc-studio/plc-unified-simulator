using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private string title = "PLC Unified Simulator";

    // プロトコル選択
    [ObservableProperty]
    private ObservableCollection<string> protocols = new() { "Mitsubishi", "Omron" };

    [ObservableProperty]
    private string selectedProtocol = "Mitsubishi";

    [ObservableProperty]
    private string hostAddress = "127.0.0.1";

    [ObservableProperty]
    private int port = 5000;

    [ObservableProperty]
    private bool isRunning = false;

    [ObservableProperty]
    private string statusMessage = "Ready";

    [ObservableProperty]
    private ObservableCollection<string> logMessages = new();

    // ログメッセージ（詳細なログエントリ）
    [ObservableProperty]
    private ObservableCollection<LogEntry> logEntries = new();

    // 利用可能なPLCシリーズ
    [ObservableProperty]
    private ObservableCollection<PLCSeriesInfo> availableSeries = new();

    [ObservableProperty]
    private PLCSeriesInfo? selectedSeries;

    // 実行中のシミュレータ
    [ObservableProperty]
    private ObservableCollection<RunningSimulatorInfo> runningSimulators = new();

    [ObservableProperty]
    private RunningSimulatorInfo? selectedRunningSimulator;

    // テストデータ設定
    [ObservableProperty]
    private string deviceType = "D";

    [ObservableProperty]
    private int deviceAddress = 100;

    [ObservableProperty]
    private int deviceValue = 1234;

    // デバイス値表示
    [ObservableProperty]
    private ObservableCollection<DeviceValueInfo> deviceValues = new();

    // 通信プロトコル設定
    [ObservableProperty]
    private bool isTcpEnabled = true;

    [ObservableProperty]
    private bool isUdpEnabled = false;

    [ObservableProperty]
    private int udpPort = 5100;

    // ダッシュボード統計情報
    [ObservableProperty]
    private string systemStatus = "準備完了";

    [ObservableProperty]
    private int totalConnections = 0;

    [ObservableProperty]
    private int communicationErrors = 0;

    [ObservableProperty]
    private bool isAutoRefreshEnabled = true;

    [ObservableProperty]
    private int autoRefreshInterval = 2000; // ミリ秒

    // ログプレビュー（最新5件）
    [ObservableProperty]
    private ObservableCollection<string> recentLogMessages = new();

    // ナビゲーション
    [ObservableProperty]
    private string selectedTab = "Dashboard";

    [ObservableProperty]
    private int selectedTabIndex = 0;

    // ログタブで使用するプロパティ
    [ObservableProperty]
    private string logFilterText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<LogEntry> filteredLogMessages = new();

    // ログ統計
    [ObservableProperty]
    private int errorLogCount = 0;

    [ObservableProperty]
    private int warningLogCount = 0;

    [ObservableProperty]
    private int infoLogCount = 0;

    private readonly Dictionary<MitsubishiPLCSeries, MitsubishiMCSimulator> _runningMitsubishiSimulators = new();
    private OmronFINSSimulator? _runningOmronSimulator;

    private System.Timers.Timer? _autoRefreshTimer;

    public MainWindowViewModel()
    {
        LogMessages.Add("Application started");
        LoadAvailableSeries();
        UpdateSystemStatus();
        LoadSettings(); // 保存済みの UI 状態を復元 (#40)
        StartAutoRefresh();

        // ログメッセージの変更を監視してプレビューとフィルタリングを更新
        LogMessages.CollectionChanged += (sender, e) =>
        {
            UpdateRecentLogs();
            UpdateLogEntries();
            UpdateFilteredLogs();
            UpdateLogStatistics();
        };
        UpdateRecentLogs();
        UpdateLogEntries();
        UpdateFilteredLogs();
        UpdateLogStatistics();

        // ログフィルタの変更を監視
        PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(LogFilterText))
            {
                UpdateFilteredLogs();
            }
            if (e.PropertyName == nameof(SelectedTab))
            {
                UpdateSelectedTabIndex();
            }
        };
    }

    private void LoadAvailableSeries()
    {
        AvailableSeries.Clear();

        // 三菱PLCシリーズの追加
        var mitsubishiSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        foreach (var (series, description, port) in mitsubishiSeries)
        {
            AvailableSeries.Add(new PLCSeriesInfo
            {
                Name = series.ToString(),
                Description = description,
                DefaultPort = port,
                Protocol = "Mitsubishi MC",
                Series = series,
                IsOmron = false
            });
        }

        // オムロンFINSの追加
        var omronInfo = OmronPLCSimulatorFactory.GetSimulatorInfo();
        AvailableSeries.Add(new PLCSeriesInfo
        {
            Name = "FINS",
            Description = omronInfo.Description,
            DefaultPort = omronInfo.DefaultPort,
            Protocol = "Omron FINS",
            Series = null,
            IsOmron = true
        });
    }

    private void UpdateSystemStatus()
    {
        if (RunningSimulators.Count > 0)
        {
            SystemStatus = $"正常動作中 ({RunningSimulators.Count}台実行中)";
        }
        else
        {
            SystemStatus = "準備完了";
        }

        // 総接続数を更新（簡易的に実行中シミュレータ数を接続数とする）
        TotalConnections = RunningSimulators.Count;
    }

    private void StartAutoRefresh()
    {
        if (_autoRefreshTimer != null)
        {
            _autoRefreshTimer.Stop();
            _autoRefreshTimer.Dispose();
        }

        _autoRefreshTimer = new System.Timers.Timer(AutoRefreshInterval);
        _autoRefreshTimer.Elapsed += async (sender, e) =>
        {
            if (IsAutoRefreshEnabled && SelectedRunningSimulator != null)
            {
                await RefreshDeviceValues();
            }
        };
        _autoRefreshTimer.Start();
    }

    private void StopAutoRefresh()
    {
        if (_autoRefreshTimer != null)
        {
            _autoRefreshTimer.Stop();
            _autoRefreshTimer.Dispose();
            _autoRefreshTimer = null;
        }
    }

    [RelayCommand]
    private void MinimizeWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = desktop.MainWindow;
            if (window != null)
            {
                window.WindowState = WindowState.Minimized;
            }
        }
    }

    [RelayCommand]
    private void MaximizeWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = desktop.MainWindow;
            if (window != null)
            {
                window.WindowState = window.WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
        }
    }

    [RelayCommand]
    private void CloseWindow()
    {
        StopAutoRefresh();
        ShutdownClient();

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    [RelayCommand]
    private void ToggleAutoRefresh()
    {
        if (IsAutoRefreshEnabled)
        {
            StartAutoRefresh();
        }
        else
        {
            StopAutoRefresh();
        }
    }

    [RelayCommand]
    private void UpdateAutoRefreshInterval(int interval)
    {
        AutoRefreshInterval = interval;
        if (IsAutoRefreshEnabled)
        {
            StartAutoRefresh(); // インターバルを変更して再開
        }
    }

    [RelayCommand]
    private void NavigateToTab(string tabName)
    {
        SelectedTab = tabName;
    }

    private void UpdateSelectedTabIndex()
    {
        SelectedTabIndex = SelectedTab switch
        {
            "Dashboard" => 0,
            "Logs" => 1,
            _ => 0
        };
    }
}
