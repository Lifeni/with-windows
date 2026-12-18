using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WithWindows.Controls;
using WithWindows.Core.Scheduling;
using WithWindows.Core.Timers;
using WithWindows.Services;

namespace WithWindows.Views;

/// <summary>定时页：以列表展示定时任务，添加操作在独立对话框中完成。</summary>
public sealed partial class TimersPage : Page
{
    private QuickTimerStore? _store;
    private bool _subscribed;
    private bool _windowSubscribed;
    private bool _reloadQueued;
    private readonly HashSet<string> _repeatInFlight =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _repeatCooldownUntil =
        new(StringComparer.Ordinal);
    private DispatcherTimer? _syncTimer;

    public TimersPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnActualThemeChanged;
    }

    public static string RouteTag => "timers";

    public ObservableCollection<QuickTimerRowViewModel> Items { get; } = [];

    private static AppHost? Host => App.Host;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _store = Host?.QuickTimers;
            QuickTimerHost? timerHost = App.TimerHost;
            if (Host is null || _store is null || timerHost is null)
            {
                ShowError("定时服务尚未启动。");
                return;
            }

            if (_store.LoadState == StoreLoadState.Faulted)
            {
                ShowError(_store.LastLoadError ?? "定时任务文件损坏，当前为只读故障态。");
            }
            else if (_store.LoadState == StoreLoadState.Recovered)
            {
                Host.Log.Info(_store.LastLoadError ?? "定时任务文件已从备份恢复。");
            }

            if (!_subscribed)
            {
                _store.Changed += OnStoreChanged;
                _subscribed = true;
            }

            if (!_windowSubscribed && App.MainWindow is MainWindow window)
            {
                window.Activated += OnWindowActivated;
                _windowSubscribed = true;
            }

            _ = timerHost.RequestSync();
            Reload();
        }
        catch (Exception ex)
        {
            ShowError($"加载定时任务失败：{ex.Message}");
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopSyncTimer();

        if (_subscribed && _store is not null)
            _store.Changed -= OnStoreChanged;
        _subscribed = false;
        if (_windowSubscribed && App.MainWindow is MainWindow window)
            window.Activated -= OnWindowActivated;
        _windowSubscribed = false;
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated
            || Host is { IsShuttingDown: true })
        {
            return;
        }

        _ = App.TimerHost?.RequestSync();
    }

    private void OnStoreChanged(object? sender, EventArgs args)
    {
        if (_reloadQueued)
            return;

        // 后台对账或取消按钮的保存回调不在同一事件栈里重建 XAML 集合。
        _reloadQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _reloadQueued = false;
            Reload();
        });
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        if (IsLoaded && XamlRoot is not null)
            Reload();
    }

    private void Reload()
    {
        if (!IsLoaded || XamlRoot is null || _store is null)
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        QuickTimerTask[] tasks = _store.GetAll()
            .Where(task => task.Status != QuickTimerStatus.Cancelled)
            .ToArray();
        QuickTimerTask[] active = tasks
            .Where(task => QuickTimerPolicy.IsOpen(task.Status))
            .OrderBy(task => task.Status switch
            {
                QuickTimerStatus.Executing => 0,
                QuickTimerStatus.Pending => 1,
                QuickTimerStatus.Disabled => 2,
                _ => 3,
            })
            .ThenBy(task => task.ScheduledAt)
            .ThenBy(task => task.CreatedAt)
            .ToArray();
        QuickTimerTask[] history = tasks
            .Where(task => QuickTimerPolicy.IsFinished(task.Status))
            .OrderByDescending(task => task.FinishedAt ?? task.CreatedAt)
            .ThenByDescending(task => task.CreatedAt)
            .ToArray();

        Items.Clear();
        foreach (QuickTimerTask task in active.Concat(history))
            Items.Add(new QuickTimerRowViewModel(task, now));

        SummaryText.Text = $"{tasks.Length} 个定时";
        EmptyState.Visibility = tasks.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        TimerList.Visibility = tasks.Length == 0
            ? Visibility.Collapsed
            : Visibility.Visible;
        ScheduleNextSync(now);
    }

    private void ScheduleNextSync(DateTimeOffset now)
    {
        if (!IsLoaded || XamlRoot is null || _store is null)
        {
            StopSyncTimer();
            return;
        }

        QuickTimerTask[] open = _store.GetAll()
            .Where(task => task.Status is QuickTimerStatus.Pending
                or QuickTimerStatus.Executing)
            .ToArray();
        if (open.Length == 0)
        {
            StopSyncTimer();
            return;
        }

        DateTimeOffset next = open.Min(task => task.Status == QuickTimerStatus.Executing
            ? now.AddSeconds(3)
            : task.ScheduledAt > now
                ? task.ScheduledAt.AddSeconds(2)
                : now.AddSeconds(5));
        TimeSpan delay = next - now;
        if (delay < TimeSpan.FromSeconds(1))
            delay = TimeSpan.FromSeconds(1);

        if (_syncTimer is null)
        {
            _syncTimer = new DispatcherTimer();
            _syncTimer.Tick += OnSyncTimerTick;
        }

        _syncTimer.Stop();
        _syncTimer.Interval = delay;
        _syncTimer.Start();
    }

    private void OnSyncTimerTick(object? sender, object args)
    {
        _syncTimer?.Stop();
        _ = App.TimerHost?.RequestSync();
        ScheduleNextSync(DateTimeOffset.UtcNow);
    }

    private void StopSyncTimer()
    {
        _syncTimer?.Stop();
        if (_syncTimer is not null)
            _syncTimer.Tick -= OnSyncTimerTick;
        _syncTimer = null;
    }

    private async void OnAddClick(object sender, RoutedEventArgs e)
    {
        try
        {
            QuickTimerHost? timerHost = App.TimerHost;
            if (timerHost is null)
            {
                ShowError("定时服务尚未启动。");
                return;
            }
            if (XamlRoot is null)
                return;

            QuickTimerDraft? draft = await QuickTimerEditorDialog.ShowAsync(XamlRoot);
            if (draft is not { } choice)
                return;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            timerHost.Add(
                choice.Action,
                now.AddMinutes(choice.DelayMinutes),
                now);
            if (!IsLoaded || XamlRoot is null)
                return;

            ErrorBar.IsOpen = false;
            Reload();
        }
        catch (Exception ex)
        {
            ShowError($"添加定时任务失败：{ex.Message}");
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;

        try
        {
            QuickTimerHost? timerHost = App.TimerHost;
            if (timerHost is null)
            {
                ShowError("定时服务尚未启动。");
                return;
            }
            if (!timerHost.Cancel(id))
            {
                ShowError("该定时任务已不在待执行状态。");
                return;
            }

            ErrorBar.IsOpen = false;
            Reload();
        }
        catch (Exception ex)
        {
            ShowError($"取消定时任务失败：{ex.Message}");
        }
    }

    private void OnDeleteFinishedClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;

        try
        {
            QuickTimerHost? timerHost = App.TimerHost;
            if (timerHost is null)
            {
                ShowError("定时服务尚未启动。");
                return;
            }
            if (!timerHost.DeleteFinished(id))
            {
                ShowError("该定时任务不是可删除的历史记录。");
                return;
            }

            ErrorBar.IsOpen = false;
            Reload();
        }
        catch (Exception ex)
        {
            ShowError($"删除定时记录失败：{ex.Message}");
        }
    }

    private void OnRepeatClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;

        long timestamp = Stopwatch.GetTimestamp();
        if (_repeatInFlight.Contains(id)
            || (_repeatCooldownUntil.TryGetValue(id, out long cooldownUntil)
                && timestamp < cooldownUntil))
        {
            return;
        }

        _repeatInFlight.Add(id);
        try
        {
            QuickTimerHost? timerHost = App.TimerHost;
            if (timerHost is null)
            {
                ShowError("定时服务尚未启动。");
                return;
            }

            DateTimeOffset now = DateTimeOffset.UtcNow;
            timerHost.RepeatCompleted(id, now);
            RecordRepeatCooldown(id);
            ErrorBar.IsOpen = false;
            Reload();
        }
        catch (Exception ex)
        {
            ShowError($"重复执行定时任务失败：{ex.Message}");
        }
        finally
        {
            _repeatInFlight.Remove(id);
        }
    }

    private void RecordRepeatCooldown(string id)
    {
        long now = Stopwatch.GetTimestamp();
        if (_repeatCooldownUntil.Count > 16)
        {
            foreach (string expired in _repeatCooldownUntil
                .Where(pair => now >= pair.Value)
                .Select(pair => pair.Key)
                .ToArray())
            {
                _repeatCooldownUntil.Remove(expired);
            }
        }

        _repeatCooldownUntil[id] = now + Stopwatch.Frequency * 2;
    }

    private void OnTimerContainerContentChanging(
        ListViewBase sender,
        ContainerContentChangingEventArgs args)
    {
        if (args.Item is not QuickTimerRowViewModel task
            || args.ItemContainer is not ListViewItem item)
        {
            return;
        }

        AutomationProperties.SetAutomationId(item, task.AutomationId);
        AutomationProperties.SetName(item, task.AccessibleName);
    }

    private void ShowError(string message)
    {
        if (!IsLoaded || XamlRoot is null)
        {
            Host?.Log.Error($"定时页（已卸载）：{message}");
            return;
        }

        ErrorBar.Message = message;
        ErrorBar.IsOpen = true;
        Host?.Log.Error($"定时页：{message}");
    }
}
