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

public class UDPCommunicationTests : TestBase
{
    [Fact]
    public async Task MitsubishiMCSimulator_Should_Support_UDP_Start()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act & Assert
        var startTask = simulator.StartUdpAsync(6000);
        startTask.Should().NotBeNull();

        // UDP is connectionless, so it should start immediately
        simulator.IsRunning.Should().BeTrue();

        // Cleanup
        await simulator.StopAsync();
    }

    [Fact]
    public async Task OmronFINSSimulator_Should_Support_UDP_Start()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act & Assert
        var startTask = simulator.StartUdpAsync(6001);
        startTask.Should().NotBeNull();

        // UDP is connectionless, so it should start immediately
        simulator.IsRunning.Should().BeTrue();

        // Cleanup
        await simulator.StopAsync();
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Support_Both_TCP_UDP_Start()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act & Assert
        var startTask = simulator.StartBothAsync(5002, 6002);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();

        // Cleanup
        await simulator.StopAsync();
    }

    [Fact]
    public async Task OmronFINSSimulator_Should_Support_Both_TCP_UDP_Start()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act & Assert
        var startTask = simulator.StartBothAsync(5003, 6003);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();

        // Cleanup
        await simulator.StopAsync();
    }

    [Fact]
    public async Task MitsubishiMCProtocol_Should_Support_UDP_Connection()
    {
        // Arrange
        var protocol = new MitsubishiMCProtocol();

        // Act & Assert
        var connectTask = protocol.ConnectUdpAsync("127.0.0.1", 6004);
        connectTask.Should().NotBeNull();

        // UDP connection should succeed immediately
        var result = await connectTask;
        result.Should().BeTrue();

        protocol.IsConnected.Should().BeTrue();

        // Cleanup
        await protocol.DisconnectAsync();
    }

    [Fact]
    public async Task OmronFINSProtocol_Should_Support_UDP_Connection()
    {
        // Arrange
        var protocol = new OmronFINSProtocol();

        // Act & Assert
        var connectTask = protocol.ConnectUdpAsync("127.0.0.1", 6005);
        connectTask.Should().NotBeNull();

        // UDP connection should succeed immediately
        var result = await connectTask;
        result.Should().BeTrue();

        protocol.IsConnected.Should().BeTrue();

        // Cleanup
        await protocol.DisconnectAsync();
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Stop_UDP_Listener_Properly()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act
        await simulator.StartUdpAsync(6006);
        simulator.IsRunning.Should().BeTrue();

        await simulator.StopAsync();

        // Assert
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task OmronFINSSimulator_Should_Stop_UDP_Listener_Properly()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act
        await simulator.StartUdpAsync(6007);
        simulator.IsRunning.Should().BeTrue();

        await simulator.StopAsync();

        // Assert
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Simulator_Should_Handle_Multiple_UDP_Starts_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act - Start UDP multiple times
        await simulator.StartUdpAsync(6008);
        await simulator.StartUdpAsync(6008); // Same port

        // Assert - Should still be running
        simulator.IsRunning.Should().BeTrue();

        // Cleanup
        await simulator.StopAsync();
    }

    [Fact]
    public async Task Simulator_Should_Handle_Both_TCP_UDP_Stop_Properly()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();

        // Act
        await simulator.StartBothAsync(5009, 6009);
        simulator.IsRunning.Should().BeTrue();

        await simulator.StopAsync();

        // Assert
        simulator.IsRunning.Should().BeFalse();
    }
}
