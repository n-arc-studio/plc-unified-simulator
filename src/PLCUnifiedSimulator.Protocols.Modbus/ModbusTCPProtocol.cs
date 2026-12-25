using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;

namespace PLCUnifiedSimulator.Protocols.Modbus;

/// <summary>
/// Modbus TCP クライアント (#46)。ステートレスな MBAP(7 バイト) + PDU フレームで
/// 関数コード 0x01/0x02/0x03/0x04/0x05/0x06/0x0F/0x10 を扱う。
/// 例外応答（関数コード | 0x80 + 例外コード 01〜11）は #22 と同じ
/// <see cref="PLCReadResult"/> / <see cref="PLCWriteResult"/> の ErrorCode として呼び出し側に返す。
/// </summary>
/// <remarks>
/// ワードレジスタはワイヤ上ビッグエンディアンだが、呼び出し側の <see cref="PLCData"/> は
/// 既定リトルエンディアン（<see cref="ByteOrder.LittleEndian"/>）で扱うため、
/// 送信時に little→big、受信時に big→little へ変換する。これにより
/// <c>BitConverter.GetBytes</c> で書いた値がそのまま読み戻せる。
/// </remarks>
public class ModbusTCPProtocol : PLCProtocolBase
{
    /// <summary>Modbus の既定ポート番号</summary>
    public const int ModbusDefaultPort = 502;

    // 関数コード
    private const byte FuncReadCoils = 0x01;
    private const byte FuncReadDiscreteInputs = 0x02;
    private const byte FuncReadHoldingRegisters = 0x03;
    private const byte FuncReadInputRegisters = 0x04;
    private const byte FuncWriteSingleCoil = 0x05;
    private const byte FuncWriteSingleRegister = 0x06;
    private const byte FuncWriteMultipleCoils = 0x0F;
    private const byte FuncWriteMultipleRegisters = 0x10;

    /// <summary>MBAP ヘッダ長（トランザクションID2 + プロトコルID2 + 長さ2 + UnitID1）</summary>
    private const int MbapLength = 7;

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private readonly object _lockObject = new();
    private ushort _transactionId;

    /// <summary>スレーブ（Unit）ID。既定 1。マルチスレーブ対応 (#46)。</summary>
    public byte UnitId { get; set; } = 1;

    public override string ProtocolName => "Modbus TCP";
    public override int DefaultPort => ModbusDefaultPort;

    public ModbusTCPProtocol(ILogger? logger = null)
        : base(logger ?? NullLogger<ModbusTCPProtocol>.Instance)
    {
    }

    public override async Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Modbus TCP 接続を開始します: {IPAddress}:{Port}", ipAddress, port);
            _tcpClient = new TcpClient();
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            await _tcpClient.ConnectAsync(ipAddress, port, timeoutCts.Token);
            _stream = _tcpClient.GetStream();
            _isConnected = true;
            _logger.LogInformation("Modbus TCP 接続に成功しました: {IPAddress}:{Port}", ipAddress, port);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus TCP 接続に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Modbus UDP 接続を設定します: {IPAddress}:{Port}", ipAddress, port);
            _udpClient = new UdpClient();
            _udpClient.Connect(ipAddress, port);
            _isConnected = true;
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus UDP 接続設定に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task DisconnectAsync()
    {
        lock (_lockObject)
        {
            _isConnected = false;
            _stream?.Dispose();
            _stream = null;
            _tcpClient?.Dispose();
            _tcpClient = null;
            _udpClient?.Dispose();
            _udpClient = null;
        }

        await Task.CompletedTask;
    }

    #region アドレス解析 (#45/#46)

    private static readonly Regex PrefixedRegex = new(@"^([0134])\s*[xX]\s*:?\s*(\d+)$", RegexOptions.Compiled);
    private static readonly Regex LegacyRegex = new(@"^\d{4,5}$", RegexOptions.Compiled);

