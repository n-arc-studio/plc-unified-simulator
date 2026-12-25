using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

/// <summary>
/// GUI クライアントモード (#25)。
/// シミュレータ側ではなく、実 PLC（または起動中のシミュレータ）へ TCP で接続し、
/// デバイスの読み書き・継続監視を行う機能を ViewModel に追加する partial。
/// </summary>
public partial class MainWindowViewModel
{
    private IPLCProtocol? _client;
    private readonly SemaphoreSlim _clientGate = new(1, 1);
    private CancellationTokenSource? _monitorCts;
    private Task? _monitorTask;

    // 接続先プロトコル（Mitsubishi / Omron）
    [ObservableProperty]
    private ObservableCollection<string> clientProtocols = new() { "Mitsubishi", "Omron" };

    [ObservableProperty]
    private string clientProtocol = "Mitsubishi";

    // 接続先ホスト / ポート
    [ObservableProperty]
    private string clientHost = "127.0.0.1";

    [ObservableProperty]
    private int clientPort = 5000;

    // 三菱シリーズ（接続先プロトコルが Mitsubishi の場合に使用）
    [ObservableProperty]
    private ObservableCollection<string> clientSeriesOptions = new(Enum.GetNames<MitsubishiPLCSeries>());

    [ObservableProperty]
    private string clientSeries = nameof(MitsubishiPLCSeries.QJ71E71_Binary_Station1);

    // 接続状態
    [ObservableProperty]
    private bool isClientConnected = false;

    // 読み書き対象デバイス
    [ObservableProperty]
    private string clientDeviceType = "D";

    [ObservableProperty]
    private int clientDeviceAddress = 100;

    [ObservableProperty]
    private int clientWriteValue = 0;

    [ObservableProperty]
    private string clientReadResult = string.Empty;

    // 継続監視
    [ObservableProperty]
    private bool isMonitoring = false;

    [ObservableProperty]
    private int monitorIntervalMs = 1000;

    [ObservableProperty]
    private ObservableCollection<MonitoredDevice> monitoredDevices = new();

    /// <summary>
    /// 接続先へ TCP 接続します。失敗しても例外は投げず、UI をフリーズさせずに状態メッセージへ報告します。
    /// </summary>
    [RelayCommand]
    private async Task ConnectClientAsync()
    {
        if (IsClientConnected)
        {
            StatusMessage = "すでに接続されています";
            return;
        }

        try
        {
            var protocol = CreateClientProtocol();
            // ConnectAsync は内部でタイムアウトを持つため、UI スレッドをブロックしない。
            var ok = await protocol.ConnectAsync(ClientHost, ClientPort);
            if (ok)
            {
                await _clientGate.WaitAsync();
                try
                {
                    _client = protocol;
                }
                finally
                {
                    _clientGate.Release();
                }

                IsClientConnected = true;
                StatusMessage = $"接続しました: {protocol.ProtocolName} {ClientHost}:{ClientPort}";
                LogMessages.Add($"[Client] 接続成功 {protocol.ProtocolName} {ClientHost}:{ClientPort}");
            }
            else
            {
                IsClientConnected = false;
                StatusMessage = $"接続に失敗しました: {ClientHost}:{ClientPort}";
                LogMessages.Add($"[Client] 接続失敗 {ClientHost}:{ClientPort}");
            }
        }
        catch (Exception ex)
        {
            IsClientConnected = false;
            StatusMessage = $"接続エラー: {ex.Message}";
            LogMessages.Add($"[Client] 接続エラー {ex.Message}");
        }
    }

    /// <summary>
    /// 接続を切断します。監視中であれば先に監視を停止します。
    /// </summary>
    [RelayCommand]
    private async Task DisconnectClientAsync()
    {
        await StopMonitoringAsync();

        await _clientGate.WaitAsync();
        try
        {
            if (_client is not null)
            {
                await _client.DisconnectAsync();
                if (_client is IDisposable disposable)
                {
                    disposable.Dispose();
                }

                _client = null;
            }
        }
        catch (Exception ex)
        {
            LogMessages.Add($"[Client] 切断エラー {ex.Message}");
        }
        finally
        {
            _clientGate.Release();
        }

        IsClientConnected = false;
        StatusMessage = "切断しました";
        LogMessages.Add("[Client] 切断");
    }

