# WPF host: XAML lives here, styling is plain WPF (no third-party UI libraries). Works in Windows PowerShell 5.1
# and PowerShell 7 on Windows. WPF needs an STA thread; Invoke-AZRSta takes care of that.

function Get-AZRThemeMode {
    $mode = 'Auto'
    try { $m = (Get-AZRSettings).Theme; if ($m -in 'Auto', 'Light', 'Dark') { $mode = $m } } catch { Write-Verbose "Theme setting unreadable: $_" }
    $mode
}

function Get-AZRWindowXaml {
    <# Shell window: dark header band with the AZR mark, toolbar, left navigation (tabs), data area, status footer. #>
    $xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Width="1180" Height="720" MinWidth="720" MinHeight="420" WindowStartupLocation="CenterScreen"
        FontFamily="Segoe UI" FontSize="13" Background="{DynamicResource BgBrush}" UseLayoutRounding="True" SnapsToDevicePixels="True">
  <Window.Resources>
@RESOURCES@
  </Window.Resources>
  <DockPanel>
    <Border DockPanel.Dock="Top" Background="{StaticResource HeaderBrush}" Padding="20,14">
      <DockPanel>
        <ContentControl x:Name="LogoHost" DockPanel.Dock="Left" Margin="0,0,14,0" VerticalAlignment="Center"/>
        <StackPanel x:Name="HeaderRight" DockPanel.Dock="Right" Orientation="Horizontal" VerticalAlignment="Center"/>
        <StackPanel VerticalAlignment="Center">
          <TextBlock x:Name="HeaderTitle" Foreground="@HeaderText@" FontSize="20" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
          <TextBlock x:Name="HeaderSub" Foreground="@HeaderMuted@" FontSize="12" Margin="0,2,0,0" TextTrimming="CharacterEllipsis"/>
        </StackPanel>
      </DockPanel>
    </Border>
    <Border DockPanel.Dock="Bottom" Background="{StaticResource SurfaceBrush}" BorderBrush="{StaticResource BorderBrush}" BorderThickness="0,1,0,0" Padding="16,7">
      <DockPanel>
        <TextBlock x:Name="ErrorText" DockPanel.Dock="Right" Foreground="{StaticResource MutedBrush}" Text="0 errors"/>
        <TextBlock x:Name="StatusText" Foreground="{StaticResource MutedBrush}" TextTrimming="CharacterEllipsis"/>
      </DockPanel>
    </Border>
    <Border DockPanel.Dock="Top" Background="{StaticResource SurfaceBrush}" BorderBrush="{StaticResource BorderBrush}" BorderThickness="0,0,0,1" Padding="16,10">
      <DockPanel>
        <StackPanel DockPanel.Dock="Right" Orientation="Horizontal">
          <Button x:Name="BtnRefresh" Content="Refresh" Margin="6,0,0,0"/>
          <Button x:Name="BtnCsv" Content="Export CSV" Margin="6,0,0,0"/>
          <Button x:Name="BtnJson" Content="Export JSON" Margin="6,0,0,0"/>
          <Button x:Name="BtnCopy" Content="Copy" Margin="6,0,0,0"/>
        </StackPanel>
        <TextBox x:Name="FilterBox" Width="280" HorizontalAlignment="Left" ToolTip="Filter rows (matches any column)" Margin="0,0,12,0"/>
        <WrapPanel x:Name="ActionBar" VerticalAlignment="Center"/>
      </DockPanel>
    </Border>
    <TabControl x:Name="Tabs" Style="{StaticResource NavTabControl}"/>
  </DockPanel>
</Window>
'@
    Expand-AZRThemeTokens -Xaml $xaml.Replace('@RESOURCES@', (Get-AZRThemeResourcesXaml)) -Palette (Get-AZRThemePalette -Mode (Get-AZRThemeMode))
}

