<#
.SYNOPSIS
    Entry point started by the ConfigMgr console for each right-click action.
.NOTES
    The console passes values using ##SUB:...## substitution. Everything is validated again
    inside the module before use.
#>
[CmdletBinding()]
param(
    [string]$Action,
    [ValidateSet('Home', 'Laps')][string]$Page,
    [string]$ComputerName,
    [string]$CollectionId,
    [string]$SiteServer,
    [string]$Namespace,
    [string]$SiteCode
)
$ErrorActionPreference = 'Stop'

# Installed layout: <root>\Launcher\this.ps1 and <root>\Module\AZR.RightClickTools
# Repo layout:      src\Launcher\this.ps1     and src\AZR.RightClickTools
$candidates = @(
    (Join-Path $PSScriptRoot '..\Module\AZR.RightClickTools\AZR.RightClickTools.psd1'),
    (Join-Path $PSScriptRoot '..\AZR.RightClickTools\AZR.RightClickTools.psd1')
)
$manifest = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $manifest) { throw 'AZR.RightClickTools module not found next to the launcher.' }
$loadTimer = [System.Diagnostics.Stopwatch]::StartNew()
Import-Module $manifest -Force
& (Get-Module AZR.RightClickTools) { param($t) Write-AZRLog -Message ('Launcher: module loaded in {0:N1} s' -f $t) } $loadTimer.Elapsed.TotalSeconds

if ($Page) {
    # Dashboard pages need no target; used by the Start Menu shortcut.
    switch ($Page) { 'Home' { Show-AZRHome } 'Laps' { Show-AZRLapsDashboard } }
    return
}
if (-not $Action) { throw 'Specify -Action <id> (console menu) or -Page Home|Laps.' }

# '##SUB:__Namespace##' resolves to e.g. root\sms\site_ABC
if (-not $SiteCode -and $Namespace -match 'site_([A-Za-z0-9]{3})$') { $SiteCode = $Matches[1] }

$params = @{ Action = $Action }
foreach ($k in 'ComputerName', 'CollectionId', 'SiteServer', 'SiteCode') {
    $v = Get-Variable -Name $k -ValueOnly
    if ($v) { $params[$k] = $v }
}
Invoke-AZRAction @params
