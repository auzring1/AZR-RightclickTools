<#
.SYNOPSIS
    Builds AZRIcons.dll, the resource assembly that gives the AZR Tools console menu its icons.
.DESCRIPTION
    The ConfigMgr console takes menu icons from a .NET assembly: the extension XML names the assembly and a resource, and the console loads the
    assembly from its bin folder. This script packs every PNG in IconDir into such an assembly (one System.Drawing.Bitmap resource per file,
    named after the file) using the C# compiler that ships with Windows (csc.exe of .NET Framework 4), so no developer tools are needed.
    It must run in Windows PowerShell 5.1: only .NET Framework can write Bitmap resources the console can read.
    The result is checked by loading it back and reading every icon.
.OUTPUTS
    The number of icons in the assembly.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$IconDir,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'New-AZRIconAssembly.ps1 needs Windows PowerShell 5.1 (powershell.exe), not PowerShell 7.' }

$pngs = @(Get-ChildItem -LiteralPath $IconDir -Filter '*.png' -File)
if (-not $pngs) { throw "No .png icons in $IconDir." }
$csc = Join-Path ([System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "The .NET Framework C# compiler was not found at $csc." }
Add-Type -AssemblyName System.Drawing

$resourceName = 'AZRIcons.Resources.resources'   # the extension XML refers to this name (Build-ConsoleExtension.ps1)
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('azr-icons-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $resFile = Join-Path $work $resourceName
    $writer = New-Object System.Resources.ResourceWriter($resFile)
    try {
        foreach ($png in $pngs) {
            $stream = New-Object System.IO.MemoryStream(, [System.IO.File]::ReadAllBytes($png.FullName))
            $image = [System.Drawing.Image]::FromStream($stream)
            $bitmap = New-Object System.Drawing.Bitmap($image)   # a copy, so the stream can go
            $writer.AddResource([System.IO.Path]::GetFileNameWithoutExtension($png.Name), $bitmap)
            $image.Dispose(); $stream.Dispose()
        }
        # Text the console nodes refer to by name (see New-AZRConsoleNode.ps1).
        $strings = @{ NodeName = 'AZR Tools'; NodeDescription = 'AZR Tools welcome page, dashboards and settings'; WelcomeTitle = 'AZR Tools' }
        foreach ($key in $strings.Keys) { $writer.AddResource($key, [string]$strings[$key]) }
        $writer.Generate()
    }
    finally { $writer.Dispose() }

    $source = Join-Path $work 'AZRIcons.cs'
    Set-Content -LiteralPath $source -Encoding ASCII -Value @'
using System.Reflection;
[assembly: AssemblyTitle("AZR Tools menu icons")]
[assembly: AssemblyVersion("1.0.0.0")]
namespace AZRIcons { internal static class Marker { } }
'@
    $built = Join-Path $work 'AZRIcons.dll'
    $output = & $csc /nologo /target:library "/out:$built" "/resource:$resFile,$resourceName" /reference:System.Drawing.dll $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $built)) { throw "csc.exe failed: $($output -join ' ')" }

    # Read every icon back the way the console will: through a ResourceManager on the assembly.
    $bytes = [System.IO.File]::ReadAllBytes($built)
    $asm = [System.Reflection.Assembly]::Load($bytes)
    $manager = New-Object System.Resources.ResourceManager('AZRIcons.Resources', $asm)
    foreach ($png in $pngs) {
        $name = [System.IO.Path]::GetFileNameWithoutExtension($png.Name)
        if ($manager.GetObject($name) -isnot [System.Drawing.Bitmap]) { throw "The icon '$name' did not read back as a bitmap." }
    }
    if ($manager.GetString('NodeName') -ne 'AZR Tools') { throw 'The node name string did not read back.' }
    New-Item -ItemType Directory -Path (Split-Path -Parent $OutputPath) -Force | Out-Null
    Copy-Item -LiteralPath $built -Destination $OutputPath -Force
    $pngs.Count
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
