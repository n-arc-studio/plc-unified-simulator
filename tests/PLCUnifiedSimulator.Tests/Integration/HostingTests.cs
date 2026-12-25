using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Hosting;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// ヘッドレス運用基盤（設定ファイル + REST API）の統合テスト (#29)。
/// </summary>
public class HostingTests
{
    private static ILoggerFactory LoggerFactory => NullLoggerFactory.Instance;

    #region ConfigLoader

    [Fact]
    public void ConfigLoader_Parse_ReadsSimulatorsAndApi()
    {
        const string json = """
        {
          "simulators": [
            { "protocol": "mitsubishi", "series": "QJ71E71_Binary_Station1", "tcp": 5000, "udp": 5000 },
            { "protocol": "omron", "tcp": 9600 }
          ],
          "api": { "enabled": true, "port": 8080 },
          "logging": { "level": "Debug" }
        }
        """;

        var config = ConfigLoader.Parse(json);

        config.Simulators.Should().HaveCount(2);
        config.Simulators[0].Protocol.Should().Be("mitsubishi");
        config.Simulators[0].Series.Should().Be("QJ71E71_Binary_Station1");
        config.Simulators[0].Tcp.Should().Be(5000);
        config.Simulators[0].Udp.Should().Be(5000);
        config.Simulators[1].Protocol.Should().Be("omron");
        config.Simulators[1].Tcp.Should().Be(9600);
        config.Simulators[1].Udp.Should().BeNull();
        config.Api.Enabled.Should().BeTrue();
        config.Api.Port.Should().Be(8080);
        config.Logging.Level.Should().Be("Debug");
    }

    [Fact]
    public void ConfigLoader_Parse_InvalidJson_ThrowsInvalidData()
    {
        var act = () => ConfigLoader.Parse("{ not valid json ");

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ConfigLoader_Load_MissingFile_ThrowsFileNotFound()
    {
        var path = Path.Combine(Path.GetTempPath(), $"plc-no-such-config-{Guid.NewGuid():N}.json");

        var act = () => ConfigLoader.Load(path);

        act.Should().Throw<FileNotFoundException>();
    }

    #endregion

    #region SimulatorFactory

    [Theory]
    [InlineData("mitsubishi")]
    [InlineData("MC")]
    [InlineData("omron")]
    [InlineData("fins")]
    [InlineData("modbus")]
    [InlineData("keyence")]
    [InlineData("kv")]
    public void SimulatorFactory_Create_KnownProtocols(string protocol)
    {
        var simulator = SimulatorFactory.Create(new SimulatorConfig { Protocol = protocol });

        simulator.Should().NotBeNull();
    }

    [Fact]
    public void SimulatorFactory_Create_UnknownProtocol_Throws()
    {
        var act = () => SimulatorFactory.Create(new SimulatorConfig { Protocol = "siemens" });

        act.Should().Throw<ArgumentException>();
    }

    #endregion

    #region SimulatorManager

    [Fact]
    public async Task SimulatorManager_StartReadWriteStop_RoundTrips()
    {
        await using var manager = new SimulatorManager(LoggerFactory);

        var info = await manager.StartAsync(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });

        info.Protocol.Should().Be("mitsubishi");
        info.Running.Should().BeTrue();
        manager.List().Should().ContainSingle(s => s.Id == info.Id);

        // ワードデバイス D0 に書き込み → 読み戻し。
        manager.Write(info.Id, "D", 0, BitConverter.GetBytes((ushort)1234)).Should().BeTrue();
        var snapshot = manager.Read(info.Id, "D", 0);
        snapshot.Should().NotBeNull();
        snapshot!.Word.Should().Be(1234);

        // 未知の ID は false / null。
        manager.Write("nope", "D", 0, new byte[] { 1, 2 }).Should().BeFalse();
        manager.Read("nope", "D", 0).Should().BeNull();

        (await manager.StopAsync(info.Id)).Should().BeTrue();
        manager.List().Should().BeEmpty();
        (await manager.StopAsync(info.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task SimulatorManager_BitDevice_RoundTrips()
    {
        await using var manager = new SimulatorManager(LoggerFactory);

        var info = await manager.StartAsync(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });

        manager.Write(info.Id, "M", 0, new byte[] { 1, 0 }).Should().BeTrue();
        var snapshot = manager.Read(info.Id, "M", 0);
        snapshot.Should().NotBeNull();
        snapshot!.Bit.Should().BeTrue();
    }

    [Fact]
    public async Task SimulatorManager_StartsMultipleSimulators()
    {
        await using var manager = new SimulatorManager(LoggerFactory);

        var mitsubishi = await manager.StartAsync(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });
        var omron = await manager.StartAsync(new SimulatorConfig { Protocol = "omron", Tcp = 0 });

        mitsubishi.Id.Should().NotBe(omron.Id);
        manager.List().Should().HaveCount(2);
    }

    #endregion

    #region REST API

    [Fact]
    public async Task SimulatorApi_Endpoints_RoundTrip()
    {
        await using var manager = new SimulatorManager(LoggerFactory);
        await using var api = new SimulatorApiHost();
        await api.StartAsync(manager, port: 0, logLevel: "None");

        using var client = new HttpClient { BaseAddress = new Uri(api.BaseUrl) };

        // 起動直後は空。
        var initial = await client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        initial.Should().NotBeNull();
        initial!.Should().BeEmpty();

        // POST でシミュレータ起動。
        var postResponse = await client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });
        postResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await postResponse.Content.ReadFromJsonAsync<RunningSimulatorInfo>();
        created.Should().NotBeNull();
        var id = created!.Id;

