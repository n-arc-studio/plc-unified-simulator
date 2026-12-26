using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Hosting;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// ログ一覧 API（<c>/api/logs*</c>）と設定 API（<c>/api/settings*</c>）の統合テスト (#33)。
/// 設定ストアは毎回テンポラリファイルへ退避し、テスト後に削除する。
/// </summary>
public class LogsAndSettingsApiTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static string CreateTempSettingsPath() =>
        Path.Combine(Path.GetTempPath(), $"plc-settings-{Guid.NewGuid():N}", "settings.json");

    private static void DeleteTempDirectoryOf(string filePath)
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(filePath)!, recursive: true);
        }
        catch (IOException)
        {
            // テスト終了後の残骸は無視する。
        }
    }

    #region /api/logs

    [Fact]
    public async Task Logs_Get_ReturnsSeededEntriesInInsertionOrder()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "シミュレータを開始しました", null);
        sink.Add(LogLevel.Warning, "Simulator.omron", "接続が切断されました", null);

        var logs = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs");

        logs.Should().HaveCount(2);
        logs![0].Message.Should().Be("シミュレータを開始しました");
        logs[0].Level.Should().Be("Information");
        logs[0].Source.Should().Be("Simulator.mitsubishi");
        logs[0].Id.Should().Be(1);
        logs[1].Level.Should().Be("Warning");
        logs[1].Id.Should().Be(2);
    }

    [Fact]
    public async Task Logs_FilterByLevel_ReturnsEntriesAtOrAboveLevel()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        sink.Add(LogLevel.Debug, "Simulator.mitsubishi", "debug ログ", null);
        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "info ログ", null);
        sink.Add(LogLevel.Error, "Simulator.omron", "error ログ", new InvalidOperationException("boom"));

        // 「このレベル以上」＝深刻度が同じかそれより上。Information は Warning に含まれない。
        var infos = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?level=Information");
        infos!.Select(l => l.Message).Should().Equal("info ログ", "error ログ");

        var warnings = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?level=warning");
        warnings!.Select(l => l.Message).Should().Equal("error ログ");

        var errors = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?level=Error");
        errors.Should().ContainSingle();
        errors![0].Message.Should().Be("error ログ");
        errors[0].Exception.Should().Contain("boom");
    }

    [Fact]
    public async Task Logs_FilterByTextAndSource_ReturnsMatchingEntries()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "TCP クライアントが接続されました", null);
        sink.Add(LogLevel.Information, "Simulator.omron", "FINS/UDP で待受開始", null);

        var byText = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?text=接続");
        byText.Should().ContainSingle();
        byText![0].Source.Should().Be("Simulator.mitsubishi");

        var bySource = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?source=omron");
        bySource.Should().ContainSingle();
        bySource![0].Message.Should().Be("FINS/UDP で待受開始");
    }

    [Fact]
    public async Task Logs_Take_LimitsReturnedEntries()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        for (var i = 0; i < 10; i++)
        {
            sink.Add(LogLevel.Information, "Simulator.mitsubishi", $"ログ {i}", null);
        }

        var logs = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs?take=3");

        logs.Should().HaveCount(3);
        logs!.Select(l => l.Message).Should().Equal("ログ 7", "ログ 8", "ログ 9");
    }

    [Theory]
    [InlineData("None")]
    [InlineData("bogus")]
    public async Task Logs_InvalidLevel_ReturnsBadRequestWithError(string level)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        var response = await host.Client.GetAsync($"/api/logs?level={level}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain(level);
    }

    [Fact]
    public async Task Logs_Count_ReturnsCountAndCapacity()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 42);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "ログ", null);
        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "ログ", null);

        var body = await ReadJsonAsync(await host.Client.GetAsync("/api/logs/count"));

        body.GetProperty("count").GetInt32().Should().Be(2);
        body.GetProperty("capacity").GetInt32().Should().Be(42);
    }

    [Fact]
    public async Task Logs_Delete_ReturnsClearedCountAndEmptiesBuffer()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 100);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);

        sink.Add(LogLevel.Information, "Simulator.mitsubishi", "ログ A", null);
        sink.Add(LogLevel.Error, "Simulator.omron", "ログ B", null);

        var response = await host.Client.DeleteAsync("/api/logs");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        body.GetProperty("cleared").GetInt32().Should().Be(2);

        sink.Count.Should().Be(0);
        var after = await host.Client.GetFromJsonAsync<List<LogEntryDto>>("/api/logs");
        after!.Should().BeEmpty();
    }

    #endregion

    #region /api/settings

    [Fact]
    public async Task Settings_Get_ReturnsDocumentedDefaults()
    {
        var path = CreateTempSettingsPath();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            var store = new AppSettingsStore(path);
            await using var host = await RestApiTestHost.CreateAsync(manager, settings: store);

            var settings = await host.Client.GetFromJsonAsync<UiSettings>("/api/settings");

            settings.Should().NotBeNull();
            settings!.AutoRefresh.Should().BeTrue();
            settings.RefreshIntervalMs.Should().Be(2000);
            settings.LogBufferLimit.Should().Be(5000);
            settings.RestoreOnStartup.Should().BeTrue();
            settings.RestApiBaseUrl.Should().Be("/api");
            settings.HubUrl.Should().Be("/hubs/live");
            settings.LogLevel.Should().Be("Information");
            settings.EnabledProtocols.Should().Equal("mitsubishi", "omron");
        }
        finally
        {
            DeleteTempDirectoryOf(path);
        }
    }

    [Fact]
    public async Task Settings_Put_RoundTripsAndPersistsToDisk()
    {
        var path = CreateTempSettingsPath();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            var store = new AppSettingsStore(path);
            await using var host = await RestApiTestHost.CreateAsync(manager, settings: store);

            var updated = new UiSettings
            {
                AutoRefresh = false,
                RefreshIntervalMs = 750,
                LogBufferLimit = 1200,
                RestoreOnStartup = false,
                RestApiBaseUrl = "http://localhost:5080/api",
                HubUrl = "/hubs/custom",
                LogLevel = "Debug",
                EnabledProtocols = new List<string> { "keyence" },
            };

            var put = await host.Client.PutAsJsonAsync("/api/settings", updated);
            put.StatusCode.Should().Be(HttpStatusCode.OK);
            var returned = await put.Content.ReadFromJsonAsync<UiSettings>();
            returned!.RefreshIntervalMs.Should().Be(750);

            var fetched = await host.Client.GetFromJsonAsync<UiSettings>("/api/settings");
            fetched!.AutoRefresh.Should().BeFalse();
            fetched.RefreshIntervalMs.Should().Be(750);
            fetched.LogBufferLimit.Should().Be(1200);
            fetched.RestoreOnStartup.Should().BeFalse();
            fetched.RestApiBaseUrl.Should().Be("http://localhost:5080/api");
            fetched.HubUrl.Should().Be("/hubs/custom");
            fetched.LogLevel.Should().Be("Debug");
            fetched.EnabledProtocols.Should().Equal("keyence");

            // 同一パスから新しいストアを作っても復元される（＝ファイルへ永続化されている）。
            var reloaded = new AppSettingsStore(path).Get();
            reloaded.RefreshIntervalMs.Should().Be(750);
            reloaded.EnabledProtocols.Should().Equal("keyence");
        }
        finally
        {
            DeleteTempDirectoryOf(path);
        }
    }

    [Theory]
    [InlineData(0, 5000, "更新間隔")]
    [InlineData(1000, 0, "ログバッファ上限")]
    public async Task Settings_Put_OutOfRangeValues_ReturnBadRequest(int refreshIntervalMs, int logBufferLimit, string expectedKeyword)
    {
        var path = CreateTempSettingsPath();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            var store = new AppSettingsStore(path);
            await using var host = await RestApiTestHost.CreateAsync(manager, settings: store);

            var response = await host.Client.PutAsJsonAsync(
                "/api/settings",
                new UiSettings { RefreshIntervalMs = refreshIntervalMs, LogBufferLimit = logBufferLimit });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().Contain(expectedKeyword);

            // 不正値が拒否され、既存設定は変わらないこと。
            var current = await host.Client.GetFromJsonAsync<UiSettings>("/api/settings");
            current!.RefreshIntervalMs.Should().Be(2000);
        }
        finally
        {
            DeleteTempDirectoryOf(path);
        }
    }

    [Fact]
    public async Task Settings_Reset_RestoresDefaults()
    {
        var path = CreateTempSettingsPath();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            var store = new AppSettingsStore(path);
            await using var host = await RestApiTestHost.CreateAsync(manager, settings: store);

            await host.Client.PutAsJsonAsync("/api/settings", new UiSettings { AutoRefresh = false, RefreshIntervalMs = 300 });

            var response = await host.Client.PostAsync("/api/settings/reset", content: null);
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var reset = await response.Content.ReadFromJsonAsync<UiSettings>();
            reset!.AutoRefresh.Should().BeTrue();
            reset.RefreshIntervalMs.Should().Be(2000);
            reset.LogBufferLimit.Should().Be(5000);
            reset.EnabledProtocols.Should().Equal("mitsubishi", "omron");

            var fetched = await host.Client.GetFromJsonAsync<UiSettings>("/api/settings");
            fetched!.RefreshIntervalMs.Should().Be(2000);
        }
        finally
        {
            DeleteTempDirectoryOf(path);
        }
    }

    [Fact]
    public async Task Settings_Endpoints_AreAbsentWhenStoreNotProvided()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        // logSink / settings を渡さない構成では設定 API は登録されない。
        var settings = await host.Client.GetAsync("/api/settings");
        var logs = await host.Client.GetAsync("/api/logs");

        settings.StatusCode.Should().Be(HttpStatusCode.NotFound);
        logs.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    #endregion
}
