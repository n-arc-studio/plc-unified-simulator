namespace PLCUnifiedSimulator.Core;

/// <summary>
/// PLCデバイスアドレスを表します。
/// <c>record</c> であるため値による同等性を持ち、ベンダー固有のアドレス型
/// (<see cref="ModbusAddress"/> / <see cref="S7Address"/> / <see cref="TagAddress"/>) の基底となる (#45)。
/// </summary>
public record PLCAddress
{
    /// <summary>
    /// デバイスタイプ（例: "D", "M", "X", "Y"）
    /// </summary>
    public string DeviceType { get; set; } = string.Empty;

    /// <summary>
    /// デバイスアドレス番号
    /// </summary>
    public int Address { get; set; }

    /// <summary>
    /// アクセスサイズ（ワード単位）
    /// </summary>
    public int Size { get; set; }

    /// <summary>
    /// PLCAddressクラスの新しいインスタンスを初期化します
    /// </summary>
    /// <param name="deviceType">デバイスタイプ</param>
    /// <param name="address">デバイスアドレス番号</param>
    /// <param name="size">アクセスサイズ（デフォルト: 1）</param>
    public PLCAddress(string deviceType, int address, int size = 1)
    {
        DeviceType = deviceType;
        Address = address;
        Size = size;
    }

    /// <summary>
    /// アドレスを文字列形式で返します
    /// </summary>
    /// <returns>デバイスタイプとアドレスを組み合わせた文字列（例: "D100"）</returns>
    public override string ToString()
    {
        return $"{DeviceType}{Address}";
    }
}

/// <summary>
/// PLCデータを表します
/// </summary>
public class PLCData
{
    /// <summary>
    /// PLCアドレス情報
    /// </summary>
    public PLCAddress Address { get; set; }

    /// <summary>
    /// バイナリデータ
    /// </summary>
    public byte[] Data { get; set; }

    /// <summary>
    /// マルチバイト値のバイトオーダ (#45)。既定は <see cref="Core.ByteOrder.LittleEndian"/> で従来動作を維持する。
    /// </summary>
    public ByteOrder ByteOrder { get; set; } = ByteOrder.LittleEndian;

    /// <summary>
    /// データ取得時のタイムスタンプ
    /// </summary>
    public DateTime Timestamp { get; set; }

    /// <summary>
    /// PLCDataクラスの新しいインスタンスを初期化します
    /// </summary>
    /// <param name="address">PLCアドレス情報</param>
    /// <param name="data">バイナリデータ</param>
    /// <param name="byteOrder">バイトオーダ（デフォルト: LittleEndian）</param>
    public PLCData(PLCAddress address, byte[] data, ByteOrder byteOrder = ByteOrder.LittleEndian)
    {
        Address = address;
        Data = data;
        ByteOrder = byteOrder;
        Timestamp = DateTime.Now;
    }

    /// <summary>
    /// バイナリデータを指定された型に変換して返します。
    /// <see cref="ByteOrder"/> に応じてバイトオーダを正規化してから変換します (#45)。
    /// </summary>
    /// <typeparam name="T">変換先の型（short, ushort, int, uint, long, ulong, float, double, bool）</typeparam>
    /// <returns>変換された値</returns>
    /// <exception cref="NotSupportedException">サポートされていない型が指定された場合</exception>
    /// <exception cref="ArgumentException">データサイズが不十分な場合</exception>
    public T GetValue<T>() where T : struct
    {
        // LittleEndian（既定）は従来どおり Data をそのまま使うことで挙動を完全に維持する。
        byte[] data = Data;
        if (ByteOrder != ByteOrder.LittleEndian && typeof(T) != typeof(bool))
        {
            int size = SizeOf<T>();
            data = new byte[size];
            Array.Copy(Data, 0, data, 0, size);
            ApplyByteOrder(data, ByteOrder);
        }

        return typeof(T) switch
        {
            var t when t == typeof(short) => (T)(object)BitConverter.ToInt16(data, 0),
            var t when t == typeof(ushort) => (T)(object)BitConverter.ToUInt16(data, 0),
            var t when t == typeof(int) => (T)(object)BitConverter.ToInt32(data, 0),
            var t when t == typeof(uint) => (T)(object)BitConverter.ToUInt32(data, 0),
            var t when t == typeof(long) => (T)(object)BitConverter.ToInt64(data, 0),
            var t when t == typeof(ulong) => (T)(object)BitConverter.ToUInt64(data, 0),
            var t when t == typeof(float) => (T)(object)BitConverter.ToSingle(data, 0),
            var t when t == typeof(double) => (T)(object)BitConverter.ToDouble(data, 0),
            var t when t == typeof(bool) => (T)(object)(data[0] != 0),
            _ => throw new NotSupportedException($"Type {typeof(T)} is not supported")
        };
    }

    private static int SizeOf<T>() => typeof(T) switch
    {
        var t when t == typeof(short) || t == typeof(ushort) => 2,
        var t when t == typeof(int) || t == typeof(uint) || t == typeof(float) => 4,
        var t when t == typeof(long) || t == typeof(ulong) || t == typeof(double) => 8,
        var t when t == typeof(bool) => 1,
        _ => throw new NotSupportedException($"Type {typeof(T)} is not supported"),
    };

    private static void ApplyByteOrder(byte[] bytes, ByteOrder order)
    {
        switch (order)
        {
            case ByteOrder.BigEndian:
                Array.Reverse(bytes);
                break;
            case ByteOrder.LittleEndianWordSwap:
                // 各 16bit 語内でバイト交換
                for (int i = 0; i + 1 < bytes.Length; i += 2)
                {
                    (bytes[i], bytes[i + 1]) = (bytes[i + 1], bytes[i]);
                }
                break;
            case ByteOrder.BigEndianWordSwap:
                // 16bit 語の順序を入れ替え
                int wordCount = bytes.Length / 2;
                var swapped = new byte[bytes.Length];
                for (int w = 0; w < wordCount; w++)
                {
                    swapped[(wordCount - 1 - w) * 2] = bytes[w * 2];
                    swapped[(wordCount - 1 - w) * 2 + 1] = bytes[w * 2 + 1];
                }
                Array.Copy(swapped, bytes, bytes.Length);
                break;
        }
    }
}
