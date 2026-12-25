namespace PLCUnifiedSimulator.Core;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// シナリオファイルで定義される単一デバイスの初期値を表します (#28)。
/// </summary>
public sealed class ScenarioDevice
{
    /// <summary>
    /// デバイスタイプ（例: "D", "M", "TN", "DM", "WR"）
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// デバイスアドレス番号
    /// </summary>
    [JsonPropertyName("address")]
    public int Address { get; set; }

    /// <summary>
    /// 設定値。数値 (short / ushort / int / float) または真偽値。
    /// <c>format</c> が <c>"hex"</c> の場合は <c>"0x1234"</c> のような文字列も許容します。
    /// </summary>
    [JsonPropertyName("value")]
    public JsonElement Value { get; set; }

    /// <summary>
    /// 値の解釈書式 (short | ushort | int | float | bool | hex)。省略時は型から推定します。
    /// </summary>
    [JsonPropertyName("format")]
    public string? Format { get; set; }

    /// <summary>
    /// シナリオの値を、シミュレータのメモリへ書き込むためのバイト列 (リトルエンディアン) に変換します。
    /// </summary>
    /// <returns>デバイス値を表すバイト列</returns>
    /// <exception cref="InvalidOperationException">値を解釈できない場合</exception>
    public byte[] ToBytes()
    {
        var format = (Format ?? string.Empty).ToLowerInvariant();

        // 真偽値 → 2 バイト (0 / 1)
        if (Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return BitConverter.GetBytes((ushort)(Value.GetBoolean() ? 1 : 0));
        }

        if (Value.ValueKind == JsonValueKind.String)
        {
            var s = Value.GetString() ?? string.Empty;

            if (format == "hex")
            {
                return HexToBytes(s);
            }

            if (bool.TryParse(s, out var b))
            {
                return BitConverter.GetBytes((ushort)(b ? 1 : 0));
            }

            // 0x 接頭辞のみの文字列も hex として扱う
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return BitConverter.GetBytes((ushort)Convert.ToUInt64(s[2..], 16));
            }

            return NumberToBytes(double.Parse(s, CultureInfo.InvariantCulture), format);
        }

        if (Value.ValueKind == JsonValueKind.Number)
        {
            return NumberToBytes(Value.GetDouble(), format);
        }

        throw new InvalidOperationException($"シナリオデバイス {Type}{Address} の値を解釈できません。");
    }

    private static byte[] NumberToBytes(double number, string format)
    {
        return format switch
        {
            "float" => BitConverter.GetBytes((float)number),
            "int" => BitConverter.GetBytes((int)number),
            "bool" => BitConverter.GetBytes((ushort)(number != 0 ? 1 : 0)),
            _ => BitConverter.GetBytes((ushort)(int)number), // short / ushort
        };
    }

    /// <summary>
    /// <c>"0x1234"</c> のような 16 進文字列を、そのままのバイト列 (大端表記をそのまま解釈) に変換します。
    /// </summary>
    private static byte[] HexToBytes(string hex)
    {
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            hex = hex[2..];
        }

        if (hex.Length % 2 == 1)
        {
            hex = "0" + hex;
        }

        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        return bytes;
    }

    /// <summary>
    /// シミュレータメモリ内のバイト列から、スナップショット用の <see cref="ScenarioDevice"/> を生成します。
    /// 2 バイトは ushort、4 バイトは int として数値化し、それ以外は 16 進文字列で表現します。
    /// </summary>
    public static ScenarioDevice FromBytes(string type, int address, byte[] bytes)
    {
        if (bytes.Length == 2)
        {
            return new ScenarioDevice
            {
                Type = type,
                Address = address,
                Value = JsonSerializer.SerializeToElement(BitConverter.ToUInt16(bytes, 0)),
                Format = "ushort",
            };
        }

        if (bytes.Length == 4)
        {
            return new ScenarioDevice
            {
                Type = type,
                Address = address,
                Value = JsonSerializer.SerializeToElement(BitConverter.ToInt32(bytes, 0)),
                Format = "int",
            };
        }

        return new ScenarioDevice
        {
            Type = type,
            Address = address,
            Value = JsonSerializer.SerializeToElement("0x" + BitConverter.ToString(bytes).Replace("-", string.Empty)),
            Format = "hex",
        };
    }
}

/// <summary>
/// シミュレータのデバイス初期値を定義するシナリオを表します (#28)。
/// JSON ファイルとして読み書きでき、同一条件での再テストや CI での再現に利用します。
/// </summary>
public sealed class SimulationScenario
{
    /// <summary>
    /// シナリオ名
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// プロトコル (Mitsubishi / Omron)
    /// </summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; set; } = "Mitsubishi";

    /// <summary>
    /// シリーズ名（三菱のみ。省略可）
    /// </summary>
    [JsonPropertyName("series")]
    public string? Series { get; set; }

    /// <summary>
    /// デバイス初期値のリスト
    /// </summary>
    [JsonPropertyName("devices")]
    public List<ScenarioDevice> Devices { get; set; } = new();
}
