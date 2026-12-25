using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Keyence;

namespace PLCUnifiedSimulator.Simulators;

/// <summary>
/// Keyence KV シリーズ（SLMP / MC 3E 互換）シミュレータ (#48)。
/// <see cref="KeyenceSLMPProtocol"/> が生成する QnA 互換 MC 3E バイナリフレーム
/// （サブヘッダ <c>5000</c>）を処理し、<c>D000</c> 応答を返す。
/// </summary>
public class KeyenceSLMPSimulator : PLCSimulatorBase
{
    private readonly KeyenceSLMPProtocol _protocol;

    // MC 3E バイナリフレームの固定長
    private const int HeaderSize = 11;
    private const int DataLengthOffset = 9;
    private const ushort CommandRead = 0x0401;
    private const ushort CommandWrite = 0x1401;

    // 応答経路パラメータ
    private const byte ResponseNetworkNumber = 0x00;
    private const byte ResponseStationNumber = 0xFF;
    private const ushort ResponseModuleIoNumber = 0x03FF;
    private const byte ResponseMultiDropStationNumber = 0x00;

    // MC 系エラーコード (#22 と同じ体系で ErrorCode として返す)
    private const ushort ErrFrameAbnormal = 0xC050;
    private const ushort ErrNoDevice = 0xC058;
    private const ushort ErrDataLength = 0xC059;
    private const ushort ErrCommand = 0xC05C;
    private const ushort ErrOther = 0xC070;

    public override IPLCProtocol Protocol => _protocol;

