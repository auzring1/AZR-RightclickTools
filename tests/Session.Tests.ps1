BeforeDiscovery {
    Import-Module (Join-Path $PSScriptRoot '..\src\AZR.RightClickTools\AZR.RightClickTools.psd1') -Force
}
BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\src\AZR.RightClickTools\AZR.RightClickTools.psd1') -Force
    $env:AZR_LOG_DIR = Join-Path $TestDrive 'logs'
    $env:AZR_SETTINGS_USER = Join-Path $TestDrive 'user.json'
    $env:AZR_SETTINGS_MACHINE = Join-Path $TestDrive 'machine.json'
}
AfterAll {
    foreach ($v in 'AZR_LOG_DIR', 'AZR_SETTINGS_USER', 'AZR_SETTINGS_MACHINE') { Remove-Item "Env:$v" -ErrorAction SilentlyContinue }
}

# Some WMI namespaces (BitLocker, the ConfigMgr client cache) refuse WinRM callers but accept an encrypted DCOM session.
Describe 'CIM session protocol fallback' {
    BeforeEach {
        Mock -ModuleName AZR.RightClickTools New-AZRCimSession { [pscustomobject]@{ Protocol = $Protocol } }
        Mock -ModuleName AZR.RightClickTools Close-AZRCimSession { }
        Mock -ModuleName AZR.RightClickTools Write-AZRLog { }
    }
    It 'recognises a refusal but not a missing namespace' {
        InModuleScope AZR.RightClickTools {
            Test-AZRWmiRefusal -Message 'Access denied ' | Should -BeTrue
            Test-AZRWmiRefusal -Message 'Access is denied.' | Should -BeTrue
            Test-AZRWmiRefusal -Message 'The WMI provider returned an unknown error: HRESULT 0x8004101e' | Should -BeTrue
            Test-AZRWmiRefusal -Message 'Invalid namespace' | Should -BeFalse
            Test-AZRWmiRefusal -Message 'The RPC server is unavailable' | Should -BeFalse
        }
    }
    It 'uses one WinRM-first session when the call works' {
        InModuleScope AZR.RightClickTools {
            $r = Invoke-AZRWithCimSession -ComputerName PC01 -ScriptBlock { param($s) 'ok' }
            $r | Should -Be 'ok'
            Should -Invoke New-AZRCimSession -Times 1 -Exactly -ParameterFilter { $Protocol -eq 'Auto' }
        }
    }
    It 'opens DCOM first with -PreferDcom' {
        InModuleScope AZR.RightClickTools {
            Invoke-AZRWithCimSession -ComputerName PC01 -PreferDcom -ScriptBlock { param($s) 'ok' } | Should -Be 'ok'
            Should -Invoke New-AZRCimSession -Times 1 -Exactly -ParameterFilter { $Protocol -eq 'Dcom' }
            Should -Invoke New-AZRCimSession -Times 0 -ParameterFilter { $Protocol -ne 'Dcom' }
        }
    }
    It 'retries over the other protocol when the device refuses the caller' {
        InModuleScope AZR.RightClickTools {
            $script:calls = 0
            $r = Invoke-AZRWithCimSession -ComputerName PC01 -ScriptBlock { param($s) $script:calls++; if ($s.Protocol -eq 'Auto') { throw 'Access denied ' } 'second' }
            $r | Should -Be 'second'
            $script:calls | Should -Be 2
            Should -Invoke New-AZRCimSession -Times 1 -Exactly -ParameterFilter { $Protocol -eq 'Dcom' }
            Should -Invoke Close-AZRCimSession -Times 2 -Exactly
        }
    }
    It 'retries WinRM after DCOM is refused or the RPC server is unavailable' {
        InModuleScope AZR.RightClickTools {
            $r = Invoke-AZRWithCimSession -ComputerName PC01 -PreferDcom -ScriptBlock { param($s) if ($s.Protocol -eq 'Dcom') { throw 'The RPC server is unavailable.' } 'via winrm' }
            $r | Should -Be 'via winrm'
            Should -Invoke New-AZRCimSession -Times 1 -Exactly -ParameterFilter { $Protocol -eq 'Wsman' }
        }
    }
    It 'names both protocols when both refuse' {
        InModuleScope AZR.RightClickTools {
            { Invoke-AZRWithCimSession -ComputerName PC01 -PreferDcom -ScriptBlock { param($s) throw "Access denied on $($s.Protocol)" } } |
                Should -Throw '*DCOM: Access denied on Dcom*WinRM: Access denied on Wsman*local administrator*'
        }
    }
    It 'does not retry an error that is not a refusal' {
        InModuleScope AZR.RightClickTools {
            { Invoke-AZRWithCimSession -ComputerName PC01 -ScriptBlock { param($s) throw 'Invalid namespace' } } | Should -Throw '*Invalid namespace*'
            Should -Invoke New-AZRCimSession -Times 1 -Exactly
        }
    }
}
