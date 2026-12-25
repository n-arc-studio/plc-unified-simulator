using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;

namespace PLCUnifiedSimulator.Protocols.Keyence;

/// <summary>
/// Keyence KV シリーズ クライアント (#48)。
/// KV 組込み Ethernet の SLMP（MC 互換）は QnA 互換 MC 3E バイナリフレーム
/// （サブヘッダ <c>5000</c> / 応答 <c>D000</c> + コマンド + データ長 + デバイスコード + デバイス番号）
/// を用いるため、既存の三菱 MC 実装の骨格を流用している。
/// </summary>
/// <remarks>
/// 対応デバイス: 内部リレー <c>R</c>（ビット）, 物理 I/O <c>X</c>/<c>Y</c>（ビット）,
/// データメモリ <c>DM</c>（ワード）, タイマ現在値 <c>TM</c>（ワード）, カウンタ現在値 <c>CM</c>（ワード）。
/// <c>TM#1</c> のように <c>#</c> を含む表記も <see cref="ParseAddress"/> で受け付ける。
/// PLC が返すエラーコードは #22 と同じ <see cref="PLCReadResult"/> / <see cref="PLCWriteResult"/> の
/// ErrorCode として呼び出し側に返す。
/// </remarks>
public class KeyenceSLMPProtocol : PLCProtocolBase
{
    /// <summary>Keyence KV 組込み Ethernet（SLMP / MC 互換）の既定ポート番号</summary>
    public const int KeyenceDefaultPort = 4999;

    // MC 3E バイナリフレームの固定長
    private const int HeaderSize = 11;
    private const int DataLengthOffset = 9;
    private const ushort CommandRead = 0x0401;
    private const ushort CommandWrite = 0x1401;
    private const ushort SubCommandWord = 0x0000;
    private const ushort SubCommandBit = 0x0001;

    // 経路パラメータ（ネットワーク0 / PC番号FF / I/O番号03FF / 局番0）
    private const byte NetworkNumber = 0x00;
    private const byte StationNumber = 0xFF;
    private const ushort ModuleIoNumber = 0x03FF;
    private const byte MultiDropStationNumber = 0x00;

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private readonly object _lockObject = new();

    public override string ProtocolName => "Keyence SLMP (KV series)";
    public override int DefaultPort => KeyenceDefaultPort;

    public KeyenceSLMPProtocol(ILogger? logger = null)
        : base(logger ?? NullLogger<KeyenceSLMPProtocol>.Instance)
    {
    }

    #region デバイス定義 (#48)

    /// <summary>
    /// Keyence KV のデバイス定義（デバイスコードとワード/ビットの別）。
    /// KV の MC 互換モードは三菱 MC と同じデバイスコード体系を用いる。
    /// </summary>
    private static readonly Dictionary<string, (byte Code, bool IsWordDevice)> Devices = new()
    {
        ["R"] = (0x90, false),   // 内部リレー（ビット）
        ["X"] = (0x9C, false),   // 物理入力（ビット）
        ["Y"] = (0x9D, false),   // 物理出力（ビット）
        ["DM"] = (0xA8, true),   // データメモリ（ワード）
        ["TM"] = (0xC2, true),   // タイマ現在値（ワード）
        ["CM"] = (0xC5, true),   // カウンタ現在値（ワード）
    };

    /// <summary>サポートされているデバイスタイプの一覧 (#48)。</summary>
    public static IReadOnlyDictionary<string, (byte Code, bool IsWordDevice)> SupportedDevices => Devices;

    /// <summary>指定デバイスタイプがサポートされているか (#48)。</summary>
    public static bool IsDeviceSupported(string deviceType)
        => Devices.ContainsKey(NormalizeDeviceType(deviceType));

    /// <summary>指定デバイスタイプがワードデバイスかどうか (#48)。</summary>
    public static bool IsWordDevice(string deviceType)
        => Devices.TryGetValue(NormalizeDeviceType(deviceType), out var d) && d.IsWordDevice;

    private static string NormalizeDeviceType(string deviceType) => deviceType.ToUpperInvariant();

    #endregion

    #region アドレス解析 (#45/#48)

