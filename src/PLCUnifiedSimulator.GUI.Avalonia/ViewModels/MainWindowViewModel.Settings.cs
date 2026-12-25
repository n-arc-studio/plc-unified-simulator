using System;

namespace PLCUnifiedSimulator.GUI.Avalonia.ViewModels;

/// <summary>
/// <see cref="MainWindowViewModel"/> の設定永続化部分 (#40)。
/// 設定は <see cref="SettingsStore"/> により ApplicationData 配下の JSON に保存する。
/// </summary>
public partial class MainWindowViewModel
{
    private readonly SettingsStore _settingsStore = new();
    private bool _suppressSettingsSave;

    /// <summary>ウィンドウタイトル（"{Product} {Version}"）。バージョン特定を容易にする (#40)。</summary>
    public string WindowTitle => AppInfo.Title;

    /// <summary>保存済みの設定を読み込み、UI 状態へ適用する。適用中は保存を抑止する。</summary>
    private void LoadSettings()
    {
        var settings = _settingsStore.Load();

        _suppressSettingsSave = true;
        try
        {
            IsAutoRefreshEnabled = settings.AutoRefreshEnabled;
            AutoRefreshInterval = settings.AutoRefreshIntervalMs;
            SelectedTab = settings.SelectedTab;
            UpdateSelectedTabIndex();
        }
        finally
        {
            _suppressSettingsSave = false;
        }
    }

    /// <summary>現在の UI 状態を設定へ保存する。保存失敗はアプリの動作を妨げない。</summary>
    private void SaveSettings()
    {
        if (_suppressSettingsSave)
        {
            return;
        }

        try
        {
            _settingsStore.Save(new GuiSettings
            {
                AutoRefreshEnabled = IsAutoRefreshEnabled,
                AutoRefreshIntervalMs = AutoRefreshInterval,
                SelectedTab = SelectedTab,
            });
        }
        catch (Exception)
        {
            // 設定保存の失敗は無視（アプリ本体は継続）
        }
    }

    partial void OnAutoRefreshIntervalChanged(int value) => SaveSettings();

    partial void OnIsAutoRefreshEnabledChanged(bool value) => SaveSettings();

    partial void OnSelectedTabChanged(string value) => SaveSettings();
}