    /// <summary>
    /// Modbus アドレス文字列を <see cref="ModbusAddress"/> に変換します (#46)。
    /// <c>4x:100</c> / <c>0x:50</c> / <c>3x:200</c> / <c>1x:300</c> 形式と、
    /// 従来の 5 桁形式（<c>40001</c>=保持レジスタ1, <c>00001</c>=コイル1, <c>10001</c>=ディスクリート入力1,
    /// <c>30001</c>=入力レジスタ1）の双方を受け付ける。
    /// </summary>
    /// <param name="addressString">アドレス文字列</param>
    /// <returns>解析された <see cref="ModbusAddress"/></returns>
    /// <exception cref="ArgumentException">アドレス形式が不正な場合</exception>
    public override PLCAddress ParseAddress(string addressString)
    {
        ArgumentNullException.ThrowIfNull(addressString);
        var s = addressString.Trim();

        var prefixed = PrefixedRegex.Match(s);
        if (prefixed.Success)
        {
            var register = DigitToRegister(prefixed.Groups[1].Value);
            var number = int.Parse(prefixed.Groups[2].Value, CultureInfo.InvariantCulture);
            return new ModbusAddress(register, number);
        }

        if (LegacyRegex.IsMatch(s))
        {
            var value = int.Parse(s, CultureInfo.InvariantCulture);
            return LegacyToAddress(value);
        }

        throw new ArgumentException($"Modbus アドレス形式が不正です: '{addressString}'（例: 4x:100, 0x:50, 40001）", nameof(addressString));
    }

    private static ModbusRegisterType DigitToRegister(string digit) => digit switch
    {
        "0" => ModbusRegisterType.Coil,
        "1" => ModbusRegisterType.DiscreteInput,
        "3" => ModbusRegisterType.InputRegister,
        "4" => ModbusRegisterType.HoldingRegister,
        _ => throw new ArgumentException($"未知の Modbus レジスタ種別です: '{digit}'"),
    };

    // 従来の 5 桁表記（1 起点）を 0 起点の ModbusAddress へ変換する。
    private static ModbusAddress LegacyToAddress(int value)
    {
        switch (value)
        {
            case >= 1 and <= 9999:
                return new ModbusAddress(ModbusRegisterType.Coil, value - 1);
            case >= 10001 and <= 19999:
                return new ModbusAddress(ModbusRegisterType.DiscreteInput, value - 10001);
            case >= 30001 and <= 39999:
                return new ModbusAddress(ModbusRegisterType.InputRegister, value - 30001);
            case >= 40001 and <= 49999:
                return new ModbusAddress(ModbusRegisterType.HoldingRegister, value - 40001);
            default:
                throw new ArgumentException($"Modbus 5 桁アドレスが範囲外です: {value}");
        }
    }

    #endregion

    #region 読み取り

    public override async Task<PLCData?> ReadAsync(PLCAddress address, CancellationToken cancellationToken = default)
    {
        var result = await ReadWithResultAsync(address, cancellationToken);
        return result.Success ? new PLCData(address, result.Data ?? Array.Empty<byte>()) : null;
    }

    public override async Task<PLCReadResult> ReadWithResultAsync(PLCAddress address, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            return PLCReadResult.CommunicationFailure("接続されていません");
        }

        var (space, start, count) = Resolve(address);
        var function = space switch
        {
            ModbusRegisterType.Coil => FuncReadCoils,
            ModbusRegisterType.DiscreteInput => FuncReadDiscreteInputs,
            ModbusRegisterType.HoldingRegister => FuncReadHoldingRegisters,
            ModbusRegisterType.InputRegister => FuncReadInputRegisters,
            _ => (byte)0,
        };