function Get-AZRSecretWindowXaml {
    $xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Width="680" SizeToContent="Height" WindowStartupLocation="CenterScreen" FontFamily="Segoe UI" FontSize="13"
        ResizeMode="CanMinimize" Topmost="True" Background="{DynamicResource BgBrush}" UseLayoutRounding="True">
  <Window.Resources>
@RESOURCES@
  </Window.Resources>
  <StackPanel>
    <Border Background="{StaticResource HeaderBrush}" Padding="20,14">
      <DockPanel>
        <ContentControl x:Name="LogoHost" DockPanel.Dock="Left" Margin="0,0,12,0" VerticalAlignment="Center"/>
        <TextBlock x:Name="HeaderTitle" Foreground="@HeaderText@" FontSize="18" FontWeight="SemiBold" VerticalAlignment="Center"/>
      </DockPanel>
    </Border>
    <Border Background="{StaticResource BgBrush}" Padding="20,14">
      <StackPanel>
        <Border BorderBrush="{StaticResource WarnBrush}" BorderThickness="3,0,0,0" Background="{StaticResource SurfaceBrush}" Padding="12,8" Margin="0,0,0,14">
          <TextBlock x:Name="Notice" TextWrapping="Wrap" Foreground="{StaticResource TextBrush}"/>
        </Border>
        <StackPanel x:Name="Items"/>
        <TextBlock x:Name="StatusText" Margin="0,6,0,0" Foreground="{StaticResource MutedBrush}"/>
        <Button x:Name="BtnClose" Content="Close" Style="{StaticResource PrimaryButton}" HorizontalAlignment="Right" Margin="0,12,0,0"/>
      </StackPanel>
    </Border>
  </StackPanel>
</Window>
'@
    Expand-AZRThemeTokens -Xaml $xaml.Replace('@RESOURCES@', (Get-AZRThemeResourcesXaml)) -Palette (Get-AZRThemePalette -Mode (Get-AZRThemeMode))
}

function Invoke-AZRSta {
    <# Runs a script block on an STA thread (required by WPF); reuses the current thread when it already is STA. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][scriptblock]$ScriptBlock, [object[]]$ArgumentList = @())
    if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -eq 'STA') { return & $ScriptBlock @ArgumentList }
    $mod = $ExecutionContext.SessionState.Module
    $manifest = Join-Path $mod.ModuleBase ($mod.Name + '.psd1')
    $iss = [initialsessionstate]::CreateDefault()
    if ($env:OS -eq 'Windows_NT') { $iss.ExecutionPolicy = [Microsoft.PowerShell.ExecutionPolicy]::Bypass }
    $rs = [runspacefactory]::CreateRunspace($iss)
    $rs.ApartmentState = 'STA'
    $rs.ThreadOptions = 'ReuseThread'
    $rs.Open()
    try {
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddCommand('Import-Module').AddParameter('Name', $manifest).AddParameter('Force').AddParameter('ErrorAction', 'Stop')
        [void]$ps.AddStatement().AddScript($ScriptBlock.ToString())
        foreach ($a in $ArgumentList) { [void]$ps.AddArgument($a) }
        $out = $ps.Invoke()
        if ($ps.Streams.Error.Count -gt 0) { throw $ps.Streams.Error[0].Exception }
        $out
    }
    finally { $rs.Close(); $rs.Dispose() }
}