    // "R100" / "DM100" / "TM#1" / "CM#1" / "X0" / "Y0" を許容（# は任意）
    private static readonly Regex DeviceAddressRegex = new(@"^([A-Za-z]+)#?(\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// Keyence アドレス文字列（例: "R100", "DM100", "TM#1", "X0"）を <see cref="PLCAddress"/> に変換します (#48)。
    /// <c>TM#1</c> のように <c>#</c> を含む表記も許容し、<c>#</c> は除去してデバイス番号として解釈する。
    /// </summary>
    /// <param name="addressString">デバイスタイプ + 番号（例: DM100, TM#1）</param>
    /// <returns>解析されたアドレス</returns>
    /// <exception cref="ArgumentException">アドレス形式が不正な場合</exception>
    public override PLCAddress ParseAddress(string addressString)
    {
        ArgumentNullException.ThrowIfNull(addressString);
        var match = DeviceAddressRegex.Match(addressString.Trim());
        if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            throw new ArgumentException($"Keyence アドレス形式が不正です: '{addressString}'（例: R100, DM100, TM#1, X0）", nameof(addressString));
        }

        return new PLCAddress(match.Groups[1].Value.ToUpperInvariant(), number, 1);
    }

    #endregion

    #region 接続

    public override async Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Keyence SLMP TCP接続を開始します: {IPAddress}:{Port}", ipAddress, port);
            _tcpClient = new TcpClient();
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            await _tcpClient.ConnectAsync(ipAddress, port, timeoutCts.Token);
            _stream = _tcpClient.GetStream();
            _isConnected = true;
            _logger.LogInformation("Keyence SLMP TCP接続に成功しました: {IPAddress}:{Port}", ipAddress, port);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP TCP接続に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Keyence SLMP UDP接続を設定します: {IPAddress}:{Port}", ipAddress, port);
            _udpClient = new UdpClient();
            _udpClient.Connect(ipAddress, port);
            _isConnected = true;
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP UDP接続設定に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task DisconnectAsync()
    {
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

        await Task.CompletedTask;
    }

    #endregion

    #region 読み取り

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
            ValidateDeviceAccess(address);
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            var request = CreateReadRequest(address);
            var response = await SendRequestAsync(request, token);
            var bytesRead = response.Length;

            var errorCode = GetResponseErrorCode(response, bytesRead);
            if (IsResponseFrameValid(bytesRead) && errorCode == 0)
            {
                var plan = GetAccessPlan(address);
                var raw = ExtractDataFromResponse(response, bytesRead, plan.WordCount * 2);
                // ビットデバイスは要求ビット数（Size）相当バイトへ切り詰め、ワードデバイスはそのまま返す
                var data = IsWordDevice(address.DeviceType)
                    ? raw
                    : TrimToBitSize(ShiftBitsRight(raw, plan.BitOffset), address.Size);
                _logger.LogDebug("Keyence 読み取り成功: {DeviceType}{Address}, {DataSize} bytes", address.DeviceType, address.Address, data.Length);
                return PLCReadResult.Ok(data);
            }

