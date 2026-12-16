using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WithWindows.Controls;
using WithWindows.Core.App;
using WithWindows.Core.Config;
using WithWindows.Services;

namespace WithWindows.Views;

/// <summary>设置页：开机自启、显示 / 隐藏窗口快捷键、默认页面、托盘图标样式与关于。</summary>
public sealed partial class SettingsPage : Page
{
    /// <summary>导航项 Tag 常量，供 MainWindow 路由表引用。</summary>
    public static string RouteTag => "settings";

    /// <summary>初始化期间抑制写回，避免程序化赋值触发 Toggled。</summary>
    private bool _initializing;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private static AppHost? Host => App.Host;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Host is null)
            return;

        _initializing = true;
        try
        {
            AutoStartToggle.IsOn = AutoStart.IsEnabled();
            AutoStartStateText.Text = AutoStartToggle.IsOn ? "开" : "关";
            DefaultWindowPageComboBox.SelectedIndex =
                WindowDefaultPage.Normalize(Host.Config.WindowState.DefaultPage) switch
                {
                    WindowDefaultPage.AiChat => 2,
                    WindowDefaultPage.Todo => 1,
                    _ => 0,
                };
            TrayIconStyleComboBox.SelectedIndex =
                TrayIconStyle.Normalize(Host.Config.Tray.IconStyle) switch
                {
                    TrayIconStyle.Default => 1,
                    _ => 0,
                };
            VersionText.Text = $"With Windows {CurrentVersion()}";
            BuildDateText.Text = BuildDate();
        }
        finally
        {
            _initializing = false;
        }
    }

    private void OnAutoStartToggled(object sender, RoutedEventArgs e)
    {
        if (_initializing)
            return;

        bool requested = AutoStartToggle.IsOn;
        try
        {
            if (requested)
                AutoStart.Enable();
            else
                AutoStart.Disable();

            AutoStartStateText.Text = requested ? "开" : "关";
            Host?.Log.Info($"开机自启已{(requested ? "开启" : "关闭")}");
        }
        catch (Exception ex)
        {
            bool actual;
            try
            {
                actual = AutoStart.IsEnabled();
            }
            catch
            {
                actual = !requested;
            }

            _initializing = true;
            try
            {
                AutoStartToggle.IsOn = actual;
                AutoStartStateText.Text = actual ? "开" : "关";
            }
            finally
            {
                _initializing = false;
            }

            Host?.Log.Error($"开机自启设置失败：{ex.Message}");
        }
    }

    private void OnDefaultWindowPageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || Host is null)
            return;

        string page = (DefaultWindowPageComboBox.SelectedItem as ComboBoxItem)?.Tag as string
            ?? WindowDefaultPage.Notepad;
        page = WindowDefaultPage.Normalize(page);
        if (string.Equals(
            Host.Config.WindowState.DefaultPage,
            page,
            StringComparison.Ordinal))
        {
            return;
        }

        Host.Config.WindowState.DefaultPage = page;
        Host.SaveConfig();
        string label = page switch
        {
            WindowDefaultPage.AiChat => "AI 对话",
            WindowDefaultPage.Todo => "待办",
            _ => "记事",
        };
        Host.Log.Info($"默认打开窗口已设为：{label}");
    }

    private void OnTrayIconStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || Host is null)
            return;

        string style = (TrayIconStyleComboBox.SelectedItem as ComboBoxItem)?.Tag as string
            ?? TrayIconStyle.LightningThin;
        style = TrayIconStyle.Normalize(style);
        if (string.Equals(Host.Config.Tray.IconStyle, style, StringComparison.Ordinal))
            return;

        Host.Config.Tray.IconStyle = style;
        Host.SaveConfig();
        if (App.MainWindow is WithWindows.MainWindow window)
            window.RefreshTrayIcon();
        Host.Log.Info($"托盘图标样式已设为：{TrayIconStyle.DisplayName(style)}");
    }

    private void OnOpenRepositoryClick(object sender, RoutedEventArgs e)
        => OpenUrl("https://github.com/Lifeni/with-windows");

    private async void OnOpenThirdPartyNoticesClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null)
            return;

        try
        {
            await ThirdPartyNoticesDialog.ShowAsync(XamlRoot);
        }
        catch (Exception ex)
        {
            Host?.Log.Error($"打开开源与第三方组件失败：{ex.Message}");
        }
    }

    /// <summary>用系统默认浏览器打开网址。</summary>
    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Host?.Log.Error($"打开链接失败（{url}）：{ex.Message}");
        }
    }

    private static string CurrentVersion()
    {
        // 不用 InformationalVersion：它带 SourceLink 的提交哈希（如 0.5.0+b106fe3f…），对用户是噪声
        Version? version = typeof(SettingsPage).Assembly.GetName().Version;
        return version is null ? "未知" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    /// <summary>构建日期：由 csproj 在编译期写入 AssemblyMetadata。</summary>
    private static string BuildDate()
        => typeof(SettingsPage).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BuildDate")?.Value ?? "未知";
}
