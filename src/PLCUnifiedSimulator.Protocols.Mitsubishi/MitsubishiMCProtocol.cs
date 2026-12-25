using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;

namespace PLCUnifiedSimulator.Protocols.Mitsubishi;

/// <summary>
/// 三菱MCプロトコル（全シリーズ対応）の実装
/// </summary>
public class MitsubishiMCProtocol : PLCProtocolBase
{
    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private readonly object _lockObject = new();
    private MitsubishiPLCSeriesInfo _seriesInfo;

    public MitsubishiPLCSeries PLCSeries { get; }
    public override string ProtocolName => $"Mitsubishi MC Protocol ({_seriesInfo.Description})";
    public override int DefaultPort => _seriesInfo.DefaultPort;

    public MitsubishiMCProtocol(MitsubishiPLCSeries series = MitsubishiPLCSeries.QJ71E71_Binary_Station1, ILogger? logger = null)
        : base(logger ?? NullLogger<MitsubishiMCProtocol>.Instance)
    {
        PLCSeries = series;
        _seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);
    }

    public override async Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("TCP接続を開始します: {IPAddress}:{Port}", ipAddress, port);
            _tcpClient = new TcpClient();
            // 接続にもタイムアウトを適用し、OS 依存の長時間ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            await _tcpClient.ConnectAsync(ipAddress, port, timeoutCts.Token);
            _stream = _tcpClient.GetStream();
            _isConnected = true;
            _logger.LogInformation("TCP接続に成功しました: {IPAddress}:{Port}", ipAddress, port);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TCP接続に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("UDP接続を設定します: {IPAddress}:{Port}", ipAddress, port);
            _udpClient = new UdpClient();
            // 既定の送信先として接続先を関連付け
            _udpClient.Connect(ipAddress, port);
            _isConnected = true;
            _logger.LogInformation("UDP接続設定が完了しました: {IPAddress}:{Port}", ipAddress, port);
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "UDP接続設定に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task DisconnectAsync()
    {
        _logger.LogInformation("接続を切断します");
        lock (_lockObject)
        {
            _stream?.Close();
            _stream?.Dispose();
            _tcpClient?.Close();
            _tcpClient?.Dispose();
            _udpClient?.Close();
            _udpClient?.Dispose();
            _stream = null;
            _tcpClient = null;
            _udpClient = null;
            _isConnected = false;
        }
        _logger.LogInformation("接続が切断されました");
        await Task.CompletedTask;
    }

    public override async Task<PLCData?> ReadAsync(PLCAddress address, CancellationToken cancellationToken = default)
    {
        var result = await ReadWithResultAsync(address, cancellationToken);
        return result.Success ? new PLCData(address, result.Data!) : null;
    }

    public override async Task<PLCReadResult> ReadWithResultAsync(PLCAddress address, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            _logger.LogWarning("読み取り要求が拒否されました: 接続されていません");
            return PLCReadResult.CommunicationFailure("接続されていません");
        }

        try
        {
            _logger.LogDebug("デバイス読み取りを開始します: {DeviceType}{Address} (サイズ: {Size})", address.DeviceType, address.Address, address.Size);

            // デバイスアクセス前の検証
            ValidateDeviceAccess(address);

            var request = CreateReadRequest(address);
            byte[] response;
            int bytesRead;

            // 要求タイムアウトとユーザーの CancellationToken を統合し、応答が無い場合の無限ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            if (_stream != null)
            {
                await _stream.WriteAsync(request, token);
                // TCP はストリームでありフレーム分割・結合が起きるため、ヘッダのデータ長から 1 フレーム分を揃えて読む (#24)
                response = await ReadMcTcpFrameAsync(_stream, token) ?? Array.Empty<byte>();
                bytesRead = response.Length;
            }
            else if (_udpClient != null)
            {
                await _udpClient.SendAsync(request, token);
                // ReceiveAsync() はオーバーロード選択によりトークンを無視するため、明示的にトークンを渡す (#23)
                var udpResult = await _udpClient.ReceiveAsync(token);
                response = udpResult.Buffer;
                bytesRead = response.Length;
            }
            else
            {
                _logger.LogWarning("読み取り要求が拒否されました: 通信チャネルが初期化されていません");
                return PLCReadResult.CommunicationFailure("通信チャネルが初期化されていません");
            }

            // PLC から返されたエラーコードを取得 (#22)
            var errorCode = GetResponseErrorCode(response, bytesRead);
            if (bytesRead >= 13 && errorCode == 0)
            {
                var data = ExtractDataFromResponse(response, bytesRead, address.Size * 2); // 2 bytes per word
                _logger.LogDebug("デバイス読み取りに成功しました: {DeviceType}{Address}, データサイズ: {DataSize} bytes", address.DeviceType, address.Address, data.Length);
                return PLCReadResult.Ok(data);
            }

            if (bytesRead >= 13)
            {
                _logger.LogWarning("デバイス読み取りで PLC エラーが返されました: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, PLCErrorCode.GetMessage(errorCode));
                return PLCReadResult.Error(errorCode);
            }

            _logger.LogWarning("デバイス読み取りに失敗しました: 無効なレスポンスを受信しました - {DeviceType}{Address} (生データ {BytesRead} バイト: {RawData})", address.DeviceType, address.Address, bytesRead, BitConverter.ToString(response, 0, Math.Min(bytesRead, response.Length)));
            return PLCReadResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            // 未サポートデバイスの例外は再スロー
            _logger.LogError("未サポートデバイスへのアクセスが試行されました: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            // 引数エラーの例外は再スロー
            _logger.LogError("無効なアドレス指定です: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // タイムアウト（ユーザーキャンセルではなく RequestTimeout による打ち切り）
            _logger.LogWarning("デバイス読み取りがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return PLCReadResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // ユーザーによるキャンセル
            _logger.LogInformation("デバイス読み取りがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCReadResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "デバイス読み取り中にエラーが発生しました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCReadResult.CommunicationFailure($"読み取り中にエラーが発生しました: {ex.Message}");
        }
    }

    public override async Task<bool> WriteAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        var result = await WriteWithResultAsync(address, data, cancellationToken);
        return result.Success;
    }

    public override async Task<PLCWriteResult> WriteWithResultAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            _logger.LogWarning("書き込み要求が拒否されました: 接続されていません");
            return PLCWriteResult.CommunicationFailure("接続されていません");
        }

        try
        {
            _logger.LogDebug("デバイス書き込みを開始します: {DeviceType}{Address}, データサイズ: {DataSize} bytes", address.DeviceType, address.Address, data.Length);

            // デバイスアクセス前の検証
            ValidateDeviceAccess(address);

            var request = CreateWriteRequest(address, data);
            byte[] response;
            int bytesRead;

            // 要求タイムアウトとユーザーの CancellationToken を統合し、応答が無い場合の無限ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            if (_stream != null)
            {
                await _stream.WriteAsync(request, token);
                // 応答をヘッダのデータ長から 1 フレーム分揃えて読む (#24)
                response = await ReadMcTcpFrameAsync(_stream, token) ?? Array.Empty<byte>();
                bytesRead = response.Length;
            }
            else if (_udpClient != null)
            {
                await _udpClient.SendAsync(request, token);
                // ReceiveAsync() はオーバーロード選択によりトークンを無視するため、明示的にトークンを渡す (#23)
                var udpResult = await _udpClient.ReceiveAsync(token);
                response = udpResult.Buffer;
                bytesRead = response.Length;
            }
            else
            {
                _logger.LogWarning("書き込み要求が拒否されました: 通信チャネルが初期化されていません");
                return PLCWriteResult.CommunicationFailure("通信チャネルが初期化されていません");
            }

            // PLC から返されたエラーコードを取得 (#22)
            var errorCode = GetResponseErrorCode(response, bytesRead);
            if (bytesRead >= 13 && errorCode == 0)
            {
                _logger.LogDebug("デバイス書き込みに成功しました: {DeviceType}{Address}", address.DeviceType, address.Address);
                return PLCWriteResult.Ok();
            }

            if (bytesRead >= 13)
            {
                _logger.LogWarning("デバイス書き込みで PLC エラーが返されました: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, PLCErrorCode.GetMessage(errorCode));
                return PLCWriteResult.Error(errorCode);
            }

            _logger.LogWarning("デバイス書き込みに失敗しました: 無効なレスポンスを受信しました - {DeviceType}{Address} (生データ {BytesRead} バイト: {RawData})", address.DeviceType, address.Address, bytesRead, BitConverter.ToString(response, 0, Math.Min(bytesRead, response.Length)));
            return PLCWriteResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            // 未サポートデバイスの例外は再スロー
            _logger.LogError("未サポートデバイスへのアクセスが試行されました: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            // 引数エラーの例外は再スロー
            _logger.LogError("無効なアドレス指定です: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // タイムアウト（ユーザーキャンセルではなく RequestTimeout による打ち切り）
            _logger.LogWarning("デバイス書き込みがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // ユーザーによるキャンセル
            _logger.LogInformation("デバイス書き込みがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "デバイス書き込み中にエラーが発生しました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure($"書き込み中にエラーが発生しました: {ex.Message}");
        }
    }

    private byte[] CreateReadRequest(PLCAddress address)
    {
        if (_seriesInfo.IsBinaryProtocol)
        {
            return CreateBinaryReadRequest(address);
        }
        else
        {
            return CreateASCIIReadRequest(address);
        }
    }

    private byte[] CreateBinaryReadRequest(PLCAddress address)
    {
        // MCプロトコル バイナリ バッチ読み出し要求フレーム
        var frame = new List<byte>();

        // フレームヘッダ
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.Add(_seriesInfo.NetworkNumber); // 要求先ネットワーク番号
        frame.Add(_seriesInfo.StationNumber); // 要求先局番号
        frame.AddRange(BitConverter.GetBytes(_seriesInfo.ModuleIONumber)); // 要求先ユニットI/O番号
        frame.Add(_seriesInfo.MultiDropStationNumber); // 要求先マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)10)); // 要求データ長

        // コマンド
        frame.AddRange(BitConverter.GetBytes((ushort)0x0401)); // バッチ読み出し

        // サブコマンド
        frame.AddRange(BitConverter.GetBytes((ushort)0x0000));

        // デバイスコードとアドレス
        var deviceInfo = GetDeviceInfo(address.DeviceType);
        frame.AddRange(BitConverter.GetBytes(address.Address).Take(3).ToArray()); // 先頭デバイス番号(3バイト)
        frame.Add(deviceInfo.Code); // デバイスコード
        frame.AddRange(BitConverter.GetBytes((ushort)address.Size)); // デバイス点数

        return frame.ToArray();
    }

    private byte[] CreateASCIIReadRequest(PLCAddress address)
    {
        // MCプロトコル ASCII バッチ読み出し要求フレーム
        var deviceInfo = GetDeviceInfo(address.DeviceType);

        var command = $"0401" + // コマンド
                     $"0000" + // サブコマンド
                     $"{address.Address:D6}" + // デバイス番号（6桁）
                     $"{address.DeviceType}" + // デバイスコード
                     $"{address.Size:D4}"; // 点数（4桁）

        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.NetworkNumber:X2}")); // ネットワーク番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.StationNumber:X2}")); // 局番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.ModuleIONumber:X4}")); // モジュールI/O番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.MultiDropStationNumber:X2}")); // マルチドロップ局番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{command.Length:X4}")); // データ長
        frame.AddRange(Encoding.ASCII.GetBytes(command)); // コマンドデータ

        return frame.ToArray();
    }

    private byte[] CreateWriteRequest(PLCAddress address, byte[] data)
    {
        if (_seriesInfo.IsBinaryProtocol)
        {
            return CreateBinaryWriteRequest(address, data);
        }
        else
        {
            return CreateASCIIWriteRequest(address, data);
        }
    }

    private byte[] CreateBinaryWriteRequest(PLCAddress address, byte[] data)
    {
        // MCプロトコル バイナリ バッチ書き込み要求フレーム
        var frame = new List<byte>();

        // フレームヘッダ
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.Add(_seriesInfo.NetworkNumber); // 要求先ネットワーク番号
        frame.Add(_seriesInfo.StationNumber); // 要求先局番号
        frame.AddRange(BitConverter.GetBytes(_seriesInfo.ModuleIONumber)); // 要求先ユニットI/O番号
        frame.Add(_seriesInfo.MultiDropStationNumber); // 要求先マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)(10 + data.Length))); // 要求データ長

        // コマンド
        frame.AddRange(BitConverter.GetBytes((ushort)0x1401)); // バッチ書き込み

        // サブコマンド
        frame.AddRange(BitConverter.GetBytes((ushort)0x0000));

        // デバイスコードとアドレス
        var deviceInfo = GetDeviceInfo(address.DeviceType);
        frame.AddRange(BitConverter.GetBytes(address.Address).Take(3).ToArray()); // 先頭デバイス番号(3バイト)
        frame.Add(deviceInfo.Code); // デバイスコード
        frame.AddRange(BitConverter.GetBytes((ushort)address.Size)); // デバイス点数

        // データ
        frame.AddRange(data);

        return frame.ToArray();
    }

    private byte[] CreateASCIIWriteRequest(PLCAddress address, byte[] data)
    {
        // MCプロトコル ASCII バッチ書き込み要求フレーム
        var deviceInfo = GetDeviceInfo(address.DeviceType);

        var dataHex = Convert.ToHexString(data);
        var command = $"1401" + // コマンド
                     $"0000" + // サブコマンド
                     $"{address.Address:D6}" + // デバイス番号（6桁）
                     $"{address.DeviceType}" + // デバイスコード
                     $"{address.Size:D4}" + // 点数（4桁）
                     dataHex; // データ（16進ASCII）

        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.NetworkNumber:X2}")); // ネットワーク番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.StationNumber:X2}")); // 局番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.ModuleIONumber:X4}")); // モジュールI/O番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{_seriesInfo.MultiDropStationNumber:X2}")); // マルチドロップ局番号
        frame.AddRange(Encoding.ASCII.GetBytes($"{command.Length:X4}")); // データ長
        frame.AddRange(Encoding.ASCII.GetBytes(command)); // コマンドデータ

        return frame.ToArray();
    }

    /// <summary>
    /// MC プロトコル応答から PLC が返したエラーコードを取得します（0 は正常）(#22)。
    /// サブヘッダ "D000" の場合はオフセット 11 のエラーコード、それ以外は末尾付近をフォールバックとして参照します。
    /// フレームが短すぎる場合は不明エラーとして 0xFFFF を返します。
    /// </summary>
    private static ushort GetResponseErrorCode(byte[] response, int length)
    {
        if (length < 13)
        {
            return 0xFFFF; // 不正フレーム → 不明エラー
        }

        // サブヘッダ確認
        if (length >= 4)
        {
            var subHeader = Encoding.ASCII.GetString(response, 0, Math.Min(4, length));
            if (subHeader == "D000")
            {
                // 応答データ長(9-10)の後にエラーコード(11-12)
                return BitConverter.ToUInt16(response, 11);
            }
        }

        // フォールバック: 旧実装との互換
        var fallbackOffset = Math.Min(11, Math.Max(0, length - 2));
        return BitConverter.ToUInt16(response, fallbackOffset);
    }

    private byte[] ExtractDataFromResponse(byte[] response, int length, int dataSize)
    {
        // データ部分はエラーコードの後(13バイト目)から開始
        var dataStart = 13;
        var data = new byte[dataSize];
        if (length > dataStart)
        {
            Array.Copy(response, dataStart, data, 0, Math.Min(dataSize, length - dataStart));
        }
        return data;
    }

    /// <summary>
    /// MC プロトコル（バイナリ）の TCP フレームを、ヘッダのデータ長フィールドから総長を計算して 1 フレーム分揃えて読み取る。
    /// TCP のフレーム分割・結合（ストリーム性）に耐えるための処理 (#24)。
    /// </summary>
    /// <param name="stream">読み取り元のストリーム</param>
    /// <param name="cancellationToken">取り消しトークン</param>
    /// <returns>読み取った 1 フレーム。接続が切断された場合は null。</returns>
    private static async Task<byte[]?> ReadMcTcpFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        // MC バイナリフレーム: サブヘッダ(4) + 固定長(5) + データ長(2, オフセット9) = 11 バイトのヘッダ。
        // データ長フィールドはヘッダ以降のバイト数を示すため、総長 = 11 + データ長。
        const int HeaderSize = 11;

        var header = await ReadExactlyAsync(stream, HeaderSize, cancellationToken);
        if (header == null)
        {
            return null; // 接続クローズ
        }

        var dataLength = BitConverter.ToUInt16(header, 9);
        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null; // 途中で切断
        }

        var frame = new byte[HeaderSize + dataLength];
        Array.Copy(header, 0, frame, 0, HeaderSize);
        Array.Copy(body, 0, frame, HeaderSize, dataLength);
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

    private (byte Code, string Name) GetDeviceInfo(string deviceType)
    {
        var upperDeviceType = deviceType.ToUpper();

        if (_seriesInfo.SupportedDevices.ContainsKey(upperDeviceType))
        {
            var device = _seriesInfo.SupportedDevices[upperDeviceType];
            return (device.Code, upperDeviceType);
        }

        // サポートされていないデバイスの場合は例外をスロー
        throw new NotSupportedException(
            $"デバイス '{deviceType}' は {_seriesInfo.Description} でサポートされていません。" +
            $"サポートされているデバイス: {string.Join(", ", _seriesInfo.SupportedDevices.Keys)}");
    }

    /// <summary>
    /// 指定されたデバイスタイプがサポートされているかチェック
    /// </summary>
    /// <param name="deviceType">デバイスタイプ</param>
    /// <returns>サポートされている場合はtrue</returns>
    public bool IsDeviceSupported(string deviceType)
    {
        var upperDeviceType = deviceType.ToUpper();
        return _seriesInfo.SupportedDevices.ContainsKey(upperDeviceType);
    }

    /// <summary>
    /// デバイスアクセス前の検証を実行
    /// </summary>
    /// <param name="address">PLCアドレス</param>
    /// <exception cref="NotSupportedException">未サポートデバイスの場合</exception>
    /// <exception cref="ArgumentException">無効なアドレスの場合</exception>
    private void ValidateDeviceAccess(PLCAddress address)
    {
        if (string.IsNullOrEmpty(address.DeviceType))
        {
            throw new ArgumentException("デバイスタイプが指定されていません", nameof(address));
        }

        if (!IsDeviceSupported(address.DeviceType))
        {
            throw new NotSupportedException(
                $"デバイス '{address.DeviceType}' は {_seriesInfo.Description} でサポートされていません。" +
                $"サポートされているデバイス: {string.Join(", ", _seriesInfo.SupportedDevices.Keys)}");
        }

        if (address.Address < 0)
        {
            throw new ArgumentException("デバイスアドレスは0以上である必要があります", nameof(address));
        }

        if (address.Size <= 0)
        {
            throw new ArgumentException("アクセスサイズは1以上である必要があります", nameof(address));
        }
    }

    /// <summary>
    /// 指定されたデバイスタイプがワードデバイスかどうかを判定
    /// </summary>
    public bool IsWordDevice(string deviceType)
    {
        var upperDeviceType = deviceType.ToUpper();
        return _seriesInfo.SupportedDevices.ContainsKey(upperDeviceType)
            ? _seriesInfo.SupportedDevices[upperDeviceType].IsWordDevice
            : false;
    }

    /// <summary>
    /// サポートされているデバイスのリストを取得
    /// </summary>
    public IReadOnlyDictionary<string, (byte Code, bool IsWordDevice)> GetSupportedDevices()
    {
        return _seriesInfo.SupportedDevices;
    }
}
