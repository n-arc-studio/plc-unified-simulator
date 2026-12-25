namespace PLCUnifiedSimulator.Core;

/// <summary>
/// Modbus レジスタ種別 (#45)。
/// Modbus ではレジスタ種別をアドレスの数値範囲で暗黙的に表現する慣習があるが、
/// ここでは型として明示する。
/// </summary>
public enum ModbusRegisterType
{
    /// <summary>コイル (0x系・読取/書込・1ビット)</summary>
    Coil,

    /// <summary>ディスクリート入力 (1x系・読取専用・1ビット)</summary>
    DiscreteInput,

    /// <summary>保持レジスタ (4x系・読取/書込・16ビット)</summary>
    HoldingRegister,

    /// <summary>入力レジスタ (3x系・読取専用・16ビット)</summary>
    InputRegister,
}

/// <summary>
/// Siemens S7 メモリエリア (#45)。
/// </summary>
public enum S7Area
{
    /// <summary>デジタル入力 (I)</summary>
    Input,

    /// <summary>デジタル出力 (Q)</summary>
    Output,

    /// <summary>メモリフラグ (M)</summary>
    Memory,

    /// <summary>データブロック (DB)</summary>
    DataBlock,

    /// <summary>タイマー (T)</summary>
    Timer,

    /// <summary>カウンタ (C)</summary>
    Counter,
}

/// <summary>
/// マルチバイト値のバイトオーダ (#45)。
/// PLC やプロトコルによって 16/32bit 値の並ばせ方が異なるため、データモデルで表現する。
/// </summary>
public enum ByteOrder
{
    /// <summary>リトルエンディアン（x86 既定・三菱 MC 等）</summary>
    LittleEndian,

    /// <summary>ビッグエンディアン（ネットワークバイトオーダ・S7 等）</summary>
    BigEndian,

    /// <summary>各 16bit 語内でバイト交換（一部の Modbus 機器）</summary>
    LittleEndianWordSwap,

    /// <summary>語順を入れ替えたビッグエンディアン（一部の Modbus 機器）</summary>
    BigEndianWordSwap,
}

/// <summary>
/// Modbus 系のアドレス (#45)。レジスタ種別を型で表現する。
/// <see cref="PLCAddress"/> を継承するため、既存の <see cref="IPLCProtocol"/> の
/// <see cref="PLCAddress"/> を受ける API をそのまま利用できる。
/// </summary>
/// <param name="Register">レジスタ種別</param>
/// <param name="Number">レジスタ番号（0 起点）</param>
/// <param name="Count">アクセス個数</param>
public sealed record ModbusAddress(ModbusRegisterType Register, int Number, int Count = 1)
    : PLCAddress(ToPrefix(Register), Number, Count)
{
    /// <summary>
    /// Modbus 慣習の文字列表現（例: 保持レジスタ 1 → "4X1"）。
    /// </summary>
    public override string ToString() => $"{ToPrefix(Register)}{Number}";

    private static string ToPrefix(ModbusRegisterType register) => register switch
    {
        ModbusRegisterType.Coil => "0X",
        ModbusRegisterType.DiscreteInput => "1X",
        ModbusRegisterType.HoldingRegister => "4X",
        ModbusRegisterType.InputRegister => "3X",
        _ => throw new ArgumentOutOfRangeException(nameof(register)),
    };
}

/// <summary>
/// Siemens S7 系のアドレス (#45)。エリア・DB番号・オフセット・ビットオフセットを型で表現する。
/// </summary>
/// <param name="Area">メモリエリア</param>
/// <param name="DbNumber">DB番号（DB 以外では 0）</param>
/// <param name="Offset">バイトオフセット</param>
/// <param name="BitOffset">ビットオフセット（0〜7）。ビット単位でない場合は -1</param>
/// <param name="Size">アクセスサイズ（ワード単位）</param>
public sealed record S7Address(S7Area Area, int DbNumber, int Offset, int BitOffset = -1, int Size = 1)
    : PLCAddress(ToPrefix(Area), Offset, Size)
{
    /// <summary>
    /// S7 慣習の文字列表現（例: DB1.0 → "DB1.0"、DB1.0.3 → "DB1.0.3"）。
    /// </summary>
    public override string ToString() => BitOffset >= 0
        ? $"{ToPrefix(Area)}{DbNumber}.{Offset}.{BitOffset}"
        : $"{ToPrefix(Area)}{DbNumber}.{Offset}";

    private static string ToPrefix(S7Area area) => area switch
    {
        S7Area.Input => "I",
        S7Area.Output => "Q",
        S7Area.Memory => "M",
        S7Area.DataBlock => "DB",
        S7Area.Timer => "T",
        S7Area.Counter => "C",
        _ => throw new ArgumentOutOfRangeException(nameof(area)),
    };
}

/// <summary>
/// Rockwell CIP 等のタグ名ベースのアドレス (#45)。数値アドレスを持たない。
/// </summary>
/// <param name="TagPath">タグパス（例: "Program:Controller.TagName"）</param>
public sealed record TagAddress(string TagPath) : PLCAddress("TAG", 0, 1)
{
    /// <summary>
    /// タグパスそのものを返す。
    /// </summary>
    public override string ToString() => TagPath;
}
