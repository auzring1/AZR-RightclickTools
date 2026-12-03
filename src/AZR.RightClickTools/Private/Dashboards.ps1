# Pure data shaping for dashboards (unit-tested); the Public functions fetch data and show windows.

function ConvertTo-AZRLapsRecord {
    <#
    .SYNOPSIS
        One AD computer object to a LAPS dashboard row. No password value is ever read: only the expiration attributes.
    .DESCRIPTION
        State: 'No LAPS password' (neither attribute set), 'Expires too far out' (more than MaxDays ahead), 'Overdue' (expired),
        otherwise 'Compliant'. Flavor is Windows LAPS, Legacy LAPS or None.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Computer, [int]$MaxDays = 30, [datetime]$Now = (Get-Date))
    $win = $Computer.'msLAPS-PasswordExpirationTime'
    $leg = $Computer.'ms-Mcs-AdmPwdExpirationTime'
    $flavor = 'None'; $expires = $null
    if ($win) { $flavor = 'Windows LAPS'; $expires = [datetime]::FromFileTime([int64]$win) }
    elseif ($leg) { $flavor = 'Legacy LAPS'; $expires = [datetime]::FromFileTime([int64]$leg) }
    $state = if ($flavor -eq 'None') { 'No LAPS password' }
    elseif ($expires -lt $Now) { 'Overdue' }
    elseif ($expires -gt $Now.AddDays($MaxDays)) { 'Expires too far out' }
    else { 'Compliant' }
    [pscustomobject]@{
        Name = $Computer.Name; State = $state; Flavor = $flavor; Expires = $expires
        PasswordLastSet = $Computer.PasswordLastSet; OS = $Computer.OperatingSystem; OSVersion = $Computer.OperatingSystemVersion
        DistinguishedName = $Computer.DistinguishedName
    }
}

function Get-AZRLapsChartSpec {
    <# Pie chart specs for the LAPS dashboard from rows made by ConvertTo-AZRLapsRecord. #>
    [CmdletBinding()]
    param([object[]]$Row)
    $count = { param($pred) @($Row | Where-Object $pred).Count }
    @(
        @{ Title = 'LAPS password in Active Directory'; Slices = @(
                @{ Label = 'With LAPS password'; Value = (& $count { $_.Flavor -ne 'None' }); Color = '#0EA5A4' }
                @{ Label = 'Without LAPS password'; Value = (& $count { $_.Flavor -eq 'None' }); Color = '#EF4444' }) }
        @{ Title = 'Compliance state'; Slices = @(
                @{ Label = 'Compliant'; Value = (& $count { $_.State -eq 'Compliant' }); Color = '#16A34A' }
                @{ Label = 'Overdue'; Value = (& $count { $_.State -eq 'Overdue' }); Color = '#F59E0B' }
                @{ Label = 'Expires too far out'; Value = (& $count { $_.State -eq 'Expires too far out' }); Color = '#8B5CF6' }
                @{ Label = 'No LAPS password'; Value = (& $count { $_.State -eq 'No LAPS password' }); Color = '#EF4444' }) }
        @{ Title = 'LAPS flavor'; Slices = @(
                @{ Label = 'Windows LAPS'; Value = (& $count { $_.Flavor -eq 'Windows LAPS' }); Color = '#0EA5A4' }
                @{ Label = 'Legacy LAPS'; Value = (& $count { $_.Flavor -eq 'Legacy LAPS' }); Color = '#3B82F6' }
                @{ Label = 'None'; Value = (& $count { $_.Flavor -eq 'None' }); Color = '#94A3B8' }) }
    )
}

function Get-AZRHomeXaml {
    $xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="AZR Tools" Width="1060" Height="640" WindowStartupLocation="CenterScreen" FontFamily="Segoe UI" FontSize="13"
        Background="{DynamicResource BgBrush}" UseLayoutRounding="True">
  <Window.Resources>
@RESOURCES@
  </Window.Resources>
  <DockPanel>
    <Border DockPanel.Dock="Top" Background="{StaticResource HeaderBrush}" Padding="28,22">
      <DockPanel>
        <ContentControl x:Name="LogoHost" DockPanel.Dock="Left" Margin="0,0,16,0" VerticalAlignment="Center"/>
        <StackPanel VerticalAlignment="Center">
          <TextBlock Text="AZR Tools" Foreground="@HeaderText@" FontSize="26" FontWeight="SemiBold"/>
          <TextBlock Text="Right-click tools, dashboards and remote management for Configuration Manager" Foreground="@HeaderMuted@" Margin="0,2,0,0"/>
        </StackPanel>
      </DockPanel>
    </Border>
    <ScrollViewer VerticalScrollBarVisibility="Auto" Padding="28,22">
      <StackPanel>
        <TextBlock Text="Dashboards" FontSize="18" FontWeight="SemiBold" Foreground="{StaticResource TextBrush}" Margin="0,0,0,12"/>
        <WrapPanel x:Name="Tiles"/>
      </StackPanel>
    </ScrollViewer>
  </DockPanel>
</Window>
'@
    Expand-AZRThemeTokens -Xaml $xaml.Replace('@RESOURCES@', (Get-AZRThemeResourcesXaml)) -Palette (Get-AZRThemePalette -Mode (Get-AZRThemeMode))
}
