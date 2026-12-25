using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Console;

/// <summary>
/// 非対話のクライアントコマンド (<c>read</c> / <c>write</c> / <c>list-devices</c> / <c>status</c>) を実装する (#32)。
/// 起動中のシミュレータへ対話メニューを経ずにデバイス値を読み書きでき、CI やスクリプトから利用できる。
/// 終了コード: 0=成功 / 1=失敗（接続不能・PLC エラー）/ 2=エラー（引数不正・想定外例外）。
/// </summary>
public static class CliClient
{
    /// <summary>成功</summary>
    public const int ExitSuccess = 0;

    /// <summary>失敗（接続できない、または PLC からエラーが返った）</summary>
    public const int ExitFailure = 1;

    /// <summary>エラー（引数が不正、または想定外例外）</summary>
    public const int ExitError = 2;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly string[] SupportedFormats = { "short", "ushort", "int", "float", "bool", "hex" };

    private static readonly Regex AddressRegex = new(@"^([A-Za-z]+)(\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// 引数付きクライアントコマンドを 1 つ実行し、終了コードを返す。
    /// 出力は <paramref name="stdout"/> / <paramref name="stderr"/> に書き出す（テストで検証可能）。
    /// </summary>
    public static async Task<int> RunAsync(string command, IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr)
    {
        CliOptions options;
        try
        {
            options = CliOptions.Parse(command, args);
        }
        catch (CliArgumentException ex)
        {
            await stderr.WriteLineAsync($"エラー: {ex.Message}");
            return ExitError;
        }

        try
        {
            return command switch
            {
                "read" => await ReadAsync(options, stdout),
                "write" => await WriteAsync(options, stdout),
                "list-devices" => await ListDevicesAsync(options, stdout),
                "status" => await StatusAsync(options, stdout),
                _ => ExitError,
            };
        }
        catch (CliArgumentException ex)
        {
            // アドレス / シリーズ / 値の解析エラー
            await stderr.WriteLineAsync($"エラー: {ex.Message}");
            return ExitError;
        }
        catch (Exception ex)
        {
            await stderr.WriteLineAsync($"エラー: {ex.Message}");
            return ExitError;
        }
    }

    private static async Task<int> ReadAsync(CliOptions o, TextWriter stdout)
    {
        // 接続前にアドレスを検証（不正なら connect せず 2 を返す）
        var address = ParseAddress(o.Address!);
        var protocol = CreateProtocol(o);
        var port = o.Port ?? protocol.DefaultPort;

        bool connected = o.Udp
            ? await protocol.ConnectUdpAsync(o.Host, port)
            : await protocol.ConnectAsync(o.Host, port);
        if (!connected)
        {
            await EmitFailureAsync(o, stdout, $"接続できません: {o.Host}:{port}", null);
            return ExitFailure;
        }

        try
        {
            var result = await protocol.ReadWithResultAsync(address);
            if (result.Success)
            {
                var data = result.Data ?? Array.Empty<byte>();
                var formatted = FormatData(data, o.Format);
                if (o.Json)
                {
                    await stdout.WriteLineAsync(JsonSerializer.Serialize(new
                    {
                        command = "read",
                        success = true,
                        protocol = o.Protocol,
                        transport = o.Udp ? "udp" : "tcp",
                        address = address.ToString(),
                        format = o.Format,
                        value = JsonValue(data, o.Format),
                        raw = ToHex(data),
                    }, JsonOptions));
                }
                else
                {
                    await stdout.WriteLineAsync($"{address} = {formatted}");
                }

                return ExitSuccess;
            }

            await EmitFailureAsync(o, stdout, $"読み取り失敗: {result.ErrorMessage}", result.ErrorCode);
            return ExitFailure;
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    private static async Task<int> WriteAsync(CliOptions o, TextWriter stdout)
    {
        var address = ParseAddress(o.Address!);
        var data = ParseValue(o.Value!);
        var protocol = CreateProtocol(o);
        var port = o.Port ?? protocol.DefaultPort;

        bool connected = o.Udp
            ? await protocol.ConnectUdpAsync(o.Host, port)
            : await protocol.ConnectAsync(o.Host, port);
        if (!connected)
        {
            await EmitFailureAsync(o, stdout, $"接続できません: {o.Host}:{port}", null);
            return ExitFailure;
        }

        try
        {
            var result = await protocol.WriteWithResultAsync(address, data);
            if (result.Success)
            {
                if (o.Json)
                {
                    await stdout.WriteLineAsync(JsonSerializer.Serialize(new
                    {
                        command = "write",
                        success = true,
                        protocol = o.Protocol,
                        transport = o.Udp ? "udp" : "tcp",
                        address = address.ToString(),
                        value = o.Value,
                    }, JsonOptions));
                }
                else
                {
                    await stdout.WriteLineAsync($"✓ {address} に {o.Value} を書き込みました");
                }

                return ExitSuccess;
            }

            await EmitFailureAsync(o, stdout, $"書き込み失敗: {result.ErrorMessage}", result.ErrorCode);
            return ExitFailure;
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    private static async Task<int> StatusAsync(CliOptions o, TextWriter stdout)
    {
        // プロトコルハンドシェイクではなく TCP ポート疎通で「起動しているか」を判定する（プロトコル非依存）。
        int port = o.Port ?? (o.Protocol == "omron" ? 9600 : 5000);
        bool listening;
        string? detail = null;

        using (var probe = new TcpClient())
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await probe.ConnectAsync(o.Host, port, cts.Token);
                listening = true;
            }
            catch (Exception ex)
            {
                listening = false;
                detail = ex.Message;
            }
        }

        if (o.Json)
        {
            await stdout.WriteLineAsync(JsonSerializer.Serialize(new
            {
                command = "status",
                listening,
                host = o.Host,
                port,
                detail = listening ? null : detail,
            }, JsonOptions));
        }
        else
        {
            await stdout.WriteLineAsync(listening
                ? $"{o.Host}:{port} は起動しています"
                : $"{o.Host}:{port} は起動していません");
        }

        return listening ? ExitSuccess : ExitFailure;
    }

    private static async Task<int> ListDevicesAsync(CliOptions o, TextWriter stdout)
    {
        var rows = new List<(string Type, string Code, string Kind)>();
        string seriesLabel = string.Empty;

        if (o.Protocol == "omron")
        {
            // FINS のデバイス表はシミュレータが保持している（接続不要・メタデータのみ）。
            var simulator = new OmronFINSSimulator();
            foreach (var kv in simulator.GetSupportedDevices())
            {
                rows.Add((kv.Key, $"0x{kv.Value:X2}", "device"));
            }
        }
        else
        {
            var series = ParseSeries(o.Series);
            seriesLabel = series.ToString();
            var protocol = new MitsubishiMCProtocol(series);
            foreach (var kv in protocol.GetSupportedDevices())
            {
                rows.Add((kv.Key, $"0x{kv.Value.Code:X2}", kv.Value.IsWordDevice ? "word" : "bit"));
            }
        }

        if (o.Json)
        {
            await stdout.WriteLineAsync(JsonSerializer.Serialize(new
            {
                command = "list-devices",
                protocol = o.Protocol,
                series = string.IsNullOrEmpty(seriesLabel) ? null : seriesLabel,
                devices = rows.Select(r => new { type = r.Type, code = r.Code, kind = r.Kind }),
            }, JsonOptions));
        }
        else
        {
            string header = string.IsNullOrEmpty(seriesLabel)
                ? $"サポートデバイス一覧 ({o.Protocol}):"
                : $"サポートデバイス一覧 ({o.Protocol}, {seriesLabel}):";
            await stdout.WriteLineAsync(header);
            foreach (var r in rows)
            {
                await stdout.WriteLineAsync($"  {r.Type,-6} code={r.Code,-6} {r.Kind}");
            }
        }

        return ExitSuccess;
    }

    private static async Task EmitFailureAsync(CliOptions o, TextWriter stdout, string message, ushort? errorCode)
    {
        if (o.Json)
        {
            await stdout.WriteLineAsync(JsonSerializer.Serialize(new
            {
                command = o.Command,
                success = false,
                protocol = o.Protocol,
                error = message,
                errorCode = errorCode.HasValue ? $"0x{errorCode.Value:X4}" : null,
            }, JsonOptions));
        }
        else
        {
            await stdout.WriteLineAsync(message);
        }
    }

    private static IPLCProtocol CreateProtocol(CliOptions o)
    {
        if (o.Protocol == "omron")
        {
            return new OmronFINSProtocol();
        }

        return new MitsubishiMCProtocol(ParseSeries(o.Series));
    }

    private static MitsubishiPLCSeries ParseSeries(string? series)
    {
        var name = string.IsNullOrEmpty(series) ? "QJ71E71_Binary_Station1" : series;
        if (Enum.TryParse(name, ignoreCase: true, out MitsubishiPLCSeries parsed))
        {
            return parsed;
        }

        var available = string.Join(", ", Enum.GetNames<MitsubishiPLCSeries>());
        throw new CliArgumentException($"不明なシリーズ '{name}' です。利用可能: {available}");
    }

    private static PLCAddress ParseAddress(string raw)
    {
        var match = AddressRegex.Match(raw.Trim());
        if (!match.Success)
        {
            throw new CliArgumentException($"アドレス形式が不正です: '{raw}'（例: D100, DM100, M100）");
        }

        return new PLCAddress(match.Groups[1].Value.ToUpperInvariant(), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 1);
    }

    private static byte[] ParseValue(string raw)
    {
        raw = raw.Trim();
        ushort value;
        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            value = 1;
        }
        else if (raw.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            value = 0;
        }
        else if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexValue))
        {
            value = hexValue;
        }
        else if (ushort.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var decValue))
        {
            value = decValue;
        }
        else
        {
            throw new CliArgumentException($"値の形式が不正です: '{raw}'（10 進 / 0x16 進 / true / false）");
        }

