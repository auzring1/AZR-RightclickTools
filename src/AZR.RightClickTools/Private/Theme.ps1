# AZR visual identity and shared WPF styles. Original design: slate header band, teal accent, flat controls,
# light and dark palettes (Theme setting: Auto follows the Windows app mode). No third-party UI libraries.
# Palette tokens are substituted into the XAML text as @Token@ before it is parsed, so every window shares one look.

function Get-AZRThemePalette {
    [CmdletBinding()]
    param([ValidateSet('Auto', 'Light', 'Dark')][string]$Mode = 'Auto')
    if ($Mode -eq 'Auto') {
        $Mode = 'Light'
        try {
            if ($env:OS -eq 'Windows_NT') {
                $v = Get-ItemPropertyValue -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name AppsUseLightTheme -ErrorAction Stop
                if ($v -eq 0) { $Mode = 'Dark' }
            }
        }
        catch { Write-Verbose "Theme detection failed: $_" }
    }
    $shared = @{
        Accent = '#6D28D9'; AccentHover = '#5B21B6'; AccentPressed = '#4C1D95'; AccentText = '#FFFFFF'
        HeaderBg1 = '#0B0A1F'; HeaderBg2 = '#1E1B4B'; HeaderText = '#F8FAFC'; HeaderMuted = '#A5B4FC'; Highlight = '#FBBF24'
        Danger = '#DC2626'; Warn = '#D97706'; Good = '#16A34A'
    }
    $light = @{
        Bg = '#F4F4FA'; Surface = '#FFFFFF'; SurfaceAlt = '#F8FAFC'; Border = '#DCDCEA'; Text = '#0F172A'; TextMuted = '#64748B'
        Hover = '#EEEDFC'; Selected = '#E0DDFB'; NavBg = '#FFFFFF'; Disabled = '#A7B0BC'
    }
    $dark = @{
        Bg = '#0B0A1F'; Surface = '#14132E'; SurfaceAlt = '#1A1838'; Border = '#2E2B55'; Text = '#E5EAF2'; TextMuted = '#A1A3C9'
        Hover = '#221F4A'; Selected = '#2E2668'; NavBg = '#100F27'; Disabled = '#566178'
    }
    $p = @{ Mode = $Mode }
    foreach ($k in $shared.Keys) { $p[$k] = $shared[$k] }
    $src = if ($Mode -eq 'Dark') { $dark } else { $light }
    foreach ($k in $src.Keys) { $p[$k] = $src[$k] }
    $p
}

function Expand-AZRThemeTokens {
    <# Replaces @Token@ markers with palette values. Unknown tokens are left alone so tests catch them. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Xaml, [hashtable]$Palette)
    if (-not $Palette) { $Palette = Get-AZRThemePalette -Mode 'Auto' }
    foreach ($k in ($Palette.Keys | Sort-Object { $_.Length } -Descending)) { $Xaml = $Xaml.Replace("@$k@", [string]$Palette[$k]) }
    $Xaml
}

