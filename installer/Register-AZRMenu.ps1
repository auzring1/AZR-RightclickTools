<#
.SYNOPSIS
    Adds the AZR Tools right-click menu to a ConfigMgr console. Run by the setup program, not by hand.
.DESCRIPTION
    Generates the console extension XML from the installed Actions.psd1 and Nodes.psd1 and writes it under
    <ConsoleDir>\XmlStorage\Extensions\Actions\<node GUID>\. The menu goes to the known device and collection folders and to every other
    console folder that looks like a device collection node (see Select-AZRCollectionNodeFolder). Everything it does is written to -LogPath.
    It exits with a non-zero code when the menu could not be written, so the setup program can say so.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InstallDir,
    [Parameter(Mandatory)][string]$ConsoleDir,
    [string]$LogPath,
    # Also add the experimental AZR Tools node (a welcome page) to Assets and Compliance; without it a node from an earlier setup is removed.
    [switch]$WithNode
)
$ErrorActionPreference = 'Stop'
# Get-AZRConsoleNodes.ps1 is dot-sourced below and has its own $ConsoleDir, which would replace this one, so keep a copy.
$consoleFolder = $ConsoleDir

# This script is meant for Windows PowerShell 5.1. When something else started it (a PowerShell 7 session, a build agent) the PSModulePath it
# inherited points at PowerShell 7 modules, and Windows PowerShell then cannot load its own core cmdlets such as Import-PowerShellDataFile.
if ($PSVersionTable.PSVersion.Major -le 5) {
    $env:PSModulePath = (@(
            (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
            (Join-Path $env:ProgramFiles 'WindowsPowerShell\Modules'),
            (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\Modules')
        )) -join ';'
}

function Write-Log([string]$Text) {
    if ($LogPath) { Add-Content -LiteralPath $LogPath -Value ("{0:u} {1}" -f (Get-Date), $Text) -Encoding UTF8 }
    Write-Host $Text
}

try {
    if ($LogPath) { Set-Content -LiteralPath $LogPath -Value '' -Encoding UTF8 }
    Write-Log "Registering the AZR Tools menu: install folder '$InstallDir', console folder '$ConsoleDir'"
    if (-not (Test-Path -LiteralPath $ConsoleDir)) { throw "The ConfigMgr console folder '$ConsoleDir' does not exist." }
    $appExe = Join-Path $InstallDir 'App\AZR.exe'
    $launcher = Join-Path $InstallDir 'Launcher\Invoke-AZRLauncher.ps1'
    $manifest = Join-Path $InstallDir 'Actions.psd1'
    $nodesFile = Join-Path $InstallDir 'Nodes.psd1'
    $tools = Join-Path $InstallDir 'tools'
    foreach ($p in $appExe, $launcher, $manifest, $nodesFile, (Join-Path $tools 'Build-ConsoleExtension.ps1'), (Join-Path $tools 'Get-AZRConsoleNodes.ps1')) {
        if (-not (Test-Path -LiteralPath $p)) { throw "Missing installed file: $p" }
    }

    $actionsDir = Join-Path $ConsoleDir 'XmlStorage\Extensions\Actions'
    New-Item -ItemType Directory -Path $actionsDir -Force | Out-Null

    # A console can keep several node folders for collections; the menu goes to every folder that looks like one.
    $extra = @()
    try {
        . (Join-Path $tools 'Get-AZRConsoleNodes.ps1')
        $known = @()
        foreach ($n in (Import-PowerShellDataFile -Path $nodesFile).Values) { $known += @($n.Guid) + @($n.AlsoGuids) }
        $extra = @(Select-AZRCollectionNodeFolder -Node @(Get-AZRConsoleNodeInfo -ActionsPath $actionsDir) -ExcludeGuid ($known | Where-Object { $_ }))
    }
    catch { Write-Log "Could not scan the console for collection folders: $($_.Exception.Message)" }
    $collectionGuid = (Import-PowerShellDataFile -Path $nodesFile).Collection.Guid
    Write-Log ("Collection menu goes to: {0}{1}" -f $collectionGuid, $(if ($extra) { ' and ' + ($extra -join ', ') } else { ' (no other collection folders found in this console)' }))

    # Menu icons: a small assembly in the console's bin folder that the menu XML refers to. When it cannot be built the menu is written without icons.
    $iconAssembly = $null
    $iconDll = Join-Path $consoleFolder 'bin\AZRIcons.dll'
    $iconDir = Join-Path $InstallDir 'icons'
    try {
        if (-not (Test-Path -LiteralPath (Join-Path $consoleFolder 'bin'))) { throw "the console has no bin folder at $consoleFolder" }
        try { $count = & (Join-Path $tools 'New-AZRIconAssembly.ps1') -IconDir $iconDir -OutputPath $iconDll }
        catch [System.IO.IOException] {
            # The console is open and holds the old file: keep it, it still has the icons.
            if (-not (Test-Path -LiteralPath $iconDll)) { throw }
            $count = 'the existing'; Write-Log "The icon assembly is in use (the console is open?), so the existing one stays: $($_.Exception.Message)"
        }
        $iconAssembly = 'AZRIcons.dll'
        Write-Log "Icons: $iconDll ($count icons)"
    }
    catch { Write-Log "Icons: none, the menu is written without them ($($_.Exception.Message))" }

    # What the welcome page and the other tools read about this installation.
    try {
        $dataDir = Join-Path $env:ProgramData 'AZR-RightClickTools'
        New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
        $version = try { (Get-Item -LiteralPath $appExe).VersionInfo.ProductVersion } catch { '' }
        Set-Content -LiteralPath (Join-Path $dataDir 'install.txt') -Encoding UTF8 -Value @("InstallDir=$InstallDir", "ConsoleDir=$consoleFolder", "Version=$version")
    }
    catch { Write-Log "Could not write install.txt: $($_.Exception.Message)" }

    # The node in the console tree (a compiled welcome page); only when asked for. Without it, a node from an earlier setup is taken out
    # (setup 0.6.2 and 0.6.3 wrote one whose tile made the console close when it was opened).
    if ($WithNode) {
        try {
            $nodeArgs = @{ InstallDir = $InstallDir; ConsoleDir = $consoleFolder }
            if ($iconAssembly) { $nodeArgs.ResourceAssembly = $iconAssembly }
            & (Join-Path $tools 'New-AZRConsoleNode.ps1') @nodeArgs | Out-Null
            Write-Log 'Console node: added (Assets and Compliance > AZR Tools)'
        }
        catch { Write-Log "Console node: not added ($($_.Exception.Message))" }
    }
    else {
        try { & (Join-Path $tools 'Remove-AZRConsoleNode.ps1') -ConsoleDir $consoleFolder | Out-Null; Write-Log 'Console node: not selected (an older one is removed)' }
        catch { Write-Log "Console node: could not remove an old one ($($_.Exception.Message))" }
    }

    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('azr-' + [guid]::NewGuid())
    try {
        $build = @{ LauncherPath = $launcher; AppPath = $appExe; ExtraCollectionGuids = $extra; OutputPath = $tmp; ManifestPath = $manifest; NodesPath = $nodesFile }
        if ($iconAssembly) { $build.IconAssembly = $iconAssembly }
        & (Join-Path $tools 'Build-ConsoleExtension.ps1') @build
        Copy-Item -Path (Join-Path $tmp '*') -Destination $actionsDir -Recurse -Force
    }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }

    $written = @(Get-ChildItem -Path $actionsDir -Recurse -Filter 'AZR-RightClickTools.xml' -ErrorAction SilentlyContinue)
    if (-not $written) { throw "No menu file was written under $actionsDir." }
    $viaApp = 0; $viaPowerShell = 0
    foreach ($f in $written) {
        Write-Log "Menu XML: $($f.FullName)"
        foreach ($path in ([xml](Get-Content -LiteralPath $f.FullName -Raw)).SelectNodes('//Executable/FilePath')) {
            if ($path.InnerText -like '*AZR.exe') { $viaApp++ } else { $viaPowerShell++ }
        }
    }
    Write-Log ("AZR.exe installed: {0} menu entries open it, {1} still use PowerShell." -f $viaApp, $viaPowerShell)
    Write-Log 'Done. Restart the ConfigMgr console.'
}
catch {
    Write-Log "FAILED: $($_.Exception.Message) (at $($_.InvocationInfo.ScriptName) line $($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim()))"
    exit 1
}
