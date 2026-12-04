BeforeAll {
    $script:Root = Join-Path $PSScriptRoot '..'
    Import-Module (Join-Path $script:Root 'src\AZR.RightClickTools\AZR.RightClickTools.psd1') -Force
}

Describe 'Theme' {
    It 'has the same keys in light and dark palettes and every token used in XAML resolves' {
        InModuleScope AZR.RightClickTools {
            $l = Get-AZRThemePalette -Mode Light
            $d = Get-AZRThemePalette -Mode Dark
            ($l.Keys | Sort-Object) -join ',' | Should -Be (($d.Keys | Sort-Object) -join ',')
            foreach ($xaml in (Get-AZRWindowXaml), (Get-AZRSecretWindowXaml), (Get-AZRHomeXaml)) {
                $xaml | Should -Not -Match '@[A-Za-z0-9]+@' -Because 'all palette tokens must be replaced'
                { [xml]$xaml } | Should -Not -Throw
            }
        }
    }
    It 'expands tokens longest-first so AccentHover is not clobbered by Accent' {
        InModuleScope AZR.RightClickTools {
            Expand-AZRThemeTokens -Xaml '@AccentHover@ @Accent@' -Palette @{ Accent = '#111111'; AccentHover = '#222222' } | Should -Be '#222222 #111111'
        }
    }
    It 'accepts only known Theme values in settings' {
        InModuleScope AZR.RightClickTools {
            Test-AZRSettingValue -Key Theme -Value 'Dark' | Should -BeNullOrEmpty
            Test-AZRSettingValue -Key Theme -Value 'Neon' | Should -Match 'must be one of'
        }
    }
    It 'parses the full window under WPF (Windows only)' -Skip:($env:OS -ne 'Windows_NT') {
        InModuleScope AZR.RightClickTools {
            $r = Invoke-AZRSta -ScriptBlock {
                & (Get-Module AZR.RightClickTools) {
                    Add-Type -AssemblyName PresentationFramework
                    $w = [System.Windows.Markup.XamlReader]::Parse((Get-AZRWindowXaml))
                    $s = [System.Windows.Markup.XamlReader]::Parse((Get-AZRSecretWindowXaml))
                    $h = [System.Windows.Markup.XamlReader]::Parse((Get-AZRHomeXaml))
                    $logo = New-AZRLogo -Size 32
                    [pscustomobject]@{ Win = [bool]$w.FindName('Tabs'); Secret = [bool]$s.FindName('Items'); Home = [bool]$h.FindName('Tiles'); Logo = [bool]$logo }
                }
            }
            $r.Win | Should -BeTrue; $r.Secret | Should -BeTrue; $r.Home | Should -BeTrue; $r.Logo | Should -BeTrue
        }
    }
}

Describe 'Pie chart geometry' {
    It 'splits slices by share and starts at 12 o''clock' {
        InModuleScope AZR.RightClickTools {
            $g = @(Get-AZRPieSlice -Slice @(@{ Label = 'a'; Value = 1; Color = '#fff' }, @{ Label = 'b'; Value = 3; Color = '#000' }) -Radius 10 -Cx 0 -Cy 0)
            $g.Count | Should -Be 2
            $g[0].Share | Should -Be 0.25
            [math]::Round($g[0].X0, 6) | Should -Be 0
            [math]::Round($g[0].Y0, 6) | Should -Be -10
            [math]::Round($g[0].X1, 6) | Should -Be 10          # 90 degrees clockwise from the top is 3 o'clock
            $g[0].LargeArc | Should -BeFalse
            $g[1].LargeArc | Should -BeTrue
        }
    }
    It 'drops zero slices, flags a lone slice as a full circle, and returns nothing for no data' {
        InModuleScope AZR.RightClickTools {
            $g = @(Get-AZRPieSlice -Slice @(@{ Label = 'a'; Value = 0; Color = '#fff' }, @{ Label = 'b'; Value = 5; Color = '#000' }))
            $g.Count | Should -Be 1
            $g[0].Full | Should -BeTrue
            @(Get-AZRPieSlice -Slice @(@{ Label = 'a'; Value = 0; Color = '#fff' })).Count | Should -Be 0
        }
    }
}

