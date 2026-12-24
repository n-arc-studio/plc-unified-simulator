using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

public partial class MainWindowViewModel
{
    private void UpdateRecentLogs()
    {
        RecentLogMessages.Clear();
        var recentLogs = LogMessages.TakeLast(5).ToList();
        foreach (var log in recentLogs)
        {
            RecentLogMessages.Add(log);
        }
    }

    private void UpdateLogEntries()
    {
        LogEntries.Clear();
        foreach (var message in LogMessages)
        {
            var logEntry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Message = message,
                LogLevel = DetermineLogLevel(message)
            };
            LogEntries.Add(logEntry);
        }
    }

    private void UpdateFilteredLogs()
    {
        FilteredLogMessages.Clear();
        var filtered = string.IsNullOrWhiteSpace(LogFilterText)
            ? LogEntries
            : LogEntries.Where(entry =>
                entry.Message.Contains(LogFilterText, StringComparison.OrdinalIgnoreCase) ||
                entry.LogLevel.Contains(LogFilterText, StringComparison.OrdinalIgnoreCase));

        foreach (var entry in filtered)
        {
            FilteredLogMessages.Add(entry);
        }
    }

    private void UpdateLogStatistics()
    {
        ErrorLogCount = LogEntries.Count(entry => entry.LogLevel == "Error");
        WarningLogCount = LogEntries.Count(entry => entry.LogLevel == "Warning");
        InfoLogCount = LogEntries.Count(entry => entry.LogLevel == "Info");
    }

    private string DetermineLogLevel(string message)
    {
        if (message.Contains("Error") || message.Contains("✗") || message.Contains("Failed"))
            return "Error";
        if (message.Contains("Warning") || message.Contains("⚠"))
            return "Warning";
        if (message.Contains("✓") || message.Contains("Success") || message.Contains("started") || message.Contains("stopped"))
            return "Info";
        return "Info";
    }

    [RelayCommand]
    private void ClearLog()
    {
        LogMessages.Clear();
        LogMessages.Add("Log cleared");
    }

    [RelayCommand]
    private Task ClearLogs()
    {
        LogMessages.Clear();
        StatusMessage = "ログをクリアしました";
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ExportLogs()
    {
        try
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"PLC_Simulator_Logs_{timestamp}.txt";

            // デスクトップに保存
            var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var filePath = Path.Combine(desktopPath, fileName);

            using (var writer = new StreamWriter(filePath))
            {
                await writer.WriteLineAsync($"PLC Unified Simulator Log Export - {DateTime.Now:yyyy/MM/dd HH:mm:ss}");
                await writer.WriteLineAsync(new string('=', 80));
                await writer.WriteLineAsync();

                foreach (var entry in FilteredLogMessages)
                {
                    await writer.WriteLineAsync($"[{entry.Timestamp:yyyy/MM/dd HH:mm:ss}] [{entry.LogLevel}] {entry.Message}");
                }
            }

            StatusMessage = $"ログをエクスポートしました: {fileName}";
            LogMessages.Add($"✓ Logs exported to {fileName}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"ログエクスポートエラー: {ex.Message}";
            LogMessages.Add($"✗ Failed to export logs: {ex.Message}");
        }
    }
}