    /// <summary>
    /// 指定デバイスを 1 回読み取り、結果を <see cref="ClientReadResult"/> に表示します。
    /// </summary>
    [RelayCommand]
    private async Task ReadClientDeviceAsync()
    {
        if (!CanAccessClient())
        {
            return;
        }

        await _clientGate.WaitAsync();
        try
        {
            var address = new PLCAddress(ClientDeviceType, ClientDeviceAddress);
            var result = await _client!.ReadWithResultAsync(address);
            if (result.Success && result.Data is not null)
            {
                ClientReadResult = FormatBytes(result.Data);
                StatusMessage = $"読込成功: {address} = {ClientReadResult}";
            }
            else
            {
                ClientReadResult = string.Empty;
                StatusMessage = $"読込失敗: {result.ErrorMessage ?? "不明なエラー"}";
            }
        }
        catch (Exception ex)
        {
            ClientReadResult = string.Empty;
            StatusMessage = $"読込エラー: {ex.Message}";
        }
        finally
        {
            _clientGate.Release();
        }
    }

    /// <summary>
    /// <see cref="ClientWriteValue"/> を指定デバイスへ書き込みます。
    /// </summary>
    [RelayCommand]
    private async Task WriteClientDeviceAsync()
    {
        if (!CanAccessClient())
        {
            return;
        }

        await _clientGate.WaitAsync();
        try
        {
            var address = new PLCAddress(ClientDeviceType, ClientDeviceAddress);
            var payload = BuildWritePayload(ClientDeviceType, ClientWriteValue);
            var result = await _client!.WriteWithResultAsync(address, payload);
            StatusMessage = result.Success
                ? $"書込成功: {address} = {ClientWriteValue}"
                : $"書込失敗: {result.ErrorMessage ?? "不明なエラー"}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"書込エラー: {ex.Message}";
        }
        finally
        {
            _clientGate.Release();
        }
    }

    /// <summary>
    /// 監視リストのデバイスを読み取り対象に追加します。
    /// </summary>
    [RelayCommand]
    private void AddMonitoredDevice()
    {
        var exists = false;
        foreach (var device in MonitoredDevices)
        {
            if (device.DeviceType == ClientDeviceType && device.Address == ClientDeviceAddress)
            {
                exists = true;
                break;
            }
        }

        if (exists)
        {
            StatusMessage = $"{ClientDeviceType}{ClientDeviceAddress} は既に監視リストにあります";
            return;
        }

        MonitoredDevices.Add(new MonitoredDevice { DeviceType = ClientDeviceType, Address = ClientDeviceAddress });
        StatusMessage = $"{ClientDeviceType}{ClientDeviceAddress} を監視リストに追加しました";
    }

    /// <summary>
    /// 監視リストからデバイスを削除します。
    /// </summary>
    [RelayCommand]
    private void RemoveMonitoredDevice(MonitoredDevice? device)
    {
        if (device is null)
        {
            return;
        }

        MonitoredDevices.Remove(device);
        StatusMessage = $"{device.Label} を監視リストから削除しました";
    }

    /// <summary>
    /// 継続監視の開始 / 停止を切り替えます。
    /// </summary>
    [RelayCommand]
    private async Task ToggleMonitoringAsync()
    {
        if (IsMonitoring)
        {
            await StopMonitoringAsync();
            StatusMessage = "監視を停止しました";
            return;
        }

        if (!CanAccessClient())
        {
            return;
        }

        if (MonitoredDevices.Count == 0)
        {
            StatusMessage = "監視リストが空です。デバイスを追加してください";
            return;
        }

        _monitorCts = new CancellationTokenSource();
        var token = _monitorCts.Token;
        IsMonitoring = true;
        StatusMessage = "監視を開始しました";
        _monitorTask = Task.Run(() => MonitorLoopAsync(token));
        await Task.CompletedTask;
    }

