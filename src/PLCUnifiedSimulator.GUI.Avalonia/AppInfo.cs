using System.Reflection;

namespace PLCUnifiedSimulator.GUI.Avalonia;

/// <summary>
/// アプリのアセンブリメタデータ（製品名・バージョン）を一元取得する (#40)。
/// ウィンドウタイトルなど複数箇所から参照し、問題報告時のバージョン特定を容易にする。
/// </summary>
public static class AppInfo
{
    private static readonly Assembly ThisAssembly = typeof(AppInfo).Assembly;

    /// <summary>製品名（<see cref="AssemblyProductAttribute"/>。未設定ならフォールバック）。</summary>
    public static string Product { get; } =
        ThisAssembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "PLC Unified Simulator";

    /// <summary>バージョン文字列（InformationalVersion の数値部分。無ければ AssemblyName.Version）。</summary>
    public static string Version { get; } = ResolveVersion();

    /// <summary>ウィンドウタイトル用の文字列（"{Product} {Version}"）。</summary>
    public static string Title => $"{Product} {Version}";

    private static string ResolveVersion()
    {
        var informational = ThisAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informational))
        {
            // "+commithash" 等のサフィックスを除去して表示用にする
            var plus = informational.IndexOf('+');
            return plus >= 0 ? informational[..plus] : informational;
        }

        return ThisAssembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
