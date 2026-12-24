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

public class MitsubishiMCSimulatorTests : TestBase
{
    [Fact]
    public void MitsubishiMCSimulator_Should_Initialize_Correctly()
    {
        // Arrange & Act
        using var simulator = new MitsubishiMCSimulator();

        // Assert
        simulator.Protocol.Should().NotBeNull();
        simulator.Protocol.ProtocolName.Should().StartWith("Mitsubishi MC Protocol");
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Store_And_Retrieve_Device_Values()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        var address = new PLCAddress("D", 100, 1);
        var expectedValue = BitConverter.GetBytes((short)1234);

        // Act
        simulator.SetDeviceValue(address, expectedValue);
        var actualValue = simulator.GetDeviceValue(address);

        // Assert
        actualValue.Should().BeEquivalentTo(expectedValue);
    }
}