    /// <summary>
    /// 監視ループ。一定間隔で監視リストの各デバイスを読み取り、値を更新します。
    /// </summary>
    private async Task MonitorLoopAsync(CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(100, MonitorIntervalMs));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (!cancellationToken.IsCancellationRequested && await timer.WaitForNextTickAsync(cancellationToken))
            {
                foreach (var device in MonitoredDevices.ToArray())
                {
                    string value;
                    await _clientGate.WaitAsync(cancellationToken);
                    try
                    {
                        if (_client is null)
                        {
                            break;
                        }

                        var result = await _client.ReadWithResultAsync(new PLCAddress(device.DeviceType, device.Address));
                        value = result.Success && result.Data is not null ? FormatBytes(result.Data) : "--";
                    }
                    finally
                    {
                        _clientGate.Release();
                    }

                    device.Value = value;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 正常終了（監視停止）
        }
        catch (Exception ex)
        {
            LogMessages.Add($"[Client] 監視ループ異常 {ex.Message}");
        }
        finally
        {
            IsMonitoring = false;
        }
    }

    /// <summary>
    /// 監視を停止し、待機中のループ完了を待ちます。
    /// </summary>
    private async Task StopMonitoringAsync()
    {
        if (_monitorCts is null && _monitorTask is null)
        {
            IsMonitoring = false;
            return;
        }

        _monitorCts?.Cancel();
        var task = _monitorTask;
        _monitorTask = null;
        if (task is not null)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
                // 無視
            }
        }

        _monitorCts?.Dispose();
        _monitorCts = null;
        IsMonitoring = false;
    }

    /// <summary>
    /// アプリ終了時にクライアント接続と監視を後片付けします（UI スレッドをブロックしない fire-and-forget）。
    /// </summary>
    private void ShutdownClient()
    {
        _monitorCts?.Cancel();
        var client = _client;
        _client = null;
        IsClientConnected = false;
        IsMonitoring = false;
        if (client is IDisposable disposable)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // 終了処理なので無視
            }
        }
    }

    /// <summary>
    /// 接続済みでないと読み書きできない旨をメッセージに出して false を返す。
    /// </summary>
    private bool CanAccessClient()
    {
        if (IsClientConnected && _client is not null)
        {
            return true;
        }

        StatusMessage = "先に接続してください";
        return false;
    }

    /// <summary>
    /// 選択されたプロトコルに応じたクライアントプロトコルインスタンスを生成します。
    /// </summary>
    private IPLCProtocol CreateClientProtocol()
    {
        if (string.Equals(ClientProtocol, "Omron", StringComparison.OrdinalIgnoreCase))
        {
            return new OmronFINSProtocol();
        }

        var series = Enum.TryParse(ClientSeries, true, out MitsubishiPLCSeries parsed)
            ? parsed
            : MitsubishiPLCSeries.QJ71E71_Binary_Station1;
        return new MitsubishiMCProtocol(series);
    }

    /// <summary>
    /// デバイスタイプに応じた書き込みペイロードを生成します。
    /// ワードデバイスは 2 バイト（リトルエンディアン ushort）、ビットデバイスは 1 バイト（0 / 1）。
    /// </summary>
    private static byte[] BuildWritePayload(string deviceType, int value)
    {
        if (IsWordDevice(deviceType))
        {
            return BitConverter.GetBytes((ushort)value);
        }

        return new byte[] { (byte)(value != 0 ? 1 : 0) };
    }

    /// <summary>
    /// ワードデバイスかどうかの簡易判定（ビットデバイスは 1 書き込み、ワードは 2 書き込み）。
    /// </summary>
    private static bool IsWordDevice(string deviceType)
    {
        var t = deviceType.Trim().ToUpperInvariant();
        return t is "D" or "W" or "R" or "ZR" or "Z" or "TN" or "CN" or "SN" or "SD" or "LW";
    }

    /// <summary>
    /// 読み取りバイト列を表示用文字列へ整形します。
    /// </summary>
    private static string FormatBytes(byte[] data)
    {
        if (data.Length == 0)
        {
            return string.Empty;
        }

        if (data.Length >= 2)
        {
            var word = BitConverter.ToUInt16(data, 0);
            return $"{word} (0x{word:X4})";
        }

        var bit = data[0];
        return bit == 0 ? "0 (FALSE)" : "1 (TRUE)";
    }
}
