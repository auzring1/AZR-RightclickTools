<#
.SYNOPSIS
    CI check: installs the setup program silently against a fake ConfigMgr console, checks the result, uninstalls and checks again.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$SetupPath)
$ErrorActionPreference = 'Stop'
function Assert-That([bool]$Condition, [string]$Message) { if (-not $Condition) { throw "Setup check failed: $Message" } }

$work = Join-Path $env:RUNNER_TEMP ('azr-setup-' + [guid]::NewGuid().ToString('N'))
$install = Join-Path $work 'Install'
$console = Join-Path $work 'AdminConsole'
$actions = Join-Path $console 'XmlStorage\Extensions\Actions'
$otherCollection = '99999999-8888-7777-6666-555555555555'
New-Item -ItemType Directory -Path (Join-Path $actions $otherCollection), (Join-Path $actions 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'), (Join-Path $console 'bin') -Force | Out-Null
# A folder of another extension that looks like a collection node, and one that does not; the first one must get the menu.
Set-Content -LiteralPath (Join-Path $actions "$otherCollection\Other.xml") -Value '<A DisplayName="Other"><P>##SUB:CollectionID## ##SUB:Name##</P></A>'
Set-Content -LiteralPath (Join-Path $actions 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee\Other.xml') -Value '<A DisplayName="Other"><P>##SUB:ResourceID##</P></A>'

function Invoke-Setup([string[]]$Arguments, [string]$What) {
    $p = Start-Process -FilePath $SetupPath -ArgumentList $Arguments -Wait -PassThru
    Assert-That ($p.ExitCode -eq 0) "$What exited with $($p.ExitCode)"
}

Invoke-Setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$install`"", "/CONSOLEDIR=`"$console`"", '/TASKS="consolenode"', "/LOG=`"$work\setup.log`"") 'Install'

foreach ($f in 'App\AZR.exe', 'Module\AZR.RightClickTools\AZR.RightClickTools.psd1', 'Launcher\Invoke-AZRLauncher.ps1', 'Actions.psd1', 'Nodes.psd1', 'tools\Build-ConsoleExtension.ps1', 'installer\Register-AZRMenu.ps1', 'unins000.exe') {
    Assert-That (Test-Path -LiteralPath (Join-Path $install $f)) "$f was not installed"
}
$log = Get-Content -LiteralPath (Join-Path $install 'install-menu.log') -Raw
Write-Host $log
Assert-That ($log -match '0 still use PowerShell') 'the menu still sends entries to PowerShell'
Assert-That ($log -match [regex]::Escape($otherCollection)) 'the extra collection folder was not found'
Assert-That (-not (Test-Path (Join-Path $actions 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee\AZR-RightClickTools.xml'))) 'a non-collection folder got the menu'
foreach ($guid in 'ed9dee86-eadd-4ac8-82a1-7234a4646e62', '3fd01cd1-9e01-461e-92cd-94866b8d1f39', $otherCollection) {
    $xml = Join-Path $actions "$guid\AZR-RightClickTools.xml"
    Assert-That (Test-Path -LiteralPath $xml) "no menu file for node $guid"
    $text = Get-Content -LiteralPath $xml -Raw
    Assert-That ($text -like "*$($install -replace '\\', '\')\App\AZR.exe*") "the menu for $guid does not point at the installed AZR.exe"
    Assert-That ($text -notmatch 'PowerShell\.exe') "the menu for $guid still starts PowerShell"
}
Assert-That ($log -match 'Icons: .*AZRIcons\.dll \(\d+ icons\)') 'the icon assembly was not built'
$iconDll = Join-Path $console 'bin\AZRIcons.dll'
Assert-That (Test-Path -LiteralPath $iconDll) 'AZRIcons.dll is not in the console bin folder'
# The icons read back as bitmaps the way the console reads them. The console is .NET Framework, so this runs in Windows PowerShell 5.1
# (PowerShell 7 cannot read Bitmap resources).
$readIcons = Join-Path $work 'read-icons.ps1'
Set-Content -LiteralPath $readIcons -Encoding ASCII -Value @'
param([string]$Dll)
Add-Type -AssemblyName System.Drawing
$asm = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($Dll))
$manager = New-Object System.Resources.ResourceManager('AZRIcons.Resources', $asm)
foreach ($name in 'Azr', 'ClientActions', 'SecurityTools') {
    $icon = $manager.GetObject($name)
    if ($icon -isnot [System.Drawing.Bitmap]) { Write-Output "NOT-BITMAP:$name"; exit 1 }
    Write-Output ("OK:{0} {1}x{2}" -f $name, $icon.Width, $icon.Height)
}
'@
$iconCheck = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $readIcons -Dll $iconDll
Write-Host ($iconCheck -join "`n")
Assert-That ($LASTEXITCODE -eq 0 -and ($iconCheck | Where-Object { $_ -like 'OK:Azr 32x32' })) 'the icons in AZRIcons.dll do not read back as 32x32 bitmaps'
$deviceMenu = Get-Content -LiteralPath (Join-Path $actions 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml') -Raw
Assert-That ($deviceMenu -match '<ImageResourceName>Azr</ImageResourceName>' -and $deviceMenu -match '<ImageResourceName>ClientActions</ImageResourceName>') 'the menu does not name its icons'
Assert-That ($deviceMenu -match '<Type>AZRIcons\.Resources\.resources</Type>') 'the menu does not name the icon resources'
# The experimental console node (selected above): its XML sits under the Assets and Compliance overview node, and the welcome control it names builds.
$nodeFile = Join-Path $console 'XmlStorage\Extensions\Nodes\f10d0965-4b26-4e37-aab5-5400fbbc8eaa\AZR Tools Node.xml'
$nodeDll = Join-Path $console 'bin\AZRNode.dll'
Assert-That ($log -match 'Console node: added') 'the console node was not added'
Assert-That ((Test-Path -LiteralPath $nodeFile) -and (Test-Path -LiteralPath $nodeDll)) 'the console node files are missing'
$nodeXml = [xml](Get-Content -LiteralPath $nodeFile -Raw)
Assert-That ($nodeXml.RootNodeDescription.ViewAssemblyDescriptions.ViewAssemblyDescription.Assembly -eq 'AdminUI.HomePageView.dll') 'the node does not use the console home page view'
Assert-That ($nodeXml.OuterXml -match 'AZR\.ConsoleNode\.WelcomeTile') 'the node does not name the welcome control'
$buildTile = Join-Path $work 'build-tile.ps1'
Set-Content -LiteralPath $buildTile -Encoding ASCII -Value @'
param([string]$Dll)
Add-Type -AssemblyName PresentationFramework
$asm = [System.Reflection.Assembly]::LoadFrom($Dll)
$tile = [Activator]::CreateInstance($asm.GetType('AZR.ConsoleNode.WelcomeTile', $true))
$tile.Measure((New-Object System.Windows.Size(1000, 700)))
Write-Output ("OK:{0} {1}" -f $tile.GetType().BaseType.Name, [math]::Round($tile.DesiredSize.Height))
'@
$tileCheck = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File $buildTile -Dll $nodeDll
Write-Host ($tileCheck -join "`n")
Assert-That ($LASTEXITCODE -eq 0 -and ($tileCheck | Where-Object { $_ -like 'OK:UserControl *' })) 'the welcome control could not be built'
Assert-That (Test-Path (Join-Path $env:ProgramData 'AZR-RightClickTools\install.txt')) 'install.txt was not written'
Assert-That (Test-Path (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'AZR Tools\AZR Tools.lnk')) 'the Start menu shortcut is missing'
$uninstallKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B5C2E7A4-3D1F-4B6A-9E0C-7A1D2F4C8E55}_is1'
Assert-That (Test-Path $uninstallKey) 'the uninstall entry for Apps & features is missing'
Write-Host ("Apps & features entry: {0} {1}" -f (Get-ItemProperty $uninstallKey).DisplayName, (Get-ItemProperty $uninstallKey).DisplayVersion)

# The installed app starts (demo data, no network).
$p = Start-Process -FilePath (Join-Path $install 'App\AZR.exe') -ArgumentList @('--page', 'action', '--computer', 'DEMO-PC01', '--action', 'HardwareInventory', '--demo') -PassThru
Assert-That ($p.WaitForExit(60000)) 'the installed AZR.exe did not finish'
Assert-That ($p.ExitCode -eq 0) "the installed AZR.exe exited with $($p.ExitCode)"

# The console API report runs (a fake console has no view classes, so the report is short but must be written).
$apiReport = Join-Path $work 'api.txt'
$api = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$install\tools\Get-AZRConsoleApi.ps1`"", '-ConsoleDir', "`"$console`"", '-OutputPath', "`"$apiReport`"") -Wait -PassThru
Assert-That ($api.ExitCode -eq 0) "Get-AZRConsoleApi.ps1 exited with $($api.ExitCode)"
Assert-That ((Get-Content -LiteralPath $apiReport -Raw) -match 'Loaded 0 console assemblies') 'the console API report was not written as expected'
# A path to bin\i386 (what SMS_ADMIN_UI_PATH holds on some consoles) is accepted and resolved to the console folder.
New-Item -ItemType Directory -Path (Join-Path $console 'bin\i386') -Force | Out-Null
$api = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$install\tools\Get-AZRConsoleApi.ps1`"", '-ConsoleDir', "`"$console\bin\i386`"", '-OutputPath', "`"$apiReport`"") -Wait -PassThru
Assert-That ($api.ExitCode -eq 0) "Get-AZRConsoleApi.ps1 given bin\i386 exited with $($api.ExitCode)"
Assert-That ((Get-Content -LiteralPath $apiReport -Raw) -match [regex]::Escape("Console folder: $console")) 'the console API report did not resolve bin\i386 to the console folder'
Remove-Item -LiteralPath (Join-Path $console 'bin\i386') -Force

# Upgrading with the node task off takes the node out again, and switching it back on puts it back (so the uninstall below has something to remove).
Invoke-Setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$install`"", "/CONSOLEDIR=`"$console`"", '/TASKS="!consolenode"') 'Upgrade over the same folder'
Assert-That (-not (Test-Path -LiteralPath $nodeFile) -and -not (Test-Path -LiteralPath $nodeDll)) 'the console node is still there after an upgrade without it'
Assert-That (Test-Path -LiteralPath $iconDll) 'the icon assembly went missing in the upgrade'
Invoke-Setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$install`"", "/CONSOLEDIR=`"$console`"", '/TASKS="consolenode"') 'Upgrade with the node'
Assert-That ((Test-Path -LiteralPath $nodeFile) -and (Test-Path -LiteralPath $nodeDll)) 'the console node was not added again'

$p = Start-Process -FilePath (Join-Path $install 'unins000.exe') -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -Wait -PassThru
Assert-That ($p.ExitCode -eq 0) "Uninstall exited with $($p.ExitCode)"
Start-Sleep -Seconds 3
Assert-That (-not (Get-ChildItem -Path $actions -Recurse -Filter 'AZR-RightClickTools.xml' -ErrorAction SilentlyContinue)) 'menu files are left in the console after uninstalling'
Assert-That (Test-Path (Join-Path $actions "$otherCollection\Other.xml")) 'the uninstaller removed another extension''s file'
Assert-That (-not (Test-Path (Join-Path $install 'App\AZR.exe'))) 'AZR.exe is left after uninstalling'
Assert-That (-not (Test-Path -LiteralPath $iconDll)) 'AZRIcons.dll is left in the console after uninstalling'
Assert-That (-not (Test-Path -LiteralPath $nodeFile) -and -not (Test-Path -LiteralPath $nodeDll)) 'the console node is left after uninstalling'
Assert-That (-not (Test-Path $uninstallKey)) 'the Apps & features entry is left after uninstalling'
Write-Host 'Setup check passed: install, upgrade and uninstall.'