        // GET で一覧に現れる。
        var list = await client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        list!.Should().ContainSingle(s => s.Id == id);

        // PUT で書き込み → GET で読み戻し。
        var putResponse = await client.PutAsJsonAsync($"/api/devices/{id}/D/0", new DeviceWriteRequest { Word = 4321 });
        putResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var snapshot = await client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/0");
        snapshot.Should().NotBeNull();
        snapshot!.Word.Should().Be(4321);

        // 未知のシミュレータは 404。
        var missing = await client.GetAsync("/api/devices/nope/D/0");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // DELETE で停止 → 一覧から消える。
        var deleteResponse = await client.DeleteAsync($"/api/simulators/{id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var afterDelete = await client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        afterDelete!.Should().BeEmpty();
    }

    [Fact]
    public async Task SimulatorApi_PutWithoutValue_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(LoggerFactory);
        await using var api = new SimulatorApiHost();
        await api.StartAsync(manager, port: 0, logLevel: "None");

        using var client = new HttpClient { BaseAddress = new Uri(api.BaseUrl) };

        var created = await client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "omron", Tcp = 0 });
        var id = (await created.Content.ReadFromJsonAsync<RunningSimulatorInfo>())!.Id;

        // word / bit / bytes いずれも未指定 → 400。
        var putResponse = await client.PutAsJsonAsync($"/api/devices/{id}/DM/0", new DeviceWriteRequest());
        putResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    #endregion

    #region HeadlessHost

    [Fact]
    public async Task HeadlessHost_StartFromConfig_StartsSimulatorsAndApi()
    {
        var config = new HostConfig
        {
            Simulators =
            {
                new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 },
                new SimulatorConfig { Protocol = "omron", Tcp = 0 },
            },
            Api = new ApiConfig { Enabled = true, Port = 0 },
            Logging = new LoggingConfig { Level = "None" },
        };

        await using var host = new HeadlessHost(LoggerFactory);
        await host.StartAsync(config);

        host.Manager.List().Should().HaveCount(2);
        host.ApiBaseUrl.Should().NotBeNullOrEmpty();

        using var client = new HttpClient { BaseAddress = new Uri(host.ApiBaseUrl!) };
        var list = await client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        list!.Should().HaveCount(2);
    }

    #endregion
}
