using Opc.Ua;
using Opc.Ua.Server;

namespace PLCUnifiedSimulator.OpcUa;

/// <summary>
/// シミュレータデバイスを OPC UA のアドレス空間ノードとして公開するノードマネージャ (#47)。
/// 各 <see cref="SimulatorDeviceSource"/> ごとにフォルダを作成し、その配下に
/// デバイスアドレス分の <see cref="BaseDataVariableState"/> を生成する。
/// 読み書きは <see cref="BaseVariableState.OnReadValue"/> / <see cref="BaseVariableState.OnWriteValue"/>
/// 経由でコアの <see cref="Core.IPLCSimulator"/> に橋渡しする。
/// </summary>
public sealed class DeviceNodeManager : CustomNodeManager2
{
    /// <summary>このノードマネージャが使用する名前空間 URI。</summary>
    public const string NamespaceUri = "urn:plc-unified-simulator:devices";

    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;

    public DeviceNodeManager(
        IServerInternal server,
        ApplicationConfiguration configuration,
        IReadOnlyList<SimulatorDeviceSource> sources)
        : base(server, configuration, NamespaceUri)
    {
        _sources = sources;
    }

    /// <inheritdoc/>
    public override void CreateAddressSpace(IDictionary<NodeId, IList<IReference>> externalReferences)
    {
        lock (Lock)
        {
            if (!externalReferences.TryGetValue(ObjectIds.ObjectsFolder, out var references))
            {
                externalReferences[ObjectIds.ObjectsFolder] = references = new List<IReference>();
            }

            foreach (var source in _sources)
            {
                var folder = CreateFolder(source.Name);
                references.Add(new NodeStateReference(ReferenceTypes.Organizes, false, folder.NodeId));
                AddPredefinedNode(SystemContext, folder);

                foreach (var device in source.Devices)
                {
                    for (var i = 0; i < source.Range; i++)
                    {
                        AddDeviceVariable(folder, source, device, i);
                    }
                }
            }
        }
    }

    private FolderState CreateFolder(string name)
    {
        var ns = (ushort)NamespaceIndex;
        return new FolderState(null)
        {
            SymbolicName = name,
            NodeId = new NodeId(name, ns),
            BrowseName = new QualifiedName(name, ns),
            DisplayName = new LocalizedText(name),
        };
    }

    private void AddDeviceVariable(
        FolderState parent,
        SimulatorDeviceSource source,
        DeviceDescriptor device,
        int address)
    {
        var ns = (ushort)NamespaceIndex;
        var nodeName = $"{device.DeviceType}{address}";
        var variable = new BaseDataVariableState(parent)
        {
            SymbolicName = nodeName,
            NodeId = new NodeId(nodeName, ns),
            BrowseName = new QualifiedName(nodeName, ns),
            DisplayName = new LocalizedText(nodeName),
            DataType = device.IsWord ? DataTypeIds.UInt16 : DataTypeIds.Boolean,
            ValueRank = -1,
            AccessLevel = AccessLevels.CurrentReadOrWrite,
            UserAccessLevel = AccessLevels.CurrentReadOrWrite,
            Value = device.IsWord ? (object)(ushort)0 : false,
        };

        var plcAddress = new Core.PLCAddress(device.DeviceType, address, 1);
        variable.OnReadValue = (
            ISystemContext ctx,
            NodeState node,
            NumericRange indexRange,
            QualifiedName dataEncoding,
            ref object value,
            ref StatusCode statusCode,
            ref DateTime timestamp) =>
        {
            value = ReadDeviceValue(source.Simulator, plcAddress, device.IsWord);
            return ServiceResult.Good;
        };
        variable.OnWriteValue = (
            ISystemContext ctx,
            NodeState node,
            NumericRange indexRange,
            QualifiedName dataEncoding,
            ref object value,
            ref StatusCode statusCode,
            ref DateTime timestamp) =>
        {
            WriteDeviceValue(source.Simulator, plcAddress, device.IsWord, value);
            return ServiceResult.Good;
        };

        AddPredefinedNode(SystemContext, variable);
    }

    private static object ReadDeviceValue(Core.IPLCSimulator simulator, Core.PLCAddress address, bool isWord)
    {
        var bytes = simulator.GetDeviceValue(address);
        if (isWord)
        {
            if (bytes == null || bytes.Length < 2)
            {
                return (ushort)0;
            }

            return BitConverter.ToUInt16(bytes, 0);
        }

        return bytes != null && bytes.Length > 0 && bytes[0] != 0;
    }

    private static void WriteDeviceValue(Core.IPLCSimulator simulator, Core.PLCAddress address, bool isWord, object value)
    {
        if (isWord)
        {
            var word = Convert.ToUInt16(value);
            simulator.SetDeviceValue(address, BitConverter.GetBytes(word));
        }
        else
        {
            var bit = value is bool b && b;
            simulator.SetDeviceValue(address, new byte[] { (byte)(bit ? 1 : 0), 0x00 });
        }
    }
}
