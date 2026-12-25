using System.Globalization;
using System.Text;

namespace PLCUnifiedSimulator.Protocols.Mitsubishi;

/// <summary>
/// MC プロトコル ASCII フレームのエンコード/デコードを提供します (#20)。
/// クライアント要求生成とシミュレータ解析/応答生成で同一のフォーマットを共有します。
///
/// 要求レイアウト（すべて ASCII 文字）:
///   "5000"(4) + net(2) + station(2) + moduleIO(4) + multidrop(2) + dataLen(4) + command
///   command = cmd(4) + subCmd(4) + deviceNumber(6) + deviceCode(英字) + count(4) + [data(16進ASCII)]
///
/// 応答レイアウト（すべて ASCII 文字）:
///   "D000"(4) + net(2) + station(2) + moduleIO(4) + multidrop(2) + dataLen(4) + errCode(4) + [data(16進ASCII)]
/// </summary>
public static class MitsubishiAsciiCodec
{
    public const string RequestSubHeader = "5000";
    public const string ResponseSubHeader = "D000";

    // 応答データ長フィールドのオフセット（文字数）: "D000"(4)+net(2)+station(2)+moduleIO(4)+multidrop(2)
    private const int RespDataLenOffset = 14;

    // 応答のオフセット（文字数）
    private const int RespErrCodeOffset = 18; // "D000"(4)+net(2)+station(2)+moduleIO(4)+multidrop(2)+dataLen(4)
    private const int RespErrCodeLength = 4;
    private const int RespMinLength = RespErrCodeOffset + RespErrCodeLength; // 22

    /// <summary>応答の固定ヘッダ長（ペイロード前の文字数）。TCP フレーム境界判定に使用 (#26)。</summary>
    public const int ResponseHeaderLength = RespErrCodeOffset; // 18

    // 要求コマンドのオフセット（文字数）
    private const int ReqCommandOffset = 18; // "5000"(4)+net(2)+station(2)+moduleIO(4)+multidrop(2)+dataLen(4)

    /// <summary>
    /// バッチ読み出し要求フレームを生成します。
    /// </summary>
    public static byte[] BuildReadRequest(MitsubishiPLCSeriesInfo info, ushort subCommand, int deviceNumber, string deviceCode, int count)
    {
        var command = $"0401{subCommand:X4}{deviceNumber:D6}{deviceCode}{count:D4}";
        return BuildRequestFrame(info, command);
    }

    /// <summary>
    /// バッチ書き込み要求フレームを生成します。
    /// </summary>
    public static byte[] BuildWriteRequest(MitsubishiPLCSeriesInfo info, ushort subCommand, int deviceNumber, string deviceCode, int count, byte[] data)
    {
        var dataHex = Convert.ToHexString(data);
        var command = $"1401{subCommand:X4}{deviceNumber:D6}{deviceCode}{count:D4}{dataHex}";
        return BuildRequestFrame(info, command);
    }

