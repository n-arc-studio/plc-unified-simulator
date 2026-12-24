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

public class OmronFINSSimulatorTests : TestBase
{
    [Fact]
    public void OmronFINSSimulator_Should_Initialize_Correctly()
    {
        // Arrange & Act
        using var simulator = new OmronFINSSimulator();

        // Assert
        simulator.Protocol.Should().NotBeNull();
        simulator.Protocol.ProtocolName.Should().Be("OMRON FINS");
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void OmronFINSSimulator_Should_Store_And_Retrieve_Device_Values()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var address = new PLCAddress("D", 100, 1);
        var expectedValue = BitConverter.GetBytes((short)5678);

        // Act
        simulator.SetDeviceValue(address, expectedValue);
        var actualValue = simulator.GetDeviceValue(address);

        // Assert
        actualValue.Should().BeEquivalentTo(expectedValue);
    }

    [Theory]
    [InlineData("IO", 0xb0)]
    [InlineData("WR", 0xb1)]
    [InlineData("HR", 0xb2)]
    [InlineData("AR", 0xb3)]
    [InlineData("TS", 0x09)]
    [InlineData("CS", 0x09)]
    [InlineData("TN", 0x89)]
    [InlineData("CN", 0x89)]
    [InlineData("DM", 0x82)]
    [InlineData("EM", 0x98)]
    [InlineData("EB", 0xa0)]
    [InlineData("TKB", 0x06)]
    [InlineData("TKS", 0x46)]
    [InlineData("IR", 0xdc)]
    [InlineData("DR", 0xbc)]
    public void OmronFINSSimulator_Should_Support_Extended_Device_Types(string deviceType, byte expectedCode)
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var address = new PLCAddress(deviceType, 100, 1);
        var testValue = BitConverter.GetBytes((short)1234);

        // Act
        simulator.SetDeviceValue(address, testValue);
        var retrievedValue = simulator.GetDeviceValue(address);
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        retrievedValue.Should().BeEquivalentTo(testValue);
        simulator.GetDeviceValue(address).Should().NotBeNull();
        supportedDevices.Should().ContainKey(deviceType);
        supportedDevices[deviceType].Should().Be(expectedCode);
    }

    [Fact]
    public void OmronFINSSimulator_Should_Get_Supported_Device_List()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        supportedDevices.Should().NotBeEmpty();
        supportedDevices.Should().ContainKeys("IO", "WR", "HR", "AR", "TS", "CS", "TN", "CN",
                                             "DM", "EM", "EB", "TKB", "TKS", "IR", "DR");
    }
}
