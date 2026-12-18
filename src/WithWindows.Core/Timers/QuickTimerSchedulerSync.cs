namespace WithWindows.Core.Timers;

/// <summary>Windows 任务计划程序中某个定时任务快照。</summary>
public sealed record QuickTimerPlatformTask(
    string Id,
    QuickTimerAction Action,
    DateTimeOffset? ScheduledAt,
    bool Enabled,
    DateTimeOffset? LastRunAt,
    int LastTaskResult,
    bool Supported = true,
    string? UnsupportedReason = null);

/// <summary>平台计划任务适配器；测试中用假实现，应用中由任务计划程序 COM 实现。</summary>
public interface IQuickTimerScheduler
{
    IReadOnlyList<QuickTimerPlatformTask> QueryAll();
    void Register(QuickTimerTask task);
    bool Delete(string id);
}

public sealed record QuickTimerSyncResult(
    int Registered,
    int Updated,
    int Removed,
    int Completed,
    int Failed,
    int Missed,
    int Cleaned,
    IReadOnlyList<string> Errors);

/// <summary>
/// 将本地定时记录与 Windows 任务计划程序中的实际任务对账：
/// 外部应用修改时间 / 动作 / 启停会被同步，删除会从列表移除，
/// 已完成、失败或错过的任务写入历史并清理系统任务。
/// </summary>
public static class QuickTimerReconciler
{
    private const int TaskRunning = 0x00041301;
    private const int TaskQueued = 0x00041325;

    public static QuickTimerSyncResult Reconcile(
        QuickTimerStore store,
        IQuickTimerScheduler scheduler,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scheduler);

        var errors = new List<string>();
        if (!store.CanWrite)
        {
            errors.Add(store.LastLoadError ?? "定时任务存储处于只读故障态。");
            return new QuickTimerSyncResult(0, 0, 0, 0, 0, 0, 0, errors);
        }

        var platformTasks = new Dictionary<string, QuickTimerPlatformTask>(
            StringComparer.Ordinal);
        try
        {
            foreach (QuickTimerPlatformTask platform in scheduler.QueryAll())
                platformTasks[platform.Id] = platform;
        }
        catch (Exception ex)
        {
            errors.Add($"读取 Windows 计划任务失败：{ex.Message}");
            return new QuickTimerSyncResult(0, 0, 0, 0, 0, 0, 0, errors);
        }

        int registered = 0;
        int updated = 0;
        int removed = 0;
        int completed = 0;
        int failed = 0;
        int missed = 0;
        int cleaned = 0;