        return BitConverter.GetBytes(value);
    }

    private static string FormatData(byte[] data, string format)
    {
        switch (format)
        {
            case "hex":
                return ToHex(data);
            case "ushort":
                return data.Length >= 2 ? BitConverter.ToUInt16(data, 0).ToString(CultureInfo.InvariantCulture) : TooShort(data);
            case "int":
                return data.Length >= 4 ? BitConverter.ToInt32(data, 0).ToString(CultureInfo.InvariantCulture) : TooShort(data);
            case "float":
                return data.Length >= 4 ? BitConverter.ToSingle(data, 0).ToString(CultureInfo.InvariantCulture) : TooShort(data);
            case "bool":
                return data.Length > 0 && data[0] != 0 ? "true" : "false";
            default: // short
                return data.Length >= 2 ? BitConverter.ToInt16(data, 0).ToString(CultureInfo.InvariantCulture) : TooShort(data);
        }
    }

    private static string TooShort(byte[] data) => $"<{data.Length} bytes>";

    /// <summary>
    /// JSON 出力用の値。数値フォーマットでは数値そのもの、bool は真偽値、hex は 16 進文字列を返す。
    /// </summary>
    private static object JsonValue(byte[] data, string format)
    {
        switch (format)
        {
            case "hex":
                return ToHex(data);
            case "bool":
                return data.Length > 0 && data[0] != 0;
            case "ushort":
                return data.Length >= 2 ? (object)BitConverter.ToUInt16(data, 0) : TooShort(data);
            case "int":
                return data.Length >= 4 ? (object)BitConverter.ToInt32(data, 0) : TooShort(data);
            case "float":
                return data.Length >= 4 ? (object)BitConverter.ToSingle(data, 0) : TooShort(data);
            default: // short
                return data.Length >= 2 ? (object)BitConverter.ToInt16(data, 0) : TooShort(data);
        }
    }

    private static string ToHex(byte[] data) => "0x" + BitConverter.ToString(data).Replace("-", string.Empty);

    /// <summary>コマンドラインオプションの解析結果。</summary>
    private sealed class CliOptions
    {
        public string Command { get; private set; } = string.Empty;
        public string Protocol { get; private set; } = "mitsubishi";
        public string? Series { get; private set; }
        public string? Address { get; private set; }
        public string? Value { get; private set; }
        public string Format { get; private set; } = "short";
        public string Host { get; private set; } = "127.0.0.1";
        public int? Port { get; private set; }
        public bool Udp { get; private set; }
        public bool Json { get; private set; }

        public static CliOptions Parse(string command, IReadOnlyList<string> args)
        {
            var options = new CliOptions { Command = command };

            for (int i = 0; i < args.Count; i++)
            {
                switch (args[i])
                {
                    case "--protocol":
                        options.Protocol = Need(args, ref i).ToLowerInvariant();
                        break;
                    case "--series":
                        options.Series = Need(args, ref i);
                        break;
                    case "--address":
                        options.Address = Need(args, ref i);
                        break;
                    case "--value":
                        options.Value = Need(args, ref i);
                        break;
                    case "--format":
                        options.Format = Need(args, ref i).ToLowerInvariant();
                        break;
                    case "--host":
                        options.Host = Need(args, ref i);
                        break;
                    case "--port":
                        if (!int.TryParse(Need(args, ref i), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port))
                        {
                            throw new CliArgumentException("--port は数値で指定してください");
                        }

                        options.Port = port;
                        break;
                    case "--udp":
                        options.Udp = true;
                        break;
                    case "--json":
                        options.Json = true;
                        break;
                    default:
                        throw new CliArgumentException($"不明なオプション: {args[i]}");
                }
            }

            if (options.Protocol is not ("mitsubishi" or "omron"))
            {
                throw new CliArgumentException($"不明なプロトコル '{options.Protocol}' です（mitsubishi / omron）");
            }

            if (!SupportedFormats.Contains(options.Format))
            {
                throw new CliArgumentException($"不明なフォーマット '{options.Format}' です（{string.Join(" / ", SupportedFormats)}）");
            }

            switch (command)
            {
                case "read":
                    if (string.IsNullOrEmpty(options.Address))
                    {
                        throw new CliArgumentException("read には --address が必要です");
                    }

                    break;
                case "write":
                    if (string.IsNullOrEmpty(options.Address))
                    {
                        throw new CliArgumentException("write には --address が必要です");
                    }

                    if (string.IsNullOrEmpty(options.Value))
                    {
                        throw new CliArgumentException("write には --value が必要です");
                    }

                    break;
            }

            return options;
        }

        private static string Need(IReadOnlyList<string> args, ref int i)
        {
            if (i + 1 >= args.Count)
            {
                throw new CliArgumentException($"オプション {args[i]} に値がありません");
            }

            i++;
            return args[i];
        }
    }

    /// <summary>引数解析エラーを表す例外（終了コード 2 にマップされる）。</summary>
    private sealed class CliArgumentException : Exception
    {
        public CliArgumentException(string message) : base(message)
        {
        }
    }
}
