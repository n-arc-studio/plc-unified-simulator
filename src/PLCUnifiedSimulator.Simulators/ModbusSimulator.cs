using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Modbus;

namespace PLCUnifiedSimulator.Simulators;

/// <summary>
/// Modbus TCP サーバ（シミュレータ）(#46)。
/// 4 つのレジスタ空間（Coil / Discrete Input / Holding / Input）をスレーブ（Unit）ID ごとに保持し、
/// 関数コード 0x01/0x02/0x03/0x04/0x05/0x06/0x0F/0x10 を処理する。
/// Holding のみ書き込み可、Input / Discrete Input は読み取り専用（Modbus に書き込み関数が無いことで強制）。
/// 例外は「関数コード | 0x80 + 例外コード」で返す (#22 と同じ設計)。
/// </summary>
public class ModbusSimulator : PLCSimulatorBase
{
    private readonly ModbusTCPProtocol _protocol;
    private readonly ConcurrentDictionary<byte, ModbusRegisterBank> _banks = new();

    /// <summary>
    /// <see cref="SetDeviceValue(PLCAddress, byte[])"/> / <see cref="GetDeviceValue(PLCAddress)"/> が
    /// アクセスする既定のスレーブ ID (#46)。既定 1。
    /// </summary>
    public byte DefaultUnitId { get; set; } = 1;

    public override IPLCProtocol Protocol => _protocol;

    public ModbusSimulator(ILogger? logger = null)
        : base(logger)
    {
        _protocol = new ModbusTCPProtocol(logger);
    }

    #region レジスタ空間の操作（テスト／シード用）

    /// <summary>指定スレーブの保持レジスタを設定する (#46)。</summary>
    public void SetHoldingRegister(byte unitId, int offset, ushort value)
        => Bank(unitId).HoldingRegisters[offset] = value;

    /// <summary>指定スレーブの入力レジスタを設定する（読取専用空間へのシード用）(#46)。</summary>
    public void SetInputRegister(byte unitId, int offset, ushort value)
        => Bank(unitId).InputRegisters[offset] = value;

    /// <summary>指定スレーブのコイルを設定する (#46)。</summary>
    public void SetCoil(byte unitId, int offset, bool value)
        => Bank(unitId).Coils[offset] = value;

    /// <summary>指定スレーブのディスクリート入力を設定する（読取専用空間へのシード用）(#46)。</summary>
    public void SetDiscreteInput(byte unitId, int offset, bool value)
        => Bank(unitId).DiscreteInputs[offset] = value;

    private ModbusRegisterBank Bank(byte unitId) => _banks.GetOrAdd(unitId, _ => new ModbusRegisterBank());

    /// <summary>
    /// デバイス値を設定する。入力は little-endian ワード（<see cref="PLCData"/> 既定）として解釈し、
    /// 既定スレーブの対応レジスタへ反映する (#46)。
    /// </summary>
    public override void SetDeviceValue(PLCAddress address, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var (space, offset) = ResolveSpace(address);
        var bank = Bank(DefaultUnitId);
        switch (space)
        {
            case ModbusRegisterType.Coil:
                bank.Coils[offset] = value.Length > 0 && value[0] != 0;
                break;
            case ModbusRegisterType.DiscreteInput:
                bank.DiscreteInputs[offset] = value.Length > 0 && value[0] != 0;
                break;
            case ModbusRegisterType.HoldingRegister:
                bank.HoldingRegisters[offset] = value.Length >= 2 ? BitConverter.ToUInt16(value, 0) : (ushort)0;
                break;
            case ModbusRegisterType.InputRegister:
                bank.InputRegisters[offset] = value.Length >= 2 ? BitConverter.ToUInt16(value, 0) : (ushort)0;
                break;
        }
    }

    /// <summary>
    /// デバイス値を取得する。ワード空間は little-endian ワード、ビット空間は 1 バイト（0/1）で返す (#46)。
    /// </summary>
    public override byte[]? GetDeviceValue(PLCAddress address)
    {
        var (space, offset) = ResolveSpace(address);
        var bank = Bank(DefaultUnitId);
        switch (space)
        {
            case ModbusRegisterType.Coil:
                return new[] { (byte)(bank.Coils.TryGetValue(offset, out var c) && c ? 1 : 0) };
            case ModbusRegisterType.DiscreteInput:
                return new[] { (byte)(bank.DiscreteInputs.TryGetValue(offset, out var d) && d ? 1 : 0) };
            case ModbusRegisterType.HoldingRegister:
                return BitConverter.GetBytes(bank.HoldingRegisters.TryGetValue(offset, out var h) ? h : (ushort)0);
            case ModbusRegisterType.InputRegister:
                return BitConverter.GetBytes(bank.InputRegisters.TryGetValue(offset, out var i) ? i : (ushort)0);
            default:
                return null;
        }
    }

