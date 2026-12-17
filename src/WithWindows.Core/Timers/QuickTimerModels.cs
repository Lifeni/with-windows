namespace WithWindows.Core.Timers;

/// <summary>定时任务可执行的预设动作。</summary>
public enum QuickTimerAction
{
    Shutdown,
    Restart,
    Lock,
    Custom,
}

/// <summary>定时任务状态；执行中单独成态，避免取消与任务计划程序执行同时发生。</summary>
public enum QuickTimerStatus
{
    Pending,
    Executing,
    Completed,
    Failed,
    Cancelled,
    Missed,
    Disabled,
    Unsupported,
}

public sealed class QuickTimerTask
{
    public string Id { get; set; } = "";
    public QuickTimerAction Action { get; set; }
    public DateTimeOffset ScheduledAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public QuickTimerStatus Status { get; set; }
    public bool Registered { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class QuickTimerDocument
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public List<QuickTimerTask> Tasks { get; set; } = [];
}

internal static class QuickTimerClone
{
    public static QuickTimerTask Task(QuickTimerTask task) => new()
    {
        Id = task.Id,
        Action = task.Action,
        ScheduledAt = task.ScheduledAt,
        CreatedAt = task.CreatedAt,
        Status = task.Status,
        Registered = task.Registered,
        FinishedAt = task.FinishedAt,
        ErrorMessage = task.ErrorMessage,
    };
}