    private static byte[] BuildRequestFrame(MitsubishiPLCSeriesInfo info, string command)
    {
        var sb = new StringBuilder();
        sb.Append(RequestSubHeader);
        sb.Append($"{info.NetworkNumber:X2}");
        sb.Append($"{info.StationNumber:X2}");
        sb.Append($"{info.ModuleIONumber:X4}");
        sb.Append($"{info.MultiDropStationNumber:X2}");
        sb.Append($"{command.Length:X4}");
        sb.Append(command);
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// ASCII 要求フレームを解析します。
    /// </summary>
    public static bool TryParseRequest(byte[] frame, int length, out ushort command, out ushort subCommand, out int deviceNumber, out string deviceCode, out int count, out byte[] data)
    {
        command = 0;
        subCommand = 0;
        deviceNumber = 0;
        deviceCode = string.Empty;
        count = 0;
        data = Array.Empty<byte>();

        if (length < ReqCommandOffset + 4)
        {
            return false;
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);
        if (!text.StartsWith(RequestSubHeader, StringComparison.Ordinal))
        {
            return false;
        }

        // コマンド（4桁 16進）
        if (!ushort.TryParse(text.Substring(ReqCommandOffset, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out command))
        {
            return false;
        }

        // サブコマンド（4桁 16進）
        if (!ushort.TryParse(text.Substring(ReqCommandOffset + 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out subCommand))
        {
            return false;
        }

        // デバイス番号（数字）→ デバイスコード（英字）→ 点数（4桁数字）の順で可変長を吸収
        var pos = ReqCommandOffset + 8;
        var numStart = pos;
        while (pos < text.Length && char.IsDigit(text[pos]))
        {
            pos++;
        }

        if (pos == numStart || !int.TryParse(text.Substring(numStart, pos - numStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out deviceNumber))
        {
            return false;
        }

        var codeStart = pos;
        while (pos < text.Length && char.IsLetter(text[pos]))
        {
            pos++;
        }

        deviceCode = text.Substring(codeStart, pos - codeStart).ToUpperInvariant();
        if (deviceCode.Length == 0)
        {
            return false;
        }

        if (pos + 4 > text.Length || !int.TryParse(text.Substring(pos, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
        {
            return false;
        }

        pos += 4;

        // 書き込みデータの残り（16進 ASCII）
        if (pos < text.Length)
        {
            var dataHex = text.Substring(pos);
            try
            {
                data = Convert.FromHexString(dataHex);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 正常応答フレームを生成します。
    /// </summary>
    public static byte[] BuildSuccessResponse(byte[] data)
    {
        var payload = $"0000{Convert.ToHexString(data)}"; // errCode(0) + data
        return BuildResponseFrame(payload);
    }

    /// <summary>
    /// エラー応答フレームを生成します。
    /// </summary>
    public static byte[] BuildErrorResponse(ushort errorCode)
    {
        return BuildResponseFrame($"{errorCode:X4}");
    }

    private static byte[] BuildResponseFrame(string payload)
    {
        var sb = new StringBuilder();
        sb.Append(ResponseSubHeader);
        sb.Append("00"); // 応答元ネットワーク番号
        sb.Append("FF"); // 応答元局番号
        sb.Append("03FF"); // 応答元ユニットI/O番号
        sb.Append("00"); // 応答元マルチドロップ局番号
        sb.Append($"{payload.Length:X4}"); // 応答データ長（文字数）
        sb.Append(payload);
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// ASCII 応答からエラーコードを取得します（0 は正常、解析不能は 0xFFFF）。
    /// </summary>
    public static ushort ParseResponseErrorCode(byte[] frame, int length)
    {
        if (length < RespMinLength)
        {
            return 0xFFFF;
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);
        if (!text.StartsWith(ResponseSubHeader, StringComparison.Ordinal))
        {
            return 0xFFFF;
        }

        if (!ushort.TryParse(text.Substring(RespErrCodeOffset, RespErrCodeLength), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var errorCode))
        {
            return 0xFFFF;
        }

        return errorCode;
    }

    /// <summary>
    /// ASCII 応答からデータ部（16進 ASCII をデコード）を取得します。
    /// </summary>
    public static byte[] ParseResponseData(byte[] frame, int length)
    {
        if (length <= RespMinLength)
        {
            return Array.Empty<byte>();
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);
        var dataHex = text.Substring(RespMinLength);
        try
        {
            return Convert.FromHexString(dataHex);
        }
        catch (FormatException)
        {
            return Array.Empty<byte>();
        }
    }

    /// <summary>
    /// ASCII フレームヘッダからペイロード長（文字数）を解析します。TCP ストリーム上のフレーム境界判定に使用します (#26)。
    /// 要求（サブヘッダ "5000"）・応答（サブヘッダ "D000"）のいずれでも、オフセット 14 の 4 文字（16 進）がペイロード長です。
    /// ヘッダは <see cref="ResponseHeaderLength"/> 文字以上必要です。
    /// </summary>
    public static bool TryParseDataLength(byte[] header, int headerLength, out int dataLength)
    {
        dataLength = 0;
        if (headerLength < ResponseHeaderLength)
        {
            return false;
        }

        var text = Encoding.ASCII.GetString(header, 0, ResponseHeaderLength);
        if (!text.StartsWith(RequestSubHeader, StringComparison.Ordinal) &&
            !text.StartsWith(ResponseSubHeader, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(text.Substring(RespDataLenOffset, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out dataLength);
    }
}
