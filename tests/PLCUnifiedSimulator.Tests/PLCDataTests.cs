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

public class PLCDataTests : TestBase
{
    [Fact]
    public void PLCData_Should_Store_Address_And_Data()
    {
        // Arrange
        var address = new PLCAddress("D", 100, 1);
        var data = BitConverter.GetBytes((short)1234);

        // Act
        var plcData = new PLCData(address, data);

        // Assert
        plcData.Address.Should().Be(address);
        plcData.Data.Should().BeEquivalentTo(data);
        plcData.Timestamp.Should().BeCloseTo(DateTime.Now, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void PLCData_GetValue_Should_Return_Correct_Short()
    {
        // Arrange
        var address = new PLCAddress("D", 100, 1);
        var expectedValue = (short)1234;
        var data = BitConverter.GetBytes(expectedValue);
        var plcData = new PLCData(address, data);

        // Act
        var actualValue = plcData.GetValue<short>();

        // Assert
        actualValue.Should().Be(expectedValue);
    }

    [Fact]
    public void PLCData_GetValue_Should_Return_Correct_Int()
    {
        // Arrange
        var address = new PLCAddress("D", 100, 2);
        var expectedValue = 1234567;
        var data = BitConverter.GetBytes(expectedValue);
        var plcData = new PLCData(address, data);

        // Act
        var actualValue = plcData.GetValue<int>();

        // Assert
        actualValue.Should().Be(expectedValue);
    }

    [Fact]
    public void PLCData_GetValue_Should_Return_Correct_Bool()
    {
        // Arrange
        var address = new PLCAddress("M", 0, 1);
        var data = new byte[] { 0x01 };
        var plcData = new PLCData(address, data);

        // Act
        var actualValue = plcData.GetValue<bool>();

        // Assert
        actualValue.Should().BeTrue();
    }
}
