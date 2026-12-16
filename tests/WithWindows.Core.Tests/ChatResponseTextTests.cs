using WithWindows.Core.Chat;

namespace WithWindows.Core.Tests;

public class ChatResponseTextTests
{
    [Fact]
    public void AppendStatus_空正文直接返回状态()
    {
        Assert.Equal("处理完成", ChatResponseText.AppendStatus("", "处理完成"));
        Assert.Equal("处理完成", ChatResponseText.AppendStatus(" \r\n", "处理完成"));
    }

    [Fact]
    public void AppendStatus_非空正文裁剪尾部空白后空行分隔()
    {
        Assert.Equal(
            "回答\n\n处理完成",
            ChatResponseText.AppendStatus("回答 \r\n", "处理完成"));
    }

    [Fact]
    public void MarkStopped_末尾助手消息只追加一次停止标记()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "问题"),
            new(ChatRole.Assistant, "回答"),
        ];

        ChatResponseText.MarkStopped(messages);
        ChatResponseText.MarkStopped(messages);

        Assert.Equal(2, messages.Count);
        Assert.Equal("回答\n\n（已停止）", messages[^1].Content);
    }

    [Fact]
    public void MarkStopped_末尾不是助手时补一条助手停止消息()
    {
        List<ChatMessage> messages = [new(ChatRole.User, "问题")];

        ChatResponseText.MarkStopped(messages, "收到一半");

        Assert.Equal(2, messages.Count);
        Assert.Equal(ChatRole.Assistant, messages[^1].Role);
        Assert.Equal("收到一半\n\n（已停止）", messages[^1].Content);
    }

    [Fact]
    public void MarkStopped_空白覆盖内容回退为停止标记()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.Assistant, "已有内容"),
        ];

        ChatResponseText.MarkStopped(messages, "  ");

        Assert.Single(messages);
        Assert.Equal("（已停止）", messages[^1].Content);
    }
}
