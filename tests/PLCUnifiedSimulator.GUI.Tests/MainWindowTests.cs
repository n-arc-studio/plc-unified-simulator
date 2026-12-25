using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using PLCUnifiedSimulator.GUI.Avalonia.ViewModels;
using PLCUnifiedSimulator.GUI.Avalonia.Views;
using Xunit;

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// <see cref="MainWindow"/> のヘッドレス起動テスト (#42)。
/// XAML はビルド時にコンパイルされるが、<c>StaticResource</c> 未定義や構造エラーは実行時でないと
/// 表面化しない。実 <see cref="PLCUnifiedSimulator.GUI.Avalonia.App"/> をヘッドレスで起動し、
/// ウィンドウが例外なく開くこと・code-behind が参照する名前付き要素が存在することを検証する。
/// </summary>
public class MainWindowTests
{
    [AvaloniaFact]
    public void MainWindow_Should_Open_Without_Exception()
    {
        var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };
        try
        {
            window.Show();

            window.IsVisible.Should().BeTrue();
            window.DataContext.Should().BeSameAs(viewModel);
        }
        finally
        {
            window.Close();
            viewModel.CloseWindowCommand.Execute(null); // 自動リフレッシュ用タイマーを停止
        }
    }

    [AvaloniaFact]
    public void MainWindow_Should_Contain_Named_Controls_Referenced_By_CodeBehind()
    {
        var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };
        try
        {
            window.Show();

            // code-behind (OnLoaded / UpdateMaximizeButton) が FindControl する名前付き要素が
            // XAML に実在すること。欠落していれば null になり構造エラーを検出できる。
            window.FindControl<Border>("TitleBarDragArea").Should().NotBeNull();
            window.FindControl<Button>("MaximizeButton").Should().NotBeNull();
        }
        finally
        {
            window.Close();
            viewModel.CloseWindowCommand.Execute(null);
        }
    }
}
