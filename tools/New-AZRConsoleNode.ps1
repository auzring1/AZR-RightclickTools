<#
.SYNOPSIS
    Adds the AZR Tools node (a welcome page under Assets and Compliance) to a ConfigMgr console. Experimental.
.DESCRIPTION
    The console shows a node whose view is the console's own HomePageView with one tile; the tile is a WPF control from AZRNode.dll that this script
    compiles from installer\ConsoleNode\WelcomeTile.cs with the C# compiler that ships with Windows (csc.exe, .NET Framework 4). The control derives
    from the console's HomepageTileControlBase, so the compile references the console's AdminUI.ViewCommon.dll (a plain control crashed the console). It then writes the node
    XML to <ConsoleDir>\XmlStorage\Extensions\Nodes\<parent node GUID>\AZR Tools Node.xml and the assembly to <ConsoleDir>\bin\AZRNode.dll.
    Use -Remove to take the node out again. Needs Windows PowerShell 5.1 for the compile; with -NoCompile only the XML is written (tests).
.PARAMETER ResourceAssembly
    File name of the resource assembly in the console's bin folder that holds the node's name and description strings (AZRIcons.dll, see
    New-AZRIconAssembly.ps1). Without it the node XML uses the plain texts.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InstallDir,
    [Parameter(Mandatory)][string]$ConsoleDir,
    [string]$ResourceAssembly,
    [string]$IconName = 'Azr',
    [switch]$Remove,
    [switch]$NoCompile
)
$ErrorActionPreference = 'Stop'

# The Overview node of Assets and Compliance: extension nodes go in a folder with this name and appear under it.
$parentGuid = 'f10d0965-4b26-4e37-aab5-5400fbbc8eaa'
$nodeGuid = '7b0e1b6c-5a54-4d0a-9d1e-3c8f0a2f6a21'
$nodeFolder = [System.IO.Path]::Combine($ConsoleDir, 'XmlStorage', 'Extensions', 'Nodes', $parentGuid)
$nodeFile = [System.IO.Path]::Combine($nodeFolder, 'AZR Tools Node.xml')
$dll = [System.IO.Path]::Combine($ConsoleDir, 'bin', 'AZRNode.dll')

function Remove-AZRNodeFiles {
    foreach ($f in $nodeFile, $dll) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
    # A folder this node created is removed with it; one that holds other extensions' nodes stays.
    if ((Test-Path -LiteralPath $nodeFolder) -and -not (Get-ChildItem -LiteralPath $nodeFolder -Force)) { Remove-Item -LiteralPath $nodeFolder -Force }
}

function ConvertTo-AZRXmlText([string]$Text) { [System.Security.SecurityElement]::Escape($Text) }

