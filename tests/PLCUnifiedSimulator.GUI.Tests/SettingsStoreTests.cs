using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia;
using Xunit;

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// <see cref="SettingsStore"/> の永続化（ApplicationData 配下 JSON への読み書き）を検証する (#40)。
/// テストでは一時パスに書き出し、実際の ApplicationData は触らない。
/// </summary>
public class SettingsStoreTests : IDisposable
{
    private readonly string _root;

    public SettingsStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "plc-gui-settings-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // クリーンアップ失敗は無視
        }
    }

    private string TempPath() => Path.Combine(_root, "sub", "gui-settings.json");

    [Fact]
    public void Save_Then_Load_RoundTrips()
    {
        var path = TempPath();
        var store = new SettingsStore(path);

        var settings = new GuiSettings
        {
            AutoRefreshEnabled = false,
            AutoRefreshIntervalMs = 5000,
            SelectedTab = "Logs",
        };
        store.Save(settings);

        File.Exists(path).Should().BeTrue("保存時に親ディレクトリが自動作成されるはず");

        var loaded = store.Load();
        loaded.AutoRefreshEnabled.Should().BeFalse();
        loaded.AutoRefreshIntervalMs.Should().Be(5000);
        loaded.SelectedTab.Should().Be("Logs");
    }

    [Fact]
    public void Load_Returns_Defaults_When_File_Missing()
    {
        var store = new SettingsStore(TempPath());

        var loaded = store.Load();

        loaded.AutoRefreshEnabled.Should().BeTrue();
        loaded.AutoRefreshIntervalMs.Should().Be(2000);
        loaded.SelectedTab.Should().Be("Dashboard");
    }

    [Fact]
    public void Load_Returns_Defaults_On_Corrupt_File()
    {
        var path = TempPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ this is not valid json ");

        var store = new SettingsStore(path);

        var loaded = store.Load();

        // 破損時は例外を投げず既定値で継続
        loaded.AutoRefreshEnabled.Should().BeTrue();
        loaded.AutoRefreshIntervalMs.Should().Be(2000);
    }

    [Fact]
    public void DefaultSettingsPath_Under_ApplicationData()
    {
        var expectedRoot = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        SettingsStore.DefaultSettingsPath.Should().StartWith(expectedRoot);
        SettingsStore.DefaultSettingsPath.Should().EndWith(Path.Combine("PLCUnifiedSimulator", "gui-settings.json"));
    }
}
