function Get-AZRLapsDashboard {
    <#
    .SYNOPSIS
        LAPS compliance for AD computers: has a LAPS password, which flavor, and whether the expiry is sane. Reads only
        the expiration attributes, never a password.
    .PARAMETER SearchBase
        Optional OU distinguished name to scan.
    .PARAMETER MaxDays
        Expiry further out than this is reported as 'Expires too far out' (default 30).
    #>
    [CmdletBinding()]
    param([string]$SearchBase, [ValidateRange(1, 365)][int]$MaxDays = 30, [pscredential]$Credential)
    if (-not (Test-AZRAdAvailable)) { throw 'The ActiveDirectory PowerShell module (RSAT) is required for the LAPS dashboard.' }
    $p = Get-AZRAdParameter -Credential $Credential
    if ($SearchBase) { $p.SearchBase = $SearchBase }
    $props = 'msLAPS-PasswordExpirationTime', 'ms-Mcs-AdmPwdExpirationTime', 'PasswordLastSet', 'OperatingSystem', 'OperatingSystemVersion'
    $now = Get-Date
    Get-ADComputer @p -Filter { Enabled -eq $true } -Properties $props | ForEach-Object { ConvertTo-AZRLapsRecord -Computer $_ -MaxDays $MaxDays -Now $now }
}

function Show-AZRLapsDashboard {
    <# Opens the LAPS dashboard: three charts above a sortable, exportable computer list. #>
    [CmdletBinding()]
    param([string]$SearchBase, [int]$MaxDays = 30)
    $sb = if ($SearchBase) { "-SearchBase '" + ($SearchBase -replace "'", "''") + "'" } else { '' }
    $tab = @{
        Name = 'Computers'
        Loader = [scriptblock]::Create("Get-AZRLapsDashboard $sb -MaxDays $MaxDays")
        Charts = { param($rows) Get-AZRLapsChartSpec -Row $rows }
    }
    Show-AZRWindow -Title 'LAPS Dashboard' -Subtitle 'Windows LAPS and legacy LAPS password presence and expiry, read from Active Directory' -Tab @($tab)
}

function Show-AZRHome {
    <#
    .SYNOPSIS
        AZR Tools home: dashboards and tools at a glance. Tiles open the available dashboards; the rest are marked as planned.
    #>
    [CmdletBinding()]
    param()
    if (-not (Test-AZRWindows)) { throw 'The home window requires Windows.' }
    Invoke-AZRSta -ScriptBlock {
        & (Get-Module AZR.RightClickTools) {
            Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
            $tiles = @(
                @{ Title = 'LAPS Dashboard'; Text = 'Shows which computers have a LAPS password in AD and whether expiry is within policy.'; Run = { Show-AZRLapsDashboard }; Ready = $true }
                @{ Title = 'BitLocker Compliance'; Text = 'Missing recovery keys and unencrypted devices. Planned for a later milestone.'; Ready = $false }
                @{ Title = 'Software Updates Status'; Text = 'Update compliance by device and category. Planned for a later milestone.'; Ready = $false }
                @{ Title = 'AD Cleanup'; Text = 'Devices in ConfigMgr but not AD and the reverse. Planned for a later milestone.'; Ready = $false }
                @{ Title = 'Content Distribution Monitor'; Text = 'Distribution point health and failed content. Planned for a later milestone.'; Ready = $false }
                @{ Title = 'Hardware and Firmware Audit'; Text = 'Chassis, model, Secure Boot, UEFI and BIOS. Planned for a later milestone.'; Ready = $false }
            )
            $xaml = Get-AZRHomeXaml
            $w = [System.Windows.Markup.XamlReader]::Parse($xaml)
            $w.FindName('LogoHost').Content = New-AZRLogo -Size 40
            $conv = New-Object System.Windows.Media.BrushConverter
            $pal = Get-AZRThemePalette -Mode (Get-AZRThemeMode)
            $host1 = $w.FindName('Tiles')
            foreach ($t in $tiles) {
                $b = New-Object System.Windows.Controls.Border
                $b.Width = 300; $b.Margin = '0,0,14,14'; $b.Padding = '18'; $b.CornerRadius = '6'; $b.BorderThickness = '1'
                $b.Background = $conv.ConvertFromString($pal.Surface); $b.BorderBrush = $conv.ConvertFromString($pal.Border)
                $sp = New-Object System.Windows.Controls.StackPanel
                $h = New-Object System.Windows.Controls.TextBlock; $h.Text = $t.Title; $h.FontSize = 16; $h.FontWeight = 'SemiBold'; $h.Foreground = $conv.ConvertFromString($pal.Text)
                $d = New-Object System.Windows.Controls.TextBlock; $d.Text = $t.Text; $d.TextWrapping = 'Wrap'; $d.Margin = '0,6,0,14'; $d.MinHeight = 54; $d.Foreground = $conv.ConvertFromString($pal.TextMuted)
                $btn = New-Object System.Windows.Controls.Button; $btn.Content = $(if ($t.Ready) { 'Open' } else { 'Planned' }); $btn.IsEnabled = $t.Ready; $btn.HorizontalAlignment = 'Left'
                if ($t.Ready) { $btn.Style = $w.FindResource('PrimaryButton'); $btn.Tag = $t.Run; $btn.Add_Click({ param($s, $e) & ([scriptblock]$s.Tag) }) }
                [void]$sp.Children.Add($h); [void]$sp.Children.Add($d); [void]$sp.Children.Add($btn)
                $b.Child = $sp
                [void]$host1.Children.Add($b)
            }
            [void]$w.ShowDialog()
        }
    }
}
