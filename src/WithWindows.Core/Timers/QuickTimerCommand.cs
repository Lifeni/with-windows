namespace WithWindows.Core.Timers;

/// <summary>预设动作对应的 Windows 系统命令；由任务计划程序直接启动。</summary>
public sealed record QuickTimerCommand(string FileName, string Arguments);

public static class QuickTimerCommands
{
    public static QuickTimerCommand? For(QuickTimerAction action)
        => action switch
        {
            QuickTimerAction.Shutdown => new QuickTimerCommand(
                "shutdown.exe",
                "/s /t 0"),
            QuickTimerAction.Restart => new QuickTimerCommand(
                "shutdown.exe",
                "/r /t 0"),
            QuickTimerAction.Lock => new QuickTimerCommand(
                "rundll32.exe",
                "user32.dll,LockWorkStation"),
            QuickTimerAction.Custom => null,
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    /// <summary>解析任务计划程序中的动作；被外部应用改成未知命令时返回 false。</summary>
    public static bool TryParseAction(
        string? executablePath,
        string? arguments,
        out QuickTimerAction action)
    {
        action = QuickTimerAction.Custom;
        if (string.IsNullOrWhiteSpace(executablePath))
            return false;

        string fileName;
        try
        {
            fileName = Path.GetFileName(executablePath.Trim().Trim('"'));
        }
        catch (ArgumentException)
        {
            return false;
        }

        string rawArguments = arguments ?? "";
        if (string.Equals(fileName, "shutdown.exe", StringComparison.OrdinalIgnoreCase))
        {
            string[] tokens = rawArguments.Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries);
            bool shutdown = tokens.Any(token =>
                string.Equals(token.Trim('"'), "/s", StringComparison.OrdinalIgnoreCase));
            bool restart = tokens.Any(token =>
                string.Equals(token.Trim('"'), "/r", StringComparison.OrdinalIgnoreCase));
            if (shutdown && !restart)
            {
                action = QuickTimerAction.Shutdown;
                return true;
            }

            if (restart && !shutdown)
            {
                action = QuickTimerAction.Restart;
                return true;
            }

            return false;
        }

        if (string.Equals(fileName, "rundll32.exe", StringComparison.OrdinalIgnoreCase))
        {
            string compact = string.Concat(rawArguments.Where(c => !char.IsWhiteSpace(c)));
            if (compact.Contains("user32.dll,LockWorkStation", StringComparison.OrdinalIgnoreCase))
            {
                action = QuickTimerAction.Lock;
                return true;
            }
        }

        return false;
    }
}
