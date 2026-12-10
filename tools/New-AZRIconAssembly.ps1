<#
.SYNOPSIS
    Builds AZRIcons.dll, the resource assembly that gives the AZR Tools console menu its icons.
.DESCRIPTION
    The ConfigMgr console takes menu icons from a .NET assembly: the extension XML names the assembly and a resource, and the console loads the
    assembly from its bin folder. This script packs every PNG in IconDir into such an assembly (one System.Drawing.Icon resource per file, named
    after the file, with a 16x16 and a 32x32 image) using the C# compiler that ships with Windows (csc.exe of .NET Framework 4), so no developer
    tools are needed. The resources are icons, not bitmaps: that is what the one extension known to show its menu icons stores, and a bitmap
    resource was shown as no icon at all in the lab (2026-12-10).
    It must run in Windows PowerShell 5.1: only .NET Framework can write Icon resources the console can read.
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

# One .ico (a 16x16 and a 32x32 image, 32-bit with alpha, stored as classic DIBs that every Windows version reads) made from a PNG.
function New-AZRIcon([System.Drawing.Image]$Source) {
    $sizes = 16, 32
    $images = @()
    foreach ($size in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.DrawImage($Source, 0, 0, $size, $size)
        $g.Dispose()
        $data = $bmp.LockBits((New-Object System.Drawing.Rectangle(0, 0, $size, $size)), [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $pixels = New-Object byte[] ($size * $size * 4)
        for ($row = 0; $row -lt $size; $row++) {   # a DIB stores its rows bottom to top
            [System.Runtime.InteropServices.Marshal]::Copy([IntPtr]($data.Scan0.ToInt64() + $row * $data.Stride), $pixels, ($size - 1 - $row) * $size * 4, $size * 4)
        }
        $bmp.UnlockBits($data); $bmp.Dispose()
        $mask = New-Object byte[] ($size * ([int][math]::Ceiling($size / 32.0) * 4))   # all zero: the alpha channel does the masking
        $ms = New-Object System.IO.MemoryStream
        $w = New-Object System.IO.BinaryWriter($ms)
        $w.Write([int]40); $w.Write([int]$size); $w.Write([int]($size * 2)); $w.Write([int16]1); $w.Write([int16]32)
        $w.Write([int]0); $w.Write([int]($pixels.Length + $mask.Length)); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
        $w.Write($pixels); $w.Write($mask); $w.Flush()
        $images += , $ms.ToArray()
        $w.Dispose()
    }
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $w.Write([byte]$sizes[$i]); $w.Write([byte]$sizes[$i]); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$images[$i].Length); $w.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $w.Write($image) }
    $w.Flush()
    New-Object System.Drawing.Icon((New-Object System.IO.MemoryStream(, $ms.ToArray())))
}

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
            $icon = New-AZRIcon $image
            $writer.AddResource([System.IO.Path]::GetFileNameWithoutExtension($png.Name), $icon)
            $image.Dispose(); $stream.Dispose()
        }
        # Text for a console node (node name and description); kept for when the node comes back.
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
        $icon = $manager.GetObject($name)
        if ($icon -isnot [System.Drawing.Icon]) { throw "The icon '$name' did not read back as an icon." }
        foreach ($size in 16, 32) {
            $sized = New-Object System.Drawing.Icon($icon, $size, $size)
            if ($sized.Width -ne $size) { throw "The icon '$name' has no ${size}x$size image." }
        }
    }
    if ($manager.GetString('NodeName') -ne 'AZR Tools') { throw 'The node name string did not read back.' }
    New-Item -ItemType Directory -Path (Split-Path -Parent $OutputPath) -Force | Out-Null
    Copy-Item -LiteralPath $built -Destination $OutputPath -Force
    $pngs.Count
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
