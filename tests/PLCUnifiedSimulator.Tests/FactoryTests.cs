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
/// ファクトリーメソッドのテスト
/// </summary>
public class FactoryTests : TestBase
{
    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Create_Simulator_With_Series()
    {
        // Arrange
        var series = MitsubishiPLCSeries.QJ71E71_Binary_Station1;

        // Act
        var simulator = MitsubishiPLCSimulatorFactory.CreateSimulator(series);

        // Assert
        simulator.Should().NotBeNull();
        simulator.Protocol.Should().NotBeNull();
        simulator.Protocol.ProtocolName.Should().StartWith("Mitsubishi MC Protocol");
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Create_Simulator_With_Logger()
    {
        // Arrange
        var series = MitsubishiPLCSeries.QJ71E71_Binary_Station1;
        var loggerMock = new Mock<ILogger>();

        // Act
        var simulator = MitsubishiPLCSimulatorFactory.CreateSimulator(series, loggerMock.Object);

        // Assert
        simulator.Should().NotBeNull();
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Create_All_Simulators()
    {
        // Act
        var simulators = MitsubishiPLCSimulatorFactory.CreateAllSimulators();

        // Assert
        simulators.Should().NotBeNull();
        simulators.Should().NotBeEmpty();

        // すべてのシリーズが含まれていることを確認
        foreach (MitsubishiPLCSeries series in Enum.GetValues<MitsubishiPLCSeries>())
        {
            simulators.Should().ContainKey(series);
            simulators[series].Should().NotBeNull();
        }
    }

    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Create_All_Simulators_With_Logger()
    {
        // Arrange
        var loggerMock = new Mock<ILogger>();

        // Act
        var simulators = MitsubishiPLCSimulatorFactory.CreateAllSimulators(loggerMock.Object);

        // Assert
        simulators.Should().NotBeNull();
        simulators.Should().NotBeEmpty();

        // すべてのシリーズが含まれていることを確認
        foreach (MitsubishiPLCSeries series in Enum.GetValues<MitsubishiPLCSeries>())
        {
            simulators.Should().ContainKey(series);
            simulators[series].Should().NotBeNull();
        }
    }

    [Theory]
    [InlineData("QJ71E71_Binary_Station1")]
    [InlineData("qj71e71_binary_station1")]
    [InlineData("FX5U_CPU_Binary")]
    [InlineData("fx5u_cpu_binary")]
    public void MitsubishiPLCSimulatorFactory_Should_Create_Simulator_By_Name(string seriesName)
    {
        // Act
        var simulator = MitsubishiPLCSimulatorFactory.CreateSimulatorByName(seriesName);

        // Assert
        simulator.Should().NotBeNull();
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Throw_Exception_For_Invalid_Series_Name()
    {
        // Arrange
        var invalidSeriesName = "InvalidSeries";

        // Act & Assert
        var action = () => MitsubishiPLCSimulatorFactory.CreateSimulatorByName(invalidSeriesName);
        action.Should().Throw<ArgumentException>()
            .WithMessage($"*無効なPLCシリーズ名です: {invalidSeriesName}*");
    }

    [Fact]
    public void MitsubishiPLCSimulatorFactory_Should_Get_Available_Series()
    {
        // Act
        var availableSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();

        // Assert
        availableSeries.Should().NotBeNull();
        availableSeries.Should().NotBeEmpty();

        // 各シリーズに必要な情報が含まれていることを確認
        foreach (var (series, description, port) in availableSeries)
        {
            series.Should().BeDefined();
            description.Should().NotBeNullOrEmpty();
            port.Should().BeGreaterThan(0);
        }

        // ポート番号でソートされていることを確認
        var ports = availableSeries.Select(x => x.Port).ToList();
        ports.Should().BeInAscendingOrder();
    }

    [Fact]
    public void OmronPLCSimulatorFactory_Should_Create_Simulator()
    {
        // Act
        var simulator = OmronPLCSimulatorFactory.CreateSimulator();

        // Assert
        simulator.Should().NotBeNull();
        simulator.Protocol.Should().NotBeNull();
        simulator.Protocol.ProtocolName.Should().Be("OMRON FINS");
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void OmronPLCSimulatorFactory_Should_Create_Simulator_With_Logger()
    {
        // Arrange
        var loggerMock = new Mock<ILogger>();

        // Act
        var simulator = OmronPLCSimulatorFactory.CreateSimulator(loggerMock.Object);

        // Assert
        simulator.Should().NotBeNull();
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void OmronPLCSimulatorFactory_Should_Get_Simulator_Info()
    {
        // Act
        var (name, description, defaultPort) = OmronPLCSimulatorFactory.GetSimulatorInfo();

        // Assert
        name.Should().Be("FINS");
        description.Should().Be("オムロンFINSプロトコル");
        defaultPort.Should().Be(9600);
    }
}
