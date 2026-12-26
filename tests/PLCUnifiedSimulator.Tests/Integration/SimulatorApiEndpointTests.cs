using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Hosting;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// シミュレータ制御 API（起動・停止・デバイス読み書き・スナップショット・シナリオ適用）の統合テスト (#33)。
/// TestServer 上使用するため HTTP の実ポートはバインドしない。
/// </summary>
public class SimulatorApiEndpointTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static string CreateTempDirectory()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"plc-api-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTempDirectory(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // テスト終了後の残骸は無視する。
        }
    }

    #region /api/simulators

    [Fact]
    public async Task Simulators_Post_ReturnsCreatedWithAllConfiguredFields()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync(
            "/api/simulators",
            new SimulatorConfig { Protocol = "mitsubishi", Series = "QJ71E71_Binary_Station1", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await response.Content.ReadFromJsonAsync<RunningSimulatorInfo>();
        created.Should().NotBeNull();
        created!.Id.Should().StartWith("mitsubishi-");
        response.Headers.Location!.ToString().Should().Be($"/api/simulators/{created.Id}");
        created.Protocol.Should().Be("mitsubishi");
        created.Series.Should().Be("QJ71E71_Binary_Station1");
        created.Tcp.Should().NotBeNull();
        created.Udp.Should().BeNull();
        created.Running.Should().BeTrue();
    }

    [Fact]
    public async Task Simulators_PostThenGet_ListsStartedSimulator()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var created = await host.Client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "omron", Tcp = 0 });
        var id = (await created.Content.ReadFromJsonAsync<RunningSimulatorInfo>())!.Id;

        var list = await host.Client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");

        list.Should().ContainSingle(s => s.Id == id)
            .Which.Protocol.Should().Be("omron");
    }

    [Fact]
    public async Task Simulators_Delete_StopsSimulatorAndSecondDeleteReturnsNotFound()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var first = await host.Client.DeleteAsync($"/api/simulators/{id}");
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var list = await host.Client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        list!.Should().BeEmpty();

        var second = await host.Client.DeleteAsync($"/api/simulators/{id}");
        second.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(second);
        body.GetProperty("error").GetString().Should().Contain(id);
    }

    [Fact]
    public async Task Simulators_Post_UnknownProtocol_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "siemens", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("siemens");
        manager.List().Should().BeEmpty();
    }

    [Fact]
    public async Task Simulators_Post_InvalidSeries_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync(
            "/api/simulators",
            new SimulatorConfig { Protocol = "mitsubishi", Series = "NotARealSeries", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("NotARealSeries");
    }

    #endregion

    #region /api/devices

    [Fact]
    public async Task Devices_PutWord_ThenGet_ReturnsSameWord()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/0", new DeviceWriteRequest { Word = 4321 });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var putSnapshot = await put.Content.ReadFromJsonAsync<DeviceSnapshot>();
        putSnapshot!.Word.Should().Be(4321);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/0");
        get!.Word.Should().Be(4321);
        get.Id.Should().Be(id);
        get.Type.Should().Be("D");
        get.Address.Should().Be(0);
    }

    [Fact]
    public async Task Devices_PutBitTrue_ThenGet_ReturnsBitTrue()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/M/5", new DeviceWriteRequest { Bit = true });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/M/5");
        get!.Bit.Should().BeTrue();
    }

    [Fact]
    public async Task Devices_PutBitFalse_ThenGet_DistinguishesFromUnset()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/M/6", new DeviceWriteRequest { Bit = false });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/M/6");
        get!.Bit.Should().BeFalse();
        get.Word.Should().Be(0);
    }

    [Fact]
    public async Task Devices_PutBytes_ThenGet_ReturnsSameBytes()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/30", new DeviceWriteRequest { Bytes = new[] { 10, 20 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/30");
        get!.Bytes.Should().Equal(10, 20);
        // ワード値は先頭 2 バイト（リトルエンディアン）から算出される。
        get.Word.Should().Be(10 + (20 * 256));
    }

    [Fact]
    public async Task Devices_SizeQuery_IsEchoedBackInSnapshot()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync(
            $"/api/devices/{id}/D/40?size=2",
            new DeviceWriteRequest { Bytes = new[] { 1, 2, 3, 4 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/40?size=2");
        get!.Size.Should().Be(2);
        get.Bytes.Should().HaveCount(4);
    }

    [Fact]
    public async Task Devices_PutWithoutValue_ReturnsBadRequestWithJapaneseMessage()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/DM/0", new DeviceWriteRequest());

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(put);
        body.GetProperty("error").GetString().Should().Be("word / bit / bytes のいずれかを指定してください。");
    }

    [Fact]
    public async Task Devices_Get_UnknownSimulator_ReturnsNotFoundWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.GetAsync("/api/devices/no-such-sim/D/0");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("no-such-sim");
    }

    [Fact]
    public async Task Devices_Put_UnknownSimulator_ReturnsNotFoundWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PutAsJsonAsync(
            "/api/devices/no-such-sim/D/0",
            new DeviceWriteRequest { Word = 1 });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("no-such-sim");
    }

    [Fact]
    public async Task Devices_Get_UnsetDevice_ReturnsEmptyBytesAndNullWord()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/9999");

        get!.Bytes.Should().BeEmpty();
        get.Word.Should().BeNull();
        get.Bit.Should().BeNull();
    }

    #endregion

    #region /api/simulators/{id}/snapshot

    [Fact]
    public async Task Snapshot_Post_WritesFileAndReturnsResolvedPath()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);
            var id = await host.StartSimulatorAsync();
            manager.Write(id, "D", 100, BitConverter.GetBytes((ushort)1234));

            var requestPath = Path.Combine(dir, "snap-{timestamp}.json");
            var response = await host.Client.PostAsJsonAsync($"/api/simulators/{id}/snapshot", new SnapshotRequest { Path = requestPath });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            var written = body.GetProperty("path").GetString();
            body.GetProperty("simulatorId").GetString().Should().Be(id);

            written.Should().NotBe(requestPath);
            written.Should().NotContain("{timestamp}");
            File.Exists(written).Should().BeTrue();

            using var snapshot = JsonDocument.Parse(File.ReadAllText(written!));
            snapshot.RootElement.GetProperty("devices").GetArrayLength().Should().BeGreaterThan(0);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_UnknownSimulator_ReturnsNotFound()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);

            var response = await host.Client.PostAsJsonAsync(
                "/api/simulators/no-such-sim/snapshot",
                new SnapshotRequest { Path = Path.Combine(dir, "snap.json") });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().Contain("no-such-sim");
            Directory.GetFiles(dir).Should().BeEmpty();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_EmptyPath_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PostAsJsonAsync($"/api/simulators/{id}/snapshot", new SnapshotRequest { Path = string.Empty });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Snapshot_Post_PathOutsideAllowedRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var outside = Path.Combine(Path.GetTempPath(), $"pls-escape-{Guid.NewGuid():N}.json");
            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = outside });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
            File.Exists(outside).Should().BeFalse();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_PathWithTraversalOutsideRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = Path.Combine("..", "..", "escaped.json") });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "escaped.json")).Should().BeFalse();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_RelativePathInsideAllowedRoot_WritesFile()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = Path.Combine("out", "snap.json") });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            var written = body.GetProperty("path").GetString();
            written.Should().Be(Path.Combine(dir, "out", "snap.json"));
            File.Exists(written).Should().BeTrue();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    #endregion

    #region /api/scenarios

    [Fact]
    public async Task Scenarios_Post_AppliesValuesAndListsScenario()
    {
        var dir = CreateTempDirectory();
        try
        {
            var scenarioPath = Path.Combine(dir, "scenario.json");
            File.WriteAllText(scenarioPath, """
            {
              "name": "api-scenario",
              "protocol": "Mitsubishi",
              "devices": [
                { "type": "D", "address": 100, "value": 1234, "format": "short" },
                { "type": "M", "address": 10, "value": true }
              ]
            }
            """);

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                "/api/scenarios",
                new ScenarioApplyRequest { SimulatorId = id, Path = scenarioPath });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            body.GetProperty("simulatorId").GetString().Should().Be(id);
            body.GetProperty("path").GetString().Should().Be(scenarioPath);

            // 適用結果がデバイス値へ反映されていること。
            var d100 = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/100");
            d100!.Word.Should().Be(1234);

            var applied = await host.Client.GetFromJsonAsync<List<ScenarioInfo>>("/api/scenarios");
            applied!.Should().ContainSingle(s => s.SimulatorId == id)
                .Which.Should().Match<ScenarioInfo>(s => s.Name == "api-scenario" && s.DeviceCount == 2);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Post_UnknownSimulator_ReturnsNotFound()
    {
        var dir = CreateTempDirectory();
        try
        {
            var scenarioPath = Path.Combine(dir, "scenario.json");
            File.WriteAllText(scenarioPath, """{ "name": "x", "protocol": "Mitsubishi", "devices": [] }""");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);

            var response = await host.Client.PostAsJsonAsync(
                "/api/scenarios",
                new ScenarioApplyRequest { SimulatorId = "no-such-sim", Path = scenarioPath });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().Contain("no-such-sim");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Post_MissingFile_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var missing = Path.Combine(Path.GetTempPath(), $"plc-no-such-scenario-{Guid.NewGuid():N}.json");

        var response = await host.Client.PostAsJsonAsync(
            "/api/scenarios",
            new ScenarioApplyRequest { SimulatorId = id, Path = missing });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Scenarios_Post_PathOutsideAllowedRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var outside = Path.Combine(Path.GetTempPath(), $"pls-escape-scenario-{Guid.NewGuid():N}.json");
            File.WriteAllText(outside, """{ "name": "x", "protocol": "Mitsubishi", "devices": [] }""");

            try
            {
                var response = await host.Client.PostAsJsonAsync(
                    "/api/scenarios",
                    new ScenarioApplyRequest { SimulatorId = id, Path = outside });

                response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
                var body = await ReadJsonAsync(response);
                body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
                manager.ListScenarios().Should().BeEmpty();
            }
            finally
            {
                File.Delete(outside);
            }
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Get_WithoutAppliedScenario_ReturnsEmptyList()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var applied = await host.Client.GetFromJsonAsync<List<ScenarioInfo>>("/api/scenarios");

        applied.Should().NotBeNull();
        applied!.Should().BeEmpty();
    }

    #endregion
}
