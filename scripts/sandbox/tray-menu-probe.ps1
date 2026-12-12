param(
    [Parameter(Mandatory = $true)]
    [string] $AppPath,

    [int] $WarmupSeconds = 10,

    [Parameter(Mandatory = $true)]
    [string] $ResultPath
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$rows = [System.Collections.Generic.List[object]]::new()
$result = [ordered]@{
    Success = $false
    Rows = @()
}
$process = $null

function Wait-TrayMenuRows {
    param(
        [int] $ProcessId,
        [string] $Label,
        [string[]] $RequiredIds,
        [int] $TimeoutSeconds = 1
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $menuRows = [System.Collections.Generic.List[object]]::new()
        foreach ($popup in [TraySandboxProbe]::Popups([uint32]$ProcessId)) {
            $scale = [TraySandboxProbe]::GetDpiForWindow($popup) / 96.0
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

function Open-TrayMenuAndRead {
    param(
        [int] $ProcessId,
        [IntPtr] $TrayWindow,
        [string] $Label,
        [string[]] $RequiredIds,
        [int] $Attempts = 12
    )

    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        [TraySandboxProbe]::PostMessage($TrayWindow, 0x8765, [IntPtr]::Zero, [IntPtr]0x7B) | Out-Null
        Start-Sleep -Milliseconds 700
        try {
            return @(Wait-TrayMenuRows `
                -ProcessId $ProcessId `
                -Label $Label `
                -RequiredIds $RequiredIds `
                -TimeoutSeconds 1)
        }
        catch {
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

public static class TraySandboxProbe
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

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
}
"@

    Get-Process -Name WithWindows -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500

    $process = Start-Process `
        -FilePath $AppPath `
        -ArgumentList "--tray" `
        -WorkingDirectory (Split-Path -Parent $AppPath) `
        -PassThru

    Start-Sleep -Seconds $WarmupSeconds
    $process.Refresh()
    if ($process.HasExited) {
        throw "WithWindows exited during tray startup with code $($process.ExitCode)."
    }

    $result.ProcessId = $process.Id
    $result.ProcessResponsive = $process.Responding
    $result.Version = (Get-Item -LiteralPath $AppPath).VersionInfo.ProductVersion

    $trayDeadline = (Get-Date).AddSeconds(8)
    $trayWindow = [IntPtr]::Zero
    while ((Get-Date) -lt $trayDeadline -and $trayWindow -eq [IntPtr]::Zero) {
        $trayWindow = [TraySandboxProbe]::FindTray([uint32]$process.Id)
        if ($trayWindow -eq [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 100
        }
    }

    if ($trayWindow -eq [IntPtr]::Zero) {
        throw "Tray icon was not registered within 8 seconds."
    }

    $topLevelIds = @(
        "TrayItemNotepad",
        "TrayItemTodo",
        "TrayItemAiChat",
        "TrayItemScheduled",
        "TraySwitchMenu",
        "TrayItemSettings",
        "TrayItemExit"
    )

    $rows.AddRange([object[]](Open-TrayMenuAndRead `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "first" `
        -RequiredIds $topLevelIds))
    [TraySandboxProbe]::ClosePopups([uint32]$process.Id)
    Start-Sleep -Milliseconds 400

    $rows.AddRange([object[]](Open-TrayMenuAndRead `
        -ProcessId $process.Id `
        -TrayWindow $trayWindow `
        -Label "second" `
        -RequiredIds $topLevelIds))
    [TraySandboxProbe]::ClosePopups([uint32]$process.Id)

    $result.Success = $true
}
catch {
    $result.Error = $_.Exception.ToString()
}
finally {
    if ($null -ne $process) {
        [TraySandboxProbe]::ClosePopups([uint32]$process.Id)
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
        }
    }

    $result.Rows = @($rows)
    $json = $result | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText(
        $ResultPath,
        $json,
        (New-Object System.Text.UTF8Encoding($false)))
}