            if (IsResponseFrameValid(bytesRead))
            {
                _logger.LogWarning("Keyence 読み取りで PLC エラー: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, PLCErrorCode.GetMessage(errorCode));
                return PLCReadResult.Error(errorCode);
            }

            _logger.LogWarning("Keyence 読み取り失敗: 無効なレスポンス {DeviceType}{Address} ({BytesRead} bytes)", address.DeviceType, address.Address, bytesRead);
            return PLCReadResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            _logger.LogError("未サポートデバイスへのアクセス: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            _logger.LogError("無効なアドレス指定: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Keyence 読み取りがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return PLCReadResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Keyence 読み取りがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCReadResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence 読み取り中にエラー: {DeviceType}{Address}", address.DeviceType, address.Address);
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
            _logger.LogWarning("書き込み要求が拒否されました: 接続されていません");
            return PLCWriteResult.CommunicationFailure("接続されていません");
        }

        try
        {
            ValidateDeviceAccess(address);
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            // ビットデバイスの書き込みはワード単位アクセスのため read-modify-write を行う (#21 と同様)。
            byte[] payload = data;
            if (!IsWordDevice(address.DeviceType))
            {
                var merged = await ReadModifyWriteBitsAsync(address, data, token);
                if (merged == null)
                {
                    return PLCWriteResult.CommunicationFailure("ビットデバイス書き込み前の読み取りに失敗しました");
                }

                payload = merged;
            }

            var request = CreateWriteRequest(address, payload);
            var response = await SendRequestAsync(request, token);
            var bytesRead = response.Length;

            var errorCode = GetResponseErrorCode(response, bytesRead);
            if (IsResponseFrameValid(bytesRead) && errorCode == 0)
            {
                _logger.LogDebug("Keyence 書き込み成功: {DeviceType}{Address}", address.DeviceType, address.Address);
                return PLCWriteResult.Ok();
            }

            if (IsResponseFrameValid(bytesRead))
            {
                _logger.LogWarning("Keyence 書き込みで PLC エラー: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, PLCErrorCode.GetMessage(errorCode));
                return PLCWriteResult.Error(errorCode);
            }

            _logger.LogWarning("Keyence 書き込み失敗: 無効なレスポンス {DeviceType}{Address} ({BytesRead} bytes)", address.DeviceType, address.Address, bytesRead);
            return PLCWriteResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            _logger.LogError("未サポートデバイスへのアクセス: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            _logger.LogError("無効なアドレス指定: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Keyence 書き込みがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Keyence 書き込みがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence 書き込み中にエラー: {DeviceType}{Address}", address.DeviceType, address.Address);
            return PLCWriteResult.CommunicationFailure($"書き込み中にエラーが発生しました: {ex.Message}");
        }
    }

    #endregion

    #region フレーム生成・解析

    private byte[] CreateReadRequest(PLCAddress address)
    {
        var plan = GetAccessPlan(address);
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.Add(NetworkNumber);
        frame.Add(StationNumber);
        frame.AddRange(BitConverter.GetBytes(ModuleIoNumber));
        frame.Add(MultiDropStationNumber);
        frame.AddRange(BitConverter.GetBytes((ushort)10)); // 要求データ長（コマンド〜点数）
        frame.AddRange(BitConverter.GetBytes(CommandRead));
        frame.AddRange(BitConverter.GetBytes(plan.SubCommand));
        frame.AddRange(BitConverter.GetBytes(plan.DeviceNumber).Take(3).ToArray()); // デバイス番号(3バイト)
        frame.Add(Devices[NormalizeDeviceType(address.DeviceType)].Code);
        frame.AddRange(BitConverter.GetBytes((ushort)plan.Count));
        return frame.ToArray();
    }

    private byte[] CreateWriteRequest(PLCAddress address, byte[] data)
    {
        var plan = GetAccessPlan(address);
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000"));
        frame.Add(NetworkNumber);
        frame.Add(StationNumber);
        frame.AddRange(BitConverter.GetBytes(ModuleIoNumber));
        frame.Add(MultiDropStationNumber);
        frame.AddRange(BitConverter.GetBytes((ushort)(10 + data.Length)));
        frame.AddRange(BitConverter.GetBytes(CommandWrite));
        frame.AddRange(BitConverter.GetBytes(plan.SubCommand));
        frame.AddRange(BitConverter.GetBytes(plan.DeviceNumber).Take(3).ToArray());
        frame.Add(Devices[NormalizeDeviceType(address.DeviceType)].Code);
        frame.AddRange(BitConverter.GetBytes((ushort)plan.Count));
        frame.AddRange(data);
        return frame.ToArray();
    }

    /// <summary>
    /// デバイスアクセスの転送計画（サブコマンド・デバイス番号・点数・ビットオフセット）を計算する (#21 と同様)。
    /// ワードデバイスはそのまま（サブコマンド 0x0000）、ビットデバイスはワードアドレスへ変換しサブコマンド 0x0001 を使う。
    /// </summary>
    private static (ushort SubCommand, int DeviceNumber, int Count, int BitOffset, int WordCount) GetAccessPlan(PLCAddress address)
    {
        if (IsWordDevice(address.DeviceType))
        {
            return (SubCommandWord, address.Address, address.Size, 0, address.Size);
        }

        var startWord = address.Address / 16;
        var bitOffset = address.Address % 16;
        var wordCount = (bitOffset + address.Size + 15) / 16;
        return (SubCommandBit, startWord, wordCount, bitOffset, wordCount);
    }

    private async Task<byte[]> SendRequestAsync(byte[] request, CancellationToken cancellationToken)
    {
        if (_stream != null)
        {
            await _stream.WriteAsync(request, cancellationToken);
            return await ReadSlmpTcpFrameAsync(_stream, cancellationToken) ?? Array.Empty<byte>();
        }

        if (_udpClient != null)
        {
            await _udpClient.SendAsync(request, cancellationToken);
            var udpResult = await _udpClient.ReceiveAsync(cancellationToken);
            return udpResult.Buffer;
        }

        throw new InvalidOperationException("通信チャネルが初期化されていません");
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

    /// <summary>応答フレームが解析可能な長さか（サブヘッダ4 + 固定5 + エラーコード2 = 11）。</summary>
    private static bool IsResponseFrameValid(int length) => length >= 13;

    /// <summary>応答から PLC エラーコードを取得（0 は正常、不正フレームは 0xFFFF）。</summary>
    private static ushort GetResponseErrorCode(byte[] response, int length)
    {
        if (length < 13)
        {
            return 0xFFFF;
        }

        return BitConverter.ToUInt16(response, 11);
    }

    private static byte[] ExtractDataFromResponse(byte[] response, int length, int dataSize)
    {
        const int dataStart = 13;
        var data = new byte[dataSize];
        if (length > dataStart)
        {
            Array.Copy(response, dataStart, data, 0, Math.Min(dataSize, length - dataStart));
        }

        return data;
    }

    /// <summary>ビットベクトルを要求ビット数（bitCount）相当のバイト数へ切り詰め、要求を超える上位ビット（近傍ビット）をクリアします。</summary>
    private static byte[] TrimToBitSize(byte[] bits, int bitCount)
    {
        var byteCount = (bitCount + 7) / 8;
        var result = new byte[byteCount];
        Array.Copy(bits, result, Math.Min(byteCount, bits.Length));

        // 要求ビット数を超える上位ビット（同一ワード内の近傍ビット）をクリアする
        var extraBits = bitCount % 8;
        if (extraBits != 0 && byteCount > 0)
        {
            result[byteCount - 1] &= (byte)((1 << extraBits) - 1);
        }

        return result;
    }

    /// <summary>ビットベクトル（リトルエンディアン）を bitOffset 分だけ右シフト (#21 と同様)。</summary>
    private static byte[] ShiftBitsRight(byte[] raw, int bitOffset)
    {
        var result = new byte[raw.Length];
        for (int i = bitOffset; i < raw.Length * 8; i++)
        {
            if ((raw[i / 8] & (1 << (i % 8))) != 0)
            {
                var dst = i - bitOffset;
                result[dst / 8] |= (byte)(1 << (dst % 8));
            }
        }

        return result;
    }

    /// <summary>ビットベクトルの bitOffset から bitCount ビット分を data の下位ビットで上書き (#21 と同様)。</summary>
    private static void MergeBits(byte[] raw, int bitOffset, byte[] data, int bitCount)
    {
        for (int i = 0; i < bitCount; i++)
        {
            var dst = bitOffset + i;
            if (dst >= raw.Length * 8)
            {
                break;
            }

            var srcByte = i / 8;
            var bitVal = srcByte < data.Length && (data[srcByte] & (1 << (i % 8))) != 0;
            if (bitVal)
            {
                raw[dst / 8] |= (byte)(1 << (dst % 8));
            }
            else
            {
                raw[dst / 8] &= (byte)~(1 << (dst % 8));
            }
        }
    }

    /// <summary>ビットデバイス書き込み用の read-modify-write (#21 と同様)。読み取り失敗時は null。</summary>
    private async Task<byte[]?> ReadModifyWriteBitsAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken)
    {
        var plan = GetAccessPlan(address);
        var readRequest = CreateReadRequest(address);
        var response = await SendRequestAsync(readRequest, cancellationToken);
        var bytesRead = response.Length;
        var errorCode = GetResponseErrorCode(response, bytesRead);
        if (!IsResponseFrameValid(bytesRead) || errorCode != 0)
        {
            _logger.LogWarning("ビットデバイス書き込み前の読み取りに失敗: {DeviceType}{Address} - 0x{ErrorCode:X4}", address.DeviceType, address.Address, errorCode);
            return null;
        }

        var raw = ExtractDataFromResponse(response, bytesRead, plan.WordCount * 2);
        MergeBits(raw, plan.BitOffset, data, address.Size);
        return raw;
    }

    #endregion

    #region 検証

    private static void ValidateDeviceAccess(PLCAddress address)
    {
        if (string.IsNullOrEmpty(address.DeviceType))
        {
            throw new ArgumentException("デバイスタイプが指定されていません", nameof(address));
        }

        if (!IsDeviceSupported(address.DeviceType))
        {
            throw new NotSupportedException(
                $"デバイス '{address.DeviceType}' は Keyence KV でサポートされていません。" +
                $"サポートされているデバイス: {string.Join(", ", Devices.Keys)}");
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

    #endregion
}
