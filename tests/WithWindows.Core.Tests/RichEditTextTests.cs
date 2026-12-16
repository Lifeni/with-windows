using WithWindows.Core.Text;

namespace WithWindows.Core.Tests;

public class RichEditTextTests
{
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("abc\r", "abc")]
    [InlineData("abc\n", "abc")]
    [InlineData("abc\r\n", "abc")]
    [InlineData("abc\r\r", "abc\r")]
    [InlineData("abc\n\n", "abc\n")]
    [InlineData("abc\r\n\r\n", "abc\r\n")]
    public void TrimFinalParagraphMark_只移除单个结尾段落标记(
        string text,
        string expected)
    {
        Assert.Equal(expected, RichEditText.TrimFinalParagraphMark(text));
    }

    [Fact]
    public void TrimFinalParagraphMark_空文本保持为空()
    {
        Assert.Equal("", RichEditText.TrimFinalParagraphMark(""));
    }
}
