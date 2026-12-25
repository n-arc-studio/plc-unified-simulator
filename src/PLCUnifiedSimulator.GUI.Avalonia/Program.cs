using System;
using System.Threading;
using Avalonia;

namespace PLCUnifiedSimulator.GUI.Avalonia;

class Program
{
    // 単一インスタンス制御用の名前付き Mutex (#40)。二重起動によるポート競合を防ぐ。
    private const string SingleInstanceMutexName = "PLCUnifiedSimulator.GUI.Avalonia.SingleInstance";

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // 二重起動時は既存インスタンスを優先し、明示的に終了する (#40)。
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            Console.Error.WriteLine("PLC Unified Simulator GUI は既に起動しています。二重起動はできません。");
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
