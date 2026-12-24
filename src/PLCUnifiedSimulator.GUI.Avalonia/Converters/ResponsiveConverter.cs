using System;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace PLCUnifiedSimulator.GUI.Avalonia.Converters;

/// <summary>
/// レスポンシブデザインのためのコンバータ
/// 
/// 画面幅に応じてレイアウトを調整する
/// </summary>
public class ResponsiveConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double width && parameter is string breakpoint)
        {
            return double.TryParse(breakpoint, out var bp) && width >= bp;
        }
        return BindingOperations.DoNothing;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// 画面サイズに応じたナビゲーションレールの可視性を返すコンバーター
/// </summary>
public class ResponsiveNavVisibilityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double width)
        {
            return width >= 768;
        }
        return true;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// 画面サイズに応じたマージンを返すコンバーター
/// </summary>
public class ResponsiveMarginConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double width)
        {
            // 大画面: 32px, 中画面: 24px, 小画面: 16px
            if (width >= 1200) return "32";
            if (width >= 768) return "24";
            return "16";
        }
        return "24";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// 画面サイズに応じたアイテム配置カラム数を返すコンバーター
/// </summary>
public class ResponsiveUniformGridConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double width)
        {
            // ダッシュボードカード用: ≥1000px: 3カラム, ≥600px: 2カラム, <600px: 1カラム
            if (width >= 1000) return 3;
            if (width >= 600) return 2;
            return 1;
        }
        return 2;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// ログレベルに応じて色を変換するコンバーター
/// </summary>
public class LogLevelToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string logLevel)
        {
            return logLevel switch
            {
                "Error" => new SolidColorBrush(Color.Parse("#DC362E")), // Error color
                "Warning" => new SolidColorBrush(Color.Parse("#FF8F00")), // Warning color
                "Info" => new SolidColorBrush(Color.Parse("#1976D2")), // Info color
                _ => new SolidColorBrush(Color.Parse("#1976D2")) // Default to info
            };
        }
        return new SolidColorBrush(Color.Parse("#1976D2"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}

/// <summary>
/// ログレベルに応じて前景色を変換するコンバーター
/// </summary>
public class LogLevelToForegroundConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string logLevel)
        {
            return logLevel switch
            {
                "Error" => new SolidColorBrush(Color.Parse("#FFFFFF")), // White text on error background
                "Warning" => new SolidColorBrush(Color.Parse("#000000")), // Black text on warning background
                "Info" => new SolidColorBrush(Color.Parse("#FFFFFF")), // White text on info background
                _ => new SolidColorBrush(Color.Parse("#FFFFFF")) // Default to white
            };
        }
        return new SolidColorBrush(Color.Parse("#FFFFFF"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 片方向変換専用。TwoWay バインディングでも例外を投げない。
        return BindingOperations.DoNothing;
    }
}
