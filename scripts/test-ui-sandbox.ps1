param(
    [string] $AppDir,

    [string] $WinAppPath,

    [int] $WarmupSeconds = 10,

    [switch] $KeepSandbox
)

$ErrorActionPreference = "Stop"
$beforeSandboxIds = @()
$tempDir = Join-Path $env:TEMP ("withwindows-sandbox-" + [guid]::NewGuid().ToString("N"))
$repoRoot = Split-Path -Parent $PSScriptRoot
$sandboxId = $null
$winapp = $null
$testSucceeded = $false
$sandboxStopFailed = $false
$minimumWinAppVersion = [version]"0.8.0"

function Resolve-WinApp {
    param(
        [string] $ExplicitPath
    )

    $candidates = @()
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $resolvedExplicitPath = $ExplicitPath
        if (Test-Path -LiteralPath $resolvedExplicitPath -PathType Container) {
            $resolvedExplicitPath = Join-Path $resolvedExplicitPath "winapp.exe"
        }

        if (-not (Test-Path -LiteralPath $resolvedExplicitPath -PathType Leaf)) {
            throw "WinAppPath does not point to winapp.exe: $ExplicitPath"
        }

        $candidates += (Resolve-Path -LiteralPath $resolvedExplicitPath).Path
    }

    $command = Get-Command winapp -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        $candidates += $command.Source
    }

    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        try {
            $versionText = (& $candidate --version 2>$null | Select-Object -First 1)
            if ($versionText -match "^\s*(\d+\.\d+\.\d+)") {
                $version = [version]$Matches[1]
                if ($version -ge $minimumWinAppVersion) {
                    return $candidate
                }
            }
        }
        catch {
        }
    }

    throw "winapp $minimumWinAppVersion or newer was not found. Install it or pass -WinAppPath <path-to-winapp.exe>."
}

function Get-SandboxIds {
    $raw = (& wsb.exe list --raw | Out-String).Trim()
    if ([string]::IsNullOrWhiteSpace($raw)) {
        return @()
    }

    $state = $raw | ConvertFrom-Json
    return @(
        @($state.WindowsSandboxEnvironments) |
            Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace($_.Id) } |
            ForEach-Object { [string]$_.Id }
    )
}

function Assert-HeightStability {
    param(
        [object[]] $Rows,
        [string] $Label
    )

    $heights = @($Rows | ForEach-Object { [double]$_.HeightDip })
    if ($heights.Count -eq 0) {
        throw "$Label did not produce any menu rows."
    }

    $minimum = ($heights | Measure-Object -Minimum).Minimum
    $maximum = ($heights | Measure-Object -Maximum).Maximum
    $average = ($heights | Measure-Object -Average).Average
    foreach ($height in $heights) {
        if ($height -lt 24.0 -or $height -gt 30.0) {
            throw "$Label has a row outside the expected 24..30 DIP range: $height."
        }
    }

    if (($maximum - $minimum) -gt 2.0) {
        throw "$Label height varies by more than 2 DIP: $minimum..$maximum."
    }

    if ($average -gt 30.0) {
        throw "$Label average height $([math]::Round($average, 2)) DIP indicates touch-density padding."
    }
}

function Save-SandboxFailureArtifacts {
    param(
        [string] $WinApp,
        [string] $SandboxId,
        [string] $WorkDir
    )

    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $artifactDir = Join-Path $env:TEMP "withwindows-sandbox-artifacts\$stamp"
    New-Item -ItemType Directory -Path $artifactDir -Force | Out-Null

    try {
        & $WinApp target screenshot sandbox --expect-sandbox $SandboxId -o (Join-Path $artifactDir "desktop.png") --json | Out-Null
    }
    catch {
        Write-Warning "Failed to capture the failed Sandbox desktop."
    }

    try {
        & $WinApp target exec sandbox --expect-sandbox $SandboxId -- cmd.exe /c copy "%APPDATA%\WithWindows\log.txt" "C:\WinApp\work\guest-log.txt" | Out-Null
        & $WinApp target pull sandbox --expect-sandbox $SandboxId guest-log.txt (Join-Path $artifactDir "guest-log.txt") --json | Out-Null
    }
    catch {
        Write-Warning "Failed to collect the failed Sandbox log."
    }

    $resultFile = Join-Path $WorkDir "ui-smoke-result.json"
    if (Test-Path -LiteralPath $resultFile) {
        Copy-Item -LiteralPath $resultFile -Destination (Join-Path $artifactDir "ui-smoke-result.json")
    }

    Write-Host "Sandbox failure artifacts: $artifactDir"
}

