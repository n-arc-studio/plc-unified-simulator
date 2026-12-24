using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.Console;

/// <summary>
/// PLCシミュレータコンソールプログラム（テストデータ設定・表示系）
/// </summary>
public partial class PLCSimulatorConsole
{
    private static Task SetDefaultTestData(MitsubishiMCSimulator simulator, MitsubishiPLCSeries series)
    {
        try
        {
            var supportedDevices = simulator.GetSupportedDevices();

            // Dレジスタのテストデータ設定
            if (supportedDevices.ContainsKey("D"))
            {
                for (int i = 0; i < 10; i++)
                {
                    var address = new PLCAddress("D", 100 + i, 1);
                    var value = BitConverter.GetBytes((ushort)(1000 + i * 111));
                    simulator.SetDeviceValue(address, value);
                }
            }

            // 内部リレーのテストデータ設定
            if (supportedDevices.ContainsKey("M"))
            {
                for (int i = 0; i < 16; i++)
                {
                    var address = new PLCAddress("M", 100 + i, 1);
                    var value = new byte[] { (byte)(i % 2), 0 };
                    simulator.SetDeviceValue(address, value);
                }
            }

            // 入力リレーのテストデータ設定
            if (supportedDevices.ContainsKey("X"))
            {
                for (int i = 0; i < 16; i++)
                {
                    var address = new PLCAddress("X", i, 1);
                    var value = new byte[] { (byte)((i % 4) == 0 ? 1 : 0), 0 };
                    simulator.SetDeviceValue(address, value);
                }
            }

            System.Console.WriteLine($"  デフォルトテストデータを設定しました (D100-109, M100-115, X0-15)");
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"  テストデータ設定エラー: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private static Task SetDefaultTestDataForOmron(OmronFINSSimulator simulator)
    {
        try
        {
            var supportedDevices = simulator.GetSupportedDevices();

            // DMレジスタのテストデータ設定
            if (supportedDevices.ContainsKey("DM"))
            {
                for (int i = 0; i < 10; i++)
                {
                    var address = new PLCAddress("DM", 100 + i, 1);
                    var value = BitConverter.GetBytes((ushort)(1000 + i * 111));
                    simulator.SetDeviceValue(address, value);
                }
            }

            // 内部補助リレーのテストデータ設定
            if (supportedDevices.ContainsKey("WR"))
            {
                for (int i = 0; i < 16; i++)
                {
                    var address = new PLCAddress("WR", 100 + i, 1);
                    var value = new byte[] { (byte)(i % 2), 0 };
                    simulator.SetDeviceValue(address, value);
                }
            }

            // 入出力リレーのテストデータ設定
            if (supportedDevices.ContainsKey("IO"))
            {
                for (int i = 0; i < 16; i++)
                {
                    var address = new PLCAddress("IO", i, 1);
                    var value = new byte[] { (byte)((i % 4) == 0 ? 1 : 0), 0 };
                    simulator.SetDeviceValue(address, value);
                }
            }

            System.Console.WriteLine($"  デフォルトテストデータを設定しました (DM100-109, WR100-115, IO0-15)");
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"  テストデータ設定エラー: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private static async Task SetTestDataAsync()
    {
        if (_runningSimulators.Count == 0)
        {
            System.Console.WriteLine("実行中のシミュレータがありません。");
            return;
        }

        System.Console.WriteLine();
        System.Console.WriteLine("テストデータを設定するシミュレータを選択:");

        var simulatorList = _runningSimulators.ToList();
        for (int i = 0; i < simulatorList.Count; i++)
        {
            System.Console.WriteLine($"{i + 1}: {simulatorList[i].Key}");
        }

        System.Console.Write($"選択してください (1-{simulatorList.Count}): ");

        if (!int.TryParse(System.Console.ReadLine(), out var selection) ||
            selection < 1 || selection > simulatorList.Count)
        {
            System.Console.WriteLine("無効な選択です。");
            return;
        }

        var selectedSimulator = simulatorList[selection - 1];
        await SetCustomTestDataAsync(selectedSimulator.Value, selectedSimulator.Key);
    }

    private static Task SetCustomTestDataAsync(MitsubishiMCSimulator simulator, MitsubishiPLCSeries series)
    {
        System.Console.WriteLine();
        System.Console.WriteLine("カスタムテストデータ設定:");
        System.Console.WriteLine($"対象シリーズ: {series}");

        var supportedDevices = simulator.GetSupportedDevices();
        System.Console.WriteLine("サポートされているデバイス:");
        foreach (var device in supportedDevices)
        {
            var deviceType = device.Value.IsWordDevice ? "ワード" : "ビット";
            System.Console.WriteLine($"  {device.Key}: {deviceType}デバイス");
        }

        System.Console.Write("デバイスタイプ (例: D): ");
        var deviceTypeInput = System.Console.ReadLine()?.ToUpper();

        if (string.IsNullOrEmpty(deviceTypeInput) || !supportedDevices.ContainsKey(deviceTypeInput))
        {
            System.Console.WriteLine("サポートされていないデバイスタイプです。");
            return Task.CompletedTask;
        }

        System.Console.Write("開始アドレス (例: 100): ");
        if (!int.TryParse(System.Console.ReadLine(), out var startAddress))
        {
            System.Console.WriteLine("無効なアドレスです。");
            return Task.CompletedTask;
        }

        System.Console.Write("値 (例: 1234): ");
        if (!int.TryParse(System.Console.ReadLine(), out var value))
        {
            System.Console.WriteLine("無効な値です。");
            return Task.CompletedTask;
        }

        try
        {
            var address = new PLCAddress(deviceTypeInput, startAddress, 1);
            var data = BitConverter.GetBytes((ushort)value);
            simulator.SetDeviceValue(address, data);

            System.Console.WriteLine($"✓ {deviceTypeInput}{startAddress} に値 {value} を設定しました");
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"✗ データ設定エラー: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private static Task ShowDeviceValuesAsync()
    {
        if (_runningSimulators.Count == 0)
        {
            System.Console.WriteLine("実行中のシミュレータがありません。");
            return Task.CompletedTask;
        }

        System.Console.WriteLine();
        System.Console.WriteLine("デバイス値を表示するシミュレータを選択:");

        var simulatorList = _runningSimulators.ToList();
        for (int i = 0; i < simulatorList.Count; i++)
        {
            System.Console.WriteLine($"{i + 1}: {simulatorList[i].Key}");
        }

        System.Console.Write($"選択してください (1-{simulatorList.Count}): ");

        if (!int.TryParse(System.Console.ReadLine(), out var selection) ||
            selection < 1 || selection > simulatorList.Count)
        {
            System.Console.WriteLine("無効な選択です。");
            return Task.CompletedTask;
        }

        var selectedSimulator = simulatorList[selection - 1];
        ShowDeviceValues(selectedSimulator.Value, selectedSimulator.Key);
        return Task.CompletedTask;
    }

    private static void ShowDeviceValues(MitsubishiMCSimulator simulator, MitsubishiPLCSeries series)
    {
        System.Console.WriteLine();
        System.Console.WriteLine($"デバイス値表示 - {series}:");
        System.Console.WriteLine("=" + new string('=', 60));

        // Dレジスタの値表示
        System.Console.WriteLine("Dレジスタ (D100-109):");
        for (int i = 0; i < 10; i++)
        {
            var address = new PLCAddress("D", 100 + i, 1);
            var data = simulator.GetDeviceValue(address);
            if (data != null && data.Length >= 2)
            {
                var value = BitConverter.ToUInt16(data, 0);
                System.Console.WriteLine($"  D{100 + i}: {value}");
            }
        }

        System.Console.WriteLine();
        System.Console.WriteLine("内部リレー (M100-107):");
        for (int i = 0; i < 8; i++)
        {
            var address = new PLCAddress("M", 100 + i, 1);
            var data = simulator.GetDeviceValue(address);
            if (data != null && data.Length >= 1)
            {
                var value = data[0] != 0 ? "ON" : "OFF";
                System.Console.WriteLine($"  M{100 + i}: {value}");
            }
        }
    }
}
