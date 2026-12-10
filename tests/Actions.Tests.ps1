BeforeAll {
    $script:Root = Join-Path $PSScriptRoot '..'
    Import-Module (Join-Path $script:Root 'src\AZR.RightClickTools\AZR.RightClickTools.psd1') -Force
    $script:Manifest = Import-PowerShellDataFile -Path (Join-Path $script:Root 'src\Actions.psd1')
    $script:Nodes = Import-PowerShellDataFile -Path (Join-Path $script:Root 'src\Nodes.psd1')
    $script:AllActions = $script:Manifest.Groups.Actions
}

Describe 'Module' {
    It 'exports every function declared in the manifest' {
        $declared = (Import-PowerShellDataFile (Join-Path $script:Root 'src\AZR.RightClickTools\AZR.RightClickTools.psd1')).FunctionsToExport
        $exported = (Get-Command -Module AZR.RightClickTools).Name
        $declared | ForEach-Object { $exported | Should -Contain $_ }
    }
    It 'declares every public function in Public\*.ps1 unless it is a known internal helper' {
        $declared = (Import-PowerShellDataFile (Join-Path $script:Root 'src\AZR.RightClickTools\AZR.RightClickTools.psd1')).FunctionsToExport
        $internal = 'Get-AZRSystemInfoSection', 'Get-AZRWindowsSecuritySection', 'Set-AZRCollectionRule', 'New-AZRCollectionRuleObject',
        'ConvertTo-AZRBitLockerMethod', 'ConvertTo-AZRBitLockerProtectorType', 'ConvertTo-AZRBitLockerStatus', 'ConvertTo-AZRSecureString',
        'ConvertTo-AZRFirewallAction', 'ConvertTo-AZRFirewallEnabled', 'ConvertTo-AZRDeviceGuardService'
        $defined = foreach ($f in Get-ChildItem (Join-Path $script:Root 'src\AZR.RightClickTools\Public') -Filter *.ps1) {
            $ast = [System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$null)
            $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false).Name
        }
        foreach ($d in $defined) { if ($d -notin $internal) { $declared | Should -Contain $d -Because "$d is public" } }
    }
    It 'parses every script without errors' {
        foreach ($f in Get-ChildItem (Join-Path $script:Root 'src'), (Join-Path $script:Root 'tools'), (Join-Path $script:Root 'installer') -Recurse -Filter *.ps1) {
            $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$errs)
            $errs | Should -BeNullOrEmpty -Because $f.Name
        }
    }
}

Describe 'Client action list' {
    It 'has unique names and well-formed schedule IDs' {
        $list = Get-AZRClientActionList
        ($list.Name | Select-Object -Unique).Count | Should -Be $list.Count
        ($list.ScheduleId | Select-Object -Unique).Count | Should -Be $list.Count
        $list.ScheduleId | ForEach-Object { $_ | Should -Match '^\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}$' }
    }
}

