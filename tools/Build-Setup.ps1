<#
.SYNOPSIS
    Builds the setup program (AZR-Tools-Setup-<version>.exe) with Inno Setup from a packaged folder.
.DESCRIPTION
    PkgDir holds app\ (AZR.exe), src\, tools\, installer\, README.md and LICENSE, the same layout as the AZR-Tools zip.
    Inno Setup is installed with Chocolatey when it is missing (the GitHub Windows runners have Chocolatey).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$PkgDir,
    [Parameter(Mandatory)][string]$OutDir
)
$ErrorActionPreference = 'Stop'
$iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path -LiteralPath $iscc)) {
    choco install innosetup -y --no-progress | Out-Host
    if (-not (Test-Path -LiteralPath $iscc)) { throw "Inno Setup was not found at $iscc after installing it." }
}
$script = Join-Path $PSScriptRoot '..\installer\AZR-Setup.iss'
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
& $iscc "/DVersion=$Version" "/DPkgDir=$((Resolve-Path $PkgDir).Path)" "/DOutDir=$((Resolve-Path $OutDir).Path)" $script | Out-Host
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
$setup = Join-Path (Resolve-Path $OutDir).Path "AZR-Tools-Setup-$Version.exe"
if (-not (Test-Path -LiteralPath $setup)) { throw "The setup program was not created: $setup" }
Write-Host "Built $setup ($([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB)"
$setup
