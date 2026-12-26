using System.Net.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Hosting;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// REST API 統合テスト用のインメモリホスト。
/// <see cref="SimulatorApiEndpoints.MapSimulatorApi"/> と <see cref="CliApiEndpoints.MapCliApi"/> を
/// <see cref="TestServer"/> 上にそのままマッピングし、実ポートをバインドせずに HTTP 疎通を行う (#33)。
/// </summary>
internal sealed class RestApiTestHost : IAsyncDisposable
{
    /// <summary><see cref="CliApiEndpoints.MapCliApi"/> が受け取る実行関数の型 (#33)。</summary>
    public delegate Task<int> CliRunnerDelegate(
        string command,
        IReadOnlyList<string> args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken);

    private readonly WebApplication _app;

    private RestApiTestHost(WebApplication app, SimulatorManager manager)
    {
        _app = app;
        Manager = manager;
        Client = ((TestServer)app.Services.GetRequiredService<IServer>()).CreateClient();
    }

    /// <summary>API が公開しているシミュレータマネージャ。</summary>
    public SimulatorManager Manager { get; }

    /// <summary>TestServer へ直接アクセスするクライアント。</summary>
    public HttpClient Client { get; }

    /// <summary>
    /// テストホストを構築・起動する。
    /// </summary>
    /// <param name="manager">公開するマネージャ</param>
    /// <param name="logSink">ログ API を有効にする場合のリングバッファ</param>
    /// <param name="settings">設定 API を有効にする場合の設定ストア</param>
    /// <param name="cliRunner">CLI プロキシの実行関数。指定すると <c>/api/cli</c> を追加</param>
    /// <param name="pathRoot">スナップショット / シナリオの許可ディレクトリ。null で無制限 (#33)</param>
    public static async Task<RestApiTestHost> CreateAsync(
        SimulatorManager manager,
        InMemoryLogSink? logSink = null,
        AppSettingsStore? settings = null,
        CliRunnerDelegate? cliRunner = null,
        string? pathRoot = null)
    {
        var builder = WebApplication.CreateBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();

        var app = builder.Build();
        app.MapSimulatorApi(manager, logSink, settings, pathRoot);

        if (cliRunner is not null)
        {
            app.MapCliApi((command, args, stdout, stderr, cancellationToken) =>
                cliRunner(command, args, stdout, stderr, cancellationToken));
        }

        await app.StartAsync();
        return new RestApiTestHost(app, manager);
    }

    /// <summary>シミュレータを 1 つ起動して ID を返す（TCP/UDP は OS 払い出し）。</summary>
    public async Task<string> StartSimulatorAsync(string protocol = "mitsubishi", string? series = null)
    {
        var info = await Manager.StartAsync(new SimulatorConfig { Protocol = protocol, Series = series, Tcp = 0 });
        return info.Id;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
