using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia.Converters;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Gui;

/// <summary>
/// <see cref="Converters"/> 配下のレスポンシブ/ログ系コンバータの境界値テスト (#15)。
/// いずれも Avalonia のランタイムを必要としない純粋な変換ロジックのため、
/// アプリ起動なしで <c>Convert</c> / <c>ConvertBack</c> を直接検証する。
/// </summary>
public class ResponsiveConverterTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    #region ResponsiveConverter（width >= parameter の breakpoint）

    [Theory]
    [InlineData(800.0, "768", true)]
    [InlineData(768.0, "768", true)] // 境界値: 等値は true
    [InlineData(767.0, "768", false)]
    [InlineData(100.0, "768", false)]
    public void ResponsiveConverter_Should_Return_Boolean_Per_Breakpoint(double width, string breakpoint, bool expected)
    {
        var converter = new ResponsiveConverter();
        var result = converter.Convert(width, typeof(bool), breakpoint, Culture);
        result.Should().Be(expected);
    }

    [Fact]
    public void ResponsiveConverter_Should_Return_DoNothing_When_Parameter_Missing()
    {
        var converter = new ResponsiveConverter();
        var result = converter.Convert(800.0, typeof(bool), null, Culture);
        result.Should().Be(BindingOperations.DoNothing);
    }

    [Fact]
    public void ResponsiveConverter_Should_Return_DoNothing_When_Value_Not_Double()
    {
        var converter = new ResponsiveConverter();
        var result = converter.Convert("not a double", typeof(bool), "768", Culture);
        result.Should().Be(BindingOperations.DoNothing);
    }

    #endregion

    #region ResponsiveNavVisibilityConverter（width >= 768）

    [Theory]
    [InlineData(768.0, true)]
    [InlineData(767.0, false)]
    [InlineData(1200.0, true)]
    public void ResponsiveNavVisibilityConverter_Should_Return_Visibility_Per_Width(double width, bool expected)
    {
        var converter = new ResponsiveNavVisibilityConverter();
        converter.Convert(width, typeof(bool), null, Culture).Should().Be(expected);
    }

    [Fact]
    public void ResponsiveNavVisibilityConverter_Should_Default_True_For_NonDouble()
    {
        var converter = new ResponsiveNavVisibilityConverter();
        converter.Convert("x", typeof(bool), null, Culture).Should().Be(true);
    }

    #endregion

    #region ResponsiveMarginConverter（1200→32 / 768→24 / else 16）

    [Theory]
    [InlineData(1200.0, "32")]
    [InlineData(1199.0, "24")]
    [InlineData(768.0, "24")]
    [InlineData(767.0, "16")]
    [InlineData(100.0, "16")]
    public void ResponsiveMarginConverter_Should_Return_Margin_Per_Width(double width, string expected)
    {
        var converter = new ResponsiveMarginConverter();
        converter.Convert(width, typeof(string), null, Culture).Should().Be(expected);
    }

    [Fact]
    public void ResponsiveMarginConverter_Should_Default_24_For_NonDouble()
    {
        var converter = new ResponsiveMarginConverter();
        converter.Convert(null, typeof(string), null, Culture).Should().Be("24");
    }

    #endregion

    #region ResponsiveUniformGridConverter（1000→3 / 600→2 / else 1）

    [Theory]
    [InlineData(1000.0, 3)]
    [InlineData(999.0, 2)]
    [InlineData(600.0, 2)]
    [InlineData(599.0, 1)]
    [InlineData(100.0, 1)]
    public void ResponsiveUniformGridConverter_Should_Return_Columns_Per_Width(double width, int expected)
    {
        var converter = new ResponsiveUniformGridConverter();
        converter.Convert(width, typeof(int), null, Culture).Should().Be(expected);
    }

    [Fact]
    public void ResponsiveUniformGridConverter_Should_Default_2_For_NonDouble()
    {
        var converter = new ResponsiveUniformGridConverter();
        converter.Convert("x", typeof(int), null, Culture).Should().Be(2);
    }

    #endregion

    #region LogLevelToColorConverter

    [Theory]
    [InlineData("Error", "#DC362E")]
    [InlineData("Warning", "#FF8F00")]
    [InlineData("Info", "#1976D2")]
    [InlineData("Unknown", "#1976D2")] // 既定は Info 色
    public void LogLevelToColorConverter_Should_Map_Level_To_Color(string level, string expectedHex)
    {
        var converter = new LogLevelToColorConverter();
        var brush = converter.Convert(level, typeof(IBrush), null, Culture)
            .Should().BeAssignableTo<SolidColorBrush>().Subject;
        brush.Color.Should().Be(Color.Parse(expectedHex));
    }

    [Fact]
    public void LogLevelToColorConverter_Should_Default_Info_Color_For_NonString()
    {
        var converter = new LogLevelToColorConverter();
        var brush = converter.Convert(123, typeof(IBrush), null, Culture)
            .Should().BeAssignableTo<SolidColorBrush>().Subject;
        brush.Color.Should().Be(Color.Parse("#1976D2"));
    }

    #endregion

    #region LogLevelToForegroundConverter

    [Theory]
    [InlineData("Error", "#FFFFFF")]
    [InlineData("Warning", "#000000")]
    [InlineData("Info", "#FFFFFF")]
    [InlineData("Unknown", "#FFFFFF")] // 既定は白
    public void LogLevelToForegroundConverter_Should_Map_Level_To_Color(string level, string expectedHex)
    {
        var converter = new LogLevelToForegroundConverter();
        var brush = converter.Convert(level, typeof(IBrush), null, Culture)
            .Should().BeAssignableTo<SolidColorBrush>().Subject;
        brush.Color.Should().Be(Color.Parse(expectedHex));
    }

    #endregion

    #region ConvertBack（片方向専用 → DoNothing）

    [Fact]
    public void All_Converters_ConvertBack_Should_Return_DoNothing()
    {
        IValueConverter[] converters =
        {
            new ResponsiveConverter(),
            new ResponsiveNavVisibilityConverter(),
            new ResponsiveMarginConverter(),
            new ResponsiveUniformGridConverter(),
            new LogLevelToColorConverter(),
            new LogLevelToForegroundConverter(),
        };

        foreach (var converter in converters)
        {
            converter.ConvertBack(true, typeof(object), null, Culture)
                .Should().Be(BindingOperations.DoNothing, $"{converter.GetType().Name} は片方向専用のはず");
        }
    }

    #endregion
}
