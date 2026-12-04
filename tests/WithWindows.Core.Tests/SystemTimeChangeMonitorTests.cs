using System.Runtime.InteropServices;
using WithWindows.Core.Interop;

namespace WithWindows.Core.Tests;

public sealed class SystemTimeChangeMonitorTests
{
    [Fact]
    public void ThemeSettingChange_DoesNotRaiseTimeChanged()
    {
        int changes = 0;
        using var window = new MessageWindow(_ => { }, () => changes++);

        SendSettingChange(window.Handle, "ImmersiveColorSet");

        Assert.Equal(0, changes);
    }

    [Fact]
    public void TimeZoneSettingChange_RaisesTimeChanged()
    {
        int changes = 0;
        using var window = new MessageWindow(_ => { }, () => changes++);

        SendSettingChange(window.Handle, "TimeZone");

        Assert.Equal(1, changes);
    }

    [Fact]
    public void TimeChange_AlwaysRaisesTimeChanged()
    {
        int changes = 0;
        using var window = new MessageWindow(_ => { }, () => changes++);

        SendMessage(window.Handle, Win32Constants.WM_TIMECHANGE, IntPtr.Zero, IntPtr.Zero);

        Assert.Equal(1, changes);
    }

    private static void SendSettingChange(IntPtr window, string setting)
    {
        IntPtr text = Marshal.StringToHGlobalUni(setting);
        try
        {
            SendMessage(window, Win32Constants.WM_SETTINGCHANGE, IntPtr.Zero, text);
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessage(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam);
}