    private static (ModbusRegisterType Space, int Offset) ResolveSpace(PLCAddress address)
    {
        var space = address switch
        {
            ModbusAddress m => m.Register,
            _ => DeviceTypeToSpace(address.DeviceType),
        };
        return (space, address.Address);
    }

    private static ModbusRegisterType DeviceTypeToSpace(string deviceType) => deviceType.ToUpperInvariant() switch
    {
        "0X" => ModbusRegisterType.Coil,
        "1X" => ModbusRegisterType.DiscreteInput,
        "3X" => ModbusRegisterType.InputRegister,
        "4X" => ModbusRegisterType.HoldingRegister,
        _ => throw new ArgumentException($"Modbus で未対応のデバイスタイプです: '{deviceType}'"),
    };

    #endregion

    #region 通信ハンドリング

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        var remoteEndPoint = client.Client.RemoteEndPoint;
        try
        {
            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                var frame = await ReadModbusTcpFrameAsync(stream, cancellationToken);
                if (frame == null)
                {
                    break; // クライアント切断
                }

                var response = ProcessModbusRequest(frame);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus TCP クライアント処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            var response = ProcessModbusRequest(data);
            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Modbus UDP パケット処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    #endregion

    #region Modbus リクエスト処理

    private const int MbapLength = 7;

    private byte[] ProcessModbusRequest(byte[] frame)
    {
        if (frame.Length < MbapLength + 1)
        {
            return Array.Empty<byte>(); // 短すぎる要求には応答しない
        }

        var txId = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(0, 2));
        var unitId = frame[6];
        var pdu = frame.AsSpan(MbapLength);
        var function = pdu[0];

        var bank = Bank(unitId);
        byte[] responsePdu = function switch
        {
            0x01 => ReadBits(bank.Coils, pdu, function),
            0x02 => ReadBits(bank.DiscreteInputs, pdu, function),
            0x03 => ReadRegisters(bank.HoldingRegisters, pdu, function),
            0x04 => ReadRegisters(bank.InputRegisters, pdu, function),
            0x05 => WriteSingleCoil(bank, pdu),
            0x06 => WriteSingleRegister(bank, pdu),
            0x0F => WriteMultipleCoils(bank, pdu),
            0x10 => WriteMultipleRegisters(bank, pdu),
            _ => ExceptionPdu(function, ModbusExceptionCode.IllegalFunction),
        };

        return BuildFrame(txId, unitId, responsePdu);
    }

    private static byte[] ReadBits(ConcurrentDictionary<int, bool> space, ReadOnlySpan<byte> pdu, byte function)
    {
        if (pdu.Length < 5)
        {
            return ExceptionPdu(function, ModbusExceptionCode.IllegalDataValue);
        }

        var start = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var quantity = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        if (quantity < 1 || quantity > 2000)
        {
            return ExceptionPdu(function, ModbusExceptionCode.IllegalDataValue);
        }

        var byteCount = (quantity + 7) / 8;
        var data = new byte[byteCount];
        for (int i = 0; i < quantity; i++)
        {
            if (space.TryGetValue(start + i, out var on) && on)
            {
                data[i / 8] |= (byte)(1 << (i % 8));
            }
        }

        var response = new byte[2 + byteCount];
        response[0] = function;
        response[1] = (byte)byteCount;
        Array.Copy(data, 0, response, 2, byteCount);
        return response;
    }

    private static byte[] ReadRegisters(ConcurrentDictionary<int, ushort> space, ReadOnlySpan<byte> pdu, byte function)
    {
        if (pdu.Length < 5)
        {
            return ExceptionPdu(function, ModbusExceptionCode.IllegalDataValue);
        }

        var start = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var quantity = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        if (quantity < 1 || quantity > 125)
        {
            return ExceptionPdu(function, ModbusExceptionCode.IllegalDataValue);
        }

        var byteCount = quantity * 2;
        var response = new byte[2 + byteCount];
        response[0] = function;
        response[1] = (byte)byteCount;
        for (int i = 0; i < quantity; i++)
        {
            var value = space.TryGetValue(start + i, out var v) ? v : (ushort)0;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(2 + i * 2, 2), value);
        }

