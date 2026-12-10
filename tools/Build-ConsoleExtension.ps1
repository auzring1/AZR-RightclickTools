<#
.SYNOPSIS
    Generates ConfigMgr console extension XML files from src\Actions.psd1 and src\Nodes.psd1.
.DESCRIPTION
    Writes <OutputPath>\<NodeGuid>\AZR-RightClickTools.xml for every node that has a GUID and at least one action.
    The manifest is validated first (schema version, ids, targets, risk, requires, ui, placeholders); a bad
    manifest stops the build with all problems listed.
    Copy the contents of OutputPath into <ConsoleDir>\XmlStorage\Extensions\Actions (the installer does this).
.PARAMETER AppPath
    Optional full path of AZR.exe. Actions that declare App = '<page>' open in the desktop app when it is given.
.PARAMETER LauncherPath
    Full path of Invoke-AZRLauncher.ps1 as it will exist on the admin workstation.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LauncherPath,
    # Full path of AZR.exe (the C# desktop app) on the admin workstation. When set, actions with an App page in the
    # manifest open in the app; otherwise they use the PowerShell window.
    [string]$AppPath,
    # Extra node folders that get the same menu as the Collection node (found by the installer, see Select-AZRCollectionNodeFolder).
    [string[]]$ExtraCollectionGuids = @(),
    # File name of the icon assembly the setup put in the console's bin folder (see tools\New-AZRIconAssembly.ps1). When set, the menu, its
    # groups and actions that name an Icon get an <ImagesDescription> pointing at it. Without it the menu has no icons.
    [string]$IconAssembly,
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$ManifestPath = $(if ($PSScriptRoot) { Join-Path $PSScriptRoot '..\src\Actions.psd1' }),
    [string]$NodesPath = $(if ($PSScriptRoot) { Join-Path $PSScriptRoot '..\src\Nodes.psd1' })
)
$ErrorActionPreference = 'Stop'
if (-not $ManifestPath -or -not $NodesPath) { throw 'Run Build-ConsoleExtension.ps1 as a file (or pass -ManifestPath and -NodesPath); it cannot be pasted into a console.' }

$ValidRisk     = 'Read', 'Change', 'Destructive', 'Secret'
$ValidRequires = 'AD', 'Graph', 'AdminSvc', 'ConfigMgrModule', 'SmsProvider'
$ValidConfirm  = 'Auto', 'None'

function ConvertTo-AZRXmlText([string]$Text) { [System.Security.SecurityElement]::Escape($Text) }

# The icon resources are embedded in the assembly under this name (New-AZRIconAssembly.ps1 uses the same one).
$IconResourceType = 'AZRIcons.Resources.resources'

function Get-AZRIconXml([string]$Indent, [string]$Name, [string]$Assembly) {
    if (-not $Assembly -or -not $Name) { return @() }
    # The action names the resource assembly itself, before the image, the way an extension that is known to show its icons does it
    # (Microsoft's own examples do too); without it the console may skip the image.
    @(
        "$Indent<ResourceAssembly>",
        "$Indent  <Assembly>$(ConvertTo-AZRXmlText $Assembly)</Assembly>",
        "$Indent  <Type>$IconResourceType</Type>",
        "$Indent</ResourceAssembly>",
        "$Indent<ImagesDescription>",
        "$Indent  <ResourceAssembly>",
        "$Indent    <Assembly>$(ConvertTo-AZRXmlText $Assembly)</Assembly>",
        "$Indent    <Type>$IconResourceType</Type>",
        "$Indent  </ResourceAssembly>",
        "$Indent  <ImageResourceName>$(ConvertTo-AZRXmlText $Name)</ImageResourceName>",
        "$Indent</ImagesDescription>"
    )
}

