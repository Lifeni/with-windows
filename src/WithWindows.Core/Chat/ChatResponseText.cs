namespace WithWindows.Core.Chat;

/// <summary>AI 回复正文的状态后缀与停止标记规则。</summary>
public static class ChatResponseText
{
    public const string StoppedMarker = "（已停止）";

    public static string AppendStatus(string current, string status)
        => string.IsNullOrWhiteSpace(current)
            ? status
            : current.TrimEnd() + "\n\n" + status;

    public static void MarkStopped(
        List<ChatMessage> messages,
        string? contentOverride = null)
    {
        if (messages.Count > 0
            && messages[^1] is { Role: ChatRole.Assistant } assistant)
        {
            string content = contentOverride ?? assistant.Content;
            if (string.IsNullOrWhiteSpace(content))
                content = StoppedMarker;
            else if (!content.EndsWith(StoppedMarker, StringComparison.Ordinal))
                content += "\n\n" + StoppedMarker;

            messages[^1] = assistant with { Content = content };
            return;
        }

        string stoppedContent = string.IsNullOrWhiteSpace(contentOverride)
            ? StoppedMarker
            : contentOverride.EndsWith(StoppedMarker, StringComparison.Ordinal)
                ? contentOverride
                : contentOverride + "\n\n" + StoppedMarker;
        messages.Add(new ChatMessage(ChatRole.Assistant, stoppedContent));
    }
}
