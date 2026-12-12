param(
    [Parameter(Mandatory = $true)]
    [string] $AppPath,

    [int] $StartupTimeoutSeconds = 15,

    [Parameter(Mandatory = $true)]
    [string] $ResultPath
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$rows = [System.Collections.Generic.List[object]]::new()
$navigation = [System.Collections.Generic.List[object]]::new()
$result = [ordered]@{
    Success = $false
    Navigation = @()
    Rows = @()
    ClosedToTray = $false
    TrayAvailable = $false
    TrayStartupPassed = $false
}
$process = $null

function Find-AutomationElementById {
    param(
        [object] $Root,
        [string] $AutomationId,
        [int] $TimeoutSeconds = 0
    )

    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty,
        $AutomationId)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $element = $Root.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            $condition)
        if ($null -ne $element) {
            return $element
        }

        if ($TimeoutSeconds -le 0) {
            return $null
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Find-PopupElementById {
    param(
        [int] $ProcessId,
        [string] $AutomationId,
        [int] $TimeoutSeconds = 0
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        foreach ($popup in [SandboxUiProbe]::Popups([uint32]$ProcessId)) {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($popup)
            $element = Find-AutomationElementById -Root $root -AutomationId $AutomationId
            if ($null -ne $element) {
                return $element
            }
        }

        if ($TimeoutSeconds -le 0) {
            return $null
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Invoke-AutomationElement {
    param(
        [object] $Element,
        [string] $AutomationId
    )

    try {
        $pattern = $Element.GetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern)
        $pattern.Invoke()
        return
    }
    catch {
    }

    try {
        $pattern = $Element.GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern)
        $pattern.Select()
        return
    }
    catch {
    }

    throw "Unable to invoke UI element $AutomationId."
}

function Expand-AutomationSubmenu {
    param(
        [int] $ProcessId,
        [string] $AutomationId,
        [ValidateSet("hover", "expand", "click")]
        [string] $Strategy
    )

    $element = Find-PopupElementById `
        -ProcessId $ProcessId `
        -AutomationId $AutomationId `
        -TimeoutSeconds 2
    if ($null -eq $element) {
        throw "Submenu $AutomationId did not appear."
    }

    $rect = $element.Current.BoundingRectangle
    if ($rect.IsEmpty) {
        throw "Submenu $AutomationId has no clickable bounds."
    }

    $x = [int](($rect.Left + $rect.Right) / 2)
    $y = [int](($rect.Top + $rect.Bottom) / 2)

    switch ($Strategy) {
        "hover" {
            [SandboxUiProbe]::MoveCursor($x, $y)
        }
        "expand" {
            $expanded = $false
            try {
                $pattern = $element.GetCurrentPattern(
                    [System.Windows.Automation.ExpandCollapsePattern]::Pattern)
                $pattern.Expand()
                $expanded = $true
            }
            catch {
            }

            if (-not $expanded) {
                try {
                    $pattern = $element.GetCurrentPattern(
                        [System.Windows.Automation.InvokePattern]::Pattern)
                    $pattern.Invoke()
                }
                catch {
                    [SandboxUiProbe]::ClickAt($x, $y)
                }
            }
        }
        "click" {
            [SandboxUiProbe]::ClickAt($x, $y)
        }
    }

    Start-Sleep -Milliseconds 250
}

function Wait-MainWindow {
    param(
        [int] $ProcessId,
        [int] $TimeoutSeconds
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $window = [SandboxUiProbe]::FindVisibleTopLevelWindow([uint32]$ProcessId)
        if ($window -ne [IntPtr]::Zero) {
            return [System.Windows.Automation.AutomationElement]::FromHandle($window)
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)

    throw "Main window did not become visible within $TimeoutSeconds seconds."
}

function Wait-TrayMenuRows {
    param(
        [int] $ProcessId,
        [string] $Label,
        [string[]] $RequiredIds,
        [int] $TimeoutSeconds = 2
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $menuRows = [System.Collections.Generic.List[object]]::new()
        foreach ($popup in [SandboxUiProbe]::Popups([uint32]$ProcessId)) {
            $scale = [SandboxUiProbe]::GetDpiForWindow($popup) / 96.0
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($popup)
            $items = $root.FindAll(
                [System.Windows.Automation.TreeScope]::Descendants,
                (New-Object System.Windows.Automation.PropertyCondition(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::MenuItem)))

            foreach ($item in $items) {
                $automationId = $item.Current.AutomationId
                if ($RequiredIds -contains $automationId) {
                    $height = $item.Current.BoundingRectangle.Height
                    $menuRows.Add([pscustomobject]@{
                        Label = $Label
                        Id = $automationId
                        HeightPx = [math]::Round($height, 2)
                        HeightDip = [math]::Round($height / $scale, 2)
                    })
                }
            }
        }

        $foundIds = @($menuRows | ForEach-Object { $_.Id } | Select-Object -Unique)
        $missingIds = @($RequiredIds | Where-Object { $foundIds -notcontains $_ })
        if ($missingIds.Count -eq 0) {
            return @($menuRows)
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)

    throw "Tray menu rows did not appear: $($missingIds -join ', ')."
}

function Open-TrayMenuAndReadSubmenu {
    param(
        [int] $ProcessId,
        [IntPtr] $TrayWindow,
        [string] $Label,
        [string[]] $TopLevelIds,
        [string[]] $SubmenuIds,
        [int] $Attempts = 6
    )

    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        [SandboxUiProbe]::PostMessage(
            $TrayWindow,
            0x8765,
            [IntPtr]::Zero,
            [IntPtr]0x7B) | Out-Null
        Start-Sleep -Milliseconds 700
        try {
            $topRows = @(Wait-TrayMenuRows `
                -ProcessId $ProcessId `
                -Label $Label `
                -RequiredIds $TopLevelIds `
                -TimeoutSeconds 1)
            $strategies = @("hover", "expand", "click")
            Expand-AutomationSubmenu `
                -ProcessId $ProcessId `
                -AutomationId "TraySwitchMenu" `
                -Strategy $strategies[($attempt - 1) % $strategies.Count]
            $submenuRows = @(Wait-TrayMenuRows `
                -ProcessId $ProcessId `
                -Label ($Label + "-submenu") `
                -RequiredIds $SubmenuIds `
                -TimeoutSeconds 2)
            return [pscustomobject]@{
                TopLevel = $topRows
                Submenu = $submenuRows
            }
        }
        catch {
            [SandboxUiProbe]::ClosePopups([uint32]$ProcessId)
            Start-Sleep -Milliseconds 300
            if ($attempt -eq $Attempts) {
                throw
            }
        }
    }
}

