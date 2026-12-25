using System.Text.Json;
using FluentAssertions;
using PLCUnifiedSimulator.Console;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// 非対話 CLI クライアントコマンド (read / write / list-devices / status) の統合テスト (#32)。
/// インプロセスで起動したシミュレータへ実際に TCP 接続し、読み書き・終了コード・JSON 出力を検証する。
/// </summary>
public class CliClientTests
{
    private static string PortArg(int port) => port.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task WriteThenRead_RoundTrips_AndReturnsSuccess()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0); // ポート 0 → OS が空きポートを割り当て（競合回避）
        var port = simulator.TcpPort;

        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var writeCode = await CliClient.RunAsync(
            "write",
            new[] { "--protocol", "mitsubishi", "--address", "D100", "--value", "1234", "--port", PortArg(port) },
            stdout, stderr);
        writeCode.Should().Be(CliClient.ExitSuccess, "書き込みは成功するはず");

        var readCode = await CliClient.RunAsync(
            "read",
            new[] { "--protocol", "mitsubishi", "--address", "D100", "--port", PortArg(port) },
            stdout, stderr);
        readCode.Should().Be(CliClient.ExitSuccess, "読み取りは成功するはず");

        stdout.ToString().Should().Contain("1234", "読み取り結果に書き込んだ値が含まれるはず");

        await simulator.StopAsync();
    }

    [Fact]
    public async Task Read_WithJson_ReturnsParsableValue()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var stdout = new StringWriter();
        var stderr = new StringWriter();

        await CliClient.RunAsync(
            "write",
            new[] { "--protocol", "mitsubishi", "--address", "D200", "--value", "4321", "--port", PortArg(port) },
            stdout, stderr);

        // read の出力だけを検証するため、書き込み出力とは分離したストリームを使う。
        var readOut = new StringWriter();
        var readCode = await CliClient.RunAsync(
            "read",
            new[] { "--protocol", "mitsubishi", "--address", "D200", "--json", "--port", PortArg(port) },
            readOut, stderr);
        readCode.Should().Be(CliClient.ExitSuccess);

        using var doc = JsonDocument.Parse(readOut.ToString());
        var root = doc.RootElement;
        root.GetProperty("success").GetBoolean().Should().BeTrue();
        root.GetProperty("command").GetString().Should().Be("read");
        root.GetProperty("value").GetInt32().Should().Be(4321);

        await simulator.StopAsync();
    }

    [Fact]
    public async Task Read_AgainstClosedPort_ReturnsFailure()
    {
        // シミュレータを一時的に起動してポートを確保し、停止後にそのポートへ接続して失敗を確認する。
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var deadPort = simulator.TcpPort;
        await simulator.StopAsync();
        simulator.Dispose();

        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync(
            "read",
            new[] { "--protocol", "mitsubishi", "--address", "D100", "--port", PortArg(deadPort) },
            stdout, stderr);

        code.Should().Be(CliClient.ExitFailure, "接続できない場合は失敗 (1) を返すはず");
    }

    [Fact]
    public async Task Read_MissingAddress_ReturnsError()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync("read", new[] { "--protocol", "mitsubishi" }, stdout, stderr);

        code.Should().Be(CliClient.ExitError, "--address 欠落は引数エラー (2) を返すはず");
        stderr.ToString().Should().Contain("--address");
    }

    [Fact]
    public async Task Write_MissingValue_ReturnsError()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync(
            "write",
            new[] { "--protocol", "mitsubishi", "--address", "D100" },
            stdout, stderr);

        code.Should().Be(CliClient.ExitError, "--value 欠落は引数エラー (2) を返すはず");
    }

    [Fact]
    public async Task Read_InvalidAddressFormat_ReturnsError()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync(
            "read",
            new[] { "--protocol", "mitsubishi", "--address", "not-an-address", "--port", "9" },
            stdout, stderr);

        code.Should().Be(CliClient.ExitError, "不正なアドレス書式は引数エラー (2) を返すはず");
    }

    [Fact]
    public async Task ListDevices_Mitsubishi_ListsWordDeviceD()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync(
            "list-devices",
            new[] { "--protocol", "mitsubishi", "--series", "QJ71E71_Binary_Station1" },
            stdout, stderr);

        code.Should().Be(CliClient.ExitSuccess);
        stdout.ToString().Should().Contain("D", "ワードデバイス D が一覧に含まれるはず");
    }

    [Fact]
    public async Task ListDevices_Omron_ReturnsSuccess()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync("list-devices", new[] { "--protocol", "omron" }, stdout, stderr);

        code.Should().Be(CliClient.ExitSuccess);
        stdout.ToString().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Status_RunningSimulator_ReturnsSuccess()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync("status", new[] { "--port", PortArg(port) }, stdout, stderr);
        code.Should().Be(CliClient.ExitSuccess, "起動中のポートは status 成功 (0) を返すはず");

        await simulator.StopAsync();
    }

    [Fact]
    public async Task Status_ClosedPort_ReturnsFailure()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var deadPort = simulator.TcpPort;
        await simulator.StopAsync();
        simulator.Dispose();

        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = await CliClient.RunAsync("status", new[] { "--port", PortArg(deadPort) }, stdout, stderr);
        code.Should().Be(CliClient.ExitFailure, "閉じたポートは status 失敗 (1) を返すはず");
    }
}
