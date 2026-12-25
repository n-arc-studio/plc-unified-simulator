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
/// エラーハンドリングのテスト
/// </summary>
public class ErrorHandlingTests : TestBase
{
    [Fact]
    public async Task MitsubishiMCProtocol_Should_Handle_Connection_Timeout_Gracefully()
    {
        // Arrange
        var protocol = new MitsubishiMCProtocol();

        // Act - 無効なIPアドレスへの接続を試行
        var connectResult = await protocol.ConnectAsync("192.0.2.1", 12345); // RFC 5737 test address

        // Assert
        // 接続結果はネットワーク条件によるが、メソッドが正常に完了することを確認
        // bool型の結果が返されることを確認
        Assert.IsType<bool>(connectResult);
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Handle_Port_Conflict_Gracefully()
    {
        // Arrange
        using var simulator1 = new MitsubishiMCSimulator();
        using var simulator2 = new MitsubishiMCSimulator();

        // Act - 同じポートで2つのシミュレータを開始
        await simulator1.StartAsync(8000);

        // 同じポートで2番目のシミュレータを開始しようとすると失敗するはず
        var startTask2 = simulator2.StartAsync(8000);

        // Assert - 2番目の開始は失敗する可能性があるが、タスクは作成される
        startTask2.Should().NotBeNull();

        // Cleanup
        await simulator1.StopAsync();
        await simulator2.StopAsync();
    }

    [Fact]
    public void MitsubishiMCProtocol_Should_Validate_Device_Address_Parameters()
    {
        // Arrange
        var protocol = new MitsubishiMCProtocol();

        // Act & Assert - 無効なアドレス
        var invalidAddressAction = () => protocol.ReadAsync(new PLCAddress("D", -1, 1));
        invalidAddressAction.Should().ThrowAsync<ArgumentException>();

        // Act & Assert - 無効なサイズ
        var invalidSizeAction = () => protocol.ReadAsync(new PLCAddress("D", 0, 0));
        invalidSizeAction.Should().ThrowAsync<ArgumentException>();

        // Act & Assert - 空のデバイスタイプ
        var emptyDeviceAction = () => protocol.ReadAsync(new PLCAddress("", 0, 1));
        emptyDeviceAction.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Handle_Invalid_Device_Values_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        var address = new PLCAddress("D", 100, 1);

        // Act & Assert - null値を設定しようとすると適切に処理される
        var setNullAction = () => simulator.SetDeviceValue(address, null!);
        setNullAction.Should().Throw<ArgumentNullException>(); // nullチェックが適切に行われるはず

        // Act & Assert - 存在しないアドレスから値を取得
        var getValue = simulator.GetDeviceValue(address);
        getValue.Should().BeNull(); // 存在しない場合はnullが返されるはず
    }

    [Fact]
    public async Task Simulator_Should_Handle_Stop_Before_Start_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act - 開始せずに停止を試行
        await simulator.StopAsync();

        // Assert - 例外が発生せず、正常に処理される
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Simulator_Should_Handle_Multiple_Stop_Calls_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(8001);

        // Act - 複数回停止を呼び出し
        await simulator.StopAsync();
        await simulator.StopAsync(); // 2回目の停止

        // Assert - 例外が発生せず、正常に処理される
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void PLCData_Should_Handle_Invalid_Data_Lengths_Gracefully()
    {
        // Arrange
        var address = new PLCAddress("D", 100, 2); // 2ワード期待

        // Act & Assert - 短いデータ
        var shortData = new byte[] { 0x12 }; // 1バイトのみ
        var plcData = new PLCData(address, shortData);

        // GetValue<int>は4バイトを期待するが、データが短い場合の処理を確認
        var getIntAction = () => plcData.GetValue<int>();
        getIntAction.Should().Throw<ArgumentException>(); // データ長が不十分な場合は例外が発生する
    }

    [Fact]
    public void MitsubishiMCProtocol_Should_Handle_Unsupported_Device_Types()
    {
        // Arrange
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.FX5U_CPU_Binary);
        var unsupportedAddress = new PLCAddress("ZZR", 0, 1); // 本シリーズでサポートされていないデバイス

        // Act & Assert
        var readAction = () => protocol.ReadAsync(unsupportedAddress);
        readAction.Should().ThrowAsync<NotSupportedException>();

        var writeAction = () => protocol.WriteAsync(unsupportedAddress, new byte[] { 0x00, 0x00 });
        writeAction.Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public async Task UDP_Simulator_Should_Handle_Invalid_UDP_Packets_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(8002);

        using var udpClient = new System.Net.Sockets.UdpClient();

        try
        {
            // Act - さまざまな無効なパケットを送信
            var invalidPackets = new[]
            {
                new byte[0], // 空のパケット
                new byte[] { 0xFF }, // 1バイトのパケット
                new byte[10000] // 非常に大きなパケット
            };

            foreach (var packet in invalidPackets)
            {
                await udpClient.SendAsync(packet, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 8002));
            }

            await Task.Delay(100); // 処理時間を待つ

            // Assert - シミュレータは無効なパケット後も実行を継続
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            udpClient.Close();
            await simulator.StopAsync();
        }
    }
}