function Test-AZRManifestDefinition {
    param($Manifest, $Nodes)
    $errors = New-Object System.Collections.Generic.List[string]
    if ($Manifest.SchemaVersion -ne 2) { $errors.Add('Manifest SchemaVersion must be 2.') }
    $seen = @{}
    $iconPattern = '^[A-Za-z][A-Za-z0-9]{1,40}$'
    if ($Manifest.MenuIcon -and $Manifest.MenuIcon -notmatch $iconPattern) { $errors.Add("MenuIcon '$($Manifest.MenuIcon)' is not a plain identifier.") }
    foreach ($group in $Manifest.Groups) {
        if ($group.Icon -and $group.Icon -notmatch $iconPattern) { $errors.Add("Group '$($group.Name)' has an invalid Icon '$($group.Icon)'.") }
        foreach ($a in $group.Actions) {
            $id = [string]$a.Id
            if ($id -notmatch '^[A-Za-z][A-Za-z0-9]{1,48}$') { $errors.Add("Action id '$id' is not a plain identifier.") }
            if ($seen.ContainsKey($id)) { $errors.Add("Duplicate action id '$id'.") }
            $seen[$id] = $true
            if (-not $a.Name) { $errors.Add("[$id] missing Name.") }
            if (-not $a.Description) { $errors.Add("[$id] missing Description.") }
            if (-not $a.Targets) { $errors.Add("[$id] needs at least one target.") }
            foreach ($t in @($a.Targets)) {
                if (-not $Nodes.ContainsKey($t)) { $errors.Add("[$id] unknown target '$t'.") }
                elseif (-not $Nodes[$t].Guid -and -not $Nodes[$t].Planned) { $errors.Add("[$id] target '$t' has no node GUID yet (see Nodes.psd1).") }
            }
            $risk = if ($a.Risk) { $a.Risk } else { 'Read' }
            if ($risk -notin $ValidRisk) { $errors.Add("[$id] invalid Risk '$risk'.") }
            foreach ($r in @($a.Requires)) { if ($r -and $r -notin $ValidRequires) { $errors.Add("[$id] invalid Requires '$r'.") } }
            if ($a.Ui -and $a.Ui -notmatch '^(None|Grid|Window:[A-Za-z]+)$') { $errors.Add("[$id] invalid Ui '$($a.Ui)'.") }
            $confirm = if ($a.Confirm) { $a.Confirm } else { 'Auto' }
            if ($confirm -notin $ValidConfirm) { $errors.Add("[$id] invalid Confirm '$confirm'.") }
            if ($confirm -eq 'None' -and $risk -in 'Destructive', 'Secret') { $errors.Add("[$id] Confirm=None is not allowed for $risk actions.") }
            if ($risk -eq 'Secret' -and ($a.Targets -contains 'Collection')) { $errors.Add("[$id] Secret actions must be single-device only.") }
            if ($a.App -and $a.App -notin 'rsc', 'laps', 'sysinfo', 'client', 'security', 'bitlocker-key', 'laps-password', 'files', 'registry', 'events', 'user', 'app', 'dp', 'kiosk', 'workflows', 'action', 'bitlocker', 'updates', 'adcleanup', 'content', 'hardware', 'home') { $errors.Add("[$id] unknown App page '$($a.App)'.") }
            # An App action on a node without an AppArgs template (for example a collection) keeps the PowerShell handler there;
            # an AppOnly action has no PowerShell handler, so every one of its targets needs the template.
            if ($a.App -and $a.AppOnly) {
                foreach ($t in @($a.Targets)) {
                    if ($Nodes.ContainsKey($t) -and $t -ne 'Device' -and -not $Nodes[$t].AppArgs) { $errors.Add("[$id] target '$t' has no AppArgs, so it cannot open an App page.") }
                }
            }
            if ($a.AppAction -and $a.AppAction -notmatch '^[A-Za-z]{3,40}$') { $errors.Add("[$id] invalid AppAction '$($a.AppAction)'.") }
            if ($a.AppSection -and $a.AppSection -notmatch '^[A-Za-z ]{1,40}$') { $errors.Add("[$id] invalid AppSection '$($a.AppSection)'.") }
            if ($a.AppAction -and $a.App -ne 'action') { $errors.Add("[$id] AppAction only goes with App = 'action'.") }
            if ($a.App -eq 'action' -and -not $a.AppAction) { $errors.Add("[$id] App = 'action' needs an AppAction.") }
            if ($a.BulkAction -and $a.BulkAction -notmatch '^[A-Za-z]{3,40}$') { $errors.Add("[$id] invalid BulkAction '$($a.BulkAction)'.") }
            if ($a.BulkAction -and $a.Targets -notcontains 'Collection') { $errors.Add("[$id] BulkAction needs the Collection target.") }
            if ($a.Icon -and $a.Icon -notmatch $iconPattern) { $errors.Add("[$id] invalid Icon '$($a.Icon)'.") }
            if ($a.AppOnly -and -not $a.App) { $errors.Add("[$id] AppOnly needs an App page.") }
        }
    }
    foreach ($name in $Nodes.Keys) {
        $n = $Nodes[$name]
        if ($n.Guid -and $n.TargetArgs) {
            foreach ($m in [regex]::Matches($n.TargetArgs, '##SUB:([^#]+)##')) {
                if ($m.Groups[1].Value -notin $n.Placeholders) { $errors.Add("Node '$name' uses placeholder '$($m.Groups[1].Value)' that is not in its Placeholders list.") }
            }
        }
        if ($n.AppArgs) {
            foreach ($m in [regex]::Matches($n.AppArgs, '##SUB:([^#]+)##')) {
                if ($m.Groups[1].Value -notin $n.Placeholders) { $errors.Add("Node '$name' uses placeholder '$($m.Groups[1].Value)' in AppArgs that is not in its Placeholders list.") }
            }
        }
        foreach ($g in @($n.AlsoGuids)) {
            if ($g -and $g -notmatch '^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$') { $errors.Add("Node '$name' has a malformed AlsoGuids entry '$g'.") }
        }
        if ($n.Guid -and $n.Guid -notmatch '^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$') { $errors.Add("Node '$name' has a malformed GUID.") }
    }
    $errors
}

