using System;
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
