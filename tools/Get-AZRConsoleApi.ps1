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

# Let the console's assemblies find each other: an index of every dll under the console folder (bin first), looked up by assembly name.
$dllIndex = @{}
foreach ($folder in (@($binFolders) + @(Get-ChildItem -LiteralPath $ConsoleDir -Directory -Recurse -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }))) {
    # The console's main assembly, Microsoft.ConfigurationManagement, is an .exe, so index those too.
    foreach ($f in @(Get-ChildItem -LiteralPath $folder -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.dll', '.exe' })) {
        $key = [System.IO.Path]::GetFileNameWithoutExtension($f.Name).ToLowerInvariant()
        if (-not $dllIndex.ContainsKey($key)) { $dllIndex[$key] = $f.FullName }
    }
}
$resolver = [System.ResolveEventHandler] {
    param($sender, $e)
    $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name.ToLowerInvariant()
    if ($dllIndex.ContainsKey($name)) { return [System.Reflection.Assembly]::LoadFrom($dllIndex[$name]) }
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

function Write-TypeReport($t) {
    Add-Line
    $kind = if ($t.IsInterface) { 'interface' } elseif ($t.IsAbstract) { 'abstract class' } else { 'class' }
    Add-Line "$kind $($t.FullName)    [assembly: $($t.Assembly.GetName().Name), $($t.Assembly.GetName().Version)]"
    try { if ($t.BaseType) { Add-Line "  base: $($t.BaseType.FullName)" } } catch { Add-Line "  base: (not loadable: $($_.Exception.Message))" }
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
            elseif ($m -is [System.Reflection.PropertyInfo]) { Add-Line "  property $($m.PropertyType.FullName) $($m.Name) { $(if ($m.CanRead) { 'get; ' })$(if ($m.CanWrite) { 'set; ' })}" }
            elseif ($m -is [System.Reflection.EventInfo]) { Add-Line "  event $($m.EventHandlerType.Name) $($m.Name)" }
            elseif ($m -is [System.Reflection.FieldInfo] -and ($m.IsPublic -or $m.IsFamily)) { Add-Line "  field $($m.FieldType.Name) $($m.Name)" }
        }
    }
    catch { Add-Line "  (members not readable: $($_.Exception.Message))" }
}

Add-Line '=== Key view types ==='
foreach ($t in ($found | Sort-Object FullName)) { Write-TypeReport $t }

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

# The first report missed classes whose base type could not be loaded (they are null in GetTypes). Show why, for the assemblies that matter.
Add-Line
Add-Line '=== Types that could not be loaded (and why) ==='
$problems = 0
foreach ($asm in $assemblies) {
    if ($asm.GetName().Name -notmatch 'HomePageView|ViewCommon|ConsoleView|WpfViews|ConsoleFramework|DetailPanel') { continue }
    try { [void]$asm.GetTypes() }
    catch [System.Reflection.ReflectionTypeLoadException] {
        $problems++
        Add-Line "$($asm.GetName().Name): $(@($_.Exception.Types | Where-Object { -not $_ }).Count) type(s) not loadable"
        foreach ($m in @($_.Exception.LoaderExceptions | ForEach-Object { $_.Message } | Select-Object -Unique | Select-Object -First 4)) { Add-Line "    $m" }
    }
    catch { $problems++; Add-Line "$($asm.GetName().Name): $($_.Exception.Message)" }
}
if (-not $problems) { Add-Line '(none)' }

# The classes the console's own nodes use for their view, with every ancestor up to System.Object.
Add-Line
Add-Line '=== View description classes and their ancestors ==='
$viewPattern = 'HomePageView\.(ViewDescription|WebDashboard\w*|HomePageViewController|NamespaceViewController)$|\.(IConsoleView\w*|ConsoleViewDescription\w*|ViewDescriptionBase|ViewDescription)$'
$shown = @{}
foreach ($asm in $assemblies) {
    foreach ($t in (Get-LoadableTypes $asm)) {
        if ($t.FullName -notmatch $viewPattern -or $t.FullName -match '^System\.') { continue }
        $chain = @(); $cur = $t
        while ($cur -and $cur.FullName -notmatch '^System\.(Object|Windows|ComponentModel)') { $chain += $cur; try { $cur = $cur.BaseType } catch { $cur = $null } }
        foreach ($c in $chain) { if (-not $shown.ContainsKey($c.FullName)) { $shown[$c.FullName] = $true; Write-TypeReport $c } }
    }
}
if ($shown.Count -eq 0) { Add-Line '(none loadable)' }

