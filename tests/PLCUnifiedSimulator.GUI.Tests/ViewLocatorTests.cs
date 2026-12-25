using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia;
using PLCUnifiedSimulator.GUI.Avalonia.ViewModels;
using PLCUnifiedSimulator.GUI.Avalonia.Views;
using Xunit;

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// <see cref="ViewLocator"/> の解決テスト (#42)。
/// ビューが実際に解決されること・解決不能時に "Not Found" テキストになることを検証する。
/// </summary>
public class ViewLocatorTests
{
    private readonly ViewLocator _locator = new();

    [AvaloniaFact]
    public void Match_Should_Be_True_For_ViewModelBase_And_False_Otherwise()
    {
        _locator.Match(new MainWindowViewModel()).Should().BeTrue();
        _locator.Match(new OrphanViewModel()).Should().BeTrue();
        _locator.Match("not a viewmodel").Should().BeFalse();
        _locator.Match(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Build_Should_Resolve_MainWindowViewModel_To_MainWindow()
    {
        var control = _locator.Build(new MainWindowViewModel());
        control.Should().BeOfType<MainWindow>();
    }

    [AvaloniaFact]
    public void Build_Should_Return_TextBlock_For_Null()
    {
        var control = _locator.Build(null);
        control.Should().BeOfType<TextBlock>();
        ((TextBlock)control).Text.Should().Be("Data is null");
    }

    [AvaloniaFact]
    public void Build_Should_Return_NotFound_TextBlock_For_Unknown_ViewModel()
    {
        var control = _locator.Build(new OrphanViewModel());
        control.Should().BeOfType<TextBlock>();
        ((TextBlock)control).Text.Should().StartWith("Not Found");
    }
}

/// <summary>対応するビューが存在しない ViewModelBase（"Not Found" 経路の検証用）。</summary>
public class OrphanViewModel : ViewModelBase
{
}
