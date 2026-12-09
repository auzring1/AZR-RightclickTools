<#
.SYNOPSIS
    Installs AZR-RightClickTools on a workstation that has the ConfigMgr console.
.DESCRIPTION
    1. Copies the module and launcher to InstallDir.
    2. Generates the console extension XML and writes it to
       <ConsoleDir>\XmlStorage\Extensions\Actions\<node GUID>\.
    Restart the console afterwards.
.EXAMPLE
    .\Install-AZRRightClickTools.ps1
.EXAMPLE
    .\Install-AZRRightClickTools.ps1 -ConsoleDir 'D:\ConfigMgr\AdminConsole' -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'AZR-RightClickTools'),
    [string]$ConsoleDir,
    # Folder holding AZR.exe (from the release zip, or dotnet publish output). Defaults to <repo>\app.
    [string]$AppSource
)
$ErrorActionPreference = 'Stop'

# $PSScriptRoot is empty when the script text is pasted into a console or run via Invoke-Expression.
if ([string]::IsNullOrEmpty($PSScriptRoot)) {
    throw ('Install-AZRRightClickTools.ps1 must be run as a file, not pasted into a console. ' +
        'Clone or extract the repository, open an elevated PowerShell, cd into it and run: ' +
        '.\installer\Install-AZRRightClickTools.ps1  ' +
        "(if script execution is blocked, use: powershell -ExecutionPolicy Bypass -File .\installer\Install-AZRRightClickTools.ps1).")
}

function Get-AZRConsoleDir {
    if ($env:SMS_ADMIN_UI_PATH) {
        # e.g. C:\Program Files (x86)\Microsoft Configuration Manager\AdminConsole\bin
        $bin = $env:SMS_ADMIN_UI_PATH.TrimEnd('\')
        $root = Split-Path -Parent (Split-Path -Parent $bin)
        if ((Split-Path -Leaf $bin) -eq 'i386') { return $root }
        return Split-Path -Parent $bin
    }
    $null
}

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $ConsoleDir) { $ConsoleDir = Get-AZRConsoleDir }
if (-not $ConsoleDir -or -not (Test-Path -LiteralPath $ConsoleDir)) {
    throw 'ConfigMgr console not found. Install the console first or pass -ConsoleDir <path to AdminConsole>.'
}
$actionsDir = Join-Path $ConsoleDir 'XmlStorage\Extensions\Actions'

$srcModule   = Join-Path $repoRoot 'src\AZR.RightClickTools'
$srcLauncher = Join-Path $repoRoot 'src\Launcher\Invoke-AZRLauncher.ps1'
$srcManifest = Join-Path $repoRoot 'src\Actions.psd1'
$srcNodes    = Join-Path $repoRoot 'src\Nodes.psd1'
foreach ($p in $srcModule, $srcLauncher, $srcManifest, $srcNodes) { if (-not (Test-Path -LiteralPath $p)) { throw "Missing source: $p" } }

if (-not $AppSource) { $AppSource = Join-Path $repoRoot 'app' }
$hasApp = Test-Path -LiteralPath (Join-Path $AppSource 'AZR.exe')
$dstApp = Join-Path $InstallDir 'App'
$dstModule   = Join-Path $InstallDir 'Module\AZR.RightClickTools'
$dstLauncher = Join-Path $InstallDir 'Launcher'

if ($PSCmdlet.ShouldProcess($InstallDir, 'Copy module and launcher')) {
    New-Item -ItemType Directory -Path $dstModule, $dstLauncher -Force | Out-Null
    Copy-Item -Path (Join-Path $srcModule '*') -Destination $dstModule -Recurse -Force
    Copy-Item -Path $srcLauncher -Destination $dstLauncher -Force
    Copy-Item -Path $srcManifest -Destination $InstallDir -Force
    Copy-Item -Path $srcNodes -Destination $InstallDir -Force
    if ($hasApp) {
        New-Item -ItemType Directory -Path $dstApp -Force | Out-Null
        Copy-Item -Path (Join-Path $AppSource '*') -Destination $dstApp -Recurse -Force
    }
    else {
        Write-Host ''
        Write-Host "AZR.exe was NOT found in $AppSource." -ForegroundColor Red
        Write-Host '  Every menu item will open the slower PowerShell windows. This is the case when you install from the "Source code (zip)" of GitHub.' -ForegroundColor Red
        Write-Host '  Fix: download AZR-Tools.zip (the release build, it contains the app folder), extract it, and run this installer from there.' -ForegroundColor Red
        Write-Host ''
    }
    Get-ChildItem -Path $InstallDir -Recurse -File | Unblock-File
}