function Get-AZRThemeResourcesXaml {
    <# Content of <Window.Resources>: colours, brushes and styles for the controls AZR windows use. #>
    @'
    <SolidColorBrush x:Key="BgBrush" Color="@Bg@"/>
    <SolidColorBrush x:Key="SurfaceBrush" Color="@Surface@"/>
    <SolidColorBrush x:Key="SurfaceAltBrush" Color="@SurfaceAlt@"/>
    <SolidColorBrush x:Key="BorderBrush" Color="@Border@"/>
    <SolidColorBrush x:Key="TextBrush" Color="@Text@"/>
    <SolidColorBrush x:Key="MutedBrush" Color="@TextMuted@"/>
    <SolidColorBrush x:Key="AccentBrush" Color="@Accent@"/>
    <SolidColorBrush x:Key="AccentHoverBrush" Color="@AccentHover@"/>
    <SolidColorBrush x:Key="AccentPressedBrush" Color="@AccentPressed@"/>
    <SolidColorBrush x:Key="HoverBrush" Color="@Hover@"/>
    <SolidColorBrush x:Key="SelectedBrush" Color="@Selected@"/>
    <SolidColorBrush x:Key="NavBrush" Color="@NavBg@"/>
    <SolidColorBrush x:Key="DisabledBrush" Color="@Disabled@"/>
    <SolidColorBrush x:Key="DangerBrush" Color="@Danger@"/>
    <SolidColorBrush x:Key="GoodBrush" Color="@Good@"/>
    <SolidColorBrush x:Key="WarnBrush" Color="@Warn@"/>
    <LinearGradientBrush x:Key="HeaderBrush" StartPoint="0,0" EndPoint="1,0">
      <GradientStop Color="@HeaderBg1@" Offset="0"/>
      <GradientStop Color="@HeaderBg2@" Offset="1"/>
    </LinearGradientBrush>

    <Style TargetType="Button">
      <Setter Property="Foreground" Value="{StaticResource TextBrush}"/>
      <Setter Property="Background" Value="{StaticResource SurfaceBrush}"/>
      <Setter Property="BorderBrush" Value="{StaticResource BorderBrush}"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="Padding" Value="14,6"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                    BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource HoverBrush}"/><Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBrush}"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Foreground" Value="{StaticResource DisabledBrush}"/><Setter TargetName="Bd" Property="Opacity" Value="0.6"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="PrimaryButton" TargetType="Button">
      <Setter Property="Foreground" Value="White"/>
      <Setter Property="Padding" Value="16,6"/>
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="Bd" Background="{StaticResource AccentBrush}" CornerRadius="4" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentHoverBrush}"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentPressedBrush}"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Bd" Property="Opacity" Value="0.45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="DangerButton" TargetType="Button" BasedOn="{StaticResource PrimaryButton}">
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="Bd" Background="{StaticResource DangerBrush}" CornerRadius="4" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Opacity" Value="0.85"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Bd" Property="Opacity" Value="0.45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType="TextBox">
      <Setter Property="Foreground" Value="{StaticResource TextBrush}"/>
      <Setter Property="Background" Value="{StaticResource SurfaceBrush}"/>
      <Setter Property="BorderBrush" Value="{StaticResource BorderBrush}"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="Padding" Value="8,6"/>
      <Setter Property="VerticalContentAlignment" Value="Center"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TextBox">
            <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4">
              <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBrush}"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType="DataGridColumnHeader">
      <Setter Property="Background" Value="{StaticResource SurfaceAltBrush}"/>
      <Setter Property="Foreground" Value="{StaticResource MutedBrush}"/>
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="Padding" Value="10,8"/>
      <Setter Property="BorderBrush" Value="{StaticResource BorderBrush}"/>
      <Setter Property="BorderThickness" Value="0,0,0,1"/>
      <Setter Property="HorizontalContentAlignment" Value="Left"/>
    </Style>
    <Style TargetType="DataGridRow">
      <Setter Property="Background" Value="{StaticResource SurfaceBrush}"/>
      <Setter Property="Foreground" Value="{StaticResource TextBrush}"/>
      <Setter Property="MinHeight" Value="32"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Style.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter Property="Background" Value="{StaticResource HoverBrush}"/></Trigger>
        <Trigger Property="IsSelected" Value="True"><Setter Property="Background" Value="{StaticResource SelectedBrush}"/></Trigger>
      </Style.Triggers>
    </Style>
    <Style TargetType="DataGridCell">
      <Setter Property="Padding" Value="10,6"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Foreground" Value="{StaticResource TextBrush}"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="DataGridCell">
            <Border Background="Transparent" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
              <ContentPresenter VerticalAlignment="Center"/>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="DataGrid">
      <Setter Property="Background" Value="{StaticResource SurfaceBrush}"/>
      <Setter Property="BorderBrush" Value="{StaticResource BorderBrush}"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="GridLinesVisibility" Value="Horizontal"/>
      <Setter Property="HorizontalGridLinesBrush" Value="{StaticResource BorderBrush}"/>
      <Setter Property="HeadersVisibility" Value="Column"/>
      <Setter Property="RowHeaderWidth" Value="0"/>
      <Setter Property="SelectionUnit" Value="FullRow"/>
      <Setter Property="IsReadOnly" Value="True"/>
      <Setter Property="CanUserAddRows" Value="False"/>
      <Setter Property="CanUserResizeRows" Value="False"/>
      <Setter Property="AutoGenerateColumns" Value="True"/>
      <Setter Property="ColumnWidth" Value="SizeToCells"/>
    </Style>

    <Style x:Key="NavTabItem" TargetType="TabItem">
      <Setter Property="Foreground" Value="{StaticResource TextBrush}"/>
      <Setter Property="FontSize" Value="13"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TabItem">
            <Border x:Name="Bd" Background="Transparent" BorderBrush="Transparent" BorderThickness="3,0,0,0" Padding="16,11" Cursor="Hand">
              <ContentPresenter ContentSource="Header" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource HoverBrush}"/></Trigger>
              <Trigger Property="IsSelected" Value="True">
                <Setter TargetName="Bd" Property="Background" Value="{StaticResource SelectedBrush}"/>
                <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBrush}"/>
                <Setter Property="FontWeight" Value="SemiBold"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="NavTabControl" TargetType="TabControl">
      <Setter Property="Background" Value="Transparent"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Padding" Value="0"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TabControl">
            <Grid>
              <Grid.ColumnDefinitions><ColumnDefinition x:Name="NavCol" Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
              <Border x:Name="NavHost" Grid.Column="0" Background="{StaticResource NavBrush}" BorderBrush="{StaticResource BorderBrush}" BorderThickness="0,0,1,0" MinWidth="190">
                <StackPanel IsItemsHost="True" Margin="0,8,0,0"/>
              </Border>
              <Border Grid.Column="1" Padding="14"><ContentPresenter ContentSource="SelectedContent"/></Border>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="HasItems" Value="False"><Setter TargetName="NavHost" Property="Visibility" Value="Collapsed"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="SingleTabControl" TargetType="TabControl">
      <Setter Property="Background" Value="Transparent"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Padding" Value="0"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TabControl">
            <Grid>
              <!-- The items host must stay in the layout (zero height, not Collapsed): WPF only creates and selects the tab pages when it is measured. -->
              <StackPanel IsItemsHost="True" Height="0" ClipToBounds="True" VerticalAlignment="Top"/>
              <Border Padding="14"><ContentPresenter ContentSource="SelectedContent"/></Border>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
