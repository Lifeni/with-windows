namespace WithWindows.Core.Interop;

/// <summary>本项目自用的 Win32 常量（CsWin32 只生成 API 与结构体，不覆盖这类字面量）。</summary>
internal static class Win32Constants
{
    /// <summary>热键消息。</summary>
    internal const uint WM_HOTKEY = 0x0312;

    /// <summary>系统时间变化消息。</summary>
    internal const uint WM_TIMECHANGE = 0x001E;

    /// <summary>系统设置变化消息。</summary>
    internal const uint WM_SETTINGCHANGE = 0x001A;

    /// <summary>系统主题或视觉样式变化消息。</summary>
    internal const uint WM_THEMECHANGED = 0x031A;

}
