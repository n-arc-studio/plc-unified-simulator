using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// #45: マルチベンダーのアドレス型・プロトコル側パース・バイトオーダのテスト。
/// </summary>
public class AddressModelTests
{
    private static PLCAddress Addr() => new("D", 100);

    [Fact]
    public void PLCAddress_Should_Have_Value_Equality_As_Record()
    {
        new PLCAddress("D", 100).Should().Be(new PLCAddress("D", 100));
        new PLCAddress("D", 100).Should().NotBe(new PLCAddress("D", 101));
        new PLCAddress("D", 100).ToString().Should().Be("D100");
    }

    [Fact]
    public void ModbusAddress_HoldingRegister_Should_Render_4X()
    {
        var a = new ModbusAddress(ModbusRegisterType.HoldingRegister, 1);
        a.Register.Should().Be(ModbusRegisterType.HoldingRegister);
        a.Number.Should().Be(1);
        a.Count.Should().Be(1);
        a.DeviceType.Should().Be("4X");
        a.Address.Should().Be(1);
        a.ToString().Should().Be("4X1");
    }

    [Theory]
    [InlineData(ModbusRegisterType.Coil, "0X")]
    [InlineData(ModbusRegisterType.DiscreteInput, "1X")]
    [InlineData(ModbusRegisterType.InputRegister, "3X")]
    [InlineData(ModbusRegisterType.HoldingRegister, "4X")]
    public void ModbusAddress_Prefixes_Should_Match_Convention(ModbusRegisterType type, string prefix)
    {
        var a = new ModbusAddress(type, 42);
        a.DeviceType.Should().Be(prefix);
        a.ToString().Should().Be($"{prefix}42");
    }

    [Fact]
    public void ModbusAddress_Should_Be_A_PLCAddress()
    {
        PLCAddress plc = new ModbusAddress(ModbusRegisterType.HoldingRegister, 1);
        plc.ToString().Should().Be("4X1"); // 派生型の ToString が呼ばれる
        plc.DeviceType.Should().Be("4X");
    }

    [Fact]
    public void S7Address_DataBlock_Without_Bit_Should_Render_DbDotOffset()
    {
        var a = new S7Address(S7Area.DataBlock, 1, 0);
        a.Area.Should().Be(S7Area.DataBlock);
        a.DbNumber.Should().Be(1);
        a.Offset.Should().Be(0);
        a.BitOffset.Should().Be(-1);
        a.DeviceType.Should().Be("DB");
        a.Address.Should().Be(0);
        a.ToString().Should().Be("DB1.0");
    }

    [Fact]
    public void S7Address_With_BitOffset_Should_Render_ThirdComponent()
    {
        var a = new S7Address(S7Area.DataBlock, 1, 0, 3);
        a.BitOffset.Should().Be(3);
        a.ToString().Should().Be("DB1.0.3");
    }

    [Theory]
    [InlineData(S7Area.Input, "I")]
    [InlineData(S7Area.Output, "Q")]
    [InlineData(S7Area.Memory, "M")]
    [InlineData(S7Area.DataBlock, "DB")]
    [InlineData(S7Area.Timer, "T")]
    [InlineData(S7Area.Counter, "C")]
    public void S7Area_Prefixes_Should_Match_Convention(S7Area area, string prefix)
    {
        var a = new S7Address(area, 0, 5);
        a.DeviceType.Should().Be(prefix);
    }

    [Fact]
    public void TagAddress_Should_Use_TagPath_As_ToString()
    {
        var a = new TagAddress("Program:Controller.MyTag");
        a.TagPath.Should().Be("Program:Controller.MyTag");
        a.DeviceType.Should().Be("TAG");
        a.ToString().Should().Be("Program:Controller.MyTag");
    }

    [Fact]
    public void Mitsubishi_ParseAddress_Should_Parse_Devices()
    {
        var p = new MitsubishiMCProtocol();
        var d = p.ParseAddress("D100");
        d.DeviceType.Should().Be("D");
        d.Address.Should().Be(100);
        d.Size.Should().Be(1);
        p.ParseAddress("m0").DeviceType.Should().Be("M"); // 小文字は大文字化
        p.ParseAddress(" X16 ").Address.Should().Be(16); // トリム
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("100")]
    [InlineData("D")]
    [InlineData("")]
    public void Mitsubishi_ParseAddress_Should_Throw_On_Invalid(string bad)
    {
        var p = new MitsubishiMCProtocol();
        var act = () => p.ParseAddress(bad);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Mitsubishi_ParseAddress_Should_Throw_On_Null()
    {
        var p = new MitsubishiMCProtocol();
        var act = () => p.ParseAddress(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Omron_ParseAddress_Should_Parse_Devices()
    {
        var p = new OmronFINSProtocol();
        var dm = p.ParseAddress("DM100");
        dm.DeviceType.Should().Be("DM");
        dm.Address.Should().Be(100);
        p.ParseAddress("W0").DeviceType.Should().Be("W");
    }

    [Fact]
    public void Omron_ParseAddress_Should_Throw_On_Invalid()
    {
        var p = new OmronFINSProtocol();
        var act = () => p.ParseAddress("bad-address");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void PLCData_Default_ByteOrder_Should_Be_LittleEndian_And_Unchanged()
    {
        var data = BitConverter.GetBytes((short)0x1234);
        var plc = new PLCData(Addr(), data);
        plc.ByteOrder.Should().Be(ByteOrder.LittleEndian);
        plc.GetValue<short>().Should().Be(0x1234);
    }

    [Fact]
    public void PLCData_BigEndian_Short_Should_Be_Normalized()
    {
        var plc = new PLCData(Addr(), new byte[] { 0x12, 0x34 }, ByteOrder.BigEndian);
        plc.GetValue<short>().Should().Be(0x1234);
    }

    [Fact]
    public void PLCData_BigEndian_Int_Should_Be_Normalized()
    {
        var plc = new PLCData(Addr(), new byte[] { 0x12, 0x34, 0x56, 0x78 }, ByteOrder.BigEndian);
        plc.GetValue<int>().Should().Be(0x12345678);
    }

    [Fact]
    public void PLCData_BigEndian_Float_Should_Be_Normalized()
    {
        var be = BitConverter.GetBytes(1.0f).Reverse().ToArray();
        var plc = new PLCData(Addr(), be, ByteOrder.BigEndian);
        plc.GetValue<float>().Should().Be(1.0f);
    }

    [Fact]
    public void PLCData_LittleEndianWordSwap_Int_Should_Be_Normalized()
    {
        var plc = new PLCData(Addr(), new byte[] { 0x56, 0x78, 0x12, 0x34 }, ByteOrder.LittleEndianWordSwap);
        plc.GetValue<int>().Should().Be(0x12345678);
    }

    [Fact]
    public void PLCData_BigEndianWordSwap_Int_Should_Be_Normalized()
    {
        var plc = new PLCData(Addr(), new byte[] { 0x34, 0x12, 0x78, 0x56 }, ByteOrder.BigEndianWordSwap);
        plc.GetValue<int>().Should().Be(0x12345678);
    }
}
