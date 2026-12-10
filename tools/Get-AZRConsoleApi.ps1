<#
.SYNOPSIS
    Writes a report of the ConfigMgr console's own view classes, so an AZR Tools node (a welcome page in the console tree) can be written against them.
.DESCRIPTION
    A custom node in the console tree is a small .NET assembly that derives from the console's view classes. Those classes are not published as a
    package, so this script reads them from your installed console (Reflection only, nothing is changed) and lists their namespaces, base types and
    members, plus how the console's own nodes name their view classes. Send the report file back; the node is written from it.
    Run it on a machine that has the ConfigMgr console, in Windows PowerShell 5.1 (powershell.exe). The console may be open.
.PARAMETER ConsoleDir
    The console folder, the one that contains bin and XmlStorage. A path to bin or bin\i386 is accepted too. Found from SMS_ADMIN_UI_PATH and the usual
    install folders when left out.
.PARAMETER OutputPath
    Where the report goes. Default: AZR-console-api.txt on the desktop.
#>
[CmdletBinding()]
param(
    [string]$ConsoleDir,
    [string]$OutputPath = (Join-Path ([Environment]::GetFolderPath('Desktop')) 'AZR-console-api.txt')
)
$ErrorActionPreference = 'Stop'
# The console folder is the one that holds both bin and XmlStorage. SMS_ADMIN_UI_PATH points at bin (or bin\i386), so walk up from whatever
# was given until a folder like that is found; without a path, try the variable and then the usual install locations.
function Find-AZRConsoleRoot([string]$Start) {
    $dir = $Start
    for ($i = 0; $dir -and $i -lt 4; $i++) {
        $dir = $dir.TrimEnd('\', '/')
        if ((Test-Path -LiteralPath (Join-Path $dir 'bin')) -and ((Test-Path -LiteralPath (Join-Path $dir 'XmlStorage')) -or (Test-Path -LiteralPath (Join-Path $dir 'bin\Microsoft.ConfigurationManagement.exe')))) { return $dir }
        $dir = Split-Path -Parent $dir
    }
    $null
}
$tried = New-Object System.Collections.Generic.List[string]
$candidates = @()
if ($ConsoleDir) { $candidates += $ConsoleDir }
else {
    if ($env:SMS_ADMIN_UI_PATH) { $candidates += $env:SMS_ADMIN_UI_PATH }
    foreach ($pf in $env:ProgramFiles, ${env:ProgramFiles(x86)}) {
        if (-not $pf) { continue }
        foreach ($product in 'Microsoft Configuration Manager', 'Microsoft Endpoint Manager') { $candidates += (Join-Path $pf "$product\AdminConsole") }
    }
}
$found = $null
foreach ($c in $candidates) {
    $tried.Add($c)
    if (Test-Path -LiteralPath $c) { $found = Find-AZRConsoleRoot $c }
    if ($found) { break }
}
if (-not $found) {
    throw ("The ConfigMgr console folder was not found (the one that has bin and XmlStorage in it). Tried:`n  " + ($tried -join "`n  ") + "`nRun this again with -ConsoleDir `"<path to AdminConsole>`".")
}
$ConsoleDir = $found
$bin = Join-Path $ConsoleDir 'bin'
$binFolders = @($bin) + @(Join-Path $bin 'i386' | Where-Object { Test-Path -LiteralPath $_ })   # older consoles keep some assemblies in bin\i386

$out = New-Object System.Collections.Generic.List[string]
function Add-Line([string]$Text = '') { $out.Add($Text) }

# Let the console's assemblies find each other in its bin folder.
$resolver = [System.ResolveEventHandler] {
    param($sender, $e)
    $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name
    foreach ($folder in $binFolders) {
        $candidate = Join-Path $folder "$name.dll"
        if (Test-Path -LiteralPath $candidate) { return [System.Reflection.Assembly]::LoadFrom($candidate) }
    }
    $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)

Add-Line "AZR console API report, $(Get-Date -Format 'u')"
Add-Line "Console folder: $ConsoleDir"
Add-Line "PowerShell $($PSVersionTable.PSVersion), CLR $([Environment]::Version)"
$consoleExe = Join-Path $bin 'Microsoft.ConfigurationManagement.exe'
if (Test-Path -LiteralPath $consoleExe) { Add-Line "Console version: $((Get-Item $consoleExe).VersionInfo.FileVersion)" }
Add-Line

$wanted = '^(OverviewControllerBase|IConsoleView2?|ConsoleView\w*|Overview|ScopeNode|AssemblyDescription|ViewAssemblyDescription|ViewDescription|NodeDescription|RootNodeDescription|ControllerBase\w*|ViewBase\w*)$'
$flags = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'

function Get-LoadableTypes($asm) {
    try { $asm.GetTypes() }
    catch [System.Reflection.ReflectionTypeLoadException] { $_.Exception.Types | Where-Object { $_ } }
    catch { @() }
}

$assemblies = @()
foreach ($file in ($binFolders | ForEach-Object { Get-ChildItem -LiteralPath $_ -Filter '*.dll' })) {
    if ($file.Name -notmatch '^(AdminUI|Microsoft\.ConfigurationManagement|SmsAdminUI|Microsoft\.EnterpriseManagement)') { continue }
    try { $assemblies += [System.Reflection.Assembly]::LoadFrom($file.FullName) } catch { Add-Line "(could not load $($file.Name): $($_.Exception.Message))" }
}
Add-Line "Loaded $($assemblies.Count) console assemblies."
Add-Line

$found = @()
$derived = @()
foreach ($asm in $assemblies) {
    foreach ($t in (Get-LoadableTypes $asm)) {
        if ($t.Name -match $wanted) { $found += $t }
        $b = $null; try { $b = $t.BaseType } catch { }
        if ($b -and $b.Name -eq 'OverviewControllerBase' -and $t.Name -ne 'OverviewControllerBase') { $derived += $t }
    }
}

Add-Line '=== Key view types ==='
foreach ($t in ($found | Sort-Object FullName)) {
    Add-Line
    $kind = if ($t.IsInterface) { 'interface' } elseif ($t.IsAbstract) { 'abstract class' } else { 'class' }
    Add-Line "$kind $($t.FullName)    [assembly: $($t.Assembly.GetName().Name), $($t.Assembly.GetName().Version)]"
    try { if ($t.BaseType) { Add-Line "  base: $($t.BaseType.FullName)" } } catch { Add-Line '  base: (not loadable)' }
    try { $i = @($t.GetInterfaces() | ForEach-Object { $_.FullName }); if ($i) { Add-Line "  implements: $($i -join ', ')" } } catch { }
    try {
        foreach ($c in $t.GetConstructors($flags)) { if ($c.IsPublic -or $c.IsFamily) { Add-Line "  ctor($(($c.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '))" } }
        foreach ($m in $t.GetMembers($flags)) {
            if ($m.MemberType -eq 'Constructor') { continue }
            if ($m -is [System.Reflection.MethodBase]) {
                if (-not ($m.IsPublic -or $m.IsFamily -or $m.IsFamilyOrAssembly)) { continue }
                if ($m.IsSpecialName) { continue }
                $mods = (@($(if ($m.IsAbstract) { 'abstract' }), $(if ($m.IsVirtual -and -not $m.IsAbstract) { 'virtual' }), $(if ($m.IsFamily) { 'protected' } else { 'public' }), $(if ($m.IsStatic) { 'static' })) | Where-Object { $_ }) -join ' '
                Add-Line "  $mods $($m.ReturnType.Name) $($m.Name)($(($m.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '))"
            }
            elseif ($m -is [System.Reflection.PropertyInfo]) { Add-Line "  property $($m.PropertyType.Name) $($m.Name) { $(if ($m.CanRead) { 'get; ' })$(if ($m.CanWrite) { 'set; ' })}" }
            elseif ($m -is [System.Reflection.EventInfo]) { Add-Line "  event $($m.EventHandlerType.Name) $($m.Name)" }
            elseif ($m -is [System.Reflection.FieldInfo] -and ($m.IsPublic -or $m.IsFamily)) { Add-Line "  field $($m.FieldType.Name) $($m.Name)" }
        }
    }
    catch { Add-Line "  (members not readable: $($_.Exception.Message))" }
}

Add-Line
Add-Line '=== Console classes that derive from OverviewControllerBase (the console''s own overview nodes) ==='
foreach ($t in ($derived | Sort-Object FullName | Select-Object -First 25)) { Add-Line "$($t.FullName)    [$($t.Assembly.GetName().Name)]" }
if (-not $derived) { Add-Line '(none found)' }

Add-Line
Add-Line '=== How the console names view classes in its node XML (first 12 that are not the plain grid view) ==='
$nodeXml = Join-Path $ConsoleDir 'XmlStorage'
$seen = 0
if (Test-Path -LiteralPath $nodeXml) {
    foreach ($f in Get-ChildItem -LiteralPath $nodeXml -Recurse -Filter '*.xml' -ErrorAction SilentlyContinue) {
        if ($seen -ge 12) { break }
        try { $xml = [xml](Get-Content -LiteralPath $f.FullName -Raw) } catch { continue }
        foreach ($v in $xml.SelectNodes('//ViewAssemblyDescription')) {
            if ($seen -ge 12) { break }
            if ($v.Type -and $v.Type -notmatch 'ConsoleView\.ViewDescription$') {
                $seen++
                Add-Line "$($f.FullName.Substring($ConsoleDir.Length)): Assembly=$($v.Assembly) Type=$($v.Type)"
            }
        }
    }
}
if ($seen -eq 0) { Add-Line '(none found)' }

Add-Line
Add-Line '=== Our own node folder, if any ==='
$ours = Join-Path $ConsoleDir 'XmlStorage\Extensions\Nodes'
Add-Line $(if (Test-Path -LiteralPath $ours) { (Get-ChildItem -LiteralPath $ours -Recurse -File | ForEach-Object { $_.FullName.Substring($ConsoleDir.Length) }) -join "`n" } else { '(no extension nodes installed)' })

[System.IO.File]::WriteAllLines($OutputPath, $out, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Report written to $OutputPath ($($out.Count) lines). Send that file back."
