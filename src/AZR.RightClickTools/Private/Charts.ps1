# Dependency-free charts for dashboards: pie/donut built from WPF path geometry.

function Get-AZRPieSlice {
    <#
    .SYNOPSIS
        Pure geometry for a pie chart. Returns one object per non-zero slice with start/end points on the circle,
        the arc flag and the share. A single 100 % slice is flagged Full (a full circle cannot be drawn as one arc).
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][object[]]$Slice, [double]$Radius = 80, [double]$Cx = 90, [double]$Cy = 90)
    $items = @($Slice | Where-Object { [double]$_.Value -gt 0 })
    $total = [double](($items | ForEach-Object { [double]$_.Value } | Measure-Object -Sum).Sum)
    if ($total -le 0) { return @() }
    $angle = -90.0
    foreach ($i in $items) {
        $share = [double]$i.Value / $total
        $sweep = 360.0 * $share
        $a0 = $angle * [math]::PI / 180
        $a1 = ($angle + $sweep) * [math]::PI / 180
        [pscustomobject]@{
            Label = [string]$i.Label; Value = [double]$i.Value; Color = [string]$i.Color; Share = $share
            Full = ($items.Count -eq 1)
            X0 = $Cx + $Radius * [math]::Cos($a0); Y0 = $Cy + $Radius * [math]::Sin($a0)
            X1 = $Cx + $Radius * [math]::Cos($a1); Y1 = $Cy + $Radius * [math]::Sin($a1)
            LargeArc = ($sweep -gt 180)
            Radius = $Radius; Cx = $Cx; Cy = $Cy
        }
        $angle += $sweep
    }
}

function New-AZRPieChart {
    <# Returns a WPF element: title, pie with centre total, and a legend with counts. Requires WPF to be loaded. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Title, [Parameter(Mandatory)][object[]]$Slice, [hashtable]$Palette)
    if (-not $Palette) { $Palette = Get-AZRThemePalette -Mode (Get-AZRThemeMode) }
    $conv = New-Object System.Windows.Media.BrushConverter
    $panel = New-Object System.Windows.Controls.Border
    $panel.Background = $conv.ConvertFromString($Palette.Surface)
    $panel.BorderBrush = $conv.ConvertFromString($Palette.Border)
    $panel.BorderThickness = '1'
    $panel.CornerRadius = '6'
    $panel.Padding = '16'
    $panel.Margin = '0,0,12,12'
    $stack = New-Object System.Windows.Controls.StackPanel
    $head = New-Object System.Windows.Controls.TextBlock
    $head.Text = $Title; $head.FontWeight = 'SemiBold'; $head.Margin = '0,0,0,10'
    $head.Foreground = $conv.ConvertFromString($Palette.Text)
    [void]$stack.Children.Add($head)
    $row = New-Object System.Windows.Controls.StackPanel
    $row.Orientation = 'Horizontal'
    $canvas = New-Object System.Windows.Controls.Canvas
    $canvas.Width = 180; $canvas.Height = 180
    $geo = @(Get-AZRPieSlice -Slice $Slice)
    $total = [int](($Slice | ForEach-Object { [double]$_.Value } | Measure-Object -Sum).Sum)
    foreach ($g in $geo) {
        $brush = $conv.ConvertFromString($g.Color)
        if ($g.Full) {
            $el = New-Object System.Windows.Shapes.Ellipse
            $el.Width = 2 * $g.Radius; $el.Height = 2 * $g.Radius; $el.Fill = $brush
            [System.Windows.Controls.Canvas]::SetLeft($el, $g.Cx - $g.Radius); [System.Windows.Controls.Canvas]::SetTop($el, $g.Cy - $g.Radius)
            [void]$canvas.Children.Add($el)
            continue
        }
        $fig = New-Object System.Windows.Media.PathFigure
        $fig.StartPoint = New-Object System.Windows.Point $g.Cx, $g.Cy
        [void]$fig.Segments.Add((New-Object System.Windows.Media.LineSegment (New-Object System.Windows.Point $g.X0, $g.Y0), $true))
        $arc = New-Object System.Windows.Media.ArcSegment
        $arc.Point = New-Object System.Windows.Point $g.X1, $g.Y1
        $arc.Size = New-Object System.Windows.Size $g.Radius, $g.Radius
        $arc.IsLargeArc = $g.LargeArc
        $arc.SweepDirection = 'Clockwise'
        [void]$fig.Segments.Add($arc)
        $fig.IsClosed = $true
        $pg = New-Object System.Windows.Media.PathGeometry
        [void]$pg.Figures.Add($fig)
        $path = New-Object System.Windows.Shapes.Path
        $path.Data = $pg; $path.Fill = $brush
        $path.Stroke = $conv.ConvertFromString($Palette.Surface); $path.StrokeThickness = 2
        $path.ToolTip = '{0}: {1} ({2:P0})' -f $g.Label, $g.Value, $g.Share
        [void]$canvas.Children.Add($path)
    }
    # Donut hole with the total in the centre.
    $hole = New-Object System.Windows.Shapes.Ellipse
    $hole.Width = 84; $hole.Height = 84; $hole.Fill = $conv.ConvertFromString($Palette.Surface)
    [System.Windows.Controls.Canvas]::SetLeft($hole, 48); [System.Windows.Controls.Canvas]::SetTop($hole, 48)
    [void]$canvas.Children.Add($hole)
    $tot = New-Object System.Windows.Controls.TextBlock
    $tot.Text = [string]$total; $tot.FontSize = 22; $tot.FontWeight = 'SemiBold'; $tot.Width = 84; $tot.TextAlignment = 'Center'
    $tot.Foreground = $conv.ConvertFromString($Palette.Text)
    [System.Windows.Controls.Canvas]::SetLeft($tot, 48); [System.Windows.Controls.Canvas]::SetTop($tot, 74)
    [void]$canvas.Children.Add($tot)
    [void]$row.Children.Add($canvas)
    $legend = New-Object System.Windows.Controls.StackPanel
    $legend.Margin = '16,0,0,0'; $legend.VerticalAlignment = 'Center'
    foreach ($s in $Slice) {
        $line = New-Object System.Windows.Controls.StackPanel
        $line.Orientation = 'Horizontal'; $line.Margin = '0,3,0,3'
        $sw = New-Object System.Windows.Shapes.Rectangle
        $sw.Width = 12; $sw.Height = 12; $sw.RadiusX = 2; $sw.RadiusY = 2; $sw.Margin = '0,0,8,0'; $sw.Fill = $conv.ConvertFromString([string]$s.Color)
        $lb = New-Object System.Windows.Controls.TextBlock
        $lb.Text = '{0}  ({1})' -f $s.Label, $s.Value
        $lb.Foreground = $conv.ConvertFromString($Palette.Text)
        [void]$line.Children.Add($sw); [void]$line.Children.Add($lb)
        [void]$legend.Children.Add($line)
    }
    [void]$row.Children.Add($legend)
    [void]$stack.Children.Add($row)
    $panel.Child = $stack
    $panel
}