        foreach (QuickTimerTask task in store.GetAll())
        {
            if (QuickTimerPolicy.IsFinished(task.Status))
            {
                if (platformTasks.Remove(task.Id, out _))
                    TryDelete(scheduler, task.Id, errors, ref cleaned);
                continue;
            }

            platformTasks.TryGetValue(task.Id, out QuickTimerPlatformTask? platform);
            if (platform is not null)
                platformTasks.Remove(task.Id);

            if (platform is null)
            {
                if (task.Status == QuickTimerStatus.Executing)
                {
                    if (store.MarkMissed(
                            task.Id,
                            QuickTimerPolicy.MissingPlatformTaskMessage,
                            now))
                    {
                        missed++;
                    }

                    continue;
                }

                if (task.Registered)
                {
                    if (store.Cancel(task.Id))
                        removed++;
                    continue;
                }

                if (task.Status == QuickTimerStatus.Pending
                    && task.ScheduledAt > now)
                {
                    try
                    {
                        scheduler.Register(task);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(
                            $"注册已有定时任务失败（{task.Id}）：{ex.Message}");
                        continue;
                    }

                    try
                    {
                        if (store.MarkRegistered(task.Id))
                            registered++;
                        else
                            TryDelete(scheduler, task.Id, errors, ref cleaned);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(
                            $"记录定时任务注册状态失败（{task.Id}）：{ex.Message}");
                        TryDelete(scheduler, task.Id, errors, ref cleaned);
                    }
                }
                else if (task.Status == QuickTimerStatus.Disabled)
                {
                    if (store.Cancel(task.Id))
                        removed++;
                }
                else if (task.Status == QuickTimerStatus.Unsupported)
                {
                    if (store.Cancel(task.Id))
                        removed++;
                }
                else
                {
                    if (store.MarkMissed(
                            task.Id,
                            QuickTimerPolicy.UnregisteredExpiredMessage,
                            now))
                    {
                        missed++;
                    }
                }

                continue;
            }

            DateTimeOffset scheduledAt = platform.ScheduledAt ?? task.ScheduledAt;
            if (!platform.Supported)
            {
                if (store.SyncOpenState(
                        task.Id,
                        QuickTimerStatus.Unsupported,
                        platform.Action,
                        scheduledAt,
                        statusMessage: platform.UnsupportedReason
                            ?? "外部应用修改了任务计划形式，当前只能跟踪单个单次定时任务。"))
                {
                    updated++;
                }
                continue;
            }

            int lastResult = platform.LastTaskResult;
            bool hasLastRun = HasLastRunForSchedule(platform.LastRunAt, scheduledAt);
            if (hasLastRun && lastResult is TaskRunning or TaskQueued)
            {
                if (store.SyncOpenState(
                        task.Id,
                        QuickTimerStatus.Executing,
                        platform.Action,
                        scheduledAt))
                {
                    updated++;
                }

                continue;
            }

            if (hasLastRun && !IsSchedulerStatusCode(lastResult))
            {
                bool success = lastResult == 0;
                DateTimeOffset finishedAt = platform.LastRunAt ?? now;
                bool changed = success
                    ? store.CompleteExecution(
                        task.Id,
                        finishedAt,
                        platform.Action,
                        scheduledAt)
                    : store.FailExecution(
                        task.Id,
                        $"Windows 计划任务返回 0x{lastResult:X8}。",
                        finishedAt,
                        platform.Action,
                        scheduledAt);
                if (changed)
                {
                    if (success)
                        completed++;
                    else
                        failed++;
                }

                TryDelete(scheduler, task.Id, errors, ref cleaned);
                continue;
            }

            if (!platform.Enabled)
            {
                if (store.SyncOpenState(
                        task.Id,
                        QuickTimerStatus.Disabled,
                        platform.Action,
                        scheduledAt))
                {
                    updated++;
                }

                continue;
            }

            if (QuickTimerPolicy.IsTooLate(scheduledAt, now))
            {
                if (store.MarkMissed(
                        task.Id,
                        QuickTimerPolicy.LateMessage,
                        now,
                        platform.Action,
                        scheduledAt))
                    missed++;
                TryDelete(scheduler, task.Id, errors, ref cleaned);
                continue;
            }

            if (store.SyncOpenState(
                    task.Id,
                    QuickTimerStatus.Pending,
                    platform.Action,
                    scheduledAt))
            {
                updated++;
            }
        }

        return new QuickTimerSyncResult(
            registered,
            updated,
            removed,
            completed,
            failed,
            missed,
            cleaned,
            errors);
    }

    private static bool HasLastRunForSchedule(
        DateTimeOffset? lastRunAt,
        DateTimeOffset scheduledAt)
        => lastRunAt is { Year: >= 2000 } runAt
            && runAt >= scheduledAt.AddMinutes(-1);

    private static bool IsSchedulerStatusCode(int code)
        => code is 0x00041300
            or 0x00041301
            or 0x00041302
            or 0x00041303
            or 0x00041304
            or 0x00041305
            or 0x00041307
            or TaskQueued;

    private static void TryDelete(
        IQuickTimerScheduler scheduler,
        string id,
        List<string> errors,
        ref int cleaned)
    {
        try
        {
            if (scheduler.Delete(id))
                cleaned++;
        }
        catch (Exception ex)
        {
            errors.Add($"清理 Windows 计划任务失败（{id}）：{ex.Message}");
        }
    }
}