# The node: the console's HomePageView with one tile whose control is ours (the same shape the console's own Lifecycle node uses).
function New-AZRNodeXml {
    $res = if ($ResourceAssembly) { ConvertTo-AZRXmlText $ResourceAssembly } else { $null }
    $name = if ($res) { 'NodeName' } else { 'AZR Tools' }
    $desc = if ($res) { 'NodeDescription' } else { 'AZR Tools welcome page, dashboards and settings' }
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('<?xml version="1.0" encoding="utf-8"?>')
    $lines.Add("<RootNodeDescription xmlns:xsi=`"http://www.w3.org/2001/XMLSchema-instance`" xmlns:xsd=`"http://www.w3.org/2001/XMLSchema`" NamespaceGuid=`"$nodeGuid`" Id=`"$nodeGuid`" DisplayName=`"$name`" Description=`"$desc`">")
    if ($res) {
        $lines.Add('  <ResourceAssembly>')
        $lines.Add("    <Assembly>$res</Assembly>")
        $lines.Add('    <Type>AZRIcons.Resources.resources</Type>')
        $lines.Add('  </ResourceAssembly>')
        $lines.Add('  <ImagesDescription>')
        $lines.Add('    <ResourceAssembly>')
        $lines.Add("      <Assembly>$res</Assembly>")
        $lines.Add('      <Type>AZRIcons.Resources.resources</Type>')
        $lines.Add('    </ResourceAssembly>')
        $lines.Add("    <ImageResourceName>$(ConvertTo-AZRXmlText $IconName)</ImageResourceName>")
        $lines.Add('  </ImagesDescription>')
    }
    $lines.Add('  <ViewAssemblyDescriptions>')
    $lines.Add('    <ViewAssemblyDescription>')
    $lines.Add('      <Assembly>AdminUI.HomePageView.dll</Assembly>')
    $lines.Add('      <Type>Microsoft.ConfigurationManagement.AdminConsole.HomePageView.ViewDescription</Type>')
    $lines.Add('      <CustomData>')
    $lines.Add('        <HomePageConfigurationData xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">')
    $lines.Add('          <TileList>')
    $lines.Add('            <TileDescription>')
    $lines.Add('              <AlternateUris />')
    $lines.Add($(if ($res) { '              <Title>WelcomeTitle</Title>' } else { '              <Title>AZR Tools</Title>' }))
    if ($res) {
        $lines.Add('              <ResourceAssembly>')
        $lines.Add("                <Assembly>$res</Assembly>")
        $lines.Add('                <Type>AZRIcons.Resources.resources</Type>')
        $lines.Add('              </ResourceAssembly>')
    }
    $lines.Add('              <TileControlAssembly>')
    $lines.Add('                <Assembly>AZRNode.dll</Assembly>')
    $lines.Add('                <Type>AZR.ConsoleNode.WelcomeTile</Type>')
    $lines.Add('              </TileControlAssembly>')
    $lines.Add('              <PrimaryUri xsi:nil="true" />')
    $lines.Add('              <UnhandledErrorUri xsi:nil="true" />')
    $lines.Add('            </TileDescription>')
    $lines.Add('          </TileList>')
    $lines.Add('        </HomePageConfigurationData>')
    $lines.Add('      </CustomData>')
    $lines.Add('    </ViewAssemblyDescription>')
    $lines.Add('  </ViewAssemblyDescriptions>')
    $lines.Add('</RootNodeDescription>')
    $lines -join "`r`n"
}

if ($Remove) { Remove-AZRNodeFiles; Write-Host 'Removed the AZR Tools node.'; return }

if (-not $NoCompile) {
    if ($PSVersionTable.PSEdition -eq 'Core') { throw 'New-AZRConsoleNode.ps1 needs Windows PowerShell 5.1 (powershell.exe) to compile.' }
    $source = [System.IO.Path]::Combine($InstallDir, 'installer', 'ConsoleNode', 'WelcomeTile.cs')
    if (-not (Test-Path -LiteralPath $source)) { throw "Missing $source." }
    $framework = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    $csc = Join-Path $framework 'csc.exe'
    $wpf = Join-Path $framework 'WPF'
    foreach ($p in $csc, (Join-Path $wpf 'PresentationFramework.dll')) { if (-not (Test-Path -LiteralPath $p)) { throw "Not found: $p" } }
    $work = Join-Path ([System.IO.Path]::GetTempPath()) ('azr-node-' + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $work | Out-Null
    try {
        $built = Join-Path $work 'AZRNode.dll'
        # System.Xaml.dll lives next to csc.exe; the WPF assemblies are in the WPF subfolder.
        $baseRefs = @('System.dll', 'System.Core.dll', 'System.Xaml.dll') + @('PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll' | ForEach-Object { Join-Path $wpf $_ })
        # The tile derives from the console's HomepageTileControlBase, so the console's own assemblies are references. Try the two it needs
        # first; when the compiler asks for more (a type in another assembly), give it every managed console assembly.
        $consoleBin = [System.IO.Path]::Combine($ConsoleDir, 'bin')
        $viewCommon = Join-Path $consoleBin 'AdminUI.ViewCommon.dll'
        if (-not (Test-Path -LiteralPath $viewCommon)) { throw "Not found: $viewCommon (is this the console folder?)" }
        $minimal = @($viewCommon) + @(Get-ChildItem -LiteralPath $consoleBin -Filter 'Microsoft.ConfigurationManagement.ManagementProvider.dll' | ForEach-Object { $_.FullName })
        $attempts = @(, $minimal)
        $managed = New-Object System.Collections.Generic.List[string]
        foreach ($f in @(Get-ChildItem -LiteralPath $consoleBin -File | Where-Object { $_.Name -match '^(AdminUI|Microsoft\.ConfigurationManagement|Microsoft\.EnterpriseManagement)' -and $_.Extension -in '.dll', '.exe' })) {
            try { [void][System.Reflection.AssemblyName]::GetAssemblyName($f.FullName); $managed.Add($f.FullName) } catch { }
        }
        $attempts += , @($managed)
        $output = $null
        foreach ($consoleRefs in $attempts) {
            if (Test-Path -LiteralPath $built) { Remove-Item -LiteralPath $built -Force }
            $refs = $baseRefs + @($consoleRefs)
            $output = & $csc /nologo /target:library "/out:$built" ($refs | ForEach-Object { "/reference:$_" }) $source 2>&1
            if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $built)) { break }
        }
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $built)) { throw "csc.exe failed: $($output -join ' ')" }
        New-Item -ItemType Directory -Path ([System.IO.Path]::GetDirectoryName($dll)) -Force | Out-Null
        Copy-Item -LiteralPath $built -Destination $dll -Force
    }
    finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}

$xml = New-AZRNodeXml
[void][xml]$xml   # throws if not well-formed
New-Item -ItemType Directory -Path $nodeFolder -Force | Out-Null
[System.IO.File]::WriteAllText($nodeFile, $xml, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "AZR Tools node: $nodeFile"
