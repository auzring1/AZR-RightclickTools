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