function Test-AZRRowMatch {
    <# Case-insensitive "any property contains text" match used by the filter box. #>
    param($Row, [string]$Text)
    if ([string]::IsNullOrWhiteSpace($Text)) { return $true }
    foreach ($p in $Row.PSObject.Properties) {
        if ($null -ne $p.Value -and ([string]$p.Value).IndexOf($Text, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
    }
    $false
}

function New-AZRWindowObject {
    <#
    .SYNOPSIS
        Builds (but does not show) the host window. Returns @{ Window; State }. State holds the tab list for tests.
    .PARAMETER Tab
        Array of @{ Name; Data = <objects> } or @{ Name; Loader = <scriptblock returning objects> } (loaded when the tab is first shown).
    .PARAMETER Action
        Array of @{ Name; Script = <scriptblock taking the selected row>; Risk; NeedsSelection } buttons.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][object[]]$Tab,
        [object[]]$Action = @(),
        [string[]]$Target = @(),
        [string]$Subtitle
    )
    Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
    $window = [System.Windows.Markup.XamlReader]::Parse((Get-AZRWindowXaml))
    $window.Title = $Title
    $window.FindName('HeaderTitle').Text = $Title
    if (-not $Subtitle -and $Target.Count) { $Subtitle = 'Target: ' + ($Target -join ', ') }
    $window.FindName('HeaderSub').Text = $Subtitle
    $window.FindName('LogoHost').Content = New-AZRLogo -Size 38
    $state = @{
        Window  = $window
        Tabs    = New-Object System.Collections.Generic.List[object]
        Target  = $Target
        Title   = $Title
        Actions = $Action
        Name    = ($Title -replace '[^A-Za-z0-9_\-]', '_')
        ActionButtons = @()
        Errors  = 0
    }
    $state.TabControl = $window.FindName('Tabs')
    $state.Status = $window.FindName('StatusText')
    $state.Filter = $window.FindName('FilterBox')
    $state.ErrorText = $window.FindName('ErrorText')
    $state.TabControl.Style = $window.FindResource($(if (@($Tab).Count -gt 1) { 'NavTabControl' } else { 'SingleTabControl' }))
    $actionBar = $window.FindName('ActionBar')

    foreach ($t in $Tab) {
        $grid = New-Object System.Windows.Controls.DataGrid
        $grid.IsReadOnly = $true
        $grid.AutoGenerateColumns = $true
        $grid.SelectionMode = 'Extended'
        $grid.CanUserAddRows = $false
        $item = New-Object System.Windows.Controls.TabItem
        $item.Header = $t.Name
        $item.Style = $window.FindResource('NavTabItem')
        $tabHost = New-Object System.Windows.Controls.DockPanel
        $chartHost = New-Object System.Windows.Controls.WrapPanel
        $chartHost.Visibility = 'Collapsed'
        [System.Windows.Controls.DockPanel]::SetDock($chartHost, 'Top')
        [void]$tabHost.Children.Add($chartHost)
        [void]$tabHost.Children.Add($grid)
        $item.Content = $tabHost
        [void]$state.TabControl.Items.Add($item)
        # Re-create script blocks here so they are bound to this module and runspace.
        $loader = if ($t.Loader) { [scriptblock]::Create($t.Loader.ToString()) } else { $null }
        $charts = if ($t.Charts) { [scriptblock]::Create($t.Charts.ToString()) } else { $null }
        $entry = @{ Name = $t.Name; Grid = $grid; Loader = $loader; Loaded = $false; Data = $t.Data; ChartHost = $chartHost; Charts = $charts }
        $state.Tabs.Add($entry)
        if (-not $t.Loader) { Set-AZRWindowTabData -State $state -Entry $entry -Rows $t.Data }
    }

    foreach ($a in $Action) {
        $btn = New-Object System.Windows.Controls.Button
        $btn.Content = $a.Name
        $btn.Margin = '0,0,6,0'
        $btn.Style = $window.FindResource($(if ($a.Risk -eq 'Destructive') { 'DangerButton' } else { 'PrimaryButton' }))
        $btn.Tag = @{ Tab = $a.Tab; Name = $a.Name; Risk = $a.Risk; NeedsSelection = [bool]$a.NeedsSelection; Script = [scriptblock]::Create($a.Script.ToString()) }
        $btn.Add_Click({ param($s, $e) Invoke-AZRWindowAction -State $script:AZRWindowState -Action $s.Tag })
        [void]$actionBar.Children.Add($btn)
        $state.ActionButtons += $btn
    }
    if (-not $Action) { $actionBar.Visibility = 'Collapsed' }

    # Select the first page explicitly: a TabControl that is not shown yet can stay at SelectedIndex -1, which left single-tab windows empty.
    if ($state.TabControl.Items.Count -gt 0) { $state.TabControl.SelectedIndex = 0 }
    $script:AZRWindowState = $state
    $state.TabControl.Add_SelectionChanged({ param($s, $e) if ($e.OriginalSource -eq $s) { Update-AZRWindowTab -State $script:AZRWindowState; Update-AZRActionBar -State $script:AZRWindowState } })
    $state.Filter.Add_TextChanged({ Update-AZRWindowFilter -State $script:AZRWindowState })
    $window.FindName('BtnRefresh').Add_Click({ Update-AZRWindowTab -State $script:AZRWindowState -Force })
    $window.FindName('BtnCsv').Add_Click({ Export-AZRWindowRows -State $script:AZRWindowState -Format Csv })
    $window.FindName('BtnJson').Add_Click({ Export-AZRWindowRows -State $script:AZRWindowState -Format Json })
    $window.FindName('BtnCopy').Add_Click({ Export-AZRWindowRows -State $script:AZRWindowState -Format Clipboard })
    $window.Add_Loaded({ Update-AZRWindowTab -State $script:AZRWindowState; Update-AZRActionBar -State $script:AZRWindowState })
    @{ Window = $window; State = $state }
}

