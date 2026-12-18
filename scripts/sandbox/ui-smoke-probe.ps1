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
    TimerAdded = $false
    TimerCancelled = $false
    CompletedTimerRepeated = $false
    CompletedTimerDeleted = $false
    ScheduledTaskRegistered = $false
    ScheduledTaskRemoved = $false
    ScheduledTaskModifiedSynced = $false
    ScheduledTaskPersisted = $false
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

function Add-TimerTaskViaDialog {
    param([object] $MainWindow)

    $addButton = Find-AutomationElementById `
        -Root $MainWindow `
        -AutomationId "QuickTimerAddButton" `
        -TimeoutSeconds 8
    if ($null -eq $addButton) {
        throw "QuickTimerAddButton was not found."
    }

    Invoke-AutomationElement -Element $addButton -AutomationId "QuickTimerAddButton"
    $shutdownActionButton = Find-AutomationElementById `
        -Root $MainWindow `
        -AutomationId "QuickTimerActionShutdownButton" `
        -TimeoutSeconds 6
    if ($null -eq $shutdownActionButton) {
        throw "QuickTimerEditorDialog did not open with action buttons."
    }

    $delay30Button = Find-AutomationElementById `
        -Root $MainWindow `
        -AutomationId "QuickTimerDelay30Button" `
        -TimeoutSeconds 4
    if ($null -eq $delay30Button) {
        throw "QuickTimerEditorDialog did not show the delay shortcut buttons."
    }

    $dialogPrimaryButton = Find-AutomationElementById `
        -Root $MainWindow `
        -AutomationId "PrimaryButton" `
        -TimeoutSeconds 4
    if ($null -eq $dialogPrimaryButton) {
        throw "QuickTimerEditorDialog PrimaryButton was not found."
    }

    Invoke-AutomationElement -Element $dialogPrimaryButton -AutomationId "PrimaryButton"
    $timerRow = Find-AutomationElementByAutomationIdPrefix `
        -Root $MainWindow `
        -Prefix "QuickTimerListItem_" `
        -TimeoutSeconds 5
    if ($null -eq $timerRow) {
        throw "Adding a timer did not produce a QuickTimerListItem row."
    }
}

function Find-AutomationElementByAutomationIdPrefix {
    param(
        [object] $Root,
        [string] $Prefix,
        [int] $TimeoutSeconds = 0
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $elements = $Root.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($element in $elements) {
            if ($element.Current.AutomationId -like ($Prefix + "*")) {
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

function Get-TimerScheduledTasks {
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $folder = $null
    try {
        $folder = $service.GetFolder('\').GetFolder('WithWindows').GetFolder('Timers')
    }
    catch {
        return @()
    }

    $tasks = $folder.GetTasks(1)
    $items = @()
    for ($index = 1; $index -le $tasks.Count; $index++) {
        $task = $tasks.Item($index)
        $actionPath = ''
        $actionArguments = ''
        $actions = $task.Definition.Actions
        if ($actions.Count -ge 1) {
            $action = $actions.Item(1)
            $actionPath = [string]$action.Path
            $actionArguments = [string]$action.Arguments
        }

        $triggerStart = ''
        $triggerEnabled = $false
        $triggers = $task.Definition.Triggers
        if ($triggers.Count -ge 1) {
            $trigger = $triggers.Item(1)
            $triggerStart = [string]$trigger.StartBoundary
            $triggerEnabled = [bool]$trigger.Enabled
        }

        $items += [pscustomobject]@{
            Name = [string]$task.Name
            Enabled = [bool]$task.Enabled
            TriggerEnabled = $triggerEnabled
            ActionPath = $actionPath
            ActionArguments = $actionArguments
            TriggerStart = $triggerStart
        }
    }

    return $items
}

function New-ResidualTimerScheduledTask {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Name
    )

    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $root = $service.GetFolder('\')
    try {
        $parent = $root.GetFolder('WithWindows')
    }
    catch {
        $parent = $root.CreateFolder('WithWindows')
    }
    try {
        $folder = $parent.GetFolder('Timers')
    }
    catch {
        $folder = $parent.CreateFolder('Timers')
    }

    $definition = $service.NewTask(0)
    $definition.RegistrationInfo.Author = 'With Windows Sandbox Probe'
    $definition.Principal.UserId =
        [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    $definition.Principal.LogonType = 3
    $definition.Principal.RunLevel = 0
    $trigger = $definition.Triggers.Create(1)
    $trigger.StartBoundary =
        (Get-Date).AddHours(1).ToString('yyyy-MM-ddTHH:mm:ss')
    $trigger.Enabled = $true
    $action = $definition.Actions.Create(0)
    $action.Path = Join-Path $env:SystemRoot 'System32\shutdown.exe'
    $action.Arguments = '/s /t 0'
    $definition.Settings.Enabled = $true
    $definition.Settings.StartWhenAvailable = $false
    $null = $folder.RegisterTaskDefinition(
        $Name,
        $definition,
        6,
        $null,
        $null,
        3,
        $null)
}

function Update-TimerScheduledTask {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Name,

        [Parameter(Mandatory = $true)]
        [string] $Arguments,

        [Parameter(Mandatory = $true)]
        [string] $StartBoundary,

        [Parameter(Mandatory = $true)]
        [bool] $Enabled
    )

    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $folder = $service.GetFolder('\').GetFolder('WithWindows').GetFolder('Timers')
    $task = $folder.GetTask($Name)
    $definition = $task.Definition
    $definition.Actions.Item(1).Path = Join-Path $env:SystemRoot 'System32\shutdown.exe'
    $definition.Actions.Item(1).Arguments = $Arguments
    $definition.Triggers.Item(1).StartBoundary = $StartBoundary
    $definition.Triggers.Item(1).Enabled = $Enabled
    $definition.Settings.Enabled = $Enabled
    $null = $folder.RegisterTaskDefinition($Name, $definition, 6, $null, $null, 3, $null)
}

function Open-TrayMenuAndReadSubmenu {
    param(
        [int] $ProcessId,
        [IntPtr] $TrayWindow,
        [string] $Label,
        [string[]] $TopLevelIds,
        [string] $SubmenuAutomationId,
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
            $strategy = $strategies[($attempt - 1) % $strategies.Count]
            Expand-AutomationSubmenu `
                -ProcessId $ProcessId `
                -AutomationId $SubmenuAutomationId `
                -Strategy $strategy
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

    $appDataDir = Join-Path $env:APPDATA "WithWindows"
    New-Item -ItemType Directory -Force -Path $appDataDir | Out-Null
    $completedTimerId = [guid]::NewGuid().ToString("N")
    $seedNow = (Get-Date).ToUniversalTime()
    [ordered]@{
        version = 2
        tasks = @(
            [ordered]@{
                id = $completedTimerId
                action = "shutdown"
                scheduledAt = $seedNow.AddMinutes(-10).ToString("o")
                createdAt = $seedNow.AddMinutes(-20).ToString("o")
                status = "completed"
                registered = $true
                finishedAt = $seedNow.AddMinutes(-9).ToString("o")
                errorMessage = $null
            }
        )
    } | ConvertTo-Json -Depth 5 | Set-Content `
        -LiteralPath (Join-Path $appDataDir "timers.json") `
        -Encoding utf8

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
        [pscustomobject]@{ NavId = "NavItemTimers"; TargetId = "QuickTimerAddButton" },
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

    $timersNav = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId "NavItemTimers" `
        -TimeoutSeconds 5
    if ($null -eq $timersNav) {
        throw "Navigation item NavItemTimers was not found for the timer creation check."
    }

    Invoke-AutomationElement -Element $timersNav -AutomationId "NavItemTimers"
    $minuteText = ([string][char]0x5206) + [char]0x949F
    $afterText = [string][char]0x540E
    $executeText = ([string][char]0x6267) + [char]0x884C
    $shutdownText = ([string][char]0x5173) + [char]0x673A
    $completedText = ([string][char]0x5DF2) + [char]0x5B8C + [char]0x6210
    $pendingText = ([string][char]0x5F85) + [char]0x6267 + [char]0x884C
    $alreadyText = ([string][char]0x5DF2) + [char]0x4E8E
    $expectedText = ([string][char]0x9884) + [char]0x8BA1
    $repeatTitle = "10 " + $minuteText + $afterText + $executeText + $shutdownText

    $completedRow = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId ("QuickTimerListItem_" + $completedTimerId) `
        -TimeoutSeconds 8
    if ($null -eq $completedRow) {
        throw "The seeded completed timer history row was not found."
    }
    if ($completedRow.Current.Name -notlike ("*" + $repeatTitle + "*") `
        -or $completedRow.Current.Name -notlike ("*" + $alreadyText + "*") `
        -or $completedRow.Current.Name -notlike ("*" + $completedText + "*")) {
        throw "The completed timer row did not show its execution content, scheduled time, and completed state."
    }

    $completedRepeatButton = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId ("QuickTimerRepeat_" + $completedTimerId) `
        -TimeoutSeconds 5
    if ($null -eq $completedRepeatButton) {
        throw "A completed timer history record did not expose a repeat button."
    }

    Invoke-AutomationElement -Element $completedRepeatButton -AutomationId "QuickTimerRepeat"
    $secondRepeatButton = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId ("QuickTimerRepeat_" + $completedTimerId) `
        -TimeoutSeconds 2
    if ($null -eq $secondRepeatButton) {
        throw "The repeat button was not available after the first repeat request."
    }
    Invoke-AutomationElement -Element $secondRepeatButton -AutomationId "QuickTimerRepeat"
    Start-Sleep -Milliseconds 250

    $repeatDeadline = (Get-Date).AddSeconds(6)
    $repeatedTasks = @()
    $repeatedTask = $null
    do {
        $repeatDocument = Get-Content `
            -LiteralPath (Join-Path $appDataDir "timers.json") `
            -Raw | ConvertFrom-Json
        $repeatedTasks = @($repeatDocument.tasks | Where-Object {
            $_.id -ne $completedTimerId -and $_.status -eq "pending"
        })
        $repeatedTask = $repeatedTasks | Select-Object -First 1
        if ($null -eq $repeatedTask) {
            Start-Sleep -Milliseconds 100
        }
    } while ($null -eq $repeatedTask -and (Get-Date) -lt $repeatDeadline)

    if ($null -eq $repeatedTask) {
        throw "Repeating a completed timer did not create a new pending timer record."
    }

    Start-Sleep -Milliseconds 350
    $repeatDocument = Get-Content `
        -LiteralPath (Join-Path $appDataDir "timers.json") `
        -Raw | ConvertFrom-Json
    $repeatedTasks = @($repeatDocument.tasks | Where-Object {
        $_.id -ne $completedTimerId -and $_.status -eq "pending"
    })
    if ($repeatedTasks.Count -ne 1) {
        throw "Repeating a completed timer more than once within the debounce window created duplicate pending records."
    }
    $repeatedTask = $repeatedTasks[0]

    $originalTask = @($repeatDocument.tasks | Where-Object id -eq $completedTimerId)
    if ($originalTask.Count -ne 1 -or $originalTask[0].status -ne "completed") {
        throw "Repeating a completed timer did not preserve the original history record."
    }
    if ($repeatedTask.action -ne "shutdown" -or -not [bool]$repeatedTask.registered) {
        throw "The repeated timer did not preserve the shutdown action or registration state."
    }

    $repeatedScheduledAt = [DateTimeOffset]::Parse(
        [string]$repeatedTask.scheduledAt,
        [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::RoundtripKind)
    $repeatedCreatedAt = [DateTimeOffset]::Parse(
        [string]$repeatedTask.createdAt,
        [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::RoundtripKind)
    $repeatedDelayMinutes = ($repeatedScheduledAt - $repeatedCreatedAt).TotalMinutes
    if ([math]::Abs($repeatedDelayMinutes - 10) -gt 0.05) {
        throw "Repeating a completed timer did not preserve its 10 minute delay."
    }

    $repeatedRow = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId ("QuickTimerListItem_" + $repeatedTask.id) `
        -TimeoutSeconds 5
    if ($null -eq $repeatedRow) {
        throw "Repeating a completed timer did not add a new row to the list."
    }
    if ($repeatedRow.Current.Name -notlike ("*" + $repeatTitle + "*") `
        -or $repeatedRow.Current.Name -notlike ("*" + $expectedText + "*") `
        -or $repeatedRow.Current.Name -notlike ("*" + $pendingText + "*")) {
        throw "The repeated timer row did not show its execution content and pending state."
    }

    $repeatedScheduledDeadline = (Get-Date).AddSeconds(5)
    do {
        $repeatedScheduledTasks = @(Get-TimerScheduledTasks | Where-Object {
            $_.Name -eq [string]$repeatedTask.id
        })
        if ($repeatedScheduledTasks.Count -eq 1) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $repeatedScheduledDeadline)

    if ($repeatedScheduledTasks.Count -ne 1 `
        -or -not $repeatedScheduledTasks[0].Enabled `
        -or -not $repeatedScheduledTasks[0].TriggerEnabled `
        -or $repeatedScheduledTasks[0].ActionPath -notlike '*\shutdown.exe' `
        -or $repeatedScheduledTasks[0].ActionArguments -notmatch '/s\s+/t\s+0' `
        -or [string]::IsNullOrWhiteSpace($repeatedScheduledTasks[0].TriggerStart)) {
        throw "The repeated timer did not register the expected Windows scheduled task."
    }

    $result.CompletedTimerRepeated = $true
    $repeatedCancelButton = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId ("QuickTimerCancel_" + $repeatedTask.id) `
        -TimeoutSeconds 5
    if ($null -eq $repeatedCancelButton) {
        throw "The repeated timer did not expose a cancel button."
    }

    Invoke-AutomationElement -Element $repeatedCancelButton -AutomationId "QuickTimerCancel"
    $repeatedCancelDeadline = (Get-Date).AddSeconds(5)
    do {
        $remainingRepeatedRow = Find-AutomationElementById `
            -Root $mainWindow `
            -AutomationId ("QuickTimerListItem_" + $repeatedTask.id) `
            -TimeoutSeconds 0
        $remainingRepeatedTasks = @(Get-TimerScheduledTasks)
        $remainingRepeatDocument = Get-Content `
            -LiteralPath (Join-Path $appDataDir "timers.json") `
            -Raw | ConvertFrom-Json
        $remainingRepeatedRecord = @($remainingRepeatDocument.tasks | Where-Object {
            $_.id -eq [string]$repeatedTask.id
        })
        if ($null -eq $remainingRepeatedRow `
            -and $remainingRepeatedTasks.Count -eq 0 `
            -and $remainingRepeatedRecord.Count -eq 0) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $repeatedCancelDeadline)

    if ($null -ne $remainingRepeatedRow `
        -or $remainingRepeatedTasks.Count -ne 0 `
        -or $remainingRepeatedRecord.Count -ne 0) {
        throw "Cancelling the repeated timer did not remove its row, record, and Windows scheduled task."
    }

    New-ResidualTimerScheduledTask -Name $completedTimerId
    $residualScheduledTasks = @(Get-TimerScheduledTasks | Where-Object {
        $_.Name -eq $completedTimerId
    })
    if ($residualScheduledTasks.Count -ne 1) {
        throw "Failed to seed a residual Windows scheduled task for the completed history cleanup check."
    }

    $completedDeleteButton = Find-AutomationElementByAutomationIdPrefix `
        -Root $mainWindow `
        -Prefix "QuickTimerDelete_" `
        -TimeoutSeconds 8
    if ($null -eq $completedDeleteButton) {
        throw "A completed timer history record did not expose a delete button."
    }

    Invoke-AutomationElement -Element $completedDeleteButton -AutomationId "QuickTimerDelete"
    $completedRemoveDeadline = (Get-Date).AddSeconds(5)
    do {
        $remainingCompletedRow = Find-AutomationElementById `
            -Root $mainWindow `
            -AutomationId ("QuickTimerListItem_" + $completedTimerId) `
            -TimeoutSeconds 0
        if ($null -eq $remainingCompletedRow) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $completedRemoveDeadline)

    if ($null -ne $remainingCompletedRow) {
        throw "Deleting a completed timer history record did not remove its row."
    }

    $completedCleanupDeadline = (Get-Date).AddSeconds(5)
    do {
        $remainingCompletedSystemTasks = @(Get-TimerScheduledTasks | Where-Object {
            $_.Name -eq $completedTimerId
        })
        if ($remainingCompletedSystemTasks.Count -eq 0) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $completedCleanupDeadline)

    if ($remainingCompletedSystemTasks.Count -ne 0) {
        throw "Deleting a completed timer history record did not clean its residual Windows scheduled task."
    }

    $persistedTimerDocument = Get-Content `
        -LiteralPath (Join-Path $appDataDir "timers.json") `
        -Raw | ConvertFrom-Json
    if (@($persistedTimerDocument.tasks | Where-Object id -eq $completedTimerId).Count -ne 0) {
        throw "Deleting a completed timer history record did not persist to timers.json."
    }

    $result.CompletedTimerDeleted = $true
    Add-TimerTaskViaDialog -MainWindow $mainWindow
    $result.TimerAdded = $true

    $scheduledTasks = @(Get-TimerScheduledTasks)
    if ($scheduledTasks.Count -ne 1) {
        throw "Expected 1 Windows scheduled task after adding a timer, found $($scheduledTasks.Count)."
    }
    $scheduledTask = $scheduledTasks[0]
    if (-not $scheduledTask.Enabled `
        -or -not $scheduledTask.TriggerEnabled `
        -or $scheduledTask.ActionPath -notlike '*\shutdown.exe' `
        -or $scheduledTask.ActionArguments -notmatch '/s\s+/t\s+0' `
        -or [string]::IsNullOrWhiteSpace($scheduledTask.TriggerStart)) {
        throw "The Windows scheduled task does not contain the expected shutdown action or trigger."
    }

    Update-TimerScheduledTask `
        -Name $scheduledTask.Name `
        -Arguments "/r /t 0" `
        -StartBoundary (Get-Date).AddMinutes(45).ToString("yyyy-MM-ddTHH:mm:ss") `
        -Enabled $false
    $updatedTask = @(Get-TimerScheduledTasks)[0]
    if ($updatedTask.ActionArguments -notmatch '/r\s+/t\s+0' `
        -or $updatedTask.Enabled `
        -or $updatedTask.TriggerEnabled) {
        throw "The external task modification did not update and disable the Windows scheduled task."
    }

    $scheduledNav = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId "NavItemScheduled" `
        -TimeoutSeconds 5
    if ($null -eq $scheduledNav) {
        throw "Navigation item NavItemScheduled was not found for the external modification check."
    }
    Invoke-AutomationElement -Element $scheduledNav -AutomationId "NavItemScheduled"
    Start-Sleep -Milliseconds 200

    $timersNav = Find-AutomationElementById `
        -Root $mainWindow `
        -AutomationId "NavItemTimers" `
        -TimeoutSeconds 5
    if ($null -eq $timersNav) {
        throw "Navigation item NavItemTimers was not found for the external modification check."
    }
    Invoke-AutomationElement -Element $timersNav -AutomationId "NavItemTimers"

    $modificationDeadline = (Get-Date).AddSeconds(8)
    $modifiedRow = $null
    $restartText = ([string][char]0x91CD) + [char]0x542F
    $disabledText = ([string][char]0x5DF2) + [char]0x505C + [char]0x7528
    do {
        $candidate = Find-AutomationElementByAutomationIdPrefix `
            -Root $mainWindow `
            -Prefix "QuickTimerListItem_" `
            -TimeoutSeconds 0
        if ($null -ne $candidate `
            -and $candidate.Current.Name -like ("*" + $restartText + "*") `
            -and $candidate.Current.Name -like ("*" + $disabledText + "*")) {
            $modifiedRow = $candidate
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $modificationDeadline)

    if ($null -eq $modifiedRow) {
        throw "The Timers page did not synchronize an external task action and disabled state."
    }

    $result.ScheduledTaskModifiedSynced = $true

    $cancelButton = Find-AutomationElementByAutomationIdPrefix `
        -Root $mainWindow `
        -Prefix "QuickTimerCancel_" `
        -TimeoutSeconds 5
    if ($null -eq $cancelButton) {
        throw "The added timer did not expose a cancel button."
    }

    Invoke-AutomationElement -Element $cancelButton -AutomationId "QuickTimerCancel"
    $removeDeadline = (Get-Date).AddSeconds(5)
    do {
        $remainingRow = Find-AutomationElementByAutomationIdPrefix `
            -Root $mainWindow `
            -Prefix "QuickTimerListItem_" `
            -TimeoutSeconds 0
        if ($null -eq $remainingRow) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $removeDeadline)

    if ($null -ne $remainingRow) {
        throw "Cancelling a timer did not remove it from the list."
    }

    $taskRemovalDeadline = (Get-Date).AddSeconds(5)
    do {
        $remainingTasks = @(Get-TimerScheduledTasks)
        if ($remainingTasks.Count -eq 0) {
            break
        }

        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $taskRemovalDeadline)

    if ($remainingTasks.Count -ne 0) {
        throw "Cancelling a timer did not remove its Windows scheduled task."
    }

    $result.ScheduledTaskRemoved = $true
    $result.TimerCancelled = $true
    Add-TimerTaskViaDialog -MainWindow $mainWindow
    $scheduledTasks = @(Get-TimerScheduledTasks)
    if ($scheduledTasks.Count -ne 1) {
        throw "Re-adding a timer did not register a Windows scheduled task."
    }

    $result.ScheduledTaskRegistered = $true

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
        "TrayTimerMenu",
        "TraySwitchMenu",
        "TrayItemSettings",
        "TrayItemExit"
    )
    $submenuIds = @(
        "TrayItemSwitchDisplay",
        "TrayItemSwitchTheme"
    )
    $timerSubmenuIds = @(
        "TrayTimerItem_0",
        "TrayTimerManage"
    )

    $firstMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "first" `
        -TopLevelIds $topLevelIds `
        -SubmenuAutomationId "TraySwitchMenu" `
        -SubmenuIds $submenuIds
    $rows.AddRange([object[]]$firstMenu.TopLevel)
    $rows.AddRange([object[]]$firstMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)
    Start-Sleep -Milliseconds 400

    $firstTimerMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "first-timer" `
        -TopLevelIds $topLevelIds `
        -SubmenuAutomationId "TrayTimerMenu" `
        -SubmenuIds $timerSubmenuIds
    $rows.AddRange([object[]]$firstTimerMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)
    Start-Sleep -Milliseconds 400

    $secondMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "second" `
        -TopLevelIds $topLevelIds `
        -SubmenuAutomationId "TraySwitchMenu" `
        -SubmenuIds $submenuIds
    $rows.AddRange([object[]]$secondMenu.TopLevel)
    $rows.AddRange([object[]]$secondMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)
    Start-Sleep -Milliseconds 400

    $secondTimerMenu = Open-TrayMenuAndReadSubmenu `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "second-timer" `
        -TopLevelIds $topLevelIds `
        -SubmenuAutomationId "TrayTimerMenu" `
        -SubmenuIds $timerSubmenuIds
    $rows.AddRange([object[]]$secondTimerMenu.Submenu)
    [SandboxUiProbe]::ClosePopups([uint32]$process.Id)

    $process.Refresh()
    $result.ProcessResponsive = $result.ProcessResponsive -and $process.Responding
    if (-not $result.ProcessResponsive) {
        throw "WithWindows stopped responding during the UI smoke test."
    }

    $persistedTasks = @(Get-TimerScheduledTasks)
    if ($persistedTasks.Count -ne 1) {
        throw "The Windows scheduled task disappeared before the app exited."
    }

    Stop-Process -Id $process.Id -Force
    $process.WaitForExit()
    $process = $null
    Start-Sleep -Milliseconds 500

    $persistedTasks = @(Get-TimerScheduledTasks)
    if ($persistedTasks.Count -ne 1) {
        throw "The Windows scheduled task did not persist after the app exited."
    }

    $result.ScheduledTaskPersisted = $true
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
