using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using PLCUnifiedSimulator.Console;
using PLCUnifiedSimulator.Hosting;

namespace PLCUnifiedSimulator.Console;

class Program
{
    static async Task<int> Main(string[] args)
    {
        // ログ設定
        using var serviceProvider = ConfigureServices();
        var logger = serviceProvider.GetRequiredService<ILogger<Program>>();

        // 引数なし / ヘルプ → 使い方表示 (#34: 対話メニューは廃止し CLI コマンドへ集約)
        if (args.Length == 0 || (args.Length == 1 && (args[0] == "--help" || args[0] == "-h" || args[0] == "help")))
        {
            ShowUsage();
            return 0;
        }

        // --config <path>: 設定ファイルから複数シミュレータ + REST API をヘッドレス起動 (#29)。
        var configPath = GetOptionValue(args, "--config");
        if (configPath is not null)
        {
            return await RunHeadlessAsync(configPath, serviceProvider);
        }

        // コマンド解析
        var command = args[0].ToLower();

        // 非対話クライアントコマンド (#32): 起動中のシミュレータへ読み書き / 一覧 / 状態確認。
        // CI やスクリプトから対話メニューを介さず利用でき、終了コードで成否を表す。
        if (command is "read" or "write" or "list-devices" or "status")
        {
            return await CliClient.RunAsync(command, args.Skip(1).ToArray(), System.Console.Out, System.Console.Error);
        }

        try
        {
            switch (command)
            {
                case "mitsubishi":
                    var mitsubishiArgs = ParseMitsubishiArgs(args);
                    logger.LogInformation("三菱MCプロトコルシミュレータを開始します - ポート: {Port}, シリーズ: {Series}",
                        mitsubishiArgs.Port, mitsubishiArgs.Series);
                    await PLCSimulatorConsole.RunMitsubishiSimulatorAsync(mitsubishiArgs.Port, mitsubishiArgs.Series, serviceProvider, mitsubishiArgs.Scenario, mitsubishiArgs.SnapshotOut);
                    break;

                case "omron":
                    var omronArgs = ParseOmronArgs(args);
                    logger.LogInformation("オムロンFINSプロトコルシミュレータを開始します - ポート: {Port}", omronArgs.Port);
                    await PLCSimulatorConsole.RunOmronSimulatorAsync(omronArgs.Port, serviceProvider, omronArgs.Scenario, omronArgs.SnapshotOut);
                    break;

                default:
                    System.Console.WriteLine($"不明なコマンド: {command}");
                    ShowUsage();
                    return 1;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "コマンド実行中にエラーが発生しました");
            System.Console.WriteLine($"エラーが発生しました: {ex.Message}");
            return 1;
        }

        return 0;
    }