'@
}

function Get-AZRLogoXaml {
    <# The AZR mark (indigo-to-violet tile, cursor, context menu with the amber row). Drawn with shapes, no image files. #>
    @'
<Viewbox Width="@Size@" Height="@Size@" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
  <Canvas Width="128" Height="128">
    <Rectangle Width="128" Height="128" RadiusX="30" RadiusY="30">
      <Rectangle.Fill>
        <LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#4338CA" Offset="0"/><GradientStop Color="#7C3AED" Offset="1"/></LinearGradientBrush>
      </Rectangle.Fill>
    </Rectangle>
    <Rectangle Canvas.Left="58" Canvas.Top="58" Width="48" Height="46" RadiusX="8" RadiusY="8" Fill="#29FFFFFF" Stroke="#8CFFFFFF" StrokeThickness="2.5"/>
    <Rectangle Canvas.Left="66" Canvas.Top="67" Width="32" Height="6" RadiusX="3" RadiusY="3" Fill="#B3FFFFFF"/>
    <Rectangle Canvas.Left="66" Canvas.Top="79" Width="32" Height="6" RadiusX="3" RadiusY="3" Fill="#FBBF24"/>
    <Rectangle Canvas.Left="66" Canvas.Top="91" Width="22" Height="6" RadiusX="3" RadiusY="3" Fill="#B3FFFFFF"/>
    <Path Data="M30,24 V80 L44,67 L53,89 L63,85 L54,63 L72,63 Z" Stroke="#312E81" StrokeThickness="7" StrokeLineJoin="Round"/>
    <Path Data="M30,24 V80 L44,67 L53,89 L63,85 L54,63 L72,63 Z" Fill="White"/>
  </Canvas>
</Viewbox>
'@
}

function New-AZRLogo {
    <# Returns a WPF element with the AZR mark at the given size (px). Requires WPF to be loaded. #>
    [CmdletBinding()]
    param([int]$Size = 40)
    [System.Windows.Markup.XamlReader]::Parse((Get-AZRLogoXaml).Replace('@Size@', [string]$Size))
}
