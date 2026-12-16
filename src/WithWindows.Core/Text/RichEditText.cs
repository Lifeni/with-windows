namespace WithWindows.Core.Text;

/// <summary>RichEditBox 文本收尾规则。</summary>
public static class RichEditText
{
    /// <summary>只移除 RichEdit 文本末尾的单个段落标记，保留用户输入的尾部空行。</summary>
    public static string TrimFinalParagraphMark(string text)
    {
        if (text.EndsWith("\r\n", StringComparison.Ordinal))
            return text[..^2];
        if (text.EndsWith('\r') || text.EndsWith('\n'))
            return text[..^1];
        return text;
    }
}
