using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia;
using Xunit;

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// <see cref="AppInfo"/> によるアセンブリメタデータの取得を検証する (#40)。
/// ウィンドウタイトルに製品名とバージョンが表示されることの担保。
/// </summary>
public class AppInfoTests
{
    [Fact]
    public void Product_Should_Be_Configured()
    {
        AppInfo.Product.Should().NotBeNullOrWhiteSpace();
        AppInfo.Product.Should().Be("PLC Unified Simulator");
    }

    [Fact]
    public void Version_Should_Be_Semantic()
    {
        AppInfo.Version.Should().NotBeNullOrWhiteSpace();
        // "1.0.0" のような数値バージョン（+commithash 等は除去されている）
        AppInfo.Version.Should().MatchRegex(@"^\d+\.\d+(\.\d+)*$");
    }

    [Fact]
    public void Title_Should_Contain_Product_And_Version()
    {
        AppInfo.Title.Should().Contain(AppInfo.Product);
        AppInfo.Title.Should().Contain(AppInfo.Version);
    }
}
