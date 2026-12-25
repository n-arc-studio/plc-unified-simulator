namespace PLCUnifiedSimulator.OpcUa;

/// <summary>
/// OPC UA に公開する単一のデバイス種別（例: "D", "M"）の記述 (#47)。
/// </summary>
/// <param name="DeviceType">シミュレータのデバイスタイプ文字列（<c>PLCAddress.DeviceType</c>）。</param>
/// <param name="IsWord">ワードデバイス（true）かビットデバイス（false）か。</param>
public readonly record struct DeviceDescriptor(string DeviceType, bool IsWord);

/// <summary>
/// OPC UA のフォルダとして公開するシミュレータ（1 プロトコル相当） (#47)。
/// </summary>
/// <param name="Name">アドレス空間内のフォルダ名（例: "Mitsubishi"）。</param>
/// <param name="Simulator">バックエンドのシミュレータ。</param>
/// <param name="Devices">公開するデバイス種別の一覧。</param>
/// <param name="Range">各デバイス種別について 0 番地から何番地まで公開するか。</param>
public sealed record SimulatorDeviceSource(
    string Name,
    Core.IPLCSimulator Simulator,
    IReadOnlyList<DeviceDescriptor> Devices,
    int Range = 100);
