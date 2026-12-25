using System.Text.Json;
using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// デバイス値の永続化とシナリオファイル（読み込み・保存・差分）のテスト (#28)。
/// </summary>
public class ScenarioTests
{
    private static string TempPath(string prefix) =>
        Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid()}.json");

    [Fact]
    public async Task LoadScenarioAsync_Mitsubishi_AppliesDeviceValues()
    {
        var path = TempPath("scenario");
        File.WriteAllText(path, """
        {
          "name": "test",
          "protocol": "Mitsubishi",
          "devices": [
            { "type": "D", "address": 100, "value": 1234, "format": "short" },
            { "type": "M", "address": 10, "value": true }
          ]
        }
        """);

        using var simulator = new MitsubishiMCSimulator();
        await simulator.LoadScenarioAsync(path);

        var d100 = simulator.GetDeviceValue(new PLCAddress("D", 100));
        d100.Should().NotBeNull();
        BitConverter.ToUInt16(d100!, 0).Should().Be(1234);

        var m10 = simulator.GetDeviceValue(new PLCAddress("M", 10));
        m10.Should().NotBeNull();
        BitConverter.ToUInt16(m10!, 0).Should().Be(1);

        File.Delete(path);
    }

    [Fact]
    public async Task LoadScenarioAsync_Omron_AppliesDeviceValues()
    {
        var path = TempPath("omron-scenario");
        File.WriteAllText(path, """
        {
          "name": "omron",
          "protocol": "Omron",
          "devices": [
            { "type": "DM", "address": 100, "value": 4321, "format": "short" }
          ]
        }
        """);

        using var simulator = new OmronFINSSimulator();
        await simulator.LoadScenarioAsync(path);

        var dm100 = simulator.GetDeviceValue(new PLCAddress("DM", 100));
        dm100.Should().NotBeNull();
        BitConverter.ToUInt16(dm100!, 0).Should().Be(4321);

        File.Delete(path);
    }

    [Fact]
    public async Task SaveSnapshotAsync_WritesAllDeviceValues()
    {
        var path = TempPath("snapshot");

        using var simulator = new MitsubishiMCSimulator();
        simulator.SetDeviceValue(new PLCAddress("D", 100), BitConverter.GetBytes((ushort)1234));
        simulator.SetDeviceValue(new PLCAddress("D", 101), BitConverter.GetBytes((ushort)5678));

        await simulator.SaveSnapshotAsync(path, "snap");

        File.Exists(path).Should().BeTrue();
        var loaded = ScenarioIO.LoadScenario(path);
        loaded.Name.Should().Be("snap");
        loaded.Devices.Should().Contain(d => d.Type == "D" && d.Address == 100);

        var d100 = loaded.Devices.Single(d => d.Type == "D" && d.Address == 100);
        d100.ToBytes().Should().Equal(BitConverter.GetBytes((ushort)1234));

        File.Delete(path);
    }

    [Fact]
    public async Task LoadScenario_ThenSnapshot_DiffIsEmpty()
    {
        var scenarioPath = TempPath("scenario");
        var snapshotPath = TempPath("snapshot");
        File.WriteAllText(scenarioPath, """
        {
          "name": "roundtrip",
          "protocol": "Mitsubishi",
          "devices": [
            { "type": "D", "address": 200, "value": 777, "format": "short" },
            { "type": "M", "address": 5, "value": true }
          ]
        }
        """);

        using var simulator = new MitsubishiMCSimulator();
        await simulator.LoadScenarioAsync(scenarioPath);
        await simulator.SaveSnapshotAsync(snapshotPath);

        var expected = ScenarioIO.LoadScenario(scenarioPath);
        var actual = ScenarioIO.LoadScenario(snapshotPath);

        ScenarioIO.Diff(expected, actual).Should().BeEmpty("読み込んだ値とスナップショットは一致するはず");

        File.Delete(scenarioPath);
        File.Delete(snapshotPath);
    }

    [Fact]
    public void Diff_DetectsValueMismatch()
    {
        var expected = new SimulationScenario
        {
            Devices = { new ScenarioDevice { Type = "D", Address = 100, Value = JsonSerializer.SerializeToElement(1234), Format = "short" } },
        };
        var actual = new SimulationScenario
        {
            Devices = { new ScenarioDevice { Type = "D", Address = 100, Value = JsonSerializer.SerializeToElement(9999), Format = "short" } },
        };

        var diffs = ScenarioIO.Diff(expected, actual);

        diffs.Should().HaveCount(1);
        diffs[0].Key.Should().Be("D100");
    }

    [Fact]
    public void Diff_DetectsMissingDevice()
    {
        var expected = new SimulationScenario
        {
            Devices = { new ScenarioDevice { Type = "D", Address = 100, Value = JsonSerializer.SerializeToElement(1), Format = "short" } },
        };
        var actual = new SimulationScenario();

        var diffs = ScenarioIO.Diff(expected, actual);

        diffs.Should().HaveCount(1);
        diffs[0].Actual.Should().BeNull("実測側にデバイスが存在しないはず");
    }

    [Fact]
    public void LoadScenario_MissingFile_ThrowsInvalidData()
    {
        var path = TempPath("does-not-exist");
        var act = () => ScenarioIO.LoadScenario(path);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ScenarioDevice_ToBytes_Number_IsLittleEndianUshort()
    {
        var device = new ScenarioDevice { Type = "D", Address = 1, Value = JsonSerializer.SerializeToElement(1234), Format = "short" };
        device.ToBytes().Should().Equal(BitConverter.GetBytes((ushort)1234));
    }

    [Fact]
    public void ScenarioDevice_ToBytes_Bool_IsOneOrZero()
    {
        var t = new ScenarioDevice { Type = "M", Address = 1, Value = JsonSerializer.SerializeToElement(true) };
        t.ToBytes().Should().Equal(BitConverter.GetBytes((ushort)1));

        var f = new ScenarioDevice { Type = "M", Address = 2, Value = JsonSerializer.SerializeToElement(false) };
        f.ToBytes().Should().Equal(BitConverter.GetBytes((ushort)0));
    }

    [Fact]
    public void ScenarioDevice_ToBytes_HexString_ParsesBytes()
    {
        var device = new ScenarioDevice { Type = "D", Address = 1, Value = JsonSerializer.SerializeToElement("0x1234"), Format = "hex" };
        device.ToBytes().Should().Equal(new byte[] { 0x12, 0x34 });
    }

    [Fact]
    public void ScenarioDevice_ToBytes_Float_IsFourBytes()
    {
        var device = new ScenarioDevice { Type = "D", Address = 1, Value = JsonSerializer.SerializeToElement(1.5f), Format = "float" };
        device.ToBytes().Should().Equal(BitConverter.GetBytes(1.5f));
    }

    [Fact]
    public void ExampleScenarioFile_IsLoadable()
    {
        // リポジトリルート（.sln がある階層）からコミット済みサンプルシナリオを読み込めることを検証 (#28)。
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? repoRoot = null;
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PLCUnifiedSimulator.sln")))
            {
                repoRoot = dir.FullName;
                break;
            }

            dir = dir.Parent;
        }

        repoRoot.Should().NotBeNull("テスト実行ディレクトリからリポジトリルートを特定できるはず");

        var examplePath = Path.Combine(repoRoot!, "examples", "scenario-timer.json");
        File.Exists(examplePath).Should().BeTrue("サンプルシナリオがチェックアウトされているはず");

        var scenario = ScenarioIO.LoadScenario(examplePath);
        scenario.Protocol.Should().Be("Mitsubishi");
        scenario.Devices.Should().HaveCount(5);
    }
}
