using System;
using CommunityToolkit.Mvvm.ComponentModel;
using PLCUnifiedSimulator.Protocols.Mitsubishi;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

public class LogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Message { get; set; } = string.Empty;
    public string LogLevel { get; set; } = "Info";
}

public class PLCSeriesInfo
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int DefaultPort { get; set; }
    public string Protocol { get; set; } = string.Empty;
    public MitsubishiPLCSeries? Series { get; set; }
    public bool IsOmron { get; set; }
}

public class RunningSimulatorInfo
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Port { get; set; }
    public string Protocol { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int SupportedDevicesCount { get; set; }
    public MitsubishiPLCSeries? Series { get; set; }
    public bool IsOmron { get; set; }

    // EndPointプロパティを追加
    public string EndPoint => $"{Protocol}://localhost:{Port}";
}

public class DeviceValueInfo
{
    public string DeviceAddress { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string DataType { get; set; } = string.Empty;
}

/// <summary>
/// クライアントモードで継続監視するデバイス (#25)。
/// 監視ループが <see cref="Value"/> を更新しても UI が追従するよう <see cref="ObservableObject"/> を継承する。
/// </summary>
public partial class MonitoredDevice : ObservableObject
{
    /// <summary>デバイス種別 (例: D, M, X, Y)</summary>
    public string DeviceType { get; init; } = "D";

    /// <summary>デバイス番号</summary>
    public int Address { get; init; }

    /// <summary>最新の読み取り値 (表示用文字列)</summary>
    [ObservableProperty]
    private string _value = "--";

    /// <summary>一覧表示用のラベル (例: D100)</summary>
    public string Label => $"{DeviceType}{Address}";
}