function Set-AZRWindowTabData {
    param($State, $Entry, $Rows)
    $safe = New-Object 'System.Collections.ObjectModel.ObservableCollection[object]'
    foreach ($r in @($Rows)) { if ($null -ne $r) { $safe.Add((ConvertTo-AZRSafeRecord -InputObject $r)) } }
    $Entry.Grid.ItemsSource = $safe
    $Entry.Loaded = $true
    $view = [System.Windows.Data.CollectionViewSource]::GetDefaultView($safe)
    $view.Filter = [Predicate[object]]{ param($row) Test-AZRRowMatch -Row $row -Text $script:AZRWindowState.Filter.Text }
    $State.Status.Text = '{0}: {1} row(s)' -f $Entry.Name, $safe.Count
    Update-AZRChartHost -Entry $Entry -Rows @($safe)
}

function Update-AZRChartHost {
    <# Renders the tab's optional charts (a script block taking the rows and returning @{ Title; Slices } specs). #>
    param($Entry, $Rows)
    if (-not $Entry.Charts) { return }
    $Entry.ChartHost.Children.Clear()
    foreach ($spec in @(& $Entry.Charts $Rows)) {
        if ($spec -and @($spec.Slices).Count) { [void]$Entry.ChartHost.Children.Add((New-AZRPieChart -Title $spec.Title -Slice $spec.Slices)) }
    }
    $Entry.ChartHost.Visibility = if ($Entry.ChartHost.Children.Count) { 'Visible' } else { 'Collapsed' }
}

function Update-AZRActionBar {
    <# Shows only the action buttons that belong to the current tab (buttons without a Tab show everywhere). #>
    param($State)
    $entry = Get-AZRCurrentTabEntry -State $State
    foreach ($b in $State.ActionButtons) {
        $show = (-not $b.Tag.Tab) -or ($entry -and $entry.Name -eq $b.Tag.Tab)
        $b.Visibility = if ($show) { 'Visible' } else { 'Collapsed' }
    }
}

function Get-AZRCurrentTabEntry {
    param($State)
    $idx = $State.TabControl.SelectedIndex
    if ($idx -lt 0) { return $null }
    $State.Tabs[$idx]
}

