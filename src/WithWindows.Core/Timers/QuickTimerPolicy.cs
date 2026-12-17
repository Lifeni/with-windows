namespace WithWindows.Core.Timers;

/// <summary>定时任务的时间范围、执行宽限与状态规则。</summary>
public static class QuickTimerPolicy
{
    public const int MinimumDelayMinutes = 1;
    public const int MaximumDelayMinutes = 24 * 60;
    public const int MaximumFinishedRecords = 20;

    public const string UnregisteredExpiredMessage = "任务尚未注册到 Windows 任务计划程序，已错过执行时间。";
    public const string MissingPlatformTaskMessage = "任务计划程序中的任务已不存在，未确认执行结果。";
    public const string LateMessage = "已错过执行时间，未执行。";

    /// <summary>新建任务至少预留 30 秒，避免界面操作延迟导致一添加就到期。</summary>
    public static readonly TimeSpan MinimumLeadTime = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan MaximumLeadTime =
        TimeSpan.FromMinutes(MaximumDelayMinutes);

    /// <summary>运行中因短暂调度延迟而迟到的任务仍执行；超过宽限则记为错过。</summary>
    public static readonly TimeSpan ExecutionGrace = TimeSpan.FromSeconds(60);

    public static void ValidateNewSchedule(
        DateTimeOffset scheduledAt,
        DateTimeOffset now)
    {
        TimeSpan lead = scheduledAt - now;
        if (lead < MinimumLeadTime)
            throw new ArgumentOutOfRangeException(
                nameof(scheduledAt),
                "定时时间必须至少在 30 秒之后。");
        if (lead > MaximumLeadTime)
            throw new ArgumentOutOfRangeException(
                nameof(scheduledAt),
                "定时时间不能超过 24 小时。");
    }

    public static bool IsOpen(QuickTimerStatus status)
        => status is QuickTimerStatus.Pending
            or QuickTimerStatus.Executing
            or QuickTimerStatus.Disabled
            or QuickTimerStatus.Unsupported;

    public static bool IsFinished(QuickTimerStatus status)
        => status is QuickTimerStatus.Completed
            or QuickTimerStatus.Failed
            or QuickTimerStatus.Cancelled
            or QuickTimerStatus.Missed;

    public static bool IsTooLate(DateTimeOffset scheduledAt, DateTimeOffset now)
        => now - scheduledAt > ExecutionGrace;
}
