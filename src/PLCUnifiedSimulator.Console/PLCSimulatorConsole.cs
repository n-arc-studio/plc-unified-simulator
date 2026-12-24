using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Console;

/// <summary>
/// PLCシミュレータコンソールプログラム
/// </summary>
public partial class PLCSimulatorConsole
{
    private static readonly Dictionary<MitsubishiPLCSeries, MitsubishiMCSimulator> _runningSimulators = new();
    private static OmronFINSSimulator? _runningOmronSimulator;
    private static ILogger? _logger;
    private static IServiceProvider? _serviceProvider;

    public static async Task RunInteractiveAsync(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _logger = serviceProvider.GetRequiredService<ILogger<PLCSimulatorConsole>>();

        _logger.LogInformation("PLC Unified Simulator Console を開始します");

        System.Console.WriteLine("==============================================");
        System.Console.WriteLine("      PLC Unified Simulator Console");
        System.Console.WriteLine("==============================================");
        System.Console.WriteLine();

        try
        {
            await ShowMainMenuAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "メインメニューの実行中にエラーが発生しました");
            System.Console.WriteLine($"エラーが発生しました: {ex.Message}");
        }
        finally
        {
            await StopAllSimulatorsAsync();
            _logger.LogInformation("PLC Unified Simulator Console を終了します");
        }
    }

    private static async Task ShowMainMenuAsync()
    {
        while (true)
        {
            System.Console.WriteLine();
            System.Console.WriteLine("メインメニュー:");
            System.Console.WriteLine("1. 利用可能なPLCシリーズ一覧表示");
            System.Console.WriteLine("2. 特定のPLCシミュレータを開始");
            System.Console.WriteLine("3. 全てのPLCシミュレータを開始");
            System.Console.WriteLine("4. オムロンFINSシミュレータを開始");
            System.Console.WriteLine("5. 実行中のシミュレータ状態表示");
            System.Console.WriteLine("6. テストデータ設定");
            System.Console.WriteLine("7. デバイス値表示");
            System.Console.WriteLine("8. シミュレータ停止");
            System.Console.WriteLine("9. 通信プロトコル設定");
            System.Console.WriteLine("0. 終了");
            System.Console.WriteLine();
            System.Console.Write("選択してください (0-9): ");

            var choice = System.Console.ReadLine();

            switch (choice)
            {
                case "1":
                    ShowAvailableSeries();
                    break;
                case "2":
                    await StartSpecificSimulatorAsync();
                    break;
                case "3":
                    await StartAllSimulatorsAsync();
                    break;
                case "4":
                    await StartOmronSimulatorAsync();
                    break;
                case "5":
                    ShowRunningSimulators();
                    break;
                case "6":
                    await SetTestDataAsync();
                    break;
                case "7":
                    await ShowDeviceValuesAsync();
                    break;
                case "8":
                    await StopSimulatorAsync();
                    break;
                case "9":
                    ShowProtocolConfiguration();
                    break;
                case "0":
                    return;
                default:
                    System.Console.WriteLine("無効な選択です。0-9の範囲で入力してください。");
                    break;
            }
        }
    }

    private static void ShowAvailableSeries()
    {
        System.Console.WriteLine();
        System.Console.WriteLine("利用可能なPLCシリーズ:");
        System.Console.WriteLine("=" + new string('=', 80));

        var availableSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();

        foreach (var (series, description, port) in availableSeries)
        {
            var isRunning = _runningSimulators.ContainsKey(series) ? "[実行中]" : "[停止中]";
            System.Console.WriteLine($"{(int)series,2}: {series,-35} | Port:{port,5} | {description} {isRunning}");
        }

        System.Console.WriteLine("=" + new string('=', 80));
        System.Console.WriteLine($"総数: {availableSeries.Count} シリーズ");
    }

    private static void ShowProtocolConfiguration()
    {
        System.Console.WriteLine();
        System.Console.WriteLine("通信プロトコル設定ガイド:");
        System.Console.WriteLine("=" + new string('=', 80));
        System.Console.WriteLine();

        System.Console.WriteLine("1. TCP通信設定:");
        System.Console.WriteLine("   - 三菱MCプロトコル (バイナリ)");
        System.Console.WriteLine("     IPアドレス: 127.0.0.1, ポート: 5000-5002");
        System.Console.WriteLine("   - 三菱MCプロトコル (ASCII)");
        System.Console.WriteLine("     IPアドレス: 127.0.0.1, ポート: 5010-5012");
        System.Console.WriteLine("   - オムロンFINSプロトコル");
        System.Console.WriteLine("     IPアドレス: 127.0.0.1, ポート: 9600");
        System.Console.WriteLine();

        System.Console.WriteLine("2. UDP通信設定:");
        System.Console.WriteLine("   - 三菱MCプロトコル (UDP対応)");
        System.Console.WriteLine("     IPアドレス: 127.0.0.1, ポート: 5100-5112");
        System.Console.WriteLine("   - オムロンFINSプロトコル (UDP対応)");
        System.Console.WriteLine("     IPアドレス: 127.0.0.1, ポート: 9700");
        System.Console.WriteLine();

        System.Console.WriteLine("3. テスト用デバイスアドレス:");
        System.Console.WriteLine("   - データレジスタ: D100-D109 (値: 1000, 1111, 1222, ...)");
        System.Console.WriteLine("   - 内部リレー: M100-M115 (交互にON/OFF)");
        System.Console.WriteLine("   - 入力リレー: X0-X15 (4つおきにON)");
        System.Console.WriteLine();

        System.Console.WriteLine("4. 各PLCシリーズのポート番号:");
        var availableSeries = MitsubishiPLCSimulatorFactory.GetAvailableSeries();
        foreach (var (series, description, port) in availableSeries.Take(10))
        {
            var udpPort = port + 100; // UDP port is TCP port + 100
            System.Console.WriteLine($"   - {series}: TCP {port}, UDP {udpPort}");
        }
        if (availableSeries.Count > 10)
        {
            System.Console.WriteLine($"   ... 他 {availableSeries.Count - 10} シリーズ");
        }

        System.Console.WriteLine();
        System.Console.WriteLine("5. 接続テスト手順:");
        System.Console.WriteLine("   1) 上記メニューでシミュレータを開始");
        System.Console.WriteLine("   2) クライアントで対応するプロトコルと設定を選択");
        System.Console.WriteLine("   3) TCP/UDP通信方式を選択");
        System.Console.WriteLine("   4) 通信テストを実行");
        System.Console.WriteLine("   5) デバイス読み取り/書き込みテストを実行");
        System.Console.WriteLine();
    }

    private static string GetDescription(Enum value)
    {
        var field = value.GetType().GetField(value.ToString());
        var attribute = field?.GetCustomAttribute<DescriptionAttribute>();
        return attribute?.Description ?? value.ToString();
    }
}