# How the console's own nodes configure those views, in full (these are Microsoft's files).
Add-Line
Add-Line '=== View configuration in the console''s own node XML (distinct, first 8) ==='
$seenViews = @{}
$sampleCount = 0
if (Test-Path -LiteralPath $nodeXml) {
    foreach ($f in Get-ChildItem -LiteralPath $nodeXml -Recurse -Filter '*.xml' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\Extensions\\' }) {
        if ($sampleCount -ge 8) { break }
        try { $xml = [xml](Get-Content -LiteralPath $f.FullName -Raw) } catch { continue }
        foreach ($v in $xml.SelectNodes('//ViewAssemblyDescription')) {
            if ($sampleCount -ge 8) { break }
            if ($v.Type -notmatch 'HomePageView|WebDashboard|Overview') { continue }
            $text = $v.OuterXml
            if ($seenViews.ContainsKey($text)) { continue }
            $seenViews[$text] = $true; $sampleCount++
            $parent = $v.ParentNode; while ($parent -and $parent.Name -ne 'RootNodeDescription' -and $parent.Name -ne 'NodeDescription') { $parent = $parent.ParentNode }
            Add-Line "-- $($f.Name)  (node: $(if ($parent) { ($parent.Attributes | ForEach-Object { $_.Name + '=' + $_.Value }) -join ' ' } else { '?' }))"
            Add-Line $(if ($text.Length -gt 3000) { $text.Substring(0, 3000) + ' ...(cut)' } else { $text })
        }
    }
}
if ($sampleCount -eq 0) { Add-Line '(none found)' }

# Extension nodes already installed (for example other tools' nodes): only the shape of the XML, with the names of attributes and the node and view class names.
Add-Line
Add-Line '=== Installed extension nodes: file list and outline of the XML ==='
$ours = Join-Path $ConsoleDir 'XmlStorage\Extensions\Nodes'
$script:outlineLines = 0
function Add-Outline($el, [int]$depth) {
    if ($script:outlineLines -ge 400) { return }
    $script:outlineLines++
    $attrs = @($el.Attributes | ForEach-Object { if ($_.Name -in 'NamespaceGuid', 'Id', 'Class', 'Type', 'Assembly') { $_.Name + '=' + $_.Value } else { $_.Name } }) -join ' '
    $value = if ($el.Name -in 'Assembly', 'Type', 'ImageResourceName', 'NamespaceGuid') { ' = ' + $el.InnerText.Trim() } else { '' }
    Add-Line ((' ' * ($depth * 2)) + $el.Name + $(if ($attrs) { " [$attrs]" }) + $value)
    foreach ($child in @($el.ChildNodes | Where-Object { $_ -is [System.Xml.XmlElement] })) { Add-Outline $child ($depth + 1) }
}
if (Test-Path -LiteralPath $ours) {
    foreach ($f in Get-ChildItem -LiteralPath $ours -Recurse -File) {
        Add-Line "-- $($f.FullName.Substring($ConsoleDir.Length))"
        if ($f.Extension -eq '.xml') { try { Add-Outline ([xml](Get-Content -LiteralPath $f.FullName -Raw)).DocumentElement 1 } catch { Add-Line "   (not readable as XML: $($_.Exception.Message))" } }
    }
}
else { Add-Line '(no extension nodes installed)' }

[System.IO.File]::WriteAllLines($OutputPath, $out, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Report written to $OutputPath ($($out.Count) lines). Send that file back."
