using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Keyence;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// Keyence SLMP クライアントとシミュレータの往復テスト (#48)。
/// シミュレータはポート 0（エフェメラル）で起動し、実ポートを <see cref="PLCSimulatorBase.TcpPort"/> から取得する (#26)。
/// </summary>
public class KeyenceRoundTripTests : TestBase
{
    #region ワードデバイス往復 (DM / TM / CM)

    [Fact]
    public async Task DM_Single_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new PLCAddress("DM", 100);
        var value = BitConverter.GetBytes((short)12345);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);

        read.Should().NotBeNull();
        read!.Data.Should().BeEquivalentTo(value);
        read.GetValue<short>().Should().Be(12345);
    }

    [Fact]
    public async Task DM_Multiple_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new PLCAddress("DM", 200, 3); // 3 ワード
        var value = new byte[] { 0x01, 0x00, 0x02, 0x00, 0x03, 0x00 }; // little-endian: 1, 2, 3

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);

        read!.Data.Should().BeEquivalentTo(value);
    }

    [Fact]
    public async Task DM_Should_Read_Seeded_Value()
    {
        using var sim = new KeyenceSLMPSimulator();
        // シミュレータ内部に論理値をシードし、クライアント経由で読み戻す
        sim.SetDeviceValue(new PLCAddress("DM", 0), BitConverter.GetBytes((ushort)0xABCD));
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var read = await client.ReadAsync(new PLCAddress("DM", 0));
        read!.GetValue<ushort>().Should().Be(0xABCD);
    }

    [Fact]
    public async Task TM_CurrentValue_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        // TM#1（タイマ現在値）を ParseAddress 経由で扱う
        var addr = client.ParseAddress("TM#1");
        var value = BitConverter.GetBytes((short)5000);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.GetValue<short>().Should().Be(5000);
    }

    [Fact]
    public async Task CM_CurrentValue_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = client.ParseAddress("CM#2");
        var value = BitConverter.GetBytes((short)7777);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.GetValue<short>().Should().Be(7777);
    }

    #endregion

    #region ビットデバイス往復 (R / X / Y)

    [Fact]
    public async Task R_Single_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new PLCAddress("R", 100);

        (await client.WriteAsync(addr, new byte[] { 0x01 })).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.Data.Should().BeEquivalentTo(new byte[] { 0x01 });
        read.GetValue<bool>().Should().BeTrue();

        (await client.WriteAsync(addr, new byte[] { 0x00 })).Should().BeTrue();
        read = await client.ReadAsync(addr);
        read!.Data.Should().BeEquivalentTo(new byte[] { 0x00 });
        read.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task R_Multiple_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new PLCAddress("R", 200, 10); // 10 ビット
        var value = new byte[] { 0xFF, 0x03 };   // bit0..bit9 = 1

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.Data.Should().BeEquivalentTo(value);
    }

    [Fact]
    public async Task R_ReadModifyWrite_Should_Preserve_Neighbor_Bits()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        // R100 と R101 を立てる（同一ワード内）
        (await client.WriteAsync(new PLCAddress("R", 100), new byte[] { 0x01 })).Should().BeTrue();
        (await client.WriteAsync(new PLCAddress("R", 101), new byte[] { 0x01 })).Should().BeTrue();

        // R100 を消しても R101 は保持される（read-modify-write）
        (await client.WriteAsync(new PLCAddress("R", 100), new byte[] { 0x00 })).Should().BeTrue();

        (await client.ReadAsync(new PLCAddress("R", 100)))!.GetValue<bool>().Should().BeFalse();
        (await client.ReadAsync(new PLCAddress("R", 101)))!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task X_Y_PhysicalIO_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        (await client.WriteAsync(new PLCAddress("Y", 0), new byte[] { 0x01 })).Should().BeTrue();
        (await client.ReadAsync(new PLCAddress("Y", 0)))!.GetValue<bool>().Should().BeTrue();

        (await client.WriteAsync(new PLCAddress("X", 3), new byte[] { 0x01 })).Should().BeTrue();
        (await client.ReadAsync(new PLCAddress("X", 3)))!.GetValue<bool>().Should().BeTrue();
    }

    #endregion

    #region UDP 往復

    [Fact]
    public async Task Udp_DM_Should_RoundTrip()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartUdpAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectUdpAsync("127.0.0.1", sim.UdpPort)).Should().BeTrue();

        var addr = new PLCAddress("DM", 500);
        var value = BitConverter.GetBytes((short)-1234);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.GetValue<short>().Should().Be(-1234);
    }

    #endregion

    #region アドレス解析 (#45/#48)

    [Theory]
    [InlineData("R100", "R", 100)]
    [InlineData("DM100", "DM", 100)]
    [InlineData("TM#1", "TM", 1)]
    [InlineData("CM#1", "CM", 1)]
    [InlineData("X0", "X", 0)]
    [InlineData("Y0", "Y", 0)]
    [InlineData("dm250", "DM", 250)]
    public void ParseAddress_Valid_Forms_Should_Parse(string input, string expectedType, int expectedNumber)
    {
        using var client = new KeyenceSLMPProtocol();
        var addr = client.ParseAddress(input);
        addr.DeviceType.Should().Be(expectedType);
        addr.Address.Should().Be(expectedNumber);
    }

    [Theory]
    [InlineData("")]
    [InlineData("100")]
    [InlineData("ABC")]
    [InlineData("R")]
    public void ParseAddress_Invalid_Should_Throw(string input)
    {
        using var client = new KeyenceSLMPProtocol();
        var act = () => client.ParseAddress(input);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ParseAddress_Null_Should_Throw()
    {
        using var client = new KeyenceSLMPProtocol();
        var act = () => client.ParseAddress(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region デバイスサポート / エラー

    [Fact]
    public async Task Unsupported_Device_Should_Throw_On_Client()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartAsync(0);
        using var client = new KeyenceSLMPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        // Keyence KV で未サポートのデバイス（例: M）はクライアント側で例外
        var act = () => client.ReadAsync(new PLCAddress("M", 0));
        await act.Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public void Supported_Devices_Should_Include_Issue_Table()
    {
        // 対応範囲（#48）: R / X / Y / DM / TM / CM
        KeyenceSLMPProtocol.IsDeviceSupported("R").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("X").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("Y").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("DM").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("TM").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("CM").Should().BeTrue();
        KeyenceSLMPProtocol.IsDeviceSupported("ZZZ").Should().BeFalse();

        KeyenceSLMPProtocol.IsWordDevice("DM").Should().BeTrue();
        KeyenceSLMPProtocol.IsWordDevice("R").Should().BeFalse();
    }

    #endregion
}
