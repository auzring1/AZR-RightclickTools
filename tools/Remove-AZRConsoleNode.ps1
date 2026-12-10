<#
.SYNOPSIS
    Takes the experimental AZR Tools console node out of a ConfigMgr console (setup 0.6.2 and 0.6.3 could add it).
.DESCRIPTION
    Clicking that node closed the console on Austin's machine (NullReferenceException in the console's HomePageView, 2026-12-10), so the setup no
    longer adds it and removes it on every install, upgrade and uninstall. This deletes <ConsoleDir>\XmlStorage\Extensions\Nodes\<Assets and
    Compliance overview GUID>\AZR Tools Node.xml and <ConsoleDir>\bin\AZRNode.dll. Nothing else is touched. Run it by hand if the console closes
    whenever it opens the AZR Tools node: close the console, run this, open the console.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ConsoleDir)
$ErrorActionPreference = 'Stop'

$parentGuid = 'f10d0965-4b26-4e37-aab5-5400fbbc8eaa'   # the Assets and Compliance overview node: extension nodes live in a folder with this name
$nodeFolder = [System.IO.Path]::Combine($ConsoleDir, 'XmlStorage', 'Extensions', 'Nodes', $parentGuid)
$removed = @()
foreach ($f in [System.IO.Path]::Combine($nodeFolder, 'AZR Tools Node.xml'), [System.IO.Path]::Combine($ConsoleDir, 'bin', 'AZRNode.dll')) {
    if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force; $removed += $f }
}
# A folder this node created is removed with it; one that holds other extensions' nodes stays.
if ((Test-Path -LiteralPath $nodeFolder) -and -not (Get-ChildItem -LiteralPath $nodeFolder -Force)) { Remove-Item -LiteralPath $nodeFolder -Force }
if ($removed) { Write-Host ('Removed the old AZR Tools node: ' + ($removed -join ', ')) } else { Write-Host 'No AZR Tools node to remove.' }