function New-AZRActionXml {
    param($Manifest, [string]$Target, $Node, [string]$Launcher, [string]$App, [string]$Icons)
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('<?xml version="1.0" encoding="utf-8"?>')
    [void]$sb.AppendLine('<ActionDescription Class="Group" DisplayName="' + (ConvertTo-AZRXmlText $Manifest.Menu) + '" MnemonicDisplayName="' + (ConvertTo-AZRXmlText $Manifest.Menu) + '" Description="Free right-click tools">')
    [void]$sb.AppendLine('  <ShowOn><string>ContextMenu</string></ShowOn>')
    foreach ($line in (Get-AZRIconXml '  ' $Manifest.MenuIcon $Icons)) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('  <ActionGroups>')
    foreach ($group in $Manifest.Groups) {
        $actions = @($group.Actions | Where-Object { $_.Targets -contains $Target -and (-not $_.AppOnly -or $App) })   # AppOnly: no PowerShell fallback
        if (-not $actions) { continue }
        [void]$sb.AppendLine('    <ActionDescription Class="Group" DisplayName="' + (ConvertTo-AZRXmlText $group.Name) + '" MnemonicDisplayName="' + (ConvertTo-AZRXmlText $group.Name) + '" Description="">')
        [void]$sb.AppendLine('      <ShowOn><string>ContextMenu</string></ShowOn>')
        foreach ($line in (Get-AZRIconXml '      ' $group.Icon $Icons)) { [void]$sb.AppendLine($line) }
        [void]$sb.AppendLine('      <ActionGroups>')
        foreach ($a in $actions) {
            # -STA: WPF windows (results, system information, secrets) need a single-threaded apartment.
            $file = 'PowerShell.exe'
            $params = '-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "{0}" -Action {1} {2} -SiteServer "##SUB:__Server##" -Namespace "##SUB:__Namespace##"' -f $Launcher, $a.Id, $Node.TargetArgs
            $appTemplate = if ($Node.AppArgs) { $Node.AppArgs } elseif ($Target -eq 'Device') { '--page {0} --computer "##SUB:Name##" --server "##SUB:__Server##" --namespace "##SUB:__Namespace##"' } else { $null }
            # On a collection the action opens AZR.exe's quick action runner: App = 'action' items, or BulkAction for items whose device version is a window.
            $appPage = $a.App; $appAction = $a.AppAction; $appSection = $a.AppSection
            if ($Node.AppPages -and $appPage -ne 'action' -and $a.BulkAction) { $appPage = 'action'; $appAction = $a.BulkAction; $appSection = $null }
            if ($Node.AppPages -and $appPage -notin @($Node.AppPages)) { $appPage = $null }
            if ($App -and $appPage -and $appTemplate) {
                $file = $App
                $params = $appTemplate -f $appPage
                if ($appAction) { $params += ' --action ' + $appAction }
                if ($appSection) { $params += ' --section "' + $appSection + '"' }
            }
            $name = ConvertTo-AZRXmlText $a.Name
            [void]$sb.AppendLine('        <ActionDescription Class="Executable" DisplayName="' + $name + '" MnemonicDisplayName="' + $name + '" Description="' + (ConvertTo-AZRXmlText $a.Description) + '">')
            [void]$sb.AppendLine('          <ShowOn><string>ContextMenu</string></ShowOn>')
            foreach ($line in (Get-AZRIconXml '          ' $a.Icon $Icons)) { [void]$sb.AppendLine($line) }
            [void]$sb.AppendLine('          <Executable>')
            [void]$sb.AppendLine('            <FilePath>' + (ConvertTo-AZRXmlText $file) + '</FilePath>')
            [void]$sb.AppendLine('            <Parameters>' + (ConvertTo-AZRXmlText $params) + '</Parameters>')
            [void]$sb.AppendLine('          </Executable>')
            [void]$sb.AppendLine('        </ActionDescription>')
        }
        [void]$sb.AppendLine('      </ActionGroups>')
        [void]$sb.AppendLine('    </ActionDescription>')
    }
    [void]$sb.AppendLine('  </ActionGroups>')
    [void]$sb.AppendLine('</ActionDescription>')
    $sb.ToString()
}