try {
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class SandboxUiProbe
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint message,
        UIntPtr wParam,
        IntPtr lParam,
        uint flags,
        uint timeout,
        out UIntPtr result);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("shell32.dll")]
    public static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect rect);

    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIconIdentifier
    {
        public int Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    public static IntPtr FindVisibleTopLevelWindow(uint processId)
    {
        IntPtr window = FindTopLevelWindow(processId);
        return window != IntPtr.Zero && IsWindowVisible(window)
            ? window
            : IntPtr.Zero;
    }

    public static IntPtr FindTopLevelWindow(uint processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((window, state) =>
        {
            uint ownerProcessId;
            GetWindowThreadProcessId(window, out ownerProcessId);
            if (ownerProcessId != processId)
                return true;

            var title = new StringBuilder(256);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() == "With Windows")
            {
                found = window;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool IsWindowResponsive(IntPtr window)
    {
        UIntPtr result;
        return SendMessageTimeout(
            window,
            0,
            UIntPtr.Zero,
            IntPtr.Zero,
            0x0003,
            1000,
            out result) != IntPtr.Zero;
    }

    public static IntPtr FindTray(uint processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((window, state) =>
        {
            uint ownerProcessId;
            GetWindowThreadProcessId(window, out ownerProcessId);
            if (ownerProcessId == processId && found == IntPtr.Zero)
            {
                var identifier = new NotifyIconIdentifier
                {
                    Size = Marshal.SizeOf<NotifyIconIdentifier>(),
                    Window = window,
                    Id = 0,
                    Guid = Guid.Empty
                };
                Rect rect;
                if (Shell_NotifyIconGetRect(ref identifier, out rect) == 0)
                {
                    found = window;
                }
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr[] Popups(uint processId)
    {
        var popups = new List<IntPtr>();
        EnumWindows((window, state) =>
        {
            uint ownerProcessId;
            GetWindowThreadProcessId(window, out ownerProcessId);
            if (ownerProcessId == processId && IsWindowVisible(window))
            {
                var className = new StringBuilder(256);
                GetClassName(window, className, className.Capacity);
                if (className.ToString() == "Microsoft.UI.Content.PopupWindowSiteBridge")
                {
                    popups.Add(window);
                }
            }

            return true;
        }, IntPtr.Zero);
        return popups.ToArray();
    }

    public static void ClosePopups(uint processId)
    {
        foreach (IntPtr popup in Popups(processId))
        {
            PostMessage(popup, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(50);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }

    public static void MoveCursor(int x, int y)
    {
        SetCursorPos(x, y);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);
}
"@

    Get-Process -Name WithWindows -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500

    $process = Start-Process `
        -FilePath $AppPath `
        -WorkingDirectory (Split-Path -Parent $AppPath) `
        -PassThru

    $mainWindow = Wait-MainWindow `
        -ProcessId $process.Id `
        -TimeoutSeconds $StartupTimeoutSeconds
    $process.Refresh()
    if ($process.HasExited) {
        throw "WithWindows exited during normal startup with code $($process.ExitCode)."
    }

    $result.ProcessId = $process.Id
    $result.ProcessResponsive = $process.Responding
    $result.Version = (Get-Item -LiteralPath $AppPath).VersionInfo.ProductVersion

    $navigationTests = @(
        [pscustomobject]@{ NavId = "NavItemNotepad"; TargetId = "NotepadEditor" },
        [pscustomobject]@{ NavId = "NavItemTodo"; TargetId = "TodoNewInput" },
        [pscustomobject]@{ NavId = "NavItemAi_chat"; TargetId = "ChatInput" },
        [pscustomobject]@{ NavId = "NavItemScheduled"; TargetId = "ScheduledTaskNewButton" },
        [pscustomobject]@{ NavId = "NavItemDisplay"; TargetId = "DisplaySwitchGroup" },
        [pscustomobject]@{ NavId = "SettingsItem"; TargetId = "DefaultWindowPageComboBox" }
    )

    foreach ($test in $navigationTests) {
        $navElement = Find-AutomationElementById `
            -Root $mainWindow `
            -AutomationId $test.NavId `
            -TimeoutSeconds 8
        if ($null -eq $navElement) {
            throw "Navigation item $($test.NavId) was not found."
        }

        Invoke-AutomationElement -Element $navElement -AutomationId $test.NavId
        $target = Find-AutomationElementById `
            -Root $mainWindow `
            -AutomationId $test.TargetId `
            -TimeoutSeconds 8
        if ($null -eq $target) {
            throw "Navigation target $($test.TargetId) was not found after selecting $($test.NavId)."
        }

        $navigation.Add([pscustomobject]@{
            NavId = $test.NavId
            TargetId = $test.TargetId
        })
    }

    $mainWindowHandle = [IntPtr]$mainWindow.Current.NativeWindowHandle
    try {
        $windowPattern = $mainWindow.GetCurrentPattern(
            [System.Windows.Automation.WindowPattern]::Pattern)
        $windowPattern.Close()
    }
    catch {
        [SandboxUiProbe]::PostMessage(
            $mainWindowHandle,
            0x0010,
            [IntPtr]::Zero,
            [IntPtr]::Zero) | Out-Null
    }

    $hideDeadline = (Get-Date).AddSeconds(5)
    do {
        if (-not [SandboxUiProbe]::IsWindowVisible($mainWindowHandle) -or
            [SandboxUiProbe]::IsIconic($mainWindowHandle)) {
            $result.ClosedToTray = $true
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $hideDeadline)

    if (-not $result.ClosedToTray) {
        throw "Main window remained visible and non-minimized after closing."
    }

    $process.Refresh()
    if ($process.HasExited) {
        throw "WithWindows exited after hiding to the tray."
    }

    $trayDeadline = (Get-Date).AddSeconds(8)
    $trayWindow = [IntPtr]::Zero
    while ((Get-Date) -lt $trayDeadline -and $trayWindow -eq [IntPtr]::Zero) {
        $trayWindow = [SandboxUiProbe]::FindTray([uint32]$process.Id)
        if ($trayWindow -eq [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 100
        }
    }

    if ($trayWindow -eq [IntPtr]::Zero) {
        throw "Tray icon was not registered after hiding the main window."
    }

    $result.TrayAvailable = $true
    $topLevelIds = @(
        "TrayItemNotepad",
        "TrayItemTodo",
        "TrayItemAiChat",
        "TrayItemScheduled",
        "TraySwitchMenu",
        "TrayItemSettings",
        "TrayItemExit"
    )
    $submenuIds = @(
        "TrayItemSwitchDisplay",
        "TrayItemSwitchTheme"
    )

    $firstMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "first" `
        -TopLevelIds $topLevelIds `
        -SubmenuIds $submenuIds
    $rows.AddRange([object[]]$firstMenu.TopLevel)
    $rows.AddRange([object[]]$firstMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)
    Start-Sleep -Milliseconds 400

    $secondMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "second" `
        -TopLevelIds $topLevelIds `
        -SubmenuIds $submenuIds
    $rows.AddRange([object[]]$secondMenu.TopLevel)
    $rows.AddRange([object[]]$secondMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)

    $process.Refresh()
    $result.ProcessResponsive = $result.ProcessResponsive -and $process.Responding
    if (-not $result.ProcessResponsive) {
        throw "WithWindows stopped responding during the UI smoke test."
    }

    Stop-Process -Id $process.Id -Force
    $process.WaitForExit()
    $process = $null
    Start-Sleep -Milliseconds 500

    $process = Start-Process `
        -FilePath $AppPath `
        -ArgumentList "--tray" `
        -WorkingDirectory (Split-Path -Parent $AppPath) `
        -PassThru

    $trayStartupDeadline = (Get-Date).AddSeconds($StartupTimeoutSeconds)
    $trayWindow = [IntPtr]::Zero
    while ((Get-Date) -lt $trayStartupDeadline -and $trayWindow -eq [IntPtr]::Zero) {
        $process.Refresh()
        if ($process.HasExited) {
            throw "WithWindows exited during --tray startup with code $($process.ExitCode)."
        }

        $trayWindow = [SandboxUiProbe]::FindTray([uint32]$process.Id)
        if ($trayWindow -eq [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 100
        }
    }

    if ($trayWindow -eq [IntPtr]::Zero) {
        throw "Tray icon was not registered during --tray startup."
    }

    $hiddenWindow = [IntPtr]::Zero
    $hiddenWindowDeadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $hiddenWindowDeadline -and $hiddenWindow -eq [IntPtr]::Zero) {
        $process.Refresh()
        if ($process.HasExited) {
            throw "WithWindows exited before creating its hidden main window."
        }

        $hiddenWindow = [SandboxUiProbe]::FindTopLevelWindow([uint32]$process.Id)
        if ($hiddenWindow -eq [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 100
        }
    }

    if ($hiddenWindow -eq [IntPtr]::Zero) {
        throw "The hidden main window was not found during --tray startup."
    }

    for ($sample = 1; $sample -le 6; $sample++) {
        $process.Refresh()
        if ($process.HasExited) {
            throw "WithWindows exited during --tray startup stabilization."
        }

        if ([SandboxUiProbe]::IsWindowVisible($hiddenWindow)) {
            throw "--tray startup opened a visible main window."
        }

        if (-not [SandboxUiProbe]::IsWindowResponsive($hiddenWindow)) {
            throw "--tray startup main window did not respond to a window message."
        }

        Start-Sleep -Milliseconds 200
    }

    $result.TrayStartupPassed = $true
    $result.Success = $true
}
catch {
    $result.Error = $_.Exception.ToString()
}
finally {
    if ($null -ne $process) {
        [SandboxUiProbe]::ClosePopups([uint32]$process.Id)
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
        }
    }

    $result.Navigation = @($navigation)
    $result.Rows = @($rows)
    $json = $result | ConvertTo-Json -Depth 8
    [System.IO.File]::WriteAllText(
        $ResultPath,
        $json,
        (New-Object System.Text.UTF8Encoding($false)))
}