function Update-AZRWindowTab {
    param($State, [switch]$Force)
    $entry = Get-AZRCurrentTabEntry -State $State
    if (-not $entry -or (-not $entry.Loader) -or ($entry.Loaded -and -not $Force)) { return }
    $State.Status.Text = "Loading $($entry.Name)..."
    $State.Window.Cursor = [System.Windows.Input.Cursors]::Wait
    # The loader runs on the UI thread, so let WPF paint the message and the wait cursor before the window goes busy.
    try { $State.Window.Dispatcher.Invoke([Action] {}, [System.Windows.Threading.DispatcherPriority]::Render) } catch { Write-Verbose "Render flush failed: $_" }
    try { Set-AZRWindowTabData -State $State -Entry $entry -Rows (& $entry.Loader) }
    catch { $State.Errors++; $State.ErrorText.Text = '{0} error{1}' -f $State.Errors, $(if ($State.Errors -eq 1) { '' } else { 's' }); $State.Status.Text = "Error: $($_.Exception.Message)"; Write-AZRLog -Level Error -Message "Window tab '$($entry.Name)' failed: $($_.Exception.Message)" }
    finally { $State.Window.Cursor = $null }
}

function Update-AZRWindowFilter {
    param($State)
    $entry = Get-AZRCurrentTabEntry -State $State
    if ($entry -and $entry.Grid.ItemsSource) { [System.Windows.Data.CollectionViewSource]::GetDefaultView($entry.Grid.ItemsSource).Refresh() }
}

function Export-AZRWindowRows {
    param($State, [string]$Format)
    $entry = Get-AZRCurrentTabEntry -State $State
    if (-not $entry -or -not $entry.Grid.ItemsSource) { return }
    $rows = @([System.Windows.Data.CollectionViewSource]::GetDefaultView($entry.Grid.ItemsSource) | ForEach-Object { $_ })
    if ($rows.Count -eq 0) { $State.Status.Text = 'Nothing to export.'; return }
    if ($Format -eq 'Clipboard') { $rows | Export-AZRResult -Format Clipboard; $State.Status.Text = "Copied $($rows.Count) row(s)."; return }
    $dlg = New-Object Microsoft.Win32.SaveFileDialog
    $ext = if ($Format -eq 'Json') { 'json' } else { 'csv' }
    $dlg.Filter = "$($ext.ToUpper()) file (*.$ext)|*.$ext"
    $dlg.FileName = '{0}-{1}.{2}' -f $State.Name, $entry.Name, $ext
    $dir = (Get-AZRSettings).ExportDirectory
    if ($dir -and (Test-Path -LiteralPath $dir)) { $dlg.InitialDirectory = $dir }
    if ($dlg.ShowDialog()) {
        $rows | Export-AZRResult -Format $Format -Path $dlg.FileName | Out-Null
        $State.Status.Text = "Saved $($rows.Count) row(s) to $($dlg.FileName)"
    }
}

function Invoke-AZRWindowAction {
    param($State, $Action)
    $entry = Get-AZRCurrentTabEntry -State $State
    $selected = @()
    if ($entry) { $selected = @($entry.Grid.SelectedItems) }
    if ($Action.NeedsSelection -and $selected.Count -eq 0) { $State.Status.Text = "Select at least one row first."; return }
    $risk = if ($Action.Risk) { $Action.Risk } else { 'Change' }
    $label = if ($selected.Count) { "$($Action.Name) ($($selected.Count) selected)" } else { $Action.Name }
    $targetText = if ($State.Target.Count) { $State.Target[0] } else { 'target' }
    $approval = Confirm-AZRRisk -Action $label -Risk $risk -Scope Device -Target @($(if ($risk -eq 'Destructive') { $targetText } else { $label }))
    if (-not $approval.Approved) {
        Write-AZRAudit -Action $Action.Name -Target $State.Target -Outcome Cancelled -Risk $risk
        $State.Status.Text = 'Cancelled.'
        return
    }
    try {
        if ($selected.Count) { foreach ($row in $selected) { & $Action.Script $row } } else { & $Action.Script $null }
        Write-AZRAudit -Action $Action.Name -Target $State.Target -Outcome Success -Risk $risk -Detail @{ rows = $selected.Count }
        $State.Status.Text = "$($Action.Name): done."
        Update-AZRWindowTab -State $State -Force
    }
    catch {
        Write-AZRAudit -Action $Action.Name -Target $State.Target -Outcome Failure -Risk $risk -Message $_.Exception.Message
        $State.Status.Text = "$($Action.Name) failed: $($_.Exception.Message)"
    }
}

