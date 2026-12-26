using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Hosting;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// CLI プロキシ API（<c>/api/cli</c>）の統合テスト (#33)。
/// 実際にはプロセスを起動せず、偽の実行関数を注入して引数転送と出力捕捉のみを検証する。
/// </summary>
public class CliApiEndpointTests
{
    /// <summary>呼び出し引数を記録する偽ランナー。</summary>
    private sealed record RecordedCall(string Command, IReadOnlyList<string> Args);

    private static RestApiTestHost.CliRunnerDelegate FakeRunner(
        int exitCode,
        string stdout,
        string stderr,
        ICollection<RecordedCall>? calls = null,
        Exception? failure = null) =>
        (command, args, outWriter, errWriter, cancellationToken) =>
        {
            calls?.Add(new RecordedCall(command, args.ToArray()));

            if (failure is not null)
            {
                return Task.FromException<int>(failure);
            }

            outWriter.Write(stdout);
            errWriter.Write(stderr);
            return Task.FromResult(exitCode);
        };

    #region /api/cli/commands

    [Fact]
    public async Task Cli_Commands_ReturnsAllowedCommands()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, cliRunner: FakeRunner(0, string.Empty, string.Empty));

        var commands = await host.Client.GetFromJsonAsync<List<string>>("/api/cli/commands");

        commands.Should().Equal("read", "write", "list-devices", "status");
    }

    #endregion

    #region POST /api/cli

    [Fact]
    public async Task Cli_Post_ForwardsCommandAndArgsAndReturnsStreamsAndExitCode()
    {
        var calls = new List<RecordedCall>();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(0, "D100 = 1234\n", "warning: 1 件\n", calls));

        var response = await host.Client.PostAsJsonAsync(
            "/api/cli",
            new CliRunRequest
            {
                Command = "read",
                Args = new List<string> { "--protocol", "mitsubishi", "--address", "D100" },
            });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();

        result!.Command.Should().Be("read");
        result.ExitCode.Should().Be(0);
        result.Stdout.Should().Be("D100 = 1234\n");
        result.Stderr.Should().Be("warning: 1 件\n");
        result.ElapsedMs.Should().BeGreaterThanOrEqualTo(0);

        calls.Should().ContainSingle();
        calls[0].Command.Should().Be("read");
        calls[0].Args.Should().Equal("--protocol", "mitsubishi", "--address", "D100");
    }

    [Fact]
    public async Task Cli_Post_NonZeroExitCode_IsPassedThrough()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(1, string.Empty, "デバイスが見つかりません\n"));

        var response = await host.Client.PostAsJsonAsync(
            "/api/cli",
            new CliRunRequest { Command = "write", Args = new List<string> { "--address", "D1" } });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();

        result!.ExitCode.Should().Be(1);
        result.Stderr.Should().Be("デバイスが見つかりません\n");
    }

    [Fact]
    public async Task Cli_Post_CommandIsTrimmedAndLowerCased()
    {
        var calls = new List<RecordedCall>();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(0, "ok", string.Empty, calls));

        var response = await host.Client.PostAsJsonAsync("/api/cli", new CliRunRequest { Command = "  STATUS  " });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();
        result!.Command.Should().Be("status");
        calls.Should().ContainSingle().Which.Command.Should().Be("status");
    }

    [Fact]
    public async Task Cli_Post_UnknownCommand_IsRejectedWithoutInvokingRunner()
    {
        var calls = new List<RecordedCall>();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(0, "should not run", string.Empty, calls));

        var response = await host.Client.PostAsJsonAsync(
            "/api/cli",
            new CliRunRequest { Command = "shutdown-all" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();

        result!.Command.Should().Be("shutdown-all");
        result.ExitCode.Should().Be(2);
        result.Stdout.Should().BeEmpty();
        result.Stderr.Should().Contain("shutdown-all").And.Contain("read");

        calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Cli_Post_RunnerThrows_ReturnsExitCodeTwoWithMessage()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(0, string.Empty, string.Empty, failure: new InvalidOperationException("CLI 内部エラー")));

        var response = await host.Client.PostAsJsonAsync("/api/cli", new CliRunRequest { Command = "read" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();

        result!.ExitCode.Should().Be(2);
        result.Stderr.Should().Be("CLI 内部エラー");
    }

    [Fact]
    public async Task Cli_Post_EmptyArgs_IsAccepted()
    {
        var calls = new List<RecordedCall>();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: FakeRunner(0, "一覧", string.Empty, calls));

        var response = await host.Client.PostAsJsonAsync("/api/cli", new CliRunRequest { Command = "list-devices" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<CliRunResult>();
        result!.Stdout.Should().Be("一覧");
        calls.Should().ContainSingle().Which.Args.Should().BeEmpty();
    }

    #endregion
}