        // PDU: 関数 + 開始アドレス(2) + 点数(2)
        var pdu = new byte[5];
        pdu[0] = function;
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(1, 2), (ushort)start);
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(3, 2), (ushort)count);

        try
        {
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var responsePdu = await SendRequestAsync(pdu, timeoutCts.Token);

            if (IsException(responsePdu, out var exceptionCode))
            {
                _logger.LogWarning("Modbus 例外応答: 関数 0x{Function:X2} - 例外コード 0x{Code:X2}", function, exceptionCode);
                return PLCReadResult.Error(exceptionCode);
            }

            // 正常応答 PDU: 関数 + バイト数 + データ
            if (responsePdu.Length < 2)
            {
                return PLCReadResult.CommunicationFailure("無効な応答を受信しました");
            }

            var byteCount = responsePdu[1];
            if (responsePdu.Length < 2 + byteCount)
            {
                return PLCReadResult.CommunicationFailure("応答データ長が不足しています");
            }

            var wire = responsePdu.AsSpan(2, byteCount).ToArray();
            var data = IsWordSpace(space) ? BigEndianWordsToLittle(wire) : wire;
            return PLCReadResult.Ok(data);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PLCReadResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            return PLCReadResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus 読み取り中にエラーが発生しました: {Address}", address);
            return PLCReadResult.CommunicationFailure($"読み取り中にエラーが発生しました: {ex.Message}");
        }
    }

    #endregion

    #region 書き込み

    public override async Task<bool> WriteAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        var result = await WriteWithResultAsync(address, data, cancellationToken);
        return result.Success;
    }

    public override async Task<PLCWriteResult> WriteWithResultAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            return PLCWriteResult.CommunicationFailure("接続されていません");
        }

        var (space, start, count) = Resolve(address);

        // 読み取り専用スペースへの書き込みを拒否 (#46: Input/DiscreteInput は読取専用を強制)
        if (space is ModbusRegisterType.InputRegister or ModbusRegisterType.DiscreteInput)
        {
            _logger.LogWarning("読み取り専用スペース {Space} への書き込みを拒否しました", space);
            return PLCWriteResult.Error(ModbusExceptionCode.IllegalDataAddress);
        }

        byte[] pdu;
        try
        {
            pdu = space switch
            {
                ModbusRegisterType.Coil => BuildCoilWritePdu(start, count, data),
                ModbusRegisterType.HoldingRegister => BuildRegisterWritePdu(start, data),
                _ => throw new NotSupportedException($"書き込み未対応のレジスタ種別です: {space}"),
            };
        }
        catch (ArgumentException ex)
        {
            return PLCWriteResult.CommunicationFailure(ex.Message);
        }

        try
        {
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var responsePdu = await SendRequestAsync(pdu, timeoutCts.Token);

            if (IsException(responsePdu, out var exceptionCode))
            {
                _logger.LogWarning("Modbus 例外応答（書き込み）: 例外コード 0x{Code:X2}", exceptionCode);
                return PLCWriteResult.Error(exceptionCode);
            }

            return PLCWriteResult.Ok();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PLCWriteResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            return PLCWriteResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus 書き込み中にエラーが発生しました: {Address}", address);
            return PLCWriteResult.CommunicationFailure($"書き込み中にエラーが発生しました: {ex.Message}");
        }
    }

    // 単一コイル (0x05) / 複数コイル (0x0F) を選択して PDU を組み立てる。
    private static byte[] BuildCoilWritePdu(int start, int count, byte[] data)
    {
        if (count <= 1)
        {
            var value = (data.Length > 0 && data[0] != 0) ? (ushort)0xFF00 : (ushort)0x0000;
            var single = new byte[5];
            single[0] = FuncWriteSingleCoil;
            BinaryPrimitives.WriteUInt16BigEndian(single.AsSpan(1, 2), (ushort)start);
            BinaryPrimitives.WriteUInt16BigEndian(single.AsSpan(3, 2), value);
            return single;
        }

        // 複数コイル: data は packed ビット（bit i = coil i）とみなす。
        var byteCount = (count + 7) / 8;
        var pdu = new byte[6 + byteCount];
        pdu[0] = FuncWriteMultipleCoils;
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(1, 2), (ushort)start);
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(3, 2), (ushort)count);
        pdu[5] = (byte)byteCount;
        Array.Copy(data, 0, pdu, 6, Math.Min(byteCount, data.Length));
        return pdu;
    }

    // 単一レジスタ (0x06) / 複数レジスタ (0x10) を選択して PDU を組み立てる。
    // 呼び出し側の data は little-endian ワード配列。ワイヤへ big-endian に変換する。
    private static byte[] BuildRegisterWritePdu(int start, byte[] data)
    {
        if (data.Length % 2 != 0)
        {
            throw new ArgumentException("ワードレジスタへの書き込みデータは 2 バイト単位である必要があります");
        }

        var wordCount = data.Length / 2;
        if (wordCount == 1)
        {
            var value = BitConverter.ToUInt16(data, 0); // little-endian として解釈
            var single = new byte[5];
            single[0] = FuncWriteSingleRegister;
            BinaryPrimitives.WriteUInt16BigEndian(single.AsSpan(1, 2), (ushort)start);
            BinaryPrimitives.WriteUInt16BigEndian(single.AsSpan(3, 2), value);
            return single;
        }

        var byteCount = data.Length;
        var pdu = new byte[6 + byteCount];
        pdu[0] = FuncWriteMultipleRegisters;
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(1, 2), (ushort)start);
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(3, 2), (ushort)wordCount);
        pdu[5] = (byte)byteCount;

        // little-endian ワードを big-endian ワードへ変換して格納
        for (int w = 0; w < wordCount; w++)
        {
            var value = BitConverter.ToUInt16(data, w * 2);
            BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(6 + w * 2, 2), value);
        }

        return pdu;
    }

    #endregion

    #region フレーム送受信

    // MBAP ヘッダを付与して送信し、応答から PDU を取り出して返す。
    private async Task<byte[]> SendRequestAsync(byte[] pdu, CancellationToken cancellationToken)
    {
        ushort txId;
        lock (_lockObject)
        {
            txId = _transactionId;
            _transactionId = (ushort)(_transactionId + 1);
        }

        var request = BuildFrame(txId, UnitId, pdu);

        if (_stream != null)
        {
            await _stream.WriteAsync(request, cancellationToken);
            var response = await ReadModbusTcpFrameAsync(_stream, cancellationToken);
            return response == null ? Array.Empty<byte>() : ExtractPdu(response);
        }

        if (_udpClient != null)
        {
            await _udpClient.SendAsync(request, cancellationToken);
            var result = await _udpClient.ReceiveAsync(cancellationToken);
            return ExtractPdu(result.Buffer);
        }

        throw new InvalidOperationException("通信チャネルが初期化されていません");
    }

    private static byte[] BuildFrame(ushort transactionId, byte unitId, byte[] pdu)
    {
        var frame = new byte[MbapLength + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(0, 2), transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2, 2), 0); // プロトコル ID = 0 (Modbus)
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4, 2), (ushort)(pdu.Length + 1)); // UnitID + PDU
        frame[6] = unitId;
        Array.Copy(pdu, 0, frame, MbapLength, pdu.Length);
        return frame;
    }

    private static byte[] ExtractPdu(byte[] frame)
    {
        if (frame.Length <= MbapLength)
        {
            return Array.Empty<byte>();
        }

        return frame.AsSpan(MbapLength).ToArray();
    }

    // TCP ストリームから MBAP の長さフィールドを使って 1 フレーム分を揃えて読む (#24 と同趣旨)。
    private static async Task<byte[]?> ReadModbusTcpFrameAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var header = new byte[MbapLength];
        var read = await ReadExactlyOrPartialAsync(stream, header, cancellationToken);
        if (read == 0)
        {
            return null; // 接続クローズ
        }

        if (read < MbapLength)
        {
            return header.AsSpan(0, read).ToArray();
        }

        // length フィールドは UnitID を含む。ヘッダで既読の UnitID(1) を引いて PDU 分だけ読む
        var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4, 2));
        var pduLength = Math.Max(0, length - 1);
        if (pduLength == 0)
        {
            return header;
        }

        var payload = new byte[pduLength];
        var payloadRead = await ReadExactlyOrPartialAsync(stream, payload, cancellationToken);
        var frame = new byte[MbapLength + payloadRead];
        Array.Copy(header, frame, MbapLength);
        Array.Copy(payload, 0, frame, MbapLength, payloadRead);
        return frame;
    }

    private static async Task<int> ReadExactlyOrPartialAsync(NetworkStream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken);
            if (n == 0)
            {
                break; // EOF
            }

            total += n;
        }

        return total;
    }

    #endregion

    #region ヘルパ

    private static bool IsException(byte[] pdu, out byte exceptionCode)
    {
        exceptionCode = 0;
        if (pdu.Length >= 2 && (pdu[0] & 0x80) != 0)
        {
            exceptionCode = pdu[1];
            return true;
        }

        return false;
    }

    private static (ModbusRegisterType Space, int Start, int Count) Resolve(PLCAddress address)
    {
        var space = address switch
        {
            ModbusAddress m => m.Register,
            _ => SpaceFromDeviceType(address.DeviceType),
        };
        var count = Math.Max(1, address.Size);
        return (space, address.Address, count);
    }

    private static ModbusRegisterType SpaceFromDeviceType(string deviceType) => deviceType.ToUpperInvariant() switch
    {
        "0X" => ModbusRegisterType.Coil,
        "1X" => ModbusRegisterType.DiscreteInput,
        "3X" => ModbusRegisterType.InputRegister,
        "4X" => ModbusRegisterType.HoldingRegister,
        _ => throw new ArgumentException($"Modbus で未対応のデバイスタイプです: '{deviceType}'"),
    };

    private static bool IsWordSpace(ModbusRegisterType space)
        => space is ModbusRegisterType.HoldingRegister or ModbusRegisterType.InputRegister;

    // ワイヤ上の big-endian ワード配列を、呼び出し側既定の little-endian ワード配列へ変換する。
    private static byte[] BigEndianWordsToLittle(byte[] wire)
    {
        var result = new byte[wire.Length];
        for (int w = 0; w + 1 < wire.Length; w += 2)
        {
            var value = BinaryPrimitives.ReadUInt16BigEndian(wire.AsSpan(w, 2));
            result[w] = (byte)(value & 0xFF);
            result[w + 1] = (byte)(value >> 8);
        }

        return result;
    }

    #endregion
}
