using System.Net;
using System.Net.Sockets;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.GUI.Avalonia.ViewModels;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// GUI クライアントモード (#25) の ViewModel テスト。
/// インプロセスで <see cref="MitsubishiMCSimulator"/> を起動し、<see cref="MainWindowViewModel"/> の
/// クライアントコマンド（接続 / 読み書き / 監視 / 切断）が実際に PLC 通信として振る舞うことを検証する。
/// </summary>
public class GuiClientTests
{
    /// <summary>
    /// 一時的に確保して即解放した、誰も listen していない TCP ポートを返す。
    /// </summary>
    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("条件が期限までに満たされませんでした");
    }

    [AvaloniaFact]
    public async Task Client_Connect_Write_Read_RoundTrips()
    {
        var port = GetFreePort();
        var simulator = new MitsubishiMCSimulator();
        await simulator.StartAsync(port);

        var viewModel = new MainWindowViewModel
        {
            ClientProtocol = "Mitsubishi",
            ClientHost = "127.0.0.1",
            ClientPort = port,
        };

        try
        {
            await viewModel.ConnectClientCommand.ExecuteAsync(null);
            viewModel.IsClientConnected.Should().BeTrue();
            viewModel.StatusMessage.Should().Contain("接続しました");

            viewModel.ClientDeviceType = "D";
            viewModel.ClientDeviceAddress = 100;
            viewModel.ClientWriteValue = 1234;
            await viewModel.WriteClientDeviceCommand.ExecuteAsync(null);
            viewModel.StatusMessage.Should().Contain("書込成功");

            viewModel.ClientReadResult = string.Empty;
            await viewModel.ReadClientDeviceCommand.ExecuteAsync(null);
            viewModel.ClientReadResult.Should().Contain("1234");

            // シミュレータ側にも値が届いていること
            var raw = simulator.GetDeviceValue(new PLCAddress("D", 100));
            raw.Should().NotBeNull();
            BitConverter.ToUInt16(raw!, 0).Should().Be(1234);

            await viewModel.DisconnectClientCommand.ExecuteAsync(null);
            viewModel.IsClientConnected.Should().BeFalse();
        }
        finally
        {
            await simulator.StopAsync();
            viewModel.CloseWindowCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public async Task Client_ConnectToClosedPort_DoesNotThrow_AndStaysDisconnected()
    {
        var port = GetFreePort(); // 確保直後で解放済み = 誰も listen していない
        var viewModel = new MainWindowViewModel
        {
            ClientProtocol = "Mitsubishi",
            ClientHost = "127.0.0.1",
            ClientPort = port,
        };

        try
        {
            // 例外を投げず、未接続のまま UI 状態が更新されること（UI はフリーズしない）
            await viewModel.ConnectClientCommand.ExecuteAsync(null);
            viewModel.IsClientConnected.Should().BeFalse();
            viewModel.StatusMessage.Should().Contain("接続");
        }
        finally
        {
            viewModel.CloseWindowCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public async Task Client_ReadWriteWithoutConnection_ReportsNotConnected()
    {
        var viewModel = new MainWindowViewModel();
        try
        {
            await viewModel.ReadClientDeviceCommand.ExecuteAsync(null);
            viewModel.StatusMessage.Should().Contain("接続");

            await viewModel.WriteClientDeviceCommand.ExecuteAsync(null);
            viewModel.StatusMessage.Should().Contain("接続");
        }
        finally
        {
            viewModel.CloseWindowCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public async Task Client_Monitoring_UpdatesDeviceValues()
    {
        var port = GetFreePort();
        var simulator = new MitsubishiMCSimulator();
        await simulator.StartAsync(port);
        simulator.SetDeviceValue(new PLCAddress("D", 200), BitConverter.GetBytes((ushort)777));

        var viewModel = new MainWindowViewModel
        {
            ClientProtocol = "Mitsubishi",
            ClientHost = "127.0.0.1",
            ClientPort = port,
            MonitorIntervalMs = 200,
        };

        try
        {
            await viewModel.ConnectClientCommand.ExecuteAsync(null);
            viewModel.IsClientConnected.Should().BeTrue();

            viewModel.ClientDeviceType = "D";
            viewModel.ClientDeviceAddress = 200;
            viewModel.AddMonitoredDeviceCommand.Execute(null);
            viewModel.MonitoredDevices.Should().HaveCount(1);

            await viewModel.ToggleMonitoringCommand.ExecuteAsync(null);
            viewModel.IsMonitoring.Should().BeTrue();

            // 監視ループが少なくとも 1 回読み取り、値を更新するまで待つ
            await WaitUntilAsync(() => viewModel.MonitoredDevices[0].Value.Contains("777"), TimeSpan.FromSeconds(5));
            viewModel.MonitoredDevices[0].Value.Should().Contain("777");

            await viewModel.ToggleMonitoringCommand.ExecuteAsync(null);
            viewModel.IsMonitoring.Should().BeFalse();
        }
        finally
        {
            await simulator.StopAsync();
            viewModel.CloseWindowCommand.Execute(null);
        }
    }

    [AvaloniaFact]
    public void Client_AddMonitoredDevice_RejectsDuplicates()
    {
        var viewModel = new MainWindowViewModel
        {
            ClientDeviceType = "D",
            ClientDeviceAddress = 300,
        };
        try
        {
            viewModel.AddMonitoredDeviceCommand.Execute(null);
            viewModel.AddMonitoredDeviceCommand.Execute(null);
            viewModel.MonitoredDevices.Should().HaveCount(1);
            viewModel.StatusMessage.Should().Contain("既に監視リスト");

            viewModel.RemoveMonitoredDeviceCommand.Execute(viewModel.MonitoredDevices[0]);
            viewModel.MonitoredDevices.Should().BeEmpty();
        }
        finally
        {
            viewModel.CloseWindowCommand.Execute(null);
        }
    }
}
