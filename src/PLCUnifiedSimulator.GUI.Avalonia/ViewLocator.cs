using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

namespace PLCUnifiedSimulator.GUI.Avalonia;

public class ViewLocator : IDataTemplate
{
    public Control Build(object? data)
    {
        if (data is null)
            return new TextBlock { Text = "Data is null" };

        var viewModelType = data.GetType();

        // 規約: XxxViewModel → XxxView または Xxx。同一アセンブリの Views 名前空間から検索する (#42)。
        // 本プロジェクトは MainWindowViewModel に対するビュー名が MainWindow（View サフィックスなし）であり、
        // FullName の "ViewModel"→"View" 文字列置換では解決できなかったため、名前空間ベースで解決する。
        var baseName = viewModelType.Name.EndsWith("ViewModel", StringComparison.Ordinal)
            ? viewModelType.Name.Substring(0, viewModelType.Name.Length - "ViewModel".Length)
            : viewModelType.Name;

        var viewType = viewModelType.Assembly.GetTypes()
            .FirstOrDefault(t => typeof(Control).IsAssignableFrom(t)
                && t.Namespace != null
                && t.Namespace.EndsWith(".Views", StringComparison.Ordinal)
                && (t.Name == baseName || t.Name == baseName + "View"));

        if (viewType != null)
        {
            return (Control)Activator.CreateInstance(viewType)!;
        }

        return new TextBlock { Text = "Not Found: " + baseName };
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}
