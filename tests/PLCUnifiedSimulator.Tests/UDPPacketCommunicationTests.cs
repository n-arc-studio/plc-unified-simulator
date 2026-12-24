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

public class UDPPacketCommunicationTests : TestBase
{
    [Fact]
    public async Task MitsubishiMCSimulator_Should_Handle_UDP_Packets()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(6010);

        using var udpClient = new System.Net.Sockets.UdpClient();

        try
        {
            // Act - Send a simple UDP packet to the simulator
            var testPacket = new byte[] { 0x50, 0x00, 0x00, 0x00, 0x01, 0x02, 0x03, 0x04 };
            await udpClient.SendAsync(testPacket, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 6010));

            // Wait a short time for processing
            await Task.Delay(100);

            // Assert - Simulator should still be running
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            udpClient.Close();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task OmronFINSSimulator_Should_Handle_UDP_Packets()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        await simulator.StartUdpAsync(6011);

        using var udpClient = new System.Net.Sockets.UdpClient();

        try
        {
            // Act - Send a simple UDP FINS packet to the simulator
            var testPacket = new byte[]
            {
                0x80, 0x00, 0x02, // ICF, RSV, GCT
                0x00, 0x00, 0x00, // DNA, DA1, DA2
                0x01, 0x00, 0x00, // SNA, SA1, SA2
                0x00,             // SID
                0x01, 0x01        // Memory area read command
            };
            await udpClient.SendAsync(testPacket, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 6011));

            // Wait a short time for processing
            await Task.Delay(100);

            // Assert - Simulator should still be running
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            udpClient.Close();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task UDP_Simulator_Should_Handle_Multiple_Concurrent_Packets()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(6012);

        var tasks = new List<Task>();

        try
        {
            // Act - Send multiple packets concurrently
            for (int i = 0; i < 5; i++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    using var udpClient = new System.Net.Sockets.UdpClient();
                    var testPacket = new byte[] { 0x50, 0x00, 0x00, 0x00, (byte)i };
                    await udpClient.SendAsync(testPacket, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 6012));
                    udpClient.Close();
                }));
            }

            await Task.WhenAll(tasks);
            await Task.Delay(200); // Allow processing time

            // Assert - Simulator should still be running
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task UDP_Simulator_Should_Set_And_Get_Device_Values_During_Operation()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(6013);

        var address = new PLCAddress("D", 200, 1);
        var testValue = BitConverter.GetBytes((short)9999);

        try
        {
            // Act
            simulator.SetDeviceValue(address, testValue);
            var retrievedValue = simulator.GetDeviceValue(address);

            // Assert
            retrievedValue.Should().BeEquivalentTo(testValue);
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task UDP_Simulator_Should_Handle_Invalid_Packets_Gracefully()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(6014);

        using var udpClient = new System.Net.Sockets.UdpClient();

        try
        {
            // Act - Send invalid packets
            var invalidPackets = new[]
            {
                new byte[] { }, // Empty packet
                new byte[] { 0xFF }, // Single byte
                new byte[] { 0x00, 0x00 }, // Too short
                new byte[1000] // Too long
            };

            foreach (var packet in invalidPackets)
            {
                await udpClient.SendAsync(packet, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 6014));
            }

            await Task.Delay(200);

            // Assert - Simulator should still be running despite invalid packets
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            udpClient.Close();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Both_TCP_UDP_Simulators_Should_Run_Independently()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartBothAsync(5015, 6015);

        using var udpClient = new System.Net.Sockets.UdpClient();
        using var tcpClient = new System.Net.Sockets.TcpClient();

        try
        {
            // Act - Test UDP communication
            var udpPacket = new byte[] { 0x50, 0x00, 0x00, 0x00, 0x99 };
            await udpClient.SendAsync(udpPacket, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 6015));

            // Test TCP connection (just connection, no data)
            await tcpClient.ConnectAsync(System.Net.IPAddress.Loopback, 5015);

            await Task.Delay(200);

            // Assert
            simulator.IsRunning.Should().BeTrue();
            tcpClient.Connected.Should().BeTrue();
        }
        finally
        {
            tcpClient.Close();
            udpClient.Close();
            await simulator.StopAsync();
        }
    }
}