Describe 'LAPS dashboard data' {
    It 'classifies computers by flavor and expiry' {
        InModuleScope AZR.RightClickTools {
            $Now = [datetime]'2026-12-03T12:00:00'
            $mk = { param($n, $w, $l) [pscustomobject]@{ Name = $n; 'msLAPS-PasswordExpirationTime' = $w; 'ms-Mcs-AdmPwdExpirationTime' = $l; DistinguishedName = "CN=$n" } }
            (ConvertTo-AZRLapsRecord -Computer (& $mk 'A' $null $null) -Now $Now).State | Should -Be 'No LAPS password'
            $ok = $Now.AddDays(10).ToFileTime(); $far = $Now.AddDays(90).ToFileTime(); $old = $Now.AddDays(-2).ToFileTime()
            $a = ConvertTo-AZRLapsRecord -Computer (& $mk 'B' $ok $null) -Now $Now
            $a.State | Should -Be 'Compliant'; $a.Flavor | Should -Be 'Windows LAPS'
            (ConvertTo-AZRLapsRecord -Computer (& $mk 'C' $null $far) -Now $Now).State | Should -Be 'Expires too far out'
            $l = ConvertTo-AZRLapsRecord -Computer (& $mk 'D' $null $old) -Now $Now
            $l.State | Should -Be 'Overdue'; $l.Flavor | Should -Be 'Legacy LAPS'
        }
    }
    It 'builds chart specs whose slices add up to the number of computers' {
        InModuleScope AZR.RightClickTools {
            $rows = @(
                [pscustomobject]@{ State = 'Compliant'; Flavor = 'Windows LAPS' }
                [pscustomobject]@{ State = 'Overdue'; Flavor = 'Legacy LAPS' }
                [pscustomobject]@{ State = 'No LAPS password'; Flavor = 'None' }
            )
            $specs = @(Get-AZRLapsChartSpec -Row $rows)
            $specs.Count | Should -Be 3
            foreach ($s in $specs) { (($s.Slices | ForEach-Object { $_.Value } | Measure-Object -Sum).Sum) | Should -Be 3 }
        }
    }
}

Describe 'Remote Software Center' {
    It 'maps evaluation, install and baseline codes' {
        InModuleScope AZR.RightClickTools {
            ConvertTo-AZREvaluationState -Code 7 | Should -Be 'Installing'
            ConvertTo-AZREvaluationState -Code 13 | Should -Be 'Error'
            ConvertTo-AZREvaluationState -Code 99 | Should -Be 'State 99'
            ConvertTo-AZRApplicationInstallState -Value 'NotInstalled' | Should -Be 'Not installed'
            ConvertTo-AZRApplicationInstallState -Value 'Installed' | Should -Be 'Installed'
            ConvertTo-AZRBaselineStatus -Code 1 | Should -Be 'Compliant'
            ConvertTo-AZRBaselineStatus -Code 42 | Should -Be 'Status 42'
        }
    }
    It 'reads applications through CCM_Application and shapes rows' {
        Mock -ModuleName AZR.RightClickTools Invoke-AZRWithCimSession { & $ScriptBlock ([pscustomobject]@{}) }
        Mock -ModuleName AZR.RightClickTools Get-AZRCim {
            [pscustomobject]@{ Name = 'Chrome'; Publisher = 'Google'; SoftwareVersion = '1.0'; InstallState = 'NotInstalled'; EvaluationState = 0; Deadline = $null; Id = 'ScopeId_1/Application_2'; Revision = 3; IsMachineTarget = $true }
        }
        $rows = @(Get-AZRRscApplication -ComputerName PC01)
        $rows.Count | Should -Be 1
        $rows[0].InstallState | Should -Be 'Not installed'
        $rows[0].Scope | Should -Be 'Device'
        Should -Invoke -ModuleName AZR.RightClickTools Get-AZRCim -ParameterFilter { $Namespace -eq 'root\ccm\ClientSDK' -and $ClassName -eq 'CCM_Application' }
    }
    It 'installs an application with the CCM_Application method and reports failures' {
        Mock -ModuleName AZR.RightClickTools Invoke-AZRWithCimSession { & $ScriptBlock ([pscustomobject]@{}) }
        Mock -ModuleName AZR.RightClickTools Write-AZRLog {}
        Mock -ModuleName AZR.RightClickTools Invoke-AZRCim { [pscustomobject]@{ ReturnValue = 0 } }
        $r = Invoke-AZRRscApplicationAction -ComputerName PC01 -Action Install -Id 'ScopeId_1/Application_2' -Revision 3 -Confirm:$false
        $r.Success | Should -BeTrue
        Should -Invoke -ModuleName AZR.RightClickTools Invoke-AZRCim -ParameterFilter { $MethodName -eq 'Install' -and $Arguments.Id -eq 'ScopeId_1/Application_2' -and $Arguments.Revision -eq '3' }
        Mock -ModuleName AZR.RightClickTools Invoke-AZRCim { [pscustomobject]@{ ReturnValue = 5 } }
        (Invoke-AZRRscApplicationAction -ComputerName PC01 -Action Uninstall -Id 'x' -Revision 1 -Confirm:$false).Message | Should -Match 'returned 5'
    }
    It 'rejects malformed ids and revisions' {
        { Invoke-AZRRscApplicationAction -ComputerName PC01 -Action Install -Id 'a; calc' -Revision 1 -Confirm:$false } | Should -Throw
        { Invoke-AZRRscApplicationAction -ComputerName PC01 -Action Install -Id 'ok' -Revision 'x' -Confirm:$false } | Should -Throw
        { Install-AZRRscUpdate -ComputerName PC01 -UpdateId 'not-a-guid' -Confirm:$false } | Should -Throw
    }
    It 'throws the row message from a failed window action' {
        InModuleScope AZR.RightClickTools {
            { [pscustomobject]@{ Success = $false; Message = 'boom' } | Assert-AZRRowSuccess } | Should -Throw 'boom'
            { [pscustomobject]@{ Success = $true; Message = 'ok' } | Assert-AZRRowSuccess } | Should -Not -Throw
        }
    }
}

