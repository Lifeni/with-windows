using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Xml;
using System.Xml.Linq;
using WithWindows.Core.Timers;

namespace WithWindows.Services;

/// <summary>
/// Windows 任务计划程序适配器：在 \WithWindows\Timers 文件夹维护一次性定时任务，
/// 其他应用可在任务计划程序中查看、修改或删除这些任务。
/// </summary>
public sealed class TaskSchedulerQuickTimerScheduler : IQuickTimerScheduler
{
    private const string ParentFolderName = "WithWindows";
    private const string TimersFolderName = "Timers";
    private const int TaskTriggerTime = 1;
    private const int TaskActionExec = 0;
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;
    private const int TaskRunLevelLimited = 0;

    public const string FolderDisplayPath = @"\WithWindows\Timers";

    public IReadOnlyList<QuickTimerPlatformTask> QueryAll()
    {
        dynamic service = Connect();
        dynamic? folder = GetTimersFolder(service, create: false);
        if (folder is null)
            return [];

        var result = new List<QuickTimerPlatformTask>();
        dynamic tasks = folder.GetTasks(1);
        int count = (int)tasks.Count;
        for (int index = 1; index <= count; index++)
        {
            try
            {
                dynamic task = tasks[index];
                result.Add(ReadSnapshot(task));
            }
            catch (Exception ex) when (IsNotFound(ex))
            {
                // 任务在枚举期间被其他应用删除，跳过。
            }
        }

        return result;
    }

    public void Register(QuickTimerTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!Guid.TryParseExact(task.Id, "N", out _))
            throw new ArgumentException("定时任务 ID 必须是 32 位 GUID。", nameof(task));

        QuickTimerCommand? command = QuickTimerCommands.For(task.Action);
        if (command is null)
            throw new InvalidOperationException("当前动作不能注册为 Windows 计划任务。");

        dynamic service = Connect();
        dynamic folder = GetTimersFolder(service, create: true)
            ?? throw new InvalidOperationException("无法创建任务计划程序文件夹。");
        dynamic definition = service.NewTask(0);
        definition.RegistrationInfo.Author = "With Windows";
        definition.RegistrationInfo.Description =
            $"With Windows 定时任务：{QuickTimerDisplayFormatter.ActionText(task.Action)}";
        definition.Principal.UserId = WindowsIdentity.GetCurrent().Name;
        definition.Principal.LogonType = TaskLogonInteractiveToken;
        definition.Principal.RunLevel = TaskRunLevelLimited;

        dynamic trigger = definition.Triggers.Create(TaskTriggerTime);
        trigger.StartBoundary = task.ScheduledAt.ToLocalTime().ToString(
            "yyyy-MM-ddTHH:mm:ss",
            CultureInfo.InvariantCulture);
        trigger.Enabled = true;

        dynamic action = definition.Actions.Create(TaskActionExec);
        action.Path = Path.Combine(Environment.SystemDirectory, command.FileName);
        action.Arguments = command.Arguments;

        definition.Settings.Enabled = true;
        definition.Settings.StartWhenAvailable = false;
        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;