    public KeyenceSLMPSimulator(ILogger? logger = null)
        : base(logger)
    {
        _protocol = new KeyenceSLMPProtocol(logger);
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            var response = ProcessSlmpRequest(data, data.Length);
            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP UDPパケット処理中にエラー: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        var remoteEndPoint = client.Client.RemoteEndPoint;

        try
        {
            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                // TCP はストリームであり要求が分割・結合されるため、ヘッダのデータ長から 1 フレーム分揃えて読む (#24 と同様)
                var frame = await ReadSlmpTcpFrameAsync(stream, cancellationToken);
                if (frame == null)
                {
                    _logger.LogDebug("Keyence SLMP TCPクライアントから切断を検知: {RemoteEndPoint}", remoteEndPoint);
                    break;
                }

                var response = ProcessSlmpRequest(frame, frame.Length);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP TCPクライアント処理中にエラー: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    private byte[] ProcessSlmpRequest(byte[] request, int length)
    {
        try
        {
            if (length < 21)
            {
                _logger.LogWarning("Keyence SLMP要求データ長が不足: 期待 21 bytes以上, 実際 {Length} bytes", length);
                return BuildErrorResponse(ErrDataLength);
            }

            var subHeader = Encoding.ASCII.GetString(request, 0, 4);
            if (subHeader != "5000")
            {
                _logger.LogWarning("Keyence SLMP要求フレーム異常: サブヘッダ {SubHeader} (期待: 5000)", subHeader);
                return BuildErrorResponse(ErrFrameAbnormal);
            }

            var command = BitConverter.ToUInt16(request, 11);
            return command switch
            {
                CommandRead => ProcessReadRequest(request, length),
                CommandWrite => ProcessWriteRequest(request, length),
                _ => BuildErrorResponse(ErrCommand),
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP要求処理中にエラー");
            return BuildErrorResponse(ErrOther);
        }
    }

    private byte[] ProcessReadRequest(byte[] request, int length)
    {
        try
        {
            var subCommand = BitConverter.ToUInt16(request, 13);
            var deviceAddress = BitConverter.ToInt32(request, 15) & 0xFFFFFF; // 3バイト
            var deviceCode = request[18];
            var deviceCount = BitConverter.ToUInt16(request, 19);

            var deviceType = GetDeviceTypeFromCode(deviceCode);
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコード: 0x{DeviceCode:X2}", deviceCode);
                return BuildErrorResponse(ErrNoDevice);
            }

            var responseData = new List<byte>();
            if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: deviceAddress はワードアドレス、deviceCount はワード数
                for (int w = 0; w < deviceCount; w++)
                {
                    ushort word = 0;
                    for (int b = 0; b < 16; b++)
                    {
                        var bitAddress = (deviceAddress + w) * 16 + b;
                        var bitData = GetDeviceValue(new PLCAddress(deviceType, bitAddress, 1));
                        if (bitData != null && bitData.Length > 0 && bitData[0] != 0)
                        {
                            word |= (ushort)(1 << b);
                        }
                    }

                    responseData.AddRange(BitConverter.GetBytes(word));
                }
            }
            else
            {
                // ワードデバイス（ワード単位アクセス）
                for (int i = 0; i < deviceCount; i++)
                {
                    var address = new PLCAddress(deviceType, deviceAddress + i, 1);
                    var data = GetDeviceValue(address) ?? new byte[] { 0x00, 0x00 };
                    responseData.AddRange(data);
                }
            }

            return BuildSuccessResponse(responseData.ToArray());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP読み取り要求処理中にエラー");
            return BuildErrorResponse(ErrOther);
        }
    }

    private byte[] ProcessWriteRequest(byte[] request, int length)
    {
        try
        {
            var subCommand = BitConverter.ToUInt16(request, 13);
            var deviceAddress = BitConverter.ToInt32(request, 15) & 0xFFFFFF;
            var deviceCode = request[18];
            var deviceCount = BitConverter.ToUInt16(request, 19);

            var deviceType = GetDeviceTypeFromCode(deviceCode);
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコード: 0x{DeviceCode:X2}", deviceCode);
                return BuildErrorResponse(ErrNoDevice);
            }

            var dataOffset = 21;
            if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: 各ワードを unpack しビットごとに保存
                for (int w = 0; w < deviceCount; w++)
                {
                    if (dataOffset + 2 > length)
                    {
                        break;
                    }

                    var word = BitConverter.ToUInt16(request, dataOffset);
                    for (int b = 0; b < 16; b++)
                    {
                        var bitAddress = (deviceAddress + w) * 16 + b;
                        var bitVal = (word & (1 << b)) != 0;
                        SetDeviceValue(new PLCAddress(deviceType, bitAddress, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                    }

                    dataOffset += 2;
                }
            }
            else
            {
                // ワードデバイス（ワード単位アクセス）
                for (int i = 0; i < deviceCount; i++)
                {
                    if (dataOffset + 2 > length)
                    {
                        break;
                    }

                    var address = new PLCAddress(deviceType, deviceAddress + i, 1);
                    var data = new byte[] { request[dataOffset], request[dataOffset + 1] };
                    SetDeviceValue(address, data);
                    dataOffset += 2;
                }
            }

            return BuildSuccessResponse(Array.Empty<byte>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP書き込み要求処理中にエラー");
            return BuildErrorResponse(ErrOther);
        }
    }

    private static string? GetDeviceTypeFromCode(byte deviceCode)
    {
        foreach (var device in KeyenceSLMPProtocol.SupportedDevices)
        {
            if (device.Value.Code == deviceCode)
            {
                return device.Key;
            }
        }

        return null;
    }

    private byte[] BuildSuccessResponse(byte[] data)
    {
        var response = new List<byte>();
        response.AddRange(Encoding.ASCII.GetBytes("D000")); // サブヘッダ
        response.Add(ResponseNetworkNumber);
        response.Add(ResponseStationNumber);
        response.AddRange(BitConverter.GetBytes(ResponseModuleIoNumber));
        response.Add(ResponseMultiDropStationNumber);
        response.AddRange(BitConverter.GetBytes((ushort)(2 + data.Length))); // 応答データ長
        response.AddRange(BitConverter.GetBytes((ushort)0x0000)); // エラーコード（正常）
        response.AddRange(data);
        return response.ToArray();
    }

    private byte[] BuildErrorResponse(ushort errorCode)
    {
        var response = new List<byte>();
        response.AddRange(Encoding.ASCII.GetBytes("D000"));
        response.Add(ResponseNetworkNumber);
        response.Add(ResponseStationNumber);
        response.AddRange(BitConverter.GetBytes(ResponseModuleIoNumber));
        response.Add(ResponseMultiDropStationNumber);
        response.AddRange(BitConverter.GetBytes((ushort)2)); // 応答データ長
        response.AddRange(BitConverter.GetBytes(errorCode)); // エラーコード
        return response.ToArray();
    }

    /// <summary>
    /// MC 3E バイナリフレームをヘッダのデータ長から 1 フレーム分揃えて読み取る (#24 と同様)。
    /// </summary>
    private static async Task<byte[]?> ReadSlmpTcpFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = await ReadExactlyAsync(stream, HeaderSize, cancellationToken);
        if (header == null)
        {
            return null;
        }

        var dataLength = BitConverter.ToUInt16(header, DataLengthOffset);
        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null;
        }

        var frame = new byte[HeaderSize + dataLength];
        Array.Copy(header, 0, frame, 0, HeaderSize);
        Array.Copy(body, 0, frame, HeaderSize, dataLength);
        return frame;
    }

    private static async Task<byte[]?> ReadExactlyAsync(Stream stream, int count, CancellationToken cancellationToken)
    {
        if (count == 0)
        {
            return Array.Empty<byte>();
        }

        var buffer = new byte[count];
        var offset = 0;
        while (offset < count)
        {
            var bytesRead = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), cancellationToken);
            if (bytesRead <= 0)
            {
                return null;
            }

            offset += bytesRead;
        }

        return buffer;
    }
}