Describe 'Menu layout' {
    It 'uses the five-group layout' {
        $m = Import-PowerShellDataFile (Join-Path $script:Root 'src\Actions.psd1')
        ($m.Groups.Name) -join '|' | Should -Be 'Client Actions|Client Tools|Console Tools|Security Tools|Remote Tools|User Tools|Application Tools|Distribution Point Tools'
        ($m.Groups.Actions.Id) | Should -Contain 'RemoteSoftwareCenter'
    }
}

Describe 'Desktop app launch from the console menu' {
    It 'points App actions at AZR.exe on the device node only when an app path is given' {
        $out1 = Join-Path $TestDrive 'withApp'
        $out2 = Join-Path $TestDrive 'noApp'
        $tool = Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1'
        & $tool -LauncherPath 'C:\AZR\Launcher\Invoke-AZRLauncher.ps1' -AppPath 'C:\AZR\App\AZR.exe' -OutputPath $out1
        & $tool -LauncherPath 'C:\AZR\Launcher\Invoke-AZRLauncher.ps1' -OutputPath $out2
        $dev = [xml](Get-Content -Raw (Join-Path $out1 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml'))
        $rsc = $dev.SelectNodes('//ActionDescription[@DisplayName="Remote Software Center"]') | Select-Object -First 1
        $rsc.Executable.FilePath | Should -Be 'C:\AZR\App\AZR.exe'
        $rsc.Executable.Parameters | Should -Match '^--page rsc --computer "##SUB:Name##"'
        $plain = [xml](Get-Content -Raw (Join-Path $out2 'ed9dee86-eadd-4ac8-82a1-7234a4646e62\AZR-RightClickTools.xml'))
        ($plain.SelectNodes('//ActionDescription[@DisplayName="Remote Software Center"]') | Select-Object -First 1).Executable.FilePath | Should -Be 'PowerShell.exe'
    }
}

Describe 'Console menu for the User, Application and Distribution Point nodes' {
    BeforeAll {
        $script:Tool = Join-Path $script:Root 'tools\Build-ConsoleExtension.ps1'
        $script:UserGuid = '11111111-2222-3333-4444-555555555555'
        $text = (Get-Content -Raw (Join-Path $script:Root 'src\Nodes.psd1')) -replace '(?s)(User\s+= @\{ Guid = )\$null', "`$1'$($script:UserGuid)'"
        $script:NodesFile = Join-Path $TestDrive 'Nodes.psd1'
        Set-Content -LiteralPath $script:NodesFile -Value $text -Encoding UTF8
    }
    It 'writes nothing for planned nodes whose GUID is not known' {
        $out = Join-Path $TestDrive 'planned'
        & $script:Tool -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $out
        (Get-ChildItem $out -Directory).Name | Should -Not -Contain $script:UserGuid
        @(Get-ChildItem $out -Directory).Count | Should -Be 2
    }
    It 'opens the user window with the user placeholder once the GUID is set, and only when the app is installed' {
        $withApp = Join-Path $TestDrive 'user-app'
        $noApp = Join-Path $TestDrive 'user-noapp'
        & $script:Tool -LauncherPath 'C:\L.ps1' -AppPath 'C:\AZR\AZR.exe' -OutputPath $withApp -NodesPath $script:NodesFile
        & $script:Tool -LauncherPath 'C:\L.ps1' -OutputPath $noApp -NodesPath $script:NodesFile
        $xml = [xml](Get-Content -Raw (Join-Path $withApp "$script:UserGuid\AZR-RightClickTools.xml"))
        $item = $xml.SelectNodes('//ActionDescription[@DisplayName="User Information"]') | Select-Object -First 1
        $item.Executable.FilePath | Should -Be 'C:\AZR\AZR.exe'
        $item.Executable.Parameters | Should -Match '^--page user --user "##SUB:UniqueUserName##"'
        Test-Path (Join-Path $noApp $script:UserGuid) | Should -BeFalse
    }
}