$launcherPath = Join-Path $dstLauncher 'Invoke-AZRLauncher.ps1'
if ($PSCmdlet.ShouldProcess($actionsDir, 'Write console extension XML')) {
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('azr-' + [guid]::NewGuid())
    try {
        # A console can keep several node folders for collections. Add the menu to every folder that looks like one, so a right-click on
        # a collection finds it wherever the console looks. The folders used are listed so a wrong guess is easy to see.
        $extraCollection = @()
        try {
            . (Join-Path $repoRoot 'tools\Get-AZRConsoleNodes.ps1')
            $known = @(); foreach ($n in (Import-PowerShellDataFile -Path $srcNodes).Values) { $known += @($n.Guid) + @($n.AlsoGuids) }
            $extraCollection = @(Select-AZRCollectionNodeFolder -Node @(Get-AZRConsoleNodeInfo -ActionsPath $actionsDir) -ExcludeGuid ($known | Where-Object { $_ }))
            $collectionGuid = (Import-PowerShellDataFile -Path $srcNodes).Collection.Guid
            Write-Host ("Collection menu goes to: {0}{1}" -f $collectionGuid, $(if ($extraCollection) { ' and ' + ($extraCollection -join ', ') } else { ' (no other collection folders found in this console)' })) -ForegroundColor Cyan
        }
        catch { Write-Warning "Could not scan the console for collection folders: $($_.Exception.Message)" }
        & (Join-Path $repoRoot 'tools\Build-ConsoleExtension.ps1') -LauncherPath $launcherPath -AppPath $(if ($hasApp) { Join-Path $dstApp 'AZR.exe' } else { '' }) -ExtraCollectionGuids $extraCollection -OutputPath $tmp -ManifestPath $srcManifest -NodesPath $srcNodes
        New-Item -ItemType Directory -Path $actionsDir -Force | Out-Null
        Copy-Item -Path (Join-Path $tmp '*') -Destination $actionsDir -Recurse -Force
    }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
# Start Menu shortcut for the dashboards home (the console XML mechanism cannot add nodes to the console tree).
if ($PSCmdlet.ShouldProcess('AZR Tools Start Menu shortcut', 'Create')) {
    try {
        $folder = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'AZR Tools'
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        $shell = New-Object -ComObject WScript.Shell
        $lnk = $shell.CreateShortcut((Join-Path $folder 'AZR Tools.lnk'))
        if ($hasApp) {
            $lnk.TargetPath = Join-Path $dstApp 'AZR.exe'
        }
        else {
            $lnk.TargetPath = (Join-Path $PSHOME 'powershell.exe')
            if (-not (Test-Path -LiteralPath $lnk.TargetPath)) { $lnk.TargetPath = 'powershell.exe' }
            $lnk.Arguments = '-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "{0}" -Page Home' -f $launcherPath
        }
        $lnk.Description = 'AZR Tools dashboards'
        $lnk.Save()
    }
    catch { Write-Warning "Could not create the Start Menu shortcut: $($_.Exception.Message)" }
}
# Self-check so a lab run shows immediately whether the install is usable.
if (-not $WhatIfPreference) {
    try {
        $mod = Import-Module (Join-Path $dstModule 'AZR.RightClickTools.psd1') -Force -PassThru -ErrorAction Stop
        Write-Host ("Module check OK: {0} functions load from {1}" -f $mod.ExportedFunctions.Count, $dstModule) -ForegroundColor Green
    }
    catch { Write-Warning "Module check FAILED: $($_.Exception.Message). The menu items would not work; see README 'Troubleshooting'." }
    $written = @(Get-ChildItem -Path $actionsDir -Recurse -Filter 'AZR-RightClickTools.xml' -ErrorAction SilentlyContinue)
    foreach ($f in $written) { Write-Host ("Menu XML: {0}" -f $f.FullName) }
    if (-not $written) { Write-Warning "No AZR-RightClickTools.xml found under $actionsDir." }
    # Say plainly which program each menu entry starts, so a missing AZR.exe cannot go unnoticed.
    $viaApp = 0; $viaPowerShell = 0
    foreach ($f in $written) {
        try {
            foreach ($path in ([xml](Get-Content -LiteralPath $f.FullName -Raw)).SelectNodes('//Executable/FilePath')) {
                if ($path.InnerText -like '*AZR.exe') { $viaApp++ } else { $viaPowerShell++ }
            }
        }
        catch { Write-Warning "Could not read $($f.FullName): $($_.Exception.Message)" }
    }
    if ($hasApp) {
        Write-Host ("AZR.exe installed: {0} menu entries open it, {1} still use PowerShell." -f $viaApp, $viaPowerShell) -ForegroundColor Green
    }
    else {
        Write-Host ("AZR.exe NOT installed: all {0} menu entries use PowerShell." -f ($viaApp + $viaPowerShell)) -ForegroundColor Red
    }
}
Write-Host "Installed to $InstallDir. Extension XML written under $actionsDir. Restart the ConfigMgr console." -ForegroundColor Green
Write-Host "No menu after restart? Run tools\Get-AZRConsoleNodes.ps1 and compare the GUIDs with src\Nodes.psd1 (see README 'Troubleshooting')." -ForegroundColor Yellow
