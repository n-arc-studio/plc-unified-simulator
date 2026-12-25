namespace PLCUnifiedSimulator.Simulators;

using System.Text.Json;
using PLCUnifiedSimulator.Core;

/// <summary>
/// シナリオファイルの読み書きと、シミュレータへの適用・差分比較を提供します (#28)。
/// </summary>
public static class ScenarioIO
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>
    /// JSON シナリオファイルを読み込みます。
    /// </summary>
    /// <param name="path">シナリオファイルのパス</param>
    /// <returns>読み込んだシナリオ</returns>
    /// <exception cref="InvalidDataException">ファイルが存在しない、または解析できない場合</exception>
    public static SimulationScenario LoadScenario(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"シナリオファイルが見つかりません: {path}");
        }

        var json = File.ReadAllText(path);
        var scenario = JsonSerializer.Deserialize<SimulationScenario>(json, SerializerOptions)
            ?? throw new InvalidDataException($"シナリオファイルを解析できませんでした: {path}");

        return scenario;
    }

    /// <summary>
    /// シナリオを JSON ファイルへ保存します。
    /// </summary>
    public static void SaveScenario(string path, SimulationScenario scenario)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(scenario, SerializerOptions);
        File.WriteAllText(path, json);
    }

    /// <summary>
    /// シナリオのデバイス初期値をシミュレータへ適用します。
    /// </summary>
    public static void ApplyScenario(IPLCSimulator simulator, SimulationScenario scenario)
    {
        foreach (var device in scenario.Devices)
        {
            var address = new PLCAddress(device.Type, device.Address);
            simulator.SetDeviceValue(address, device.ToBytes());
        }
    }

    /// <summary>
    /// 期待値シナリオと実測（スナップショット）シナリオを比較し、差分を返します。
    /// 比較は各デバイスのバイト列表現で行うため、書式の違い (short / ushort など) は吸収されます。
    /// </summary>
    /// <returns>不一致・欠落のリスト。すべて一致すれば空。</returns>
    public static List<ScenarioDifference> Diff(SimulationScenario expected, SimulationScenario actual)
    {
        var actualMap = new Dictionary<string, ScenarioDevice>();
        foreach (var device in actual.Devices)
        {
            actualMap[$"{device.Type}{device.Address}"] = device;
        }

        var differences = new List<ScenarioDifference>();

        foreach (var expectedDevice in expected.Devices)
        {
            var key = $"{expectedDevice.Type}{expectedDevice.Address}";

            if (!actualMap.TryGetValue(key, out var actualDevice))
            {
                differences.Add(new ScenarioDifference(key, expectedDevice, null));
                continue;
            }

            if (!expectedDevice.ToBytes().SequenceEqual(actualDevice.ToBytes()))
            {
                differences.Add(new ScenarioDifference(key, expectedDevice, actualDevice));
            }
        }

        return differences;
    }
}

/// <summary>
/// シナリオ比較で検出された 1 件の差分を表します (#28)。
/// </summary>
/// <param name="Key">デバイスアドレス文字列（例: "D100"）</param>
/// <param name="Expected">期待値デバイス。実測側に欠落の場合は該当デバイス。</param>
/// <param name="Actual">実測デバイス。欠落の場合は null。</param>
public sealed record ScenarioDifference(string Key, ScenarioDevice? Expected, ScenarioDevice? Actual);