        return response;
    }

    private static byte[] WriteSingleCoil(ModbusRegisterBank bank, ReadOnlySpan<byte> pdu)
    {
        if (pdu.Length < 5)
        {
            return ExceptionPdu(0x05, ModbusExceptionCode.IllegalDataValue);
        }

        var addr = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var value = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        if (value != 0xFF00 && value != 0x0000)
        {
            return ExceptionPdu(0x05, ModbusExceptionCode.IllegalDataValue);
        }

        bank.Coils[addr] = value == 0xFF00;
        return pdu.Slice(0, 5).ToArray(); // エコー
    }

    private static byte[] WriteSingleRegister(ModbusRegisterBank bank, ReadOnlySpan<byte> pdu)
    {
        if (pdu.Length < 5)
        {
            return ExceptionPdu(0x06, ModbusExceptionCode.IllegalDataValue);
        }

        var addr = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var value = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        bank.HoldingRegisters[addr] = value;
        return pdu.Slice(0, 5).ToArray(); // エコー
    }

    private static byte[] WriteMultipleCoils(ModbusRegisterBank bank, ReadOnlySpan<byte> pdu)
    {
        if (pdu.Length < 6)
        {
            return ExceptionPdu(0x0F, ModbusExceptionCode.IllegalDataValue);
        }

        var addr = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var quantity = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        var byteCount = pdu[5];
        if (quantity < 1 || quantity > 2000 || byteCount != (quantity + 7) / 8 || pdu.Length < 6 + byteCount)
        {
            return ExceptionPdu(0x0F, ModbusExceptionCode.IllegalDataValue);
        }

        for (int i = 0; i < quantity; i++)
        {
            var bit = (pdu[6 + (i / 8)] >> (i % 8)) & 1;
            bank.Coils[addr + i] = bit == 1;
        }

        return EchoAddrQuantity(0x0F, addr, quantity);
    }

    private static byte[] WriteMultipleRegisters(ModbusRegisterBank bank, ReadOnlySpan<byte> pdu)
    {
        if (pdu.Length < 6)
        {
            return ExceptionPdu(0x10, ModbusExceptionCode.IllegalDataValue);
        }

        var addr = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(1, 2));
        var quantity = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(3, 2));
        var byteCount = pdu[5];
        if (quantity < 1 || quantity > 123 || byteCount != quantity * 2 || pdu.Length < 6 + byteCount)
        {
            return ExceptionPdu(0x10, ModbusExceptionCode.IllegalDataValue);
        }

        for (int i = 0; i < quantity; i++)
        {
            bank.HoldingRegisters[addr + i] = BinaryPrimitives.ReadUInt16BigEndian(pdu.Slice(6 + i * 2, 2));
        }

        return EchoAddrQuantity(0x10, addr, quantity);
    }

    private static byte[] EchoAddrQuantity(byte function, ushort addr, ushort quantity)
    {
        var response = new byte[5];
        response[0] = function;
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(1, 2), addr);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(3, 2), quantity);
        return response;
    }

    private static byte[] ExceptionPdu(byte function, byte exceptionCode)
        => new[] { (byte)(function | 0x80), exceptionCode };

    private static byte[] BuildFrame(ushort transactionId, byte unitId, byte[] pdu)
    {
        var frame = new byte[MbapLength + pdu.Length];
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(0, 2), transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4, 2), (ushort)(pdu.Length + 1));
        frame[6] = unitId;
        Array.Copy(pdu, 0, frame, MbapLength, pdu.Length);
        return frame;
    }

    private static async Task<byte[]?> ReadModbusTcpFrameAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var header = new byte[MbapLength];
        var read = await ReadExactlyOrPartialAsync(stream, header, cancellationToken);
        if (read == 0)
        {
            return null;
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
                break;
            }

            total += n;
        }

        return total;
    }

    #endregion

    /// <summary>
    /// スレーブ ID ごとの 4 レジスタ空間 (#46)。
    /// </summary>
    private sealed class ModbusRegisterBank
    {
        public readonly ConcurrentDictionary<int, bool> Coils = new();
        public readonly ConcurrentDictionary<int, bool> DiscreteInputs = new();
        public readonly ConcurrentDictionary<int, ushort> HoldingRegisters = new();
        public readonly ConcurrentDictionary<int, ushort> InputRegisters = new();
    }
}
