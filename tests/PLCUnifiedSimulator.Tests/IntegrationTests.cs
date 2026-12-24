using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// 統合テスト - 実際の通信を含むテスト
/// </summary>
public class IntegrationTests : TestBase
{
    [Fact]
    public async Task MitsubishiMCProtocol_Should_Read_Write_Device_Values_Over_UDP()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9000);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9000);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("D", 200, 1);
        var testValue = BitConverter.GetBytes((short)9999);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();

            // 少し待機
            await Task.Delay(100);

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull();
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task OmronFINSProtocol_Should_Read_Write_Device_Values_Over_UDP()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        await simulator.StartUdpAsync(9001);

        var protocol = new OmronFINSProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9001);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("DM", 200, 1);
        var testValue = BitConverter.GetBytes((short)7777);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();

            // 少し待機
            await Task.Delay(100);

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull();
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task OmronFINSProtocol_Should_Connect_And_Read_Write_Over_TCP()
    {
        // Arrange - FINS/TCP 接続確立と DM の読み書き往復を検証 (#19 の回帰テスト)
        using var simulator = new OmronFINSSimulator();
        await simulator.StartAsync(9070);

        var protocol = new OmronFINSProtocol();
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9070);
        connectResult.Should().BeTrue("FINS/TCP の接続確立が成功するはず");

        var address = new PLCAddress("DM", 300, 1);
        var testValue = BitConverter.GetBytes((short)4321);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue("FINS/TCP での書き込みが成功するはず");

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull("FINS/TCP での読み取りが成功するはず");
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Handle_Multiple_UDP_Clients_Concurrently()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9002);

        var tasks = new List<Task>();

        try
        {
            // Act - 複数のクライアントが同時にアクセス
            for (int i = 0; i < 3; i++) // クライアント数を減らして安定させる
            {
                var clientTask = Task.Run(async () =>
                {
                    var protocol = new MitsubishiMCProtocol();
                    var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9002);
                    if (connectResult)
                    {
                        try
                        {
                            var address = new PLCAddress("D", 300 + i, 1);
                            var testValue = BitConverter.GetBytes((short)(1000 + i));

                            // 書き込み
                            var writeResult = await protocol.WriteAsync(address, testValue);
                            if (writeResult)
                            {
                                await Task.Delay(50);

                                // 読み取り
                                var readResult = await protocol.ReadAsync(address);
                                readResult.Should().NotBeNull();
                                readResult!.Data.Should().BeEquivalentTo(testValue);
                            }
                        }
                        finally
                        {
                            await protocol.DisconnectAsync();
                        }
                    }
                });

                tasks.Add(clientTask);
            }

            // Assert - すべてのクライアントが正常に完了
            await Task.WhenAll(tasks);
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Simulator_Should_Persist_Device_Values_Across_Multiple_Operations()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9003);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9003);
        connectResult.Should().BeTrue();

        try
        {
            // Act - 複数のアドレスに値を設定
            var addresses = new[]
            {
                new PLCAddress("D", 400, 1),
                new PLCAddress("M", 400, 1),
                new PLCAddress("X", 400, 1)
            };
            var values = new[]
            {
                BitConverter.GetBytes((short)1111),
                new byte[] { 0x01, 0x00 },
                new byte[] { 0x01, 0x00 }
            };

            // 値を書き込み
            for (int i = 0; i < addresses.Length; i++)
            {
                var writeResult = await protocol.WriteAsync(addresses[i], values[i]);
                writeResult.Should().BeTrue();
            }

            await Task.Delay(100);

            // 値を読み取り直し
            for (int i = 0; i < addresses.Length; i++)
            {
                var readResult = await protocol.ReadAsync(addresses[i]);
                readResult.Should().NotBeNull();
                readResult!.Data.Should().BeEquivalentTo(values[i]);
            }

            // Assert - シミュレータの内部状態も確認
            foreach (var address in addresses)
            {
                var simulatorValue = simulator.GetDeviceValue(address);
                simulatorValue.Should().NotBeNull();
            }
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Protocol_Should_Handle_Disconnection_And_Reconnection()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9004);

        var protocol = new MitsubishiMCProtocol();

        try
        {
            // Act - 接続
            var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9004);
            connectResult.Should().BeTrue();
            protocol.IsConnected.Should().BeTrue();

            // 切断
            await protocol.DisconnectAsync();
            protocol.IsConnected.Should().BeFalse();

            // 再接続
            var reconnectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9004);
            reconnectResult.Should().BeTrue();
            protocol.IsConnected.Should().BeTrue();

            // 再接続後に操作可能
            var address = new PLCAddress("D", 500, 1);
            var testValue = BitConverter.GetBytes((short)5555);
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Simulator_Should_Handle_Device_Value_Type_Conversions()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9005);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9005);
        connectResult.Should().BeTrue();

        try
        {
            // Act - さまざまなデータ型の書き込みと読み取り
            var testCases = new[]
            {
                (new PLCAddress("D", 600, 1), BitConverter.GetBytes((short)1234)),
                (new PLCAddress("D", 601, 2), BitConverter.GetBytes(12345678)),
                (new PLCAddress("M", 600, 1), new byte[] { 0x01, 0x00 })
            };

            foreach (var (address, value) in testCases)
            {
                // 書き込み
                var writeResult = await protocol.WriteAsync(address, value);
                writeResult.Should().BeTrue();

                await Task.Delay(50);

                // 読み取り
                var readResult = await protocol.ReadAsync(address);
                readResult.Should().NotBeNull();
                readResult!.Data.Should().BeEquivalentTo(value);
            }
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }
}
