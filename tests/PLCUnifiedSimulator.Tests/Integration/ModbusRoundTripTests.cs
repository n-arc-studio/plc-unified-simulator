using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Modbus;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// Modbus TCP クライアントとシミュレータの往復テスト (#46)。
/// シミュレータはポート 0（エフェメラル）で起動し、実ポートを <see cref="PLCSimulatorBase.TcpPort"/> から取得する (#26)。
/// </summary>
public class ModbusRoundTripTests : TestBase
{
    #region ワードレジスタ往復

    [Fact]
    public async Task HoldingRegister_Single_Should_RoundTrip()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 100);
        var value = BitConverter.GetBytes((short)9999);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);

        read.Should().NotBeNull();
        read!.Data.Should().BeEquivalentTo(value);
        read.GetValue<short>().Should().Be(9999);
    }

    [Fact]
    public async Task HoldingRegister_Multiple_Should_RoundTrip()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 200, 3); // 3 語
        var value = new byte[] { 0x01, 0x00, 0x02, 0x00, 0x03, 0x00 }; // little-endian: 1, 2, 3

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);

        read!.Data.Should().BeEquivalentTo(value);
    }

    [Fact]
    public async Task HoldingRegister_Should_Be_BigEndian_On_Wire()
    {
        using var sim = new ModbusSimulator();
        // シミュレータ内部は論理値。第三者クライアント向けにワイヤは big-endian で応答する。
        sim.SetHoldingRegister(1, 0, 0x1234);
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 0);
        var read = await client.ReadAsync(addr);
        read!.GetValue<ushort>().Should().Be(0x1234);
    }

    #endregion

    #region ビット空間往復

    [Fact]
    public async Task Coil_Single_Should_RoundTrip()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.Coil, 50);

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
    public async Task Coil_Multiple_Should_RoundTrip()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.Coil, 0, 10); // 10 コイル
        var packed = new byte[] { 0xFF, 0x03 }; // bit0..9 = 1

        (await client.WriteAsync(addr, packed)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.Data.Should().BeEquivalentTo(packed);
    }

    #endregion

    #region 読み取り専用 / 入力空間

    [Fact]
    public async Task InputRegister_Write_Should_Be_Rejected()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.InputRegister, 0);
        var result = await client.WriteWithResultAsync(addr, BitConverter.GetBytes((ushort)1));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ModbusExceptionCode.IllegalDataAddress);
    }

    [Fact]
    public async Task InputRegister_Read_Should_Return_Seeded_Value()
    {
        using var sim = new ModbusSimulator();
        sim.SetInputRegister(1, 10, 12345);
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.InputRegister, 10);
        var read = await client.ReadAsync(addr);
        read!.GetValue<ushort>().Should().Be(12345);
    }

    [Fact]
    public async Task DiscreteInput_Read_Should_Return_Seeded_Value()
    {
        using var sim = new ModbusSimulator();
        sim.SetDiscreteInput(1, 3, true);
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.DiscreteInput, 3);
        var read = await client.ReadAsync(addr);
        read!.GetValue<bool>().Should().BeTrue();
    }

    #endregion

    #region 例外応答 (#22 と同じ設計)

    [Fact]
    public async Task Read_Quantity_Too_Large_Should_Return_Exception_ErrorCode()
    {
        using var sim = new ModbusSimulator();
        await sim.StartAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        // 保持レジスタは 125 語まで。200 語要求 → 例外コード 0x03 (IllegalDataValue)
        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 0, 200);
        var result = await client.ReadWithResultAsync(addr);

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ModbusExceptionCode.IllegalDataValue);
    }

    #endregion

    #region マルチ Unit ID

    [Fact]
    public async Task MultiUnit_Should_Isolate_Registers()
    {
        using var sim = new ModbusSimulator();
        sim.SetHoldingRegister(1, 0, 111);
        sim.SetHoldingRegister(2, 0, 222);
        await sim.StartAsync(0);

        using var c1 = new ModbusTCPProtocol { UnitId = 1 };
        using var c2 = new ModbusTCPProtocol { UnitId = 2 };
        (await c1.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();
        (await c2.ConnectAsync("127.0.0.1", sim.TcpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 0);
        (await c1.ReadAsync(addr))!.GetValue<ushort>().Should().Be(111);
        (await c2.ReadAsync(addr))!.GetValue<ushort>().Should().Be(222);
    }

    #endregion

    #region UDP 往復

    [Fact]
    public async Task Udp_HoldingRegister_Should_RoundTrip()
    {
        using var sim = new ModbusSimulator();
        await sim.StartUdpAsync(0);
        using var client = new ModbusTCPProtocol();
        (await client.ConnectUdpAsync("127.0.0.1", sim.UdpPort)).Should().BeTrue();

        var addr = new ModbusAddress(ModbusRegisterType.HoldingRegister, 5);
        var value = BitConverter.GetBytes((ushort)4321);

        (await client.WriteAsync(addr, value)).Should().BeTrue();
        var read = await client.ReadAsync(addr);
        read!.Data.Should().BeEquivalentTo(value);
    }

    #endregion

    #region アドレス表記 (#46)

    [Theory]
    [InlineData("4x:100", ModbusRegisterType.HoldingRegister, 100)]
    [InlineData("0x:50", ModbusRegisterType.Coil, 50)]
    [InlineData("3x:200", ModbusRegisterType.InputRegister, 200)]
    [InlineData("1x:300", ModbusRegisterType.DiscreteInput, 300)]
    [InlineData("4X:7", ModbusRegisterType.HoldingRegister, 7)]
    public void ParseAddress_Prefixed_Form_Should_Work(string input, ModbusRegisterType expectedType, int expectedNumber)
    {
        var a = new ModbusTCPProtocol().ParseAddress(input).Should().BeOfType<ModbusAddress>().Subject;
        a.Register.Should().Be(expectedType);
        a.Number.Should().Be(expectedNumber);
    }

    [Theory]
    [InlineData("40001", ModbusRegisterType.HoldingRegister, 0)]
    [InlineData("40101", ModbusRegisterType.HoldingRegister, 100)]
    [InlineData("00001", ModbusRegisterType.Coil, 0)]
    [InlineData("10001", ModbusRegisterType.DiscreteInput, 0)]
    [InlineData("30001", ModbusRegisterType.InputRegister, 0)]
    public void ParseAddress_Legacy_Form_Should_Work(string input, ModbusRegisterType expectedType, int expectedNumber)
    {
        var a = new ModbusTCPProtocol().ParseAddress(input).Should().BeOfType<ModbusAddress>().Subject;
        a.Register.Should().Be(expectedType);
        a.Number.Should().Be(expectedNumber);
    }

    [Fact]
    public void ParseAddress_Invalid_Should_Throw()
    {
        var p = new ModbusTCPProtocol();
        var act = () => p.ParseAddress("not-modbus");
        act.Should().Throw<ArgumentException>();
    }

    #endregion
}
