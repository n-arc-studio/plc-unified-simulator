using PLCUnifiedSimulator.OpcUa;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

// シミュレータ群を OPC UA サーバとして公開する起動ホスト (#47)。
// Docker / サービスとして常駐し、全プロトコルのデバイスをアドレス空間として提供する。

var port = ReadIntEnv("OPCUA_PORT", 4840);
var range = ReadIntEnv("OPCUA_RANGE", 100);
var pkiRoot = Environment.GetEnvironmentVariable("OPCUA_PKI_ROOT");

var sources = new[]
{
    new SimulatorDeviceSource(
        "Mitsubishi",
        new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1),
        new[]
        {
            new DeviceDescriptor("D", true),
            new DeviceDescriptor("W", true),
            new DeviceDescriptor("M", false),
            new DeviceDescriptor("X", false),
            new DeviceDescriptor("Y", false),
        },
        range),
    new SimulatorDeviceSource(
        "Omron",
        new OmronFINSSimulator(),
        new[]
        {
            new DeviceDescriptor("DM", true),
            new DeviceDescriptor("W", true),
            new DeviceDescriptor("HR", true),
        },
        range),
    new SimulatorDeviceSource(
        "Modbus",
        new ModbusSimulator(),
        new[]
        {
            new DeviceDescriptor("4X", true),
            new DeviceDescriptor("3X", true),
            new DeviceDescriptor("0X", false),
            new DeviceDescriptor("1X", false),
        },
        range),
    new SimulatorDeviceSource(
        "Keyence",
        new KeyenceSLMPSimulator(),
        new[]
        {
            new DeviceDescriptor("R", true),
            new DeviceDescriptor("DM", true),
            new DeviceDescriptor("X", false),
            new DeviceDescriptor("Y", false),
        },
        range),
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

var host = new OpcUaServerHost(sources, pkiRoot, port);
await host.StartAsync(cts.Token);
Console.WriteLine($"OPC UA server started. Endpoint: {host.EndpointUrl}");

try
{
    // シグナルまで待機する。
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    // 終了シグナル。
}
finally
{
    Console.WriteLine("Shutting down OPC UA server...");
    await host.DisposeAsync();
}

return;

static int ReadIntEnv(string name, int fallback)
{
    var raw = Environment.GetEnvironmentVariable(name);
    return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
}
