using System.Text.Json;
using System.Text.Json.Serialization;
using WithWindows.Core.Scheduling;
using WithWindows.Core.Storage;

namespace WithWindows.Core.Timers;

/// <summary>
/// 定时任务仓储：保存待执行任务元数据与最近历史，原子写入并保留 .bak 备份；
/// Windows 计划任务中的实际任务由 <see cref="QuickTimerReconciler"/> 同步。
/// </summary>
public sealed class QuickTimerStore
{
    private const int MaximumErrorLength = 300;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly object _gate = new();
    private List<QuickTimerTask> _tasks = [];

    public QuickTimerStore(string path)
    {
        Path = path;
        LoadFromDisk();
    }

    public string Path { get; }

    public string BackupPath => Path + ".bak";

    public StoreLoadState LoadState { get; private set; }

    public string? LastLoadError { get; private set; }

    public bool CanWrite => LoadState != StoreLoadState.Faulted;

    public event EventHandler? Changed;

    public IReadOnlyList<QuickTimerTask> GetAll()
    {
        lock (_gate)
            return _tasks.Select(QuickTimerClone.Task).ToList();
    }

    public QuickTimerTask Add(
        QuickTimerAction action,
        DateTimeOffset scheduledAt,
        DateTimeOffset now,
        bool registered = true)
    {
        if (action is not (QuickTimerAction.Shutdown
            or QuickTimerAction.Restart
            or QuickTimerAction.Lock))
        {
            throw new ArgumentException("未知的定时动作。", nameof(action));
        }
        QuickTimerPolicy.ValidateNewSchedule(scheduledAt, now);

        var task = new QuickTimerTask
        {
            Id = Guid.NewGuid().ToString("N"),
            Action = action,
            ScheduledAt = scheduledAt,
            CreatedAt = now,
            Status = QuickTimerStatus.Pending,
            Registered = registered,
        };

        Mutate(tasks =>
        {
            tasks.Add(QuickTimerClone.Task(task));
            PruneFinished(tasks);
            return true;
        });
        return QuickTimerClone.Task(task);
    }

    public bool MarkRegistered(string id)
        => Mutate(tasks =>
        {
            QuickTimerTask? task = tasks.FirstOrDefault(item => item.Id == id);
            if (task is null
                || task.Registered
                || !QuickTimerPolicy.IsOpen(task.Status))
            {
                return false;
            }

            task.Registered = true;
            return true;
        });

