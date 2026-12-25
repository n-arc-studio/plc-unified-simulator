namespace PLCUnifiedSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 例外応答の例外コード (#46)。例外応答は「関数コード | 0x80」の後にこのコードが続く。
/// クライアントはこれを <see cref="Core.PLCReadResult"/> / <see cref="Core.PLCWriteResult"/> の
/// ErrorCode として呼び出し側に返す (#22 と同じ設計)。
/// </summary>
public static class ModbusExceptionCode
{
    /// <summary>01: 不正な関数コード</summary>
    public const byte IllegalFunction = 0x01;

    /// <summary>02: 不正なデータアドレス</summary>
    public const byte IllegalDataAddress = 0x02;

    /// <summary>03: 不正なデータ値</summary>
    public const byte IllegalDataValue = 0x03;

    /// <summary>04: スレーブデバイス障害</summary>
    public const byte SlaveDeviceFailure = 0x04;

    /// <summary>05: 応答保留 (Acknowledge)</summary>
    public const byte Acknowledge = 0x05;

    /// <summary>06: スレーブデバイスビジー</summary>
    public const byte SlaveDeviceBusy = 0x06;

    /// <summary>08: メモリパリティエラー</summary>
    public const byte MemoryParityError = 0x08;

    /// <summary>10: ゲートウェイ経路利用不可</summary>
    public const byte GatewayPathUnavailable = 0x0A;

    /// <summary>11: ゲートウェイ対象デバイス応答なし</summary>
    public const byte GatewayTargetFailedToRespond = 0x0B;

    /// <summary>例外コードに対応する日本語説明を返す。</summary>
    public static string GetMessage(byte code) => code switch
    {
        IllegalFunction => "不正な関数コード",
        IllegalDataAddress => "不正なデータアドレス",
        IllegalDataValue => "不正なデータ値",
        SlaveDeviceFailure => "スレーブデバイス障害",
        Acknowledge => "応答保留",
        SlaveDeviceBusy => "スレーブデバイスビジー",
        MemoryParityError => "メモリパリティエラー",
        GatewayPathUnavailable => "ゲートウェイ経路利用不可",
        GatewayTargetFailedToRespond => "ゲートウェイ対象デバイス応答なし",
        _ => $"例外コード 0x{code:X2}",
    };
}