function ConvertTo-AZRPlainText {
    <# Converts a SecureString to plain text for display in the secret window only. #>
    param([securestring]$Secure)
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($Secure)
    try { [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

function New-AZRSecretWindowObject {
    [CmdletBinding()]
    param([string]$Title, [object[]]$Item, [string]$Notice, [int]$ClearSeconds)
    Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
    $window = [System.Windows.Markup.XamlReader]::Parse((Get-AZRSecretWindowXaml))
    $window.Title = $Title
    $window.FindName('HeaderTitle').Text = $Title
    $window.FindName('LogoHost').Content = New-AZRLogo -Size 34
    $window.FindName('Notice').Text = $Notice
    $panel = $window.FindName('Items')
    $secretState = @{ LastCopied = $null; Seconds = $ClearSeconds; Status = $window.FindName('StatusText'); Timer = $null }
    foreach ($i in $Item) {
        $plain = if ($i.Value -is [securestring]) { ConvertTo-AZRPlainText -Secure $i.Value } else { [string]$i.Value }
        $label = New-Object System.Windows.Controls.TextBlock
        $label.Text = [string]$i.Label
        $label.FontWeight = 'SemiBold'
        $row = New-Object System.Windows.Controls.DockPanel
        $row.Margin = '0,0,0,8'
        $btn = New-Object System.Windows.Controls.Button
        $btn.Content = 'Copy'
        $btn.Margin = '8,0,0,0'
        $btn.Tag = $plain
        [System.Windows.Controls.DockPanel]::SetDock($btn, 'Right')
        $box = New-Object System.Windows.Controls.TextBox
        $box.Text = $plain
        $box.IsReadOnly = $true
        $box.FontFamily = 'Consolas'
        [void]$row.Children.Add($btn)
        [void]$row.Children.Add($box)
        [void]$panel.Children.Add($label)
        [void]$panel.Children.Add($row)
        $btn.Add_Click({ param($s, $e) Copy-AZRSecretToClipboard -State $script:AZRSecretState -Text ([string]$s.Tag) })
    }
    $script:AZRSecretState = $secretState
    $window.FindName('BtnClose').Add_Click({ param($s, $e) $script:AZRSecretState.Window.Close() })
    $secretState.Window = $window
    $window.Add_Closed({ Clear-AZRSecretClipboard -State $script:AZRSecretState })
    $window
}

function Copy-AZRSecretToClipboard {
    param($State, [string]$Text)
    [System.Windows.Clipboard]::SetText($Text)
    $State.LastCopied = $Text
    $State.Status.Text = "Copied. The clipboard is cleared in $($State.Seconds) seconds."
    if ($State.Timer) { $State.Timer.Stop() }
    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromSeconds($State.Seconds)
    $timer.Add_Tick({ Clear-AZRSecretClipboard -State $script:AZRSecretState; $script:AZRSecretState.Status.Text = 'Clipboard cleared.' })
    $State.Timer = $timer
    $timer.Start()
}

function Clear-AZRSecretClipboard {
    param($State)
    if ($State.Timer) { $State.Timer.Stop() }
    if ($State.LastCopied) {
        try { if ([System.Windows.Clipboard]::ContainsText() -and [System.Windows.Clipboard]::GetText() -eq $State.LastCopied) { [System.Windows.Clipboard]::Clear() } }
        catch { Write-Verbose "Clipboard clear failed: $_" }
        $State.LastCopied = $null
    }
}