    /// <summary>同步 Windows 计划任务中的当前时间、动作与启用状态，只作用于未结束任务。</summary>
    public bool SyncOpenState(
        string id,
        QuickTimerStatus status,
        QuickTimerAction action,
        DateTimeOffset scheduledAt,
        bool registered = true,
        string? statusMessage = null)
    {
        if (status is not (QuickTimerStatus.Pending
            or QuickTimerStatus.Executing
            or QuickTimerStatus.Disabled
            or QuickTimerStatus.Unsupported))
        {
            throw new ArgumentException("只能同步未结束的定时任务状态。", nameof(status));
        }
        if (!Enum.IsDefined(action))
            return false;

        return Mutate(tasks =>
        {
            QuickTimerTask? task = tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || !QuickTimerPolicy.IsOpen(task.Status))
                return false;

            bool changed = false;
            if (task.Status != status)
            {
                task.Status = status;
                task.FinishedAt = null;
                changed = true;
            }

            string? note = status == QuickTimerStatus.Unsupported
                ? NormalizeOptionalMessage(statusMessage)
                : null;
            if (task.ErrorMessage != note)
            {
                task.ErrorMessage = note;
                changed = true;
            }

            if (task.Action != action)
            {
                task.Action = action;
                changed = true;
            }

            if (task.ScheduledAt != scheduledAt)
            {
                task.ScheduledAt = scheduledAt;
                changed = true;
            }

            if (registered && !task.Registered)
            {
                task.Registered = true;
                changed = true;
            }

            return changed;
        });
    }

    /// <summary>取消待执行、已停用或外部修改任务：直接移除记录；执行中与已结束任务不能取消。</summary>
    public bool Cancel(string id)
        => Mutate(tasks => tasks.RemoveAll(item =>
            item.Id == id
            && item.Status is QuickTimerStatus.Pending
                or QuickTimerStatus.Disabled
                or QuickTimerStatus.Unsupported) > 0);

    /// <summary>删除已完成、失败、错过或旧取消历史记录；未结束任务仍需通过取消流程处理。</summary>
    public bool DeleteFinished(string id)
        => Mutate(tasks => tasks.RemoveAll(item =>
            item.Id == id && QuickTimerPolicy.IsFinished(item.Status)) > 0);

    public bool CompleteExecution(
        string id,
        DateTimeOffset finishedAt,
        QuickTimerAction? action = null,
        DateTimeOffset? scheduledAt = null)
    {
        if (!IsValidSyncedMetadata(action, scheduledAt))
            return false;

        return Mutate(tasks =>
        {
            QuickTimerTask? task = tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || !QuickTimerPolicy.IsOpen(task.Status))
                return false;

            ApplySyncedMetadata(task, action, scheduledAt);
            task.Status = QuickTimerStatus.Completed;
            task.FinishedAt = finishedAt;
            task.ErrorMessage = null;
            PruneFinished(tasks);
            return true;
        });
    }

    public bool FailExecution(
        string id,
        string error,
        DateTimeOffset finishedAt,
        QuickTimerAction? action = null,
        DateTimeOffset? scheduledAt = null)
    {
        if (!IsValidSyncedMetadata(action, scheduledAt))
            return false;

        return Mutate(tasks =>
        {
            QuickTimerTask? task = tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || !QuickTimerPolicy.IsOpen(task.Status))
                return false;

            ApplySyncedMetadata(task, action, scheduledAt);
            task.Status = QuickTimerStatus.Failed;
            task.FinishedAt = finishedAt;
            task.ErrorMessage = NormalizeError(error);
            PruneFinished(tasks);
            return true;
        });
    }

    public bool MarkMissed(
        string id,
        string message,
        DateTimeOffset now,
        QuickTimerAction? action = null,
        DateTimeOffset? scheduledAt = null)
    {
        if (!IsValidSyncedMetadata(action, scheduledAt))
            return false;

        return Mutate(tasks =>
        {
            QuickTimerTask? task = tasks.FirstOrDefault(item => item.Id == id);
            if (task is null || !QuickTimerPolicy.IsOpen(task.Status))
                return false;

            ApplySyncedMetadata(task, action, scheduledAt);
            task.Status = QuickTimerStatus.Missed;
            task.FinishedAt = now;
            task.ErrorMessage = NormalizeError(message);
            PruneFinished(tasks);
            return true;
        });
    }

    private static bool IsValidSyncedMetadata(
        QuickTimerAction? action,
        DateTimeOffset? scheduledAt)
        => (action is not { } resolvedAction || Enum.IsDefined(resolvedAction))
            && (scheduledAt is not { } resolvedSchedule || resolvedSchedule != default);

    private static void ApplySyncedMetadata(
        QuickTimerTask task,
        QuickTimerAction? action,
        DateTimeOffset? scheduledAt)
    {
        if (action is { } resolvedAction)
            task.Action = resolvedAction;
        if (scheduledAt is { } resolvedSchedule)
            task.ScheduledAt = resolvedSchedule;
    }

    private bool Mutate(Func<List<QuickTimerTask>, bool> mutation)
    {
        bool changed;
        lock (_gate)
        {
            if (!CanWrite)
            {
                throw new InvalidOperationException(
                    LastLoadError ?? "定时任务文件处于只读故障态，不能保存修改。");
            }

            List<QuickTimerTask> next = _tasks
                .Select(QuickTimerClone.Task)
                .ToList();
            changed = mutation(next);
            if (!changed)
                return false;

            SaveDocument(next);
            _tasks = next;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void LoadFromDisk()
    {
        bool mainExists = File.Exists(Path);
        bool backupExists = File.Exists(BackupPath);

        if (TryLoad(Path, out List<QuickTimerTask> loaded))
        {
            _tasks = loaded;
            LoadState = mainExists
                ? StoreLoadState.Healthy
                : StoreLoadState.Empty;
            return;
        }

        if (TryLoad(BackupPath, out List<QuickTimerTask> backup))
        {
            try
            {
                if (mainExists)
                    AtomicFile.QuarantineCorrupt(Path);
                WriteRecovered(backup);
                _tasks = backup;
                LoadState = StoreLoadState.Recovered;
                LastLoadError = "定时任务文件损坏，已从备份恢复。";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _tasks = backup;
                LoadState = StoreLoadState.Faulted;
                LastLoadError = $"定时任务已从备份读取，但恢复主文件失败：{ex.Message}";
            }

            return;
        }

        if (!mainExists && !backupExists)
        {
            LoadState = StoreLoadState.Empty;
            return;
        }

        if (mainExists)
        {
            try
            {
                AtomicFile.QuarantineCorrupt(Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        _tasks = [];
        LoadState = StoreLoadState.Faulted;
        LastLoadError = backupExists
            ? "定时任务文件与备份均损坏，且无法恢复；当前为只读故障态。"
            : "定时任务文件损坏，且没有可用备份；当前为只读故障态。";
    }

    private static bool TryLoad(string path, out List<QuickTimerTask> tasks)
    {
        tasks = [];
        if (!File.Exists(path))
            return false;

        try
        {
            QuickTimerDocument? document = JsonSerializer.Deserialize<QuickTimerDocument>(
                File.ReadAllText(path),
                JsonOptions);
            if (document?.Tasks is null
                || document.Version is not (1 or QuickTimerDocument.CurrentVersion)
                || document.Tasks.Any(task => task is null || !IsValid(task)))
            {
                return false;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (document.Tasks.Any(task => !ids.Add(task.Id)))
                return false;

            tasks = document.Tasks
                .Select(QuickTimerClone.Task)
                .ToList();
            if (document.Version == 1)
            {
                foreach (QuickTimerTask task in tasks)
                    task.Registered = false;
            }

            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException
            and not StackOverflowException)
        {
            return false;
        }
    }

    private static bool IsValid(QuickTimerTask task)
        => Guid.TryParseExact(task.Id, "N", out _)
            && Enum.IsDefined(task.Action)
            && Enum.IsDefined(task.Status)
            && task.ScheduledAt != default
            && task.CreatedAt != default;

    private static void PruneFinished(List<QuickTimerTask> tasks)
    {
        QuickTimerTask[] finished = tasks
            .Where(task => QuickTimerPolicy.IsFinished(task.Status))
            .OrderByDescending(task => task.FinishedAt ?? task.CreatedAt)
            .ThenByDescending(task => task.CreatedAt)
            .ToArray();
        if (finished.Length <= QuickTimerPolicy.MaximumFinishedRecords)
            return;

        HashSet<string> remove = finished
            .Skip(QuickTimerPolicy.MaximumFinishedRecords)
            .Select(task => task.Id)
            .ToHashSet(StringComparer.Ordinal);
        tasks.RemoveAll(task => remove.Contains(task.Id));
    }

    private void SaveDocument(List<QuickTimerTask> tasks)
    {
        string json = JsonSerializer.Serialize(
            new QuickTimerDocument
            {
                Tasks = tasks.Select(QuickTimerClone.Task).ToList(),
            },
            JsonOptions);
        AtomicFile.WriteWithBackup(Path, json, BackupPath);
    }

    private void WriteRecovered(List<QuickTimerTask> tasks)
    {
        string json = JsonSerializer.Serialize(
            new QuickTimerDocument
            {
                Tasks = tasks.Select(QuickTimerClone.Task).ToList(),
            },
            JsonOptions);
        AtomicFile.WriteRecovered(Path, json);
    }

    private static string NormalizeError(string? error)
    {
        string text = string.IsNullOrWhiteSpace(error) ? "执行失败。" : error.Trim();
        return text.Length <= MaximumErrorLength
            ? text
            : text[..MaximumErrorLength];
    }

    private static string? NormalizeOptionalMessage(string? message)
        => string.IsNullOrWhiteSpace(message)
            ? null
            : NormalizeError(message);
}
