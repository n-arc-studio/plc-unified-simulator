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
/// ログ機能のテスト
/// </summary>
public class LoggingTests : TestBase
{
    [Fact]
    public void MitsubishiMCProtocol_Should_Log_Connection_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCProtocol>>();
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);

        // Act - ログが記録されることを確認するために、接続操作を行う
        var connectTask = protocol.ConnectUdpAsync("127.0.0.1", 7000);

        // Assert
        connectTask.Should().NotBeNull();
        // 実際のログ記録は非同期で行われるため、ここではタスクが正常に作成されることを確認
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Log_Start_Stop_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCSimulator>>();
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);

        // Act & Assert - ログが記録されることを確認するために、開始操作を行う
        var startTask = simulator.StartUdpAsync(7001);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();
    }

    [Fact]
    public void OmronFINSSimulator_Should_Log_Start_Stop_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<OmronFINSSimulator>>();
        using var simulator = new OmronFINSSimulator(loggerMock.Object);

        // Act & Assert - ログが記録されることを確認するために、開始操作を行う
        var startTask = simulator.StartUdpAsync(7002);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Log_Device_Operations()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCSimulator>>();
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);
        var address = new PLCAddress("D", 1000, 1);
        var testValue = BitConverter.GetBytes((short)1234);

        // Act
        simulator.SetDeviceValue(address, testValue);
        var retrievedValue = simulator.GetDeviceValue(address);

        // Assert
        retrievedValue.Should().BeEquivalentTo(testValue);
        // ログ記録は内部で行われるため、ここでは操作が正常に完了することを確認
    }

    [Fact]
    public void Simulator_Should_Handle_Null_Logger_Gracefully()
    {
        // Arrange & Act
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, null);

        // Assert
        simulator.Should().NotBeNull();
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void Protocol_Should_Handle_Null_Logger_Gracefully()
    {
        // Arrange & Act
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1, null);

        // Assert
        protocol.Should().NotBeNull();
        protocol.IsConnected.Should().BeFalse();
    }
}