$manifest = Import-PowerShellDataFile -Path $ManifestPath
$nodes = Import-PowerShellDataFile -Path $NodesPath
$problems = @(Test-AZRManifestDefinition -Manifest $manifest -Nodes $nodes)
if ($problems.Count) { throw ("Action manifest is invalid:`n  " + ($problems -join "`n  ")) }

foreach ($target in $nodes.Keys) {
    $node = $nodes[$target]
    if (-not $node.Guid) { continue }
    $hasActions = @($manifest.Groups.Actions | Where-Object { $_.Targets -contains $target -and (-not $_.AppOnly -or $AppPath) }).Count -gt 0
    if (-not $hasActions) { continue }
    $xml = New-AZRActionXml -Manifest $manifest -Target $target -Node $node -Launcher $LauncherPath -App $AppPath -Icons $IconAssembly
    [void][xml]$xml   # throws if not well-formed
    # One folder per console view of the node: the main GUID plus any AlsoGuids.
    $extra = if ($target -eq 'Collection') { @($ExtraCollectionGuids | Where-Object { $_ -match '^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$' }) } else { @() }
    foreach ($guid in @(@($node.Guid) + @($node.AlsoGuids) + $extra | Where-Object { $_ } | Select-Object -Unique)) {
        $dir = Join-Path $OutputPath $guid
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $dir 'AZR-RightClickTools.xml'), $xml, (New-Object System.Text.UTF8Encoding($false)))
    }
}
Write-Verbose "Extension XML written to $OutputPath"
