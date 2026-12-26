using System.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Hosting;
using PLCUnifiedSimulator.Web;
using CliClient = PLCUnifiedSimulator.Console.CliClient;

namespace PLCUnifiedSimulator.Web;

/// <summary>
/// Web ホストのエントリポイント。SPA（wwwroot）と REST API / SignalR を同一ポートで提供する (#33)。
/// </summary>
internal static class Program
{
    private const int DefaultPort = 5080;
    private const string DefaultBind = "localhost";

    /// <summary>
    /// プログラムのメインエントリポイント。
    /// </summary>
    /// <param name="args">コマンドライン引数</param>
    /// <returns>終了コード</returns>
    public static async Task<int> Main(string[] args)
    {
        var options = WebHostOptions.Parse(args);
        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        // SPA はプロジェクト直下の wwwroot に配置されるため、実行場所から検索して明示的に配信する。
        var spaWebRoot = ResolveWebRoot();

        // --- ログ: コンソール + メモリ内リングバッファ（API / SignalR 配信用） ---
        var logLevel = ParseLogLevel(options.LogLevel);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(o =>
        {
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss ";
        });
        builder.Logging.SetMinimumLevel(logLevel);
        // リクエスト単位の ASP.NET Core ログはログ画面のノイズになるため、既定では警告のみ残す。
        if (logLevel <= LogLevel.Information)
        {
            builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        }

        var logSink = new InMemoryLogSink();
        builder.Logging.AddProvider(new RingBufferLoggerProvider(logSink, logLevel));

        // --- サービス ---
        builder.Services.AddSingleton(logSink);
        builder.Services.AddSingleton(options.SettingsStore);
        builder.Services.AddSingleton(sp => new SimulatorManager(sp.GetRequiredService<ILoggerFactory>()));
        builder.Services.AddSignalR().AddJsonProtocol(o =>
        {
            o.PayloadSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        });
        builder.Services.AddSingleton<LiveBroadcaster>();
        builder.Services.AddHostedService<LiveTicker>();
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        var app = builder.Build();

        var manager = app.Services.GetRequiredService<SimulatorManager>();
        var broadcaster = app.Services.GetRequiredService<LiveBroadcaster>();

        // ログシンク → SignalR 配信
        logSink.EntryWritten += entry => broadcaster.BroadcastLog(entry);

        app.UseCors();

        // SPA 配信: wwwroot を明示的なプロバイダで提供する。
        // コンテンツルート（実行場所）と wwwroot の位置がズレても確実に配信するため。
        var spaProvider = spaWebRoot is null ? null : new PhysicalFileProvider(spaWebRoot);
        if (spaProvider is not null)
        {
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = spaProvider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = spaProvider });
        }
        else
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

        app.MapSimulatorApi(manager, logSink, options.SettingsStore, options.AllowedPathRoot);

        if (options.EnableCliBridge)
        {
            app.MapCliApi((command, cliArgs, stdout, stderr, _) => CliClient.RunAsync(command, cliArgs, stdout, stderr));
        }

        app.MapHub<LiveHub>("/hubs/live");

        MapSpaFallback(app, spaWebRoot);

        app.Urls.Add($"http://{options.Bind}:{options.Port}");

        using var cts = new CancellationTokenSource();
        System.Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        try
        {
            await app.StartAsync(cts.Token);
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"起動に失敗しました: {ex.Message}");
            return 1;
        }

        System.Console.WriteLine($"PLC Unified Simulator Web Host");
        System.Console.WriteLine($"  UI     : http://{options.Bind}:{options.Port}/");
        System.Console.WriteLine($"  REST   : http://{options.Bind}:{options.Port}/api");
        System.Console.WriteLine($"  SignalR: ws://{options.Bind}:{options.Port}/hubs/live");
        System.Console.WriteLine($"  CLI API: {(options.EnableCliBridge ? "有効" : "無効 (--no-cli-bridge)")}");
        System.Console.WriteLine("Ctrl+C で停止します...");

        if (options.OpenBrowser)
        {
            // ワイルドカードバインドはブラウザ向けに localhost として開く
            var host = options.Bind is "0.0.0.0" or "*" or "::" or "[::]" ? "localhost" : options.Bind;
            OpenBrowser($"http://{host}:{options.Port}/");
        }

        // 設定ファイルによる先読み起動
        if (!string.IsNullOrWhiteSpace(options.ConfigPath))
        {
            try
            {
                var config = ConfigLoader.Load(options.ConfigPath!);
                await manager.StartFromConfigAsync(config, cts.Token);
            }
            catch (Exception ex)
            {
                System.Console.Error.WriteLine($"設定ファイルの読み込みに失敗しました: {ex.Message}");
                return 1;
            }
        }

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.Lifetime.ApplicationStopping.Register(() => stopped.TrySetResult());
        cts.Token.Register(() => stopped.TrySetResult());

        try
        {
            await stopped.Task;
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"予期しない終了です: {ex.Message}");
        }

        await app.StopAsync();
        return 0;
    }

    /// <summary>
    /// SPA 用フォールバックをマッピングする。ビルド済み SPA が無い場合は案内を返す。
    /// </summary>
    /// <param name="app">アプリケーション</param>
    private static void MapSpaFallback(WebApplication app, string? spaWebRoot)
    {
        var index = spaWebRoot is null ? null : Path.Combine(spaWebRoot, "index.html");

        if (index is not null && File.Exists(index))
        {
            app.MapFallback(async context =>
            {
                if (IsApiOrHubPath(context.Request.Path))
                {
                    await WriteApiNotFoundAsync(context);
                    return;
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.SendFileAsync(index);
            });
            return;
        }

        app.MapFallback(async context =>
        {
            // API 配下の未定義パスを SPA にフォールバックすると、JSON の代わりに案内文を返してしまう。
            if (IsApiOrHubPath(context.Request.Path))
            {
                await WriteApiNotFoundAsync(context);
                return;
            }

            app.Logger.LogWarning("wwwroot/index.html が見つかりません。SPA をビルドしてください (npm run build)。");
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "SPA が配置されていません。\n\n" +
                "  cd frontend\n" +
                "  npm install\n" +
                "  npm run build\n\n" +
                "ビルド成果物を src/PLCUnifiedSimulator.Web/wwwroot に配置すると、ここで表示されます。\n" +
                "REST API は /api で稼働中です。\n");
        });
    }

    /// <summary>
    /// API / SignalR の配下パスかどうかを判定する。
    /// </summary>
    /// <param name="path">リクエストパス</param>
    /// <returns>該当する場合は true。</returns>
    private static bool IsApiOrHubPath(PathString path) =>
        path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 未定義の API パスに対して JSON の 404 を返す。
    /// </summary>
    /// <param name="context">リクエストコンテキスト</param>
    /// <returns>完了を表すタスク</returns>
    private static Task WriteApiNotFoundAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return context.Response.WriteAsJsonAsync(new { error = $"未知の API パスです: {context.Request.Path}" });
    }

    /// <summary>
    /// SPA 用 wwwroot（index.html を含む）を、実行ディレクトリとプロジェクトディレクトリから検索する。
    /// </summary>
    /// <returns>見つかった wwwroot の絶対パス。存在しない場合は null。</returns>
    private static string? ResolveWebRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "wwwroot");
                if (File.Exists(Path.Combine(candidate, "index.html")))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// ログレベル名を解析する。
    /// </summary>
    /// <param name="name">レベル名（大文字小文字無視）</param>
    /// <returns>対応する <see cref="LogLevel"/>。不明な場合は Information。</returns>
    private static LogLevel ParseLogLevel(string name) =>
        Enum.TryParse<LogLevel>(name, ignoreCase: true, out var level) ? level : LogLevel.Information;

    /// <summary>
    /// 使い方を表示する。
    /// </summary>
    /// <summary>
    /// 既定のブラウザで URL を開く。失敗してもホスト自体は停止させない。
    /// </summary>
    /// <param name="url">開く URL</param>
    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"ブラウザを開けませんでした: {ex.Message}");
            System.Console.Error.WriteLine($"  手動で開いてください: {url}");
        }
    }

    private static void PrintUsage()
    {
        System.Console.WriteLine("""
            PLC Unified Simulator Web Host

            USAGE:
              PLCUnifiedSimulator.Web [options]

            OPTIONS:
              --port <n>          待ち受けポート (既定: 5080)
              --bind <addr>       待ち受けアドレス (既定: localhost。外部公開時は 0.0.0.0)
              --config <path>     起動時に読み込む JSON 設定
              --settings <path>   UI 設定の保存先 (既定: ~/.plc-simulator/settings.json)
              --log-level <lvl>   Trace|Debug|Information|Warning|Error|Critical|None
              --no-cli-bridge     /api/cli を無効化する
              --path-root <dir>   スナップショット / シナリオで許可する基準ディレクトリ (既定: カレントディレクトリ)
              --allow-any-path    上記の制限を撤廃する (信頼できる環境のみ)
              --open              起動完了後に既定のブラウザで UI を開く
              --help, -h          このヘルプを表示

            """);
    }
}