try {
    New-Item -ItemType Directory -Path $tempDir | Out-Null

    if ([string]::IsNullOrWhiteSpace($AppDir)) {
        $AppDir = Join-Path $tempDir "app"
        Write-Host "Publishing current source to the Sandbox UI test payload..."
        & dotnet publish `
            (Join-Path $repoRoot "src\WithWindows.App\WithWindows.App.csproj") `
            -c Release `
            -o $AppDir `
            -p:Platform=x64 `
            -p:SelfContained=true `
            -p:PublishSingleFile=true
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to publish the current source for Sandbox testing."
        }
    }

    $resolvedAppDir = (Resolve-Path -LiteralPath $AppDir).Path
    $exePath = Join-Path $resolvedAppDir "WithWindows.exe"
    if (-not (Test-Path -LiteralPath $exePath)) {
        throw "WithWindows.exe was not found in $resolvedAppDir."
    }

    $probePath = Join-Path $PSScriptRoot "sandbox\ui-smoke-probe.ps1"
    if (-not (Test-Path -LiteralPath $probePath)) {
        throw "Sandbox probe script was not found: $probePath"
    }

    $winapp = Resolve-WinApp -ExplicitPath $WinAppPath
    $beforeSandboxIds = @(Get-SandboxIds)
    if ($beforeSandboxIds.Count -gt 0) {
        throw "A Windows Sandbox is already running ($($beforeSandboxIds -join ', ')). Close it before running the isolated regression."
    }

    $resultPath = Join-Path $tempDir "ui-smoke-result.json"

    $sandboxId = [guid]::NewGuid().ToString()
    & wsb.exe start --id $sandboxId --raw | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to start a dedicated Windows Sandbox."
    }

    & $winapp target push sandbox $resolvedAppDir WithWindows --expect-sandbox $sandboxId --json | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to copy WithWindows to the Sandbox."
    }

    & $winapp target push sandbox $probePath ui-smoke-probe.ps1 --expect-sandbox $sandboxId --json | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to copy the UI smoke probe to the Sandbox."
    }

    & $winapp target exec sandbox `
        --expect-sandbox $sandboxId `
        --cwd "C:\WinApp\work" `
        -- powershell.exe `
            -NoLogo `
            -NoProfile `
            -NonInteractive `
            -ExecutionPolicy Bypass `
            -File "C:\WinApp\work\ui-smoke-probe.ps1" `
            -AppPath "C:\WinApp\work\WithWindows\WithWindows.exe" `
            -StartupTimeoutSeconds ([Math]::Max(15, $WarmupSeconds)) `
            -ResultPath "C:\WinApp\work\ui-smoke-result.json"
    $probeExitCode = $LASTEXITCODE

    $result = $null
    & $winapp target pull sandbox ui-smoke-result.json $resultPath --expect-sandbox $sandboxId --json | Out-Null
    if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $resultPath)) {
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    }

    if ($probeExitCode -ne 0) {
        if ($null -ne $result -and -not [string]::IsNullOrWhiteSpace($result.Error)) {
            throw "UI smoke probe failed inside the Sandbox: $($result.Error)"
        }

        throw "UI smoke probe failed inside the Sandbox."
    }

    if ($null -eq $result) {
        throw "Failed to pull the UI smoke result from the Sandbox."
    }

    if (-not $result.Success) {
        throw "UI smoke probe reported failure: $($result.Error)"
    }

    if (-not $result.ProcessResponsive) {
        throw "WithWindows is not responding in the Sandbox."
    }

    $navigationIds = @(
        "NavItemNotepad",
        "NavItemTodo",
        "NavItemAi_chat",
        "NavItemScheduled",
        "NavItemDisplay",
        "SettingsItem"
    )
    foreach ($id in $navigationIds) {
        if (@($result.Navigation | Where-Object NavId -eq $id).Count -eq 0) {
            throw "Navigation smoke test did not complete $id."
        }
    }

    if (-not $result.ClosedToTray) {
        throw "Closing the main window did not hide it to the tray."
    }

    if (-not $result.TrayAvailable) {
        throw "Tray icon was not available after closing the main window."
    }

    if (-not $result.TrayStartupPassed) {
        throw "--tray startup did not stay hidden and responsive with a tray icon."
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
    $submenuIds = @(
        "TrayItemSwitchDisplay",
        "TrayItemSwitchTheme"
    )
    $firstRows = @($result.Rows | Where-Object Label -eq "first")
    $secondRows = @($result.Rows | Where-Object Label -eq "second")
    $firstSubmenuRows = @($result.Rows | Where-Object Label -eq "first-submenu")
    $secondSubmenuRows = @($result.Rows | Where-Object Label -eq "second-submenu")

    foreach ($id in $topLevelIds) {
        if (@($firstRows | Where-Object Id -eq $id).Count -eq 0) {
            throw "First menu is missing $id."
        }

        if (@($secondRows | Where-Object Id -eq $id).Count -eq 0) {
            throw "Second menu is missing $id."
        }
    }

    foreach ($id in $submenuIds) {
        if (@($firstSubmenuRows | Where-Object Id -eq $id).Count -eq 0) {
            throw "First submenu is missing $id."
        }

        if (@($secondSubmenuRows | Where-Object Id -eq $id).Count -eq 0) {
            throw "Second submenu is missing $id."
        }
    }

    Assert-HeightStability -Rows $firstRows -Label "first menu"
    Assert-HeightStability -Rows $secondRows -Label "second menu"
    Assert-HeightStability -Rows $firstSubmenuRows -Label "first submenu"
    Assert-HeightStability -Rows $secondSubmenuRows -Label "second submenu"

    $firstAverage = ($firstRows | ForEach-Object { [double]$_.HeightDip } | Measure-Object -Average).Average
    $secondAverage = ($secondRows | ForEach-Object { [double]$_.HeightDip } | Measure-Object -Average).Average
    if ([math]::Abs($firstAverage - $secondAverage) -gt 2.0) {
        throw "First and second menu densities differ by more than 2 DIP."
    }

    $firstSubmenuAverage = ($firstSubmenuRows | ForEach-Object { [double]$_.HeightDip } | Measure-Object -Average).Average
    $secondSubmenuAverage = ($secondSubmenuRows | ForEach-Object { [double]$_.HeightDip } | Measure-Object -Average).Average
    if ([math]::Abs($firstSubmenuAverage - $secondSubmenuAverage) -gt 2.0) {
        throw "First and second submenu densities differ by more than 2 DIP."
    }

    if ([math]::Abs($firstAverage - $firstSubmenuAverage) -gt 2.0) {
        throw "Menu and submenu densities differ by more than 2 DIP."
    }

    $testSucceeded = $true
    Write-Host "Sandbox UI smoke regression passed."
    $result.Navigation |
        Select-Object NavId, TargetId |
        Format-Table -AutoSize
    $result.Rows |
        Select-Object Label, Id, HeightPx, HeightDip |
        Format-Table -AutoSize
}
finally {
    if ($null -ne $sandboxId) {
        if (-not $testSucceeded -and $null -ne $winapp) {
            try {
                Save-SandboxFailureArtifacts -WinApp $winapp -SandboxId $sandboxId -WorkDir $tempDir
            }
            catch {
                Write-Warning "Failed to collect Sandbox failure artifacts."
            }
        }

        if ($KeepSandbox) {
            Write-Host "Sandbox kept for debugging: $sandboxId"
        }
        else {
            $stopSucceeded = $false
            for ($attempt = 1; $attempt -le 3; $attempt++) {
                try {
                    & wsb.exe stop --id $sandboxId --raw | Out-Null
                    if ($LASTEXITCODE -eq 0) {
                        $stopSucceeded = $true
                        break
                    }
                }
                catch {
                }

                Start-Sleep -Seconds 1
            }

            if (-not $stopSucceeded) {
                $sandboxStopFailed = $true
                Write-Warning "Failed to stop Sandbox $sandboxId after 3 attempts."
            }
        }
    }

    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force
    }
}

if ($sandboxStopFailed) {
    throw "UI smoke test finished, but the dedicated Sandbox could not be stopped."
}
