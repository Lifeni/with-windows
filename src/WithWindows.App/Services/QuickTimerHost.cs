using System;
using System.Linq;
using System.Threading.Tasks;
using WithWindows.Core.Timers;

namespace WithWindows.Services;

/// <summary>
/// 定时任务管理器：将待执行任务注册到 Windows 任务计划程序（应用退出后仍生效），
/// 并在启动、定时页、窗口激活与托盘打开时后台合并对账，同步外部修改与执行结果。
/// </summary>
public sealed class QuickTimerHost : IDisposable
{
    private readonly AppHost _host;
    private readonly QuickTimerStore _store;
    private readonly IQuickTimerScheduler _scheduler;
    private readonly object _gate = new();
    private readonly object _queueGate = new();
    private Task? _syncTask;
    private bool _syncRequested;
    private volatile bool _disposed;

    public QuickTimerHost(
        AppHost host,
        IQuickTimerScheduler? scheduler = null)
    {
        _host = host;
        _store = host.QuickTimers;
        _scheduler = scheduler ?? new TaskSchedulerQuickTimerScheduler();
    }

    public void Start()
    {
        _host.Log.Info("定时任务：使用 Windows 任务计划程序调度");
        _ = RequestSync();
    }

    /// <summary>请求后台对账；重复请求会合并到同一条串行循环中。</summary>
    public Task RequestSync()
    {
        lock (_queueGate)
        {
            if (_disposed)
                return Task.CompletedTask;

            _syncRequested = true;
            _syncTask ??= Task.Run(RunSyncLoop);
            return _syncTask;
        }
    }

    /// <summary>托盘构建菜单时短暂等待后台对账；超时后继续使用最近快照，不长期阻塞界面。</summary>
    public bool TrySyncNow(TimeSpan timeout)
    {
        Task sync = RequestSync();
        if (sync.IsCompleted)
            return true;

        try
        {
            return sync.Wait(timeout);
        }
        catch (Exception ex)
        {
            _host.Log.Error($"定时任务：等待后台对账失败：{ex.Message}");
            return false;
        }
    }

    private void RunSyncLoop()
    {
        while (true)
        {
            lock (_queueGate)
            {
                if (_disposed || !_syncRequested)
                {
                    _syncTask = null;
                    return;
                }

                _syncRequested = false;
            }

            ReconcileOnce();
        }
    }

    private void ReconcileOnce()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            try
            {
                QuickTimerSyncResult result = QuickTimerReconciler.Reconcile(
                    _store,
                    _scheduler,
                    DateTimeOffset.UtcNow);
                foreach (string error in result.Errors)
                    _host.Log.Error($"定时任务：{error}");

                int changes = result.Registered + result.Updated + result.Removed
                    + result.Completed + result.Failed + result.Missed
                    + result.Cleaned;
                if (changes > 0)
                {
                    _host.Log.Info(
                        $"定时任务：计划任务同步完成（注册 {result.Registered}，"
                        + $"更新 {result.Updated}，移除 {result.Removed}，"
                        + $"完成 {result.Completed}，失败 {result.Failed}，"
                        + $"错过 {result.Missed}，清理 {result.Cleaned}）");
                }
            }
            catch (Exception ex)
            {
                _host.Log.Error($"定时任务：同步 Windows 计划任务失败：{ex.Message}");
            }
        }
    }

    public QuickTimerTask Add(
        QuickTimerAction action,
        DateTimeOffset scheduledAt,
        DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_disposed)
                throw new InvalidOperationException("定时服务正在退出。");

            QuickTimerTask task = _store.Add(
                action,
                scheduledAt,
                now,
                registered: false);
            try
            {
                _scheduler.Register(task);
                if (!_store.MarkRegistered(task.Id))
                {
                    throw new InvalidOperationException(
                        "Windows 计划任务已注册，但本地记录未能标记为已注册。");
                }
                task.Registered = true;
            }
            catch (Exception ex)
            {
                try
                {
                    _scheduler.Delete(task.Id);
                }
                catch (Exception cleanupEx)
                {
                    _host.Log.Error(
                        $"定时任务：回滚 Windows 计划任务失败：{cleanupEx.Message}");
                }

                try
                {
                    _store.Cancel(task.Id);
                }
                catch (Exception cleanupEx)
                {
                    _host.Log.Error(
                        $"定时任务：回滚失败的添加记录时出错：{cleanupEx.Message}");
                }

                _host.Log.Error($"定时任务：注册 Windows 计划任务失败：{ex.Message}");
                throw;
            }

            _host.Log.Info(
                $"已添加定时任务：{QuickTimerDisplayFormatter.ActionText(task.Action)}，"
                + $"计划时间 {task.ScheduledAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}，"
                + $"任务计划程序路径 "
                + $"{TaskSchedulerQuickTimerScheduler.FolderDisplayPath}\\{task.Id}");
            return task;
        }
    }

    public bool Cancel(string id)
    {
        lock (_gate)
        {
            if (_disposed)
                return false;

            QuickTimerTask? task = _store.GetAll()
                .FirstOrDefault(item => item.Id == id);
            if (task is null
                || task.Status is not (QuickTimerStatus.Pending
                    or QuickTimerStatus.Disabled
                    or QuickTimerStatus.Unsupported))
            {
                return false;
            }

            _scheduler.Delete(id);
            if (!_store.Cancel(id))
                return false;

            _host.Log.Info($"已取消定时任务：{id}");
            return true;
        }
    }

    /// <summary>应用关闭时停止后续同步；Windows 任务计划程序中的任务保持有效。</summary>
    public Task StopAsync()
    {
        _disposed = true;
        lock (_queueGate)
        {
            _syncRequested = false;
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_queueGate)
        {
            _syncRequested = false;
        }
    }
}
