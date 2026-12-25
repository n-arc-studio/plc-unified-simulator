using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;

namespace PLCUnifiedSimulator.Simulators;

/// <summary>
/// 三菱MCプロトコルシミュレータ
/// </summary>
public class MitsubishiMCSimulator : PLCSimulatorBase
{
    private readonly MitsubishiMCProtocol _protocol;
    private readonly MitsubishiPLCSeriesInfo _seriesInfo;

    public MitsubishiPLCSeries PLCSeries { get; }
    public override IPLCProtocol Protocol => _protocol;

    public MitsubishiMCSimulator(MitsubishiPLCSeries series = MitsubishiPLCSeries.QJ71E71_Binary_Station1, ILogger? logger = null)
        : base(logger)
    {
        PLCSeries = series;
        _protocol = new MitsubishiMCProtocol(series, logger);
        _seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("UDPパケット処理を開始します: {RemoteEndPoint}, データサイズ: {Size} bytes", remoteEndPoint, data.Length);
            _logger.LogDebug("UDPパケット受信: {Data}", BitConverter.ToString(data));
            var response = ProcessMCRequest(data, data.Length);
            _logger.LogDebug("UDPレスポンス生成: {Data}", BitConverter.ToString(response));
            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
                _logger.LogDebug("UDPレスポンスを送信しました: {RemoteEndPoint}, レスポンスサイズ: {Size} bytes", remoteEndPoint, response.Length);
            }
            else
            {
                _logger.LogWarning("UDPレスポンスが空のため送信をスキップしました: {RemoteEndPoint}", remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC UDPパケット処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        var remoteEndPoint = client.Client.RemoteEndPoint;

        try
        {
            _logger.LogDebug("TCPクライアント処理を開始します: {RemoteEndPoint}", remoteEndPoint);
            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                // TCP はストリームであり要求が分割・結合されるため、ヘッダのデータ長から 1 フレーム分揃えて読む (#24)。バイナリ/ASCII で長さフィールド位置が異なる (#26)
                var frame = await ReadMcTcpFrameAsync(stream, _seriesInfo.IsBinaryProtocol, cancellationToken);
                if (frame == null)
                {
                    _logger.LogDebug("TCPクライアントから切断を検知しました: {RemoteEndPoint}", remoteEndPoint);
                    break;
                }

                _logger.LogDebug("TCPデータを受信しました: {RemoteEndPoint}, サイズ: {Size} bytes", remoteEndPoint, frame.Length);
                var response = ProcessMCRequest(frame, frame.Length);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                    _logger.LogDebug("TCPレスポンスを送信しました: {RemoteEndPoint}, レスポンスサイズ: {Size} bytes", remoteEndPoint, response.Length);
                }
                else
                {
                    _logger.LogWarning("TCPレスポンスが空のため送信をスキップしました: {RemoteEndPoint}", remoteEndPoint);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC TCPクライアント処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    private byte[] ProcessMCRequest(byte[] request, int length)
    {
        try
        {
            _logger.LogDebug("MC要求処理を開始します: データサイズ {Length} bytes", length);
            _logger.LogDebug("MC要求データ: {Data}", BitConverter.ToString(request, 0, Math.Min(length, request.Length)));

            // シリーズ設定に応じてバイナリ/ASCII を分岐 (#20)
            var response = _seriesInfo.IsBinaryProtocol
                ? ProcessBinaryRequest(request, length)
                : ProcessAsciiRequest(request, length);

            _logger.LogDebug("MC要求処理が完了しました: レスポンスサイズ {ResponseSize} bytes", response.Length);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(0xC070); // その他エラー
        }
    }

    private byte[] ProcessBinaryRequest(byte[] request, int length)
    {
        if (length < 21)
        {
            _logger.LogWarning("MC要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059); // データ長異常
        }

        // MCプロトコルヘッダー解析
        var subHeader = Encoding.ASCII.GetString(request, 0, 4);
        if (subHeader != "5000")
        {
            _logger.LogWarning("MC要求フレーム異常: サブヘッダー {SubHeader} (期待: 5000)", subHeader);
            return CreateMCErrorResponse(0xC050); // フレーム異常
        }

        var command = BitConverter.ToUInt16(request, 11);
        var subCommand = BitConverter.ToUInt16(request, 13);

        _logger.LogDebug("MCコマンドを解析しました: コマンド 0x{Command:X4}, サブコマンド 0x{SubCommand:X4}", command, subCommand);

        return command switch
        {
            0x0401 => ProcessReadRequest(request, length),   // バッチ読み出し
            0x1401 => ProcessWriteRequest(request, length),  // バッチ書き込み
            _ => CreateMCErrorResponse(0xC05C) // コマンド異常
        };
    }

    private byte[] ProcessAsciiRequest(byte[] request, int length)
    {
        if (!MitsubishiAsciiCodec.TryParseRequest(request, length, out var command, out var subCommand, out var deviceNumber, out var deviceCode, out var count, out var data))
        {
            _logger.LogWarning("MC ASCII 要求フレームの解析に失敗しました: {Length} bytes", length);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC050); // フレーム異常
        }

        _logger.LogDebug("MC ASCII 要求を解析しました: コマンド 0x{Command:X4}, サブコマンド 0x{SubCommand:X4}, デバイス {DeviceCode}{DeviceNumber}, カウント {Count}",
            command, subCommand, deviceCode, deviceNumber, count);

        // サポートされていないデバイスの場合はエラーを返す
        if (!_seriesInfo.SupportedDevices.ContainsKey(deviceCode))
        {
            _logger.LogWarning("未サポートデバイスコードです: {DeviceCode} ({SeriesDescription})", deviceCode, _seriesInfo.Description);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC058); // 指定デバイスなし
        }

        return command switch
        {
            0x0401 => ProcessAsciiReadRequest(subCommand, deviceCode, deviceNumber, count),
            0x1401 => ProcessAsciiWriteRequest(subCommand, deviceCode, deviceNumber, count, data),
            _ => MitsubishiAsciiCodec.BuildErrorResponse(0xC05C) // コマンド異常
        };
    }

    private byte[] ProcessAsciiReadRequest(ushort subCommand, string deviceType, int deviceNumber, int count)
    {
        var responseData = new List<byte>();

        if (subCommand == 0x0001)
        {
            // ビットデバイス（16ビット単位アクセス）: deviceNumber はワードアドレス、count はワード数 (#20/#21)
            for (int w = 0; w < count; w++)
            {
                ushort word = 0;
                for (int b = 0; b < 16; b++)
                {
                    var bitAddress = (deviceNumber + w) * 16 + b;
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
            for (int i = 0; i < count; i++)
            {
                var address = new PLCAddress(deviceType, deviceNumber + i, 1);
                var value = GetDeviceValue(address) ?? new byte[] { 0x00, 0x00 };
                responseData.AddRange(value);
            }
        }

        return MitsubishiAsciiCodec.BuildSuccessResponse(responseData.ToArray());
    }

    private byte[] ProcessAsciiWriteRequest(ushort subCommand, string deviceType, int deviceNumber, int count, byte[] data)
    {
        var dataOffset = 0;

        if (subCommand == 0x0001)
        {
            // ビットデバイス（16ビット単位アクセス）: 各ワードを unpack しビットごとに保存 (#20/#21)
            for (int w = 0; w < count; w++)
            {
                if (dataOffset + 2 > data.Length)
                {
                    break;
                }

                var word = BitConverter.ToUInt16(data, dataOffset);
                for (int b = 0; b < 16; b++)
                {
                    var bitAddress = (deviceNumber + w) * 16 + b;
                    var bitVal = (word & (1 << b)) != 0;
                    SetDeviceValue(new PLCAddress(deviceType, bitAddress, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                }
                dataOffset += 2;
            }
        }
        else
        {
            // ワードデバイス（ワード単位アクセス）
            for (int i = 0; i < count; i++)
            {
                if (dataOffset + 2 > data.Length)
                {
                    break;
                }

                var address = new PLCAddress(deviceType, deviceNumber + i, 1);
                var value = new byte[] { data[dataOffset], data[dataOffset + 1] };
                SetDeviceValue(address, value);
                dataOffset += 2;
            }
        }

        return MitsubishiAsciiCodec.BuildSuccessResponse(Array.Empty<byte>());
    }

    private byte[] ProcessReadRequest(byte[] request, int length)
    {
        if (length < 21)
        {
            _logger.LogWarning("MC読み取り要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059);
        }

        try
        {
            // デバイス情報を取得
            var subCommand = BitConverter.ToUInt16(request, 13);
            var deviceAddress = BitConverter.ToInt32(request, 15) & 0xFFFFFF; // 3バイト
            var deviceCode = request[18];
            var deviceCount = BitConverter.ToUInt16(request, 19);

            var deviceType = GetDeviceTypeFromCode(deviceCode);

            _logger.LogDebug("MC読み取り要求を解析しました: サブコマンド 0x{SubCommand:X4}, デバイスコード 0x{DeviceCode:X2}, アドレス {DeviceAddress}, カウント {DeviceCount}",
                subCommand, deviceCode, deviceAddress, deviceCount);

            // サポートされていないデバイスの場合はエラーを返す
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコードです: 0x{DeviceCode:X2} ({SeriesDescription})", deviceCode, _seriesInfo.Description);
                return CreateMCErrorResponse(0xC058); // 指定デバイスなし
            }

            var responseData = new List<byte>();

            if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: deviceAddress はワードアドレス、deviceCount はワード数 (#21)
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
                    _logger.LogDebug("ワード {WordAddress}（ビット {FirstBit}-{LastBit}）を読み取りました: 0x{Word:X4}",
                        deviceAddress + w, (deviceAddress + w) * 16, (deviceAddress + w) * 16 + 15, word);
                }
            }
            else
            {
                // ワードデバイス（ワード単位アクセス）
                for (int i = 0; i < deviceCount; i++)
                {
                    var address = new PLCAddress(deviceType, deviceAddress + i, 1);
                    var data = GetDeviceValue(address) ?? new byte[] { 0x00, 0x00 }; // デフォルト値
                    responseData.AddRange(data);
                    _logger.LogDebug("デバイス {DeviceType}{DeviceAddress} のデータを読み取りました: {Data}",
                        deviceType, deviceAddress + i, BitConverter.ToString(data));
                }
            }

            var response = CreateMCSuccessResponse(responseData.ToArray());
            _logger.LogDebug("MC読み取り要求を正常に処理しました: {DeviceCount} ワード, レスポンスサイズ {ResponseSize} bytes",
                deviceCount, response.Length);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC読み取り要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(0xC070);
        }
    }

    private byte[] ProcessWriteRequest(byte[] request, int length)
    {
        if (length < 21)
        {
            _logger.LogWarning("MC書き込み要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059);
        }

        try
        {
            _logger.LogDebug("MC書き込み要求処理を開始します: データサイズ {Length} bytes", length);
            // デバイス情報を取得
            var subCommand = BitConverter.ToUInt16(request, 13);
            var deviceAddress = BitConverter.ToInt32(request, 15) & 0xFFFFFF; // 3バイト
            var deviceCode = request[18];
            var deviceCount = BitConverter.ToUInt16(request, 19);

            var deviceType = GetDeviceTypeFromCode(deviceCode);

            _logger.LogDebug("MC書き込み要求を解析しました: サブコマンド 0x{SubCommand:X4}, デバイスコード 0x{DeviceCode:X2}, アドレス {DeviceAddress}, カウント {DeviceCount}",
                subCommand, deviceCode, deviceAddress, deviceCount);

            // サポートされていないデバイスの場合はエラーを返す
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコードです: 0x{DeviceCode:X2} ({SeriesDescription})", deviceCode, _seriesInfo.Description);
                return CreateMCErrorResponse(0xC058); // 指定デバイスなし
            }

            var dataOffset = 21;

            if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: 各ワードを unpack しビットごとに保存 (#21)
                for (int w = 0; w < deviceCount; w++)
                {
                    if (dataOffset + 2 > length)
                    {
                        _logger.LogWarning("MC書き込み要求データが不足しています: オフセット {DataOffset}, 要求長 {Length}", dataOffset, length);
                        break;
                    }

                    var word = BitConverter.ToUInt16(request, dataOffset);
                    for (int b = 0; b < 16; b++)
                    {
                        var bitAddress = (deviceAddress + w) * 16 + b;
                        var bitVal = (word & (1 << b)) != 0;
                        SetDeviceValue(new PLCAddress(deviceType, bitAddress, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                    }
                    _logger.LogDebug("ワード {WordAddress}（ビット {FirstBit}-{LastBit}）に 0x{Word:X4} を書き込みました",
                        deviceAddress + w, (deviceAddress + w) * 16, (deviceAddress + w) * 16 + 15, word);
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
                        _logger.LogWarning("MC書き込み要求データが不足しています: オフセット {DataOffset}, 要求長 {Length}", dataOffset, length);
                        break;
                    }

                    var address = new PLCAddress(deviceType, deviceAddress + i, 1);
                    var data = new byte[] { request[dataOffset], request[dataOffset + 1] };
                    SetDeviceValue(address, data);
                    _logger.LogDebug("デバイス {DeviceType}{DeviceAddress} にデータを書き込みました: {Data}",
                        deviceType, deviceAddress + i, BitConverter.ToString(data));
                    dataOffset += 2;
                }
            }

            var response = CreateMCSuccessResponse(Array.Empty<byte>());
            _logger.LogDebug("MC書き込み要求を正常に処理しました: {DeviceCount} ワード", deviceCount);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC書き込み要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(0xC070);
        }
    }

    private string? GetDeviceTypeFromCode(byte deviceCode)
    {
        // シリーズ情報から対応するデバイスタイプを検索
        foreach (var device in _seriesInfo.SupportedDevices)
        {
            if (device.Value.Code == deviceCode)
            {
                return device.Key;
            }
        }

        // サポートされていないデバイスの場合はnullを返す
        return null;
    }

    /// <summary>
    /// 指定されたデバイスコードがサポートされているかチェック
    /// </summary>
    /// <param name="deviceCode">デバイスコード</param>
    /// <returns>サポートされている場合はtrue</returns>
    public bool IsDeviceCodeSupported(byte deviceCode)
    {
        return GetDeviceTypeFromCode(deviceCode) != null;
    }

    /// <summary>
    /// サポートされているデバイスコードの一覧を取得
    /// </summary>
    /// <returns>デバイスコードの配列</returns>
    public byte[] GetSupportedDeviceCodes()
    {
        return _seriesInfo.SupportedDevices.Values.Select(d => d.Code).ToArray();
    }

    /// <summary>
    /// サポートされているデバイスの一覧を取得
    /// </summary>
    public IReadOnlyDictionary<string, (byte Code, bool IsWordDevice)> GetSupportedDevices()
    {
        return _seriesInfo.SupportedDevices;
    }

    /// <summary>
    /// PLCシリーズの説明を取得
    /// </summary>
    public string GetSeriesDescription()
    {
        return _seriesInfo.Description;
    }

    private byte[] CreateMCSuccessResponse(byte[] data)
    {
        var response = new List<byte>();

        // 応答ヘッダ
        response.AddRange(Encoding.ASCII.GetBytes("D000")); // サブヘッダ
        response.Add(0x00); // 応答元ネットワーク番号
        response.Add(0xFF); // 応答元局番号
        response.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // 応答元ユニットI/O番号
        response.Add(0x00); // 応答元マルチドロップ局番号
        response.AddRange(BitConverter.GetBytes((ushort)(2 + data.Length))); // 応答データ長
        response.AddRange(BitConverter.GetBytes((ushort)0x0000)); // エラーコード（正常）

        // データ
        response.AddRange(data);

        return response.ToArray();
    }

    private byte[] CreateMCErrorResponse(ushort errorCode)
    {
        var response = new List<byte>();

        // 応答ヘッダ
        response.AddRange(Encoding.ASCII.GetBytes("D000")); // サブヘッダ
        response.Add(0x00); // 応答元ネットワーク番号
        response.Add(0xFF); // 応答元局番号
        response.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // 応答元ユニットI/O番号
        response.Add(0x00); // 応答元マルチドロップ局番号
        response.AddRange(BitConverter.GetBytes((ushort)2)); // 応答データ長
        response.AddRange(BitConverter.GetBytes(errorCode)); // エラーコード

        return response.ToArray();
    }

    /// <summary>
    /// MC プロトコルの TCP フレームを、ヘッダのデータ長フィールドから総長を計算して 1 フレーム分揃えて読み取る。
    /// TCP のフレーム分割・結合（ストリーム性）に耐えるための処理 (#24)。バイナリと ASCII で長さフィールドの位置が異なる (#26)。
    /// </summary>
    /// <param name="stream">読み取り元のストリーム</param>
    /// <param name="isBinary">true ならバイナリ 3E、false なら ASCII 3E</param>
    /// <param name="cancellationToken">取り消しトークン</param>
    /// <returns>読み取った 1 フレーム。接続が切断された場合は null。</returns>
    private static async Task<byte[]?> ReadMcTcpFrameAsync(Stream stream, bool isBinary, CancellationToken cancellationToken)
    {
        // MC バイナリフレーム: サブヘッダ(4) + 固定長(5) + データ長(2, オフセット9) = 11 バイトのヘッダ。総長 = 11 + データ長。
        // MC ASCII フレーム: 固定ヘッダ 18 文字（オフセット14 の 4 文字がデータ長）。総長 = 18 + データ長 (#26)。
        var headerSize = isBinary ? 11 : MitsubishiAsciiCodec.ResponseHeaderLength;

        var header = await ReadExactlyAsync(stream, headerSize, cancellationToken);
        if (header == null)
        {
            return null; // 接続クローズ
        }

        int dataLength;
        if (isBinary)
        {
            dataLength = BitConverter.ToUInt16(header, 9);
        }
        else if (!MitsubishiAsciiCodec.TryParseDataLength(header, header.Length, out dataLength))
        {
            return null; // ASCII ヘッダ解析不能
        }

        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null; // 途中で切断
        }

        var frame = new byte[headerSize + dataLength];
        Array.Copy(header, 0, frame, 0, headerSize);
        Array.Copy(body, 0, frame, headerSize, dataLength);
        return frame;
    }

    /// <summary>
    /// ストリームから指定バイト数を揃えて読み取る。途中で切断された場合は null を返す (#24)。
    /// </summary>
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
                return null; // 接続クローズ
            }
            offset += bytesRead;
        }
        return buffer;
    }
}
