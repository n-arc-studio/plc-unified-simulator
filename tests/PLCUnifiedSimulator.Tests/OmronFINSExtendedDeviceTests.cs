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
/// オムロンFINSプロトコル拡張デバイステスト
/// </summary>
public class OmronFINSExtendedDeviceTests : TestBase
{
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
    public void OmronFINSSimulator_Should_Support_All_Extended_Device_Types(string deviceType, byte expectedCode)
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        supportedDevices.Should().ContainKey(deviceType);
        supportedDevices[deviceType].Should().Be(expectedCode);
    }

    [Theory]
    [InlineData("IO")]
    [InlineData("WR")]
    [InlineData("HR")]
    [InlineData("AR")]
    [InlineData("TS")]
    [InlineData("CS")]
    [InlineData("TN")]
    [InlineData("CN")]
    [InlineData("DM")]
    [InlineData("EM")]
    [InlineData("EB")]
    [InlineData("TKB")]
    [InlineData("TKS")]
    [InlineData("IR")]
    [InlineData("DR")]
    public void OmronFINSSimulator_Should_Store_And_Retrieve_Extended_Device_Values(string deviceType)
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var address = new PLCAddress(deviceType, 500, 2);
        var testValue = BitConverter.GetBytes(0x12345678); // 32-bit value for 2-word device

        // Act
        simulator.SetDeviceValue(address, testValue);
        var retrievedValue = simulator.GetDeviceValue(address);

        // Assert
        retrievedValue.Should().BeEquivalentTo(testValue);
        retrievedValue.Should().HaveCount(4); // 2 words = 4 bytes
    }

    [Fact]
    public void OmronFINSSimulator_Should_Get_Complete_Supported_Device_List()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        supportedDevices.Should().NotBeEmpty();
        supportedDevices.Should().HaveCountGreaterThanOrEqualTo(17); // 拡張デバイス + 後方互換デバイス

        // 拡張デバイスがすべて含まれていることを確認
        supportedDevices.Should().ContainKeys("IO", "WR", "HR", "AR", "TS", "CS", "TN", "CN",
                                             "DM", "EM", "EB", "TKB", "TKS", "IR", "DR");

        // 後方互換デバイスの確認
        supportedDevices.Should().ContainKeys("W", "H", "A", "C");
    }

    [Fact]
    public void OmronFINSSimulator_Should_Handle_Backward_Compatibility_Devices()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var supportedDevices = simulator.GetSupportedDevices();

        // Act & Assert - 後方互換デバイスの確認
        supportedDevices.Should().ContainKey("W").WhoseValue.Should().Be(0x31);
        supportedDevices.Should().ContainKey("H").WhoseValue.Should().Be(0x32);
        supportedDevices.Should().ContainKey("A").WhoseValue.Should().Be(0x33);
        supportedDevices.Should().ContainKey("C").WhoseValue.Should().Be(0x09);
    }

    [Fact]
    public void OmronFINSSimulator_Should_Validate_Device_Type_Consistency()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var supportedDevices = simulator.GetSupportedDevices();

        // Act & Assert - 各デバイスタイプが一意のメモリエリアコードを持つことを確認
        var memoryAreaCodes = supportedDevices.Values.ToList();
        var uniqueCodes = memoryAreaCodes.Distinct().ToList();

        // 19個のデバイス（拡張15個 + 後方互換4個）があり、そのうちのいくつかは同じコードを共有
        supportedDevices.Should().HaveCount(19);
        uniqueCodes.Should().HaveCountGreaterThan(15); // 一部のデバイスは同じコードを共有（TS/CS, TN/CNなど）
    }
}
