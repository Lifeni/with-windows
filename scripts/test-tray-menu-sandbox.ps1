param(
    [string] $AppDir,

    [string] $WinAppPath,

    [int] $WarmupSeconds = 10,

    [switch] $KeepSandbox
)

$ErrorActionPreference = "Stop"

Write-Warning "test-tray-menu-sandbox.ps1 is a compatibility entry point. Use test-ui-sandbox.ps1 for the full Sandbox UI suite."
& (Join-Path $PSScriptRoot "test-ui-sandbox.ps1") @PSBoundParameters
