using Opc.Ua;
using Opc.Ua.Server;

namespace PLCUnifiedSimulator.OpcUa;

/// <summary>
/// シミュレータデバイスを公開する OPC UA サーバ (#47)。
/// <see cref="OpcUaServerHost"/> によって起動・停止される。
/// </summary>
public sealed class OpcUaSimulatorServer : StandardServer
{
    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;

    public OpcUaSimulatorServer(IReadOnlyList<SimulatorDeviceSource> sources)
    {
        _sources = sources;
    }

    /// <inheritdoc/>
    protected override MasterNodeManager CreateMasterNodeManager(
        IServerInternal server,
        ApplicationConfiguration configuration)
    {
        return new MasterNodeManager(
            server,
            configuration,
            null,
            new DeviceNodeManager(server, configuration, _sources));
    }
}
