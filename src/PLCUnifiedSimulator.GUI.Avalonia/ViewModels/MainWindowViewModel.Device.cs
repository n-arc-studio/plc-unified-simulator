using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

public partial class MainWindowViewModel
{
    [RelayCommand]
    private async Task SetTestData()
    {
        if (SelectedRunningSimulator == null)
        {
            StatusMessage = "テストデータを設定するシミュレータを選択してください";
            return;
        }

        try
        {
            var address = new PLCAddress(DeviceType, DeviceAddress, 1);
            var data = BitConverter.GetBytes((ushort)DeviceValue);

            if (SelectedRunningSimulator.IsOmron && _runningOmronSimulator != null)
            {
                _runningOmronSimulator.SetDeviceValue(address, data);
            }
            else if (SelectedRunningSimulator.Series.HasValue &&
                     _runningMitsubishiSimulators.TryGetValue(SelectedRunningSimulator.Series.Value, out var simulator))
            {
                simulator.SetDeviceValue(address, data);
            }

            StatusMessage = $"テストデータ設定完了: {DeviceType}{DeviceAddress} = {DeviceValue}";
            LogMessages.Add($"Test data set: {DeviceType}{DeviceAddress} = {DeviceValue}");

            // デバイス値表示を更新
            await RefreshDeviceValues();
        }
        catch (Exception ex)
        {
            StatusMessage = $"テストデータ設定エラー: {ex.Message}";
            LogMessages.Add($"Error setting test data: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task RefreshDeviceValues()
    {
        if (SelectedRunningSimulator == null)
        {
            return;
        }

        try
        {
            DeviceValues.Clear();

            if (SelectedRunningSimulator.IsOmron && _runningOmronSimulator != null)
            {
                await RefreshOmronDeviceValues();
            }
            else if (SelectedRunningSimulator.Series.HasValue &&
                     _runningMitsubishiSimulators.TryGetValue(SelectedRunningSimulator.Series.Value, out var simulator))
            {
                await RefreshMitsubishiDeviceValues(simulator);
            }
        }
        catch (Exception ex)
        {
            LogMessages.Add($"Error refreshing device values: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SetDefaultTestData()
    {
        if (SelectedRunningSimulator == null)
        {
            StatusMessage = "デフォルトテストデータを設定するシミュレータを選択してください";
            return;
        }

        try
        {
            if (SelectedRunningSimulator.IsOmron && _runningOmronSimulator != null)
            {
                await SetDefaultTestDataForOmron(_runningOmronSimulator);
            }
            else if (SelectedRunningSimulator.Series.HasValue &&
                     _runningMitsubishiSimulators.TryGetValue(SelectedRunningSimulator.Series.Value, out var simulator))
            {
                await SetDefaultTestDataForMitsubishi(simulator, SelectedRunningSimulator.Series.Value);
            }

            StatusMessage = "デフォルトテストデータを設定しました";
            LogMessages.Add("Default test data set successfully");

            // デバイス値表示を更新
            await RefreshDeviceValues();
        }
        catch (Exception ex)
        {
            StatusMessage = $"デフォルトテストデータ設定エラー: {ex.Message}";
            LogMessages.Add($"Error setting default test data: {ex.Message}");
        }
    }

    private Task SetDefaultTestDataForMitsubishi(MitsubishiMCSimulator simulator, MitsubishiPLCSeries series)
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
        }
        catch (Exception ex)
        {
            LogMessages.Add($"Error setting default test data: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private Task SetDefaultTestDataForOmron(OmronFINSSimulator simulator)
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
        }
        catch (Exception ex)
        {
            LogMessages.Add($"Error setting default test data: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private Task RefreshMitsubishiDeviceValues(MitsubishiMCSimulator simulator)
    {
        try
        {
            // Dレジスタの値表示
            for (int i = 0; i < 10; i++)
            {
                var address = new PLCAddress("D", 100 + i, 1);
                var data = simulator.GetDeviceValue(address);
                if (data != null && data.Length >= 2)
                {
                    var value = BitConverter.ToUInt16(data, 0);
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"D{100 + i}",
                        Value = value.ToString(),
                        DataType = "Word"
                    });
                }
            }

            // 内部リレーの値表示
            for (int i = 0; i < 8; i++)
            {
                var address = new PLCAddress("M", 100 + i, 1);
                var data = simulator.GetDeviceValue(address);
                if (data != null && data.Length >= 1)
                {
                    var value = data[0] != 0 ? "ON" : "OFF";
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"M{100 + i}",
                        Value = value,
                        DataType = "Bit"
                    });
                }
            }

            // 入力リレーの値表示
            for (int i = 0; i < 8; i++)
            {
                var address = new PLCAddress("X", i, 1);
                var data = simulator.GetDeviceValue(address);
                if (data != null && data.Length >= 1)
                {
                    var value = data[0] != 0 ? "ON" : "OFF";
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"X{i}",
                        Value = value,
                        DataType = "Bit"
                    });
                }
            }
        }
        catch (Exception ex)
        {
            LogMessages.Add($"Error refreshing Mitsubishi device values: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private Task RefreshOmronDeviceValues()
    {
        try
        {
            if (_runningOmronSimulator == null) return Task.CompletedTask;

            // DMレジスタの値表示
            for (int i = 0; i < 10; i++)
            {
                var address = new PLCAddress("DM", 100 + i, 1);
                var data = _runningOmronSimulator.GetDeviceValue(address);
                if (data != null && data.Length >= 2)
                {
                    var value = BitConverter.ToUInt16(data, 0);
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"DM{100 + i}",
                        Value = value.ToString(),
                        DataType = "Word"
                    });
                }
            }

            // WRリレーの値表示
            for (int i = 0; i < 8; i++)
            {
                var address = new PLCAddress("WR", 100 + i, 1);
                var data = _runningOmronSimulator.GetDeviceValue(address);
                if (data != null && data.Length >= 1)
                {
                    var value = data[0] != 0 ? "ON" : "OFF";
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"WR{100 + i}",
                        Value = value,
                        DataType = "Bit"
                    });
                }
            }

            // 入力リレーの値表示
            for (int i = 0; i < 8; i++)
            {
                var address = new PLCAddress("X", i, 1);
                var data = _runningOmronSimulator.GetDeviceValue(address);
                if (data != null && data.Length >= 1)
                {
                    var value = data[0] != 0 ? "ON" : "OFF";
                    DeviceValues.Add(new DeviceValueInfo
                    {
                        DeviceAddress = $"X{i}",
                        Value = value,
                        DataType = "Bit"
                    });
                }
            }
        }
        catch (Exception ex)
        {
            LogMessages.Add($"Error refreshing Omron device values: {ex.Message}");
        }

        return Task.CompletedTask;
    }
}
