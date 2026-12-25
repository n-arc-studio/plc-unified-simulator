using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using PLCUnifiedSimulator.GUI.Avalonia;

// このアセンブリの Avalonia テストを、ヘッドレスプラットフォームで実 App に紐付ける (#42)。
// プロジェクト内で一度だけ定義する。
[assembly: AvaloniaTestApplication(typeof(PLCUnifiedSimulator.GUI.Tests.TestAppBuilder))]

namespace PLCUnifiedSimulator.GUI.Tests;

/// <summary>
/// ヘッドレステスト用の AppBuilder。実アプリの <see cref="App"/>（App.axaml のリソース/DataTemplates を含む）を
/// そのまま使い、プラットフォームのみヘッドレスに差し替える。ピクセル出力は不要なので
/// <c>UseHeadlessDrawing = true</c> とし、実ディスプレイ/X11 依存を排除する。
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = true
            });
}