Describe 'Action manifest (schema v2)' {
    It 'is schema version 2' { $script:Manifest.SchemaVersion | Should -Be 2 }
    It 'has a handler for every action id (except AppOnly actions, which live in AZR.exe)' {
        InModuleScope AZR.RightClickTools -Parameters @{ ids = @($script:AllActions | Where-Object { -not $_.AppOnly }).Id } {
            $table = Get-AZRActionTable
            foreach ($id in $ids) { $table.ContainsKey($id) | Should -BeTrue -Because $id }
        }
    }
    It 'has a handler scope for every declared target' {
        InModuleScope AZR.RightClickTools -Parameters @{ actions = @($script:AllActions | Where-Object { -not $_.AppOnly }) } {
            $table = Get-AZRActionTable
            foreach ($a in $actions) {
                foreach ($t in $a.Targets) { $table[$a.Id].ContainsKey($t) | Should -BeTrue -Because "$($a.Id) declares target $t" }
            }
        }
    }
    It 'has unique action IDs' {
        ($script:AllActions.Id | Select-Object -Unique).Count | Should -Be $script:AllActions.Count
    }
    It 'only uses allowed Risk, Requires, Confirm and Ui values' {
        foreach ($a in $script:AllActions) {
            $risk = if ($a.Risk) { $a.Risk } else { 'Read' }
            $risk | Should -BeIn 'Read', 'Change', 'Destructive', 'Secret'
            foreach ($r in @($a.Requires)) { if ($r) { $r | Should -BeIn 'AD', 'Graph', 'AdminSvc', 'ConfigMgrModule', 'SmsProvider' } }
            if ($a.Confirm) { $a.Confirm | Should -BeIn 'Auto', 'None' }
            if ($a.Ui) { $a.Ui | Should -Match '^(None|Grid|Window:[A-Za-z]+)$' }
        }
    }
    It 'never skips confirmation for destructive or secret actions, and keeps secrets single-device' {
        foreach ($a in $script:AllActions) {
            if ($a.Risk -in 'Destructive', 'Secret') { $a.Confirm | Should -Not -Be 'None' -Because $a.Id }
            if ($a.Risk -eq 'Secret') { $a.Targets | Should -Not -Contain 'Collection' -Because $a.Id }
        }
    }
    It 'targets only nodes that exist, and each node either has a GUID or is marked Planned' {
        foreach ($a in $script:AllActions) {
            foreach ($t in $a.Targets) {
                $script:Nodes.ContainsKey($t) | Should -BeTrue -Because "$($a.Id) -> $t"
                ($script:Nodes[$t].Guid -or $script:Nodes[$t].Planned) | Should -BeTrue -Because "$($a.Id) -> $t"
            }
        }
    }
    It 'gives every AppOnly action an App page and an AppArgs template on every non-device node it is on' {
        foreach ($a in $script:AllActions) {
            if ($a.AppOnly) { $a.App | Should -Not -BeNullOrEmpty -Because $a.Id }
            if ($a.AppOnly) { foreach ($t in $a.Targets) { if ($t -ne 'Device') { $script:Nodes[$t].AppArgs | Should -Not -BeNullOrEmpty -Because "$($a.Id) -> $t" } } }
        }
    }
    It 'opens every right-click action in AZR.exe (an App page, or a BulkAction on collections)' {
        $expectApp = 'MachinePolicyRetrieval', 'UserPolicyRetrieval', 'HardwareInventory', 'SoftwareInventory', 'DiscoveryDataCollection', 'SoftwareUpdatesScan', 'SoftwareUpdatesEvaluation',
        'ApplicationEvaluation', 'FileCollection', 'SoftwareMeteringUsage', 'WindowsInstallerSource', 'SendUnsentStateMessages', 'ComplianceEvaluation', 'RefreshUpdateCompliance',
        'ClientCache', 'BitLockerDetail', 'DeviceInfo', 'Services', 'LocalAdmins', 'EventLog',
        'ClientHealthCheck', 'ClearClientCache', 'SetClientCacheSize', 'RestartCcmExec', 'StopCcmExec', 'RepairClient', 'UninstallClient', 'Restart', 'Shutdown', 'AbortShutdown', 'GpUpdate',
        'SendNotification', 'Ping', 'Rdp', 'RdpAdmin', 'BrowseC', 'ComputerManagement', 'ClientLogs', 'RemoteShell', 'BitLockerRecoveryKey', 'LapsPassword',
        'WakeOnLan', 'ShowCollections', 'StatusMessages', 'AddToCollection', 'RemoveFromCollection', 'LapsStatus', 'LapsRotate', 'CollectionSummary', 'ExportMembers', 'BitLockerCompliance'
        foreach ($id in $expectApp) { ($script:AllActions | Where-Object Id -eq $id).App | Should -Not -BeNullOrEmpty -Because $id }
        foreach ($a in $script:AllActions) {
            if ($a.Targets -contains 'Collection') { ($a.App -eq 'action' -or $a.BulkAction -or $a.AppOnly) | Should -BeTrue -Because "$($a.Id) is on the collection menu, which only opens quick actions and dashboards" }
        }
    }
    It 'passes the action and the page section to AZR.exe, on devices and on collections' {
        $out = Join-Path $TestDrive 'appaction'
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $out
        $dev = Get-Content -Raw (Join-Path $out 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml')
        $dev | Should -Match '--page action --computer[^<]*--action HardwareInventory'
        $dev | Should -Match '--page client --computer[^<]*--section &quot;Cache&quot;|--page client --computer[^<]*--section "Cache"'
        $dev | Should -Match '--page security --computer[^<]*--section[^<]*BitLocker'
        $col = Get-Content -Raw (Join-Path $out '3fd01cd1-9e01-461e-92cd-94866b8d1f39\AZR-RightClickTools.xml')
        $col | Should -Match '--page action --collection[^<]*--action HardwareInventory'
        $col | Should -Match '--page action --collection[^<]*--action LocalAdmins'
        $col | Should -Not -Match 'Invoke-AZRLauncher'
    }
    It 'gives the menu, its groups and actions icons only when an icon assembly is named, and every icon has a PNG' {
        $plain = Join-Path $TestDrive 'noicons'
        $icons = Join-Path $TestDrive 'icons'
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $plain
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -IconAssembly 'AZRIcons.dll' -OutputPath $icons
        $guid = 'ed9dee86-eadd-4ac8-82a1-7234a4646e62'
        (Get-Content -Raw (Join-Path $plain "$guid\AZR-RightClickTools.xml")) | Should -Not -Match 'ImagesDescription'
        $xml = [xml](Get-Content -Raw (Join-Path $icons "$guid\AZR-RightClickTools.xml"))
        $xml.ActionDescription.ImagesDescription.ImageResourceName | Should -Be 'Azr'
        $xml.ActionDescription.ImagesDescription.ResourceAssembly.Assembly | Should -Be 'AZRIcons.dll'
        $xml.ActionDescription.ImagesDescription.ResourceAssembly.Type | Should -Be 'AZRIcons.Resources.resources'
        $groups = @($xml.ActionDescription.ActionGroups.ActionDescription)
        $groups.Count | Should -BeGreaterThan 3
        foreach ($g in $groups) { $g.ImagesDescription.ImageResourceName | Should -Not -BeNullOrEmpty -Because "group $($g.DisplayName) has an icon" }
        # The action's own ResourceAssembly and its ImagesDescription come right after ShowOn, before the groups or the Executable.
        $names = @($xml.ActionDescription.ChildNodes | ForEach-Object { $_.Name })
        $names | Should -Be @('ShowOn', 'ResourceAssembly', 'ImagesDescription', 'ActionGroups')
        $xml.ActionDescription.ResourceAssembly.Assembly | Should -Be 'AZRIcons.dll'
        # Every action has its own icon, and so does every item in the generated menu.
        foreach ($action in $script:AllActions) { $action.Icon | Should -Not -BeNullOrEmpty -Because "action $($action.Id) has an icon" }
        $leaves = @($xml.SelectNodes('//ActionDescription[@Class="Executable"]'))
        $leaves.Count | Should -BeGreaterThan 20
        foreach ($leaf in $leaves) { $leaf.ImagesDescription.ImageResourceName | Should -Not -BeNullOrEmpty -Because "menu item $($leaf.DisplayName) has an icon" }
        $wanted = @($script:Manifest.MenuIcon) + @($script:Manifest.Groups | ForEach-Object { $_.Icon }) + @($script:AllActions | ForEach-Object { $_.Icon }) | Where-Object { $_ }
        foreach ($name in $wanted) {
            (Join-Path $script:Root "branding\icons\$name.png") | Should -Exist -Because "the manifest names the icon '$name'"
        }
    }
    It 'has no Dashboards submenu (the console node holds the dashboards), and the user, app and DP menus have more than one item' {
        $out = Join-Path $TestDrive 'menus'
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $out
        foreach ($guid in 'ed9dee86-eadd-4ac8-82a1-7234a4646e62', '3fd01cd1-9e01-461e-92cd-94866b8d1f39') {
            $xml = Get-Content -Raw (Join-Path $out "$guid\AZR-RightClickTools.xml")
            $xml | Should -Not -Match 'DisplayName="Dashboards"'
            $xml | Should -Not -Match '--page bitlocker '
            $xml | Should -Match '--page action '
        }
        $count = { param($guid) ([xml](Get-Content -Raw (Join-Path $out "$guid\AZR-RightClickTools.xml"))).SelectNodes('//Executable').Count }
        (& $count 'a2560e1f-dd80-4280-8e8e-cbd9c6794ba7') | Should -BeGreaterThan 4
        (& $count '968164ab-af86-459c-b89e-d3a49c05d367') | Should -BeGreaterThan 1
        (& $count 'aaf6fdee-9cf8-419c-8a5d-b4c4ab66dd55') | Should -BeGreaterThan 2
        (Get-Content -Raw (Join-Path $out 'a2560e1f-dd80-4280-8e8e-cbd9c6794ba7\AZR-RightClickTools.xml')) | Should -Match '--page action --user[^<]*--action UnlockUser'
    }
    It 'writes the collection menu to extra node folders the installer found' {
        $out = Join-Path $TestDrive 'extra'
        $extra = '99999999-8888-7777-6666-555555555555'
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -ExtraCollectionGuids $extra, 'not-a-guid' -OutputPath $out
        Test-Path (Join-Path $out "$extra\AZR-RightClickTools.xml") | Should -BeTrue
        Test-Path (Join-Path $out 'not-a-guid') | Should -BeFalse
        (Get-Content -Raw (Join-Path $out "$extra\AZR-RightClickTools.xml")) | Should -Match '--collection'
    }
    It 'sends no menu entry to PowerShell when AZR.exe is installed' {
        $out = Join-Path $TestDrive 'noposh'
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $out
        foreach ($f in Get-ChildItem -Path $out -Recurse -Filter '*.xml') {
            foreach ($path in ([xml](Get-Content -LiteralPath $f.FullName -Raw)).SelectNodes('//Executable/FilePath')) { $path.InnerText | Should -BeLike '*AZR.exe' -Because $f.FullName }
        }
    }
    It 'uses only placeholders its node supports in AppArgs' {
        foreach ($n in $script:Nodes.Keys) {
            $node = $script:Nodes[$n]
            if (-not $node.AppArgs) { continue }
            foreach ($m in [regex]::Matches($node.AppArgs, '##SUB:([^#]+)##')) { $node.Placeholders | Should -Contain $m.Groups[1].Value -Because $n }
        }
    }
    It 'uses only placeholders its node supports' {
        foreach ($n in $script:Nodes.Keys) {
            $node = $script:Nodes[$n]
            if (-not $node.TargetArgs) { continue }
            foreach ($m in [regex]::Matches($node.TargetArgs, '##SUB:([^#]+)##')) { $node.Placeholders | Should -Contain $m.Groups[1].Value }
        }
    }
    It 'resolves definitions from the manifest with defaults' {
        InModuleScope AZR.RightClickTools {
            $d = Get-AZRActionDefinition -Id 'BitLockerRecoveryKey'
            $d.Risk | Should -Be 'Secret'
            (Get-AZRActionDefinition -Id 'Ping').Risk | Should -Be 'Read'
            Get-AZRActionDefinition -Id 'NoSuchAction' | Should -BeNullOrEmpty
        }
    }
}

Describe 'Invoke-AZRAction' {
    It 'rejects unknown actions' {
        { Invoke-AZRAction -Action 'Nope' -ComputerName 'PC01' } | Should -Throw '*Unknown action*'
    }
}

Describe 'Build-ConsoleExtension' {
    BeforeAll {
        $script:Out = Join-Path ([System.IO.Path]::GetTempPath()) ('azr-test-' + [guid]::NewGuid())
        & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\Program Files\AZR-RightClickTools\Launcher\Invoke-AZRLauncher.ps1' -OutputPath $script:Out
    }
    AfterAll { Remove-Item -LiteralPath $script:Out -Recurse -Force -ErrorAction SilentlyContinue }

    It 'writes well-formed XML for each node that has a GUID and actions' {
        $files = Get-ChildItem -Path $script:Out -Recurse -Filter '*.xml'
        $files.Count | Should -Be 2
        foreach ($f in $files) { { [xml](Get-Content -LiteralPath $f.FullName -Raw) } | Should -Not -Throw }
    }
    It 'uses the device substitution on the device node and collection ID on the collection node' {
        $dev = Get-Content -Raw (Join-Path $script:Out 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml')
        $col = Get-Content -Raw (Join-Path $script:Out '3fd01cd1-9e01-461e-92cd-94866b8d1f39\AZR-RightClickTools.xml')
        $dev | Should -Match '##SUB:Name##'
        $col | Should -Match '##SUB:CollectionID##'
        $col | Should -Not -Match 'Action RemoteShell'
        $col | Should -Not -Match 'Action BitLockerRecoveryKey'
        $dev | Should -Match 'Action BitLockerRecoveryKey'
    }
    It 'launches PowerShell in STA mode for the WPF windows' {
        (Get-Content -Raw (Join-Path $script:Out 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml')) | Should -Match '-STA'
    }
    It 'escapes XML special characters in menu names' {
        $dev = Get-Content -Raw (Join-Path $script:Out 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml')
        $dev | Should -Match 'Machine Policy Retrieval &amp;&amp; Evaluation'
        $dev | Should -Not -Match 'Retrieval && Evaluation'
    }
    It 'generates one menu entry per action per target' {
        $dev = [xml](Get-Content -Raw (Join-Path $script:Out 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml'))
        $count = @($dev.SelectNodes('//ActionDescription[@Class="Executable"]')).Count
        $count | Should -Be @($script:AllActions | Where-Object { $_.Targets -contains 'Device' -and -not $_.AppOnly }).Count
    }
    It 'refuses an invalid manifest and lists the problems' {
        $bad = Join-Path $TestDrive 'bad.psd1'
        Set-Content -LiteralPath $bad -Value "@{ SchemaVersion = 2; Menu = 'X'; Groups = @(@{ Name = 'G'; Actions = @(@{ Id = 'A'; Name = 'n'; Description = 'd'; Targets = 'Nowhere'; Risk = 'Explode' }, @{ Id = 'Danger'; Name = 'n'; Description = 'd'; Targets = 'Device'; Risk = 'Destructive'; Confirm = 'None' }) }) }"
        { & (Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1') -LauncherPath 'C:\l.ps1' -OutputPath (Join-Path $TestDrive 'o') -ManifestPath $bad } |
            Should -Throw '*unknown target*'
    }
}

Describe 'Get-AZRConsoleNodes tool' {
    It 'reports placeholders and menu names per node GUID folder' {
        . (Join-Path $script:Root 'tools\Get-AZRConsoleNodes.ps1')
        $guid = '11111111-2222-3333-4444-555555555555'
        $dir = Join-Path $TestDrive "Actions\$guid"
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        New-Item -ItemType Directory -Path (Join-Path $TestDrive 'Actions\not-a-guid') -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $dir 'x.xml') -Value '<A DisplayName="Delete"><P>-n ##SUB:Name## ##SUB:ResourceID## ##SUB:Name##</P></A>'
        $r = @(Get-AZRConsoleNodeInfo -ActionsPath (Join-Path $TestDrive 'Actions'))
        $r.Count | Should -Be 1
        $r[0].Guid | Should -Be $guid
        $r[0].Placeholders | Should -Be @('Name', 'ResourceID')
        $r[0].MenuNames | Should -Contain 'Delete'
    }
    It 'finds collection node folders and skips every other kind of node' {
        . (Join-Path $script:Root 'tools\Get-AZRConsoleNodes.ps1')
        $nodes = @(
            [pscustomobject]@{ Guid = 'a'; Placeholders = @('CollectionID', 'Name', '__Server') }
            [pscustomobject]@{ Guid = 'b'; Placeholders = @('CollectionID', 'AssignmentID') }
            [pscustomobject]@{ Guid = 'c'; Placeholders = @('Name', 'ResourceID') }
            [pscustomobject]@{ Guid = 'd'; Placeholders = @('CollectionID') }
            [pscustomobject]@{ Guid = 'e'; Placeholders = @('CollectionID', 'UniqueUserName') }
            [pscustomobject]@{ Guid = 'f'; Placeholders = @() }
        )
        @(Select-AZRCollectionNodeFolder -Node $nodes -ExcludeGuid 'd') | Should -Be @('a')
        @(Select-AZRCollectionNodeFolder -Node $nodes) | Should -Be @('a', 'd')
    }
    It 'ignores our own menu file when it reads a folder' {
        . (Join-Path $script:Root 'tools\Get-AZRConsoleNodes.ps1')
        $dir = Join-Path $TestDrive 'Actions2\11111111-2222-3333-4444-555555555555'
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $dir 'AZR-RightClickTools.xml') -Value '<A DisplayName="AZR"><P>##SUB:CollectionID##</P></A>'
        @(Get-AZRConsoleNodeInfo -ActionsPath (Join-Path $TestDrive 'Actions2'))[0].Placeholders.Count | Should -Be 0
    }
}
