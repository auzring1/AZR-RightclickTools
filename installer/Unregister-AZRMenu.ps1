<#
.SYNOPSIS
    Removes the AZR Tools menu from a ConfigMgr console. Run by the uninstaller, not by hand.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ConsoleDir)
$ErrorActionPreference = 'Stop'
$actionsDir = Join-Path $ConsoleDir 'XmlStorage\Extensions\Actions'
$removed = 0
Get-ChildItem -Path $actionsDir -Recurse -Filter 'AZR-RightClickTools.xml' -ErrorAction SilentlyContinue | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force
    $removed++
    # A folder this menu created (it holds nothing else) is removed with it; a folder with other extensions stays.
    $dir = Split-Path -Parent $_.FullName
    if (-not (Get-ChildItem -LiteralPath $dir -Force -ErrorAction SilentlyContinue)) { Remove-Item -LiteralPath $dir -Force -ErrorAction SilentlyContinue }
}
Write-Host "Removed $removed menu file(s) from $actionsDir."
# The icon assembly belongs to this menu. A console that is open keeps the file locked; it is then left (harmless) and the uninstall still succeeds.
$iconDll = Join-Path $ConsoleDir 'bin\AZRIcons.dll'
if (Test-Path -LiteralPath $iconDll) {
    try { Remove-Item -LiteralPath $iconDll -Force; Write-Host "Removed $iconDll." }
    catch { Write-Host "Could not remove $iconDll (the console is open?): $($_.Exception.Message)" }
}
# The experimental console node and the install note the welcome page reads.
try { & (Join-Path $PSScriptRoot '..\tools\New-AZRConsoleNode.ps1') -InstallDir (Split-Path -Parent $PSScriptRoot) -ConsoleDir $ConsoleDir -Remove | Out-Null }
catch { Write-Host "Could not remove the console node: $($_.Exception.Message)" }
Remove-Item -LiteralPath (Join-Path $env:ProgramData 'AZR-RightClickTools\install.txt') -Force -ErrorAction SilentlyContinue