        folder.RegisterTaskDefinition(
            task.Id,
            definition,
            TaskCreateOrUpdate,
            null,
            null,
            TaskLogonInteractiveToken,
            null);
    }

    public bool Delete(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _))
            return false;

        dynamic service = Connect();
        dynamic? folder = GetTimersFolder(service, create: false);
        if (folder is null)
            return false;

        try
        {
            folder.DeleteTask(id, 0);
            return true;
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            return false;
        }
    }

    private static dynamic Connect()
    {
        Type? serviceType = Type.GetTypeFromProgID("Schedule.Service");
        if (serviceType is null)
            throw new InvalidOperationException("找不到 Windows 任务计划程序服务。");

        dynamic service = Activator.CreateInstance(serviceType)
            ?? throw new InvalidOperationException("无法连接 Windows 任务计划程序服务。");
        service.Connect();
        return service;
    }

    private static dynamic? GetTimersFolder(dynamic service, bool create)
    {
        dynamic root = service.GetFolder("\\");
        dynamic? parent = GetOrCreateFolder(root, ParentFolderName, create);
        return parent is null ? null : GetOrCreateFolder(parent, TimersFolderName, create);
    }

    private static dynamic? GetOrCreateFolder(
        dynamic parent,
        string name,
        bool create)
    {
        try
        {
            return parent.GetFolder(name);
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            if (!create)
                return null;
            return parent.CreateFolder(name);
        }
    }

    private static QuickTimerPlatformTask ReadSnapshot(dynamic task)
    {
        string id = (string)task.Name;
        bool taskEnabled = (bool)task.Enabled;
        bool triggerEnabled = false;
        bool supported = true;
        string? unsupportedReason = null;
        string? definitionXml = (string?)task.Definition.XmlText;
        bool hasRepetition = HasRepetition(definitionXml);

        DateTimeOffset? scheduledAt = null;
        dynamic triggers = task.Definition.Triggers;
        int triggerCount = (int)triggers.Count;
        if (triggerCount != 1)
        {
            supported = false;
            unsupportedReason =
                "外部应用修改了触发器数量，当前仅支持单个单次时间触发器；取消会删除对应系统任务。";
        }

        for (int index = 1; index <= triggerCount; index++)
        {
            dynamic trigger = triggers[index];
            if ((int)trigger.Type != TaskTriggerTime)
            {
                if (index == 1)
                {
                    supported = false;
                    unsupportedReason ??=
                        "外部应用将触发器改成了非单次时间触发器，当前仅支持单个单次时间触发器；取消会删除对应系统任务。";
                }

                continue;
            }

            if (index == 1)
            {
                triggerEnabled = (bool)trigger.Enabled;
                if (hasRepetition)
                {
                    supported = false;
                    unsupportedReason ??=
                        "外部应用启用了重复触发，当前仅支持单个单次时间触发器；取消会删除对应系统任务。";
                }

                string? boundary = (string?)trigger.StartBoundary;
                if (DateTime.TryParse(
                        boundary,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal,
                        out DateTime local))
                {
                    scheduledAt = new DateTimeOffset(local);
                }
                else
                {
                    supported = false;
                    unsupportedReason ??=
                        "外部应用移除了有效的触发时间，当前无法按单次定时跟踪；取消会删除对应系统任务。";
                }
            }
        }

        QuickTimerAction action = QuickTimerAction.Custom;
        dynamic actions = task.Definition.Actions;
        int actionCount = (int)actions.Count;
        if (actionCount != 1)
        {
            supported = false;
            unsupportedReason ??=
                "外部应用修改了动作数量，当前仅支持单个可执行动作；取消会删除对应系统任务。";
        }

        bool hasExecAction = false;
        for (int index = 1; index <= actionCount; index++)
        {
            dynamic candidate = actions[index];
            if ((int)candidate.Type != TaskActionExec)
                continue;

            if (hasExecAction)
                continue;

            hasExecAction = true;
            string executable = (string?)candidate.Path ?? "";
            string arguments = (string?)candidate.Arguments ?? "";
            if (QuickTimerCommands.TryParseAction(
                    executable,
                    arguments,
                    out QuickTimerAction parsed))
            {
                action = parsed;
            }
        }

        if (!hasExecAction)
        {
            supported = false;
            unsupportedReason ??=
                "外部应用将动作改成了非可执行程序，当前仅支持单个可执行动作；取消会删除对应系统任务。";
        }

        DateTime lastRun = (DateTime)task.LastRunTime;
        DateTimeOffset? lastRunAt = lastRun.Year >= 2000
            ? new DateTimeOffset(lastRun)
            : null;
        int lastTaskResult = (int)task.LastTaskResult;

        return new QuickTimerPlatformTask(
            id,
            action,
            scheduledAt,
            taskEnabled && triggerEnabled,
            lastRunAt,
            lastTaskResult,
            supported,
            unsupportedReason);
    }

    private static bool HasRepetition(string? definitionXml)
    {
        if (string.IsNullOrWhiteSpace(definitionXml))
            return false;

        try
        {
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            XDocument document = XDocument.Parse(definitionXml);
            return document.Root?
                .Element(ns + "Triggers")?
                .Elements()
                .SelectMany(trigger => trigger.Elements(ns + "Repetition"))
                .Any() == true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static bool IsNotFound(Exception exception)
        => exception is FileNotFoundException
            or DirectoryNotFoundException
            || (exception is COMException com
                && (uint)com.HResult is 0x80070002 or 0x80070003);
}