    private static (int Port, string Series, string? Scenario, string? SnapshotOut) ParseMitsubishiArgs(string[] args)
    {
        int port = 5000;
        string series = "QJ71E71_Binary_Station1";
        string? scenario = null;
        string? snapshotOut = null;

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port":
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var p))
                    {
                        port = p;
                        i++; // 次の引数をスキップ
                    }
                    else
                    {
                        throw new ArgumentException("Invalid port number");
                    }
                    break;

                case "--series":
                    if (i + 1 < args.Length)
                    {
                        series = args[i + 1];
                        i++; // 次の引数をスキップ
                    }
                    else
                    {
                        throw new ArgumentException("Series name is required");
                    }
                    break;

                case "--scenario":
                    if (i + 1 < args.Length)
                    {
                        scenario = args[i + 1];
                        i++;
                    }
                    else
                    {
                        throw new ArgumentException("Scenario file path is required");
                    }
                    break;

                case "--snapshot-out":
                    if (i + 1 < args.Length)
                    {
                        snapshotOut = args[i + 1];
                        i++;
                    }
                    else
                    {
                        throw new ArgumentException("Snapshot file path is required");
                    }
                    break;

                default:
                    throw new ArgumentException($"Unknown option: {args[i]}");
            }
        }

        return (port, series, scenario, snapshotOut);
    }

    private static (int Port, string? Scenario, string? SnapshotOut) ParseOmronArgs(string[] args)
    {
        int port = 9600;
        string? scenario = null;
        string? snapshotOut = null;

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port":
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var p))
                    {
                        port = p;
                        i++; // 次の引数をスキップ
                    }
                    else
                    {
                        throw new ArgumentException("Invalid port number");
                    }
                    break;

                case "--scenario":
                    if (i + 1 < args.Length)
                    {
                        scenario = args[i + 1];
                        i++;
                    }
                    else
                    {
                        throw new ArgumentException("Scenario file path is required");
                    }
                    break;

                case "--snapshot-out":
                    if (i + 1 < args.Length)
                    {
                        snapshotOut = args[i + 1];
                        i++;
                    }
                    else
                    {
                        throw new ArgumentException("Snapshot file path is required");
                    }
                    break;

                default:
                    throw new ArgumentException($"Unknown option: {args[i]}");
            }
        }

        return (port, scenario, snapshotOut);
    }

    private static void ShowUsage()
    {
        System.Console.WriteLine("PLC Unified Simulator Console Application");
        System.Console.WriteLine();
        System.Console.WriteLine("USAGE:");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console [command] [options]");
        System.Console.WriteLine();
        System.Console.WriteLine("SIMULATOR COMMANDS (headless, Ctrl+C to stop):");
        System.Console.WriteLine("  mitsubishi        Start Mitsubishi MC Protocol simulator");
        System.Console.WriteLine("  omron             Start Omron FINS Protocol simulator");
        System.Console.WriteLine("  --config <path>   Start simulators + REST API from a JSON config file (#29)");
        System.Console.WriteLine("  help, --help, -h  Show this help information");
        System.Console.WriteLine();
        System.Console.WriteLine("CLIENT COMMANDS (against a running simulator):");
        System.Console.WriteLine("  read              Read a device value");
        System.Console.WriteLine("  write             Write a device value");
        System.Console.WriteLine("  list-devices      List supported devices for a protocol/series");
        System.Console.WriteLine("  status            Check whether a simulator is listening");
        System.Console.WriteLine();
        System.Console.WriteLine("CLIENT OPTIONS:");
        System.Console.WriteLine("  --protocol <p>    mitsubishi (default) | omron");
        System.Console.WriteLine("  --series <s>      Mitsubishi series (default: QJ71E71_Binary_Station1)");
        System.Console.WriteLine("  --address <a>     Device address, e.g. D100, DM100, M100");
        System.Console.WriteLine("  --value <v>       Value to write (decimal / 0x hex / true / false)");
        System.Console.WriteLine("  --format <f>      Read format: short (default) | ushort | int | float | bool | hex");
        System.Console.WriteLine("  --host <ip>       Target host (default: 127.0.0.1)");
        System.Console.WriteLine("  --port <port>     Target port (default: protocol default)");
        System.Console.WriteLine("  --udp             Use UDP transport");
        System.Console.WriteLine("  --json            Machine-readable (JSON) output");
        System.Console.WriteLine();
        System.Console.WriteLine("EXIT CODES: 0=success  1=failure (unreachable / PLC error)  2=error (bad args)");
        System.Console.WriteLine();
        System.Console.WriteLine("MITSUBISHI OPTIONS:");
        System.Console.WriteLine("  --port <port>     Port number to listen on (default: 5000)");
        System.Console.WriteLine("  --series <series> PLC series to simulate (default: QJ71E71_Binary_Station1)");
        System.Console.WriteLine("  --scenario <path> Load device initial values from a JSON scenario file");
        System.Console.WriteLine("  --snapshot-out <path> Save a snapshot of all device values on shutdown");
        System.Console.WriteLine();
        System.Console.WriteLine("OMRON OPTIONS:");
        System.Console.WriteLine("  --port <port>     Port number to listen on (default: 9600)");
        System.Console.WriteLine("  --scenario <path> Load device initial values from a JSON scenario file");
        System.Console.WriteLine("  --snapshot-out <path> Save a snapshot of all device values on shutdown");
        System.Console.WriteLine();
        System.Console.WriteLine("AVAILABLE PLC SERIES:");
        var availableSeries = PLCUnifiedSimulator.Simulators.MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        foreach (var (series, description, port) in availableSeries)
        {
            System.Console.WriteLine($"  {series,-35} - {description}");
        }
        System.Console.WriteLine();
        System.Console.WriteLine("EXAMPLES:");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console mitsubishi --port 5001");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console mitsubishi --series FX5U_CPU_Binary --port 5002");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console omron --port 9601");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console mitsubishi --scenario examples/scenario-timer.json");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console --help");
        System.Console.WriteLine();
        System.Console.WriteLine("  # client commands (against a running simulator):");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console write --protocol mitsubishi --address D100 --value 1234");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console read  --protocol mitsubishi --address D100 --json");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console list-devices --protocol mitsubishi --series QJ71E71_Binary_Station1");
        System.Console.WriteLine("  PLCUnifiedSimulator.Console status --protocol omron --port 9600");
    }

    /// <summary>
    /// 設定ファイルから複数シミュレータと REST API をヘッドレス起動し、終了シグナルまで待機する (#29)。
    /// </summary>
    private static async Task<int> RunHeadlessAsync(string configPath, IServiceProvider serviceProvider)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<Program>>();

        HostConfig config;
        try
        {
            config = ConfigLoader.Load(configPath);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "設定ファイルを読み込めません: {Path}", configPath);
            System.Console.WriteLine($"設定ファイルを読み込めません: {ex.Message}");
            return 2;
        }

        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        using var cts = new CancellationTokenSource();
        System.Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

        var host = new HeadlessHost(loggerFactory);
        try
        {
            await host.StartAsync(config, cts.Token);

            foreach (var simulator in host.Manager.List())
            {
                System.Console.WriteLine(
                    $"シミュレータ起動中: {simulator.Id} ({simulator.Protocol}) TCP={simulator.Tcp?.ToString() ?? "-"} UDP={simulator.Udp?.ToString() ?? "-"}");
            }

            if (host.ApiBaseUrl is not null)
            {
                System.Console.WriteLine($"REST API: {host.ApiBaseUrl}");
            }

            // 終了シグナルまで待機する。
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // 終了シグナル。
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ヘッドレス起動中にエラーが発生しました");
            System.Console.WriteLine($"エラーが発生しました: {ex.Message}");
            return 1;
        }
        finally
        {
            System.Console.WriteLine("シャットダウンしています...");
            await host.DisposeAsync();
        }

        return 0;
    }

    /// <summary>
    /// 引数配列から <c>--name value</c> 形式のオプション値を取得する。無ければ null (#29)。
    /// </summary>
    private static string? GetOptionValue(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // ログ設定
        services.AddLogging(configure =>
        {
            configure.AddConsole();
            configure.Services.Configure<ConsoleFormatterOptions>(options =>
            {
                options.TimestampFormat = "[yyyy-MM-dd HH:mm:ss] ";
            });
            configure.SetMinimumLevel(LogLevel.Information);
        });

        return services.BuildServiceProvider();
    }
}
