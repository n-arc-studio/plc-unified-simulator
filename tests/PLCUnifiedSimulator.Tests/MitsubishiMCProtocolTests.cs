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

public class MitsubishiMCProtocolTests : TestBase
{
    [Fact]
    public void MitsubishiMCProtocol_Should_Have_Correct_Properties()
    {
        // Arrange & Act
        var protocol = new MitsubishiMCProtocol();

        // Assert
        protocol.ProtocolName.Should().StartWith("Mitsubishi MC Protocol");
        protocol.DefaultPort.Should().Be(5000);
        protocol.IsConnected.Should().BeFalse();
    }
}
