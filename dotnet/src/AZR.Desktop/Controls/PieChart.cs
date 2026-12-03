using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Azr.Core;

namespace Azr.Desktop.Controls;

/// <summary>Donut chart card: title, wedges with tooltips, total in the centre, legend with counts.</summary>
public sealed class PieChart : Border
{
    private const double Size = 150, Radius = 68, Hole = 74;

    public PieChart(ChartSpec spec)
    {
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        SetResourceReference(BorderBrushProperty, "LineBrush");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(16, 14, 18, 14);
        Margin = new Thickness(0, 0, 14, 14);

        var stack = new StackPanel();
        var title = new TextBlock { Text = spec.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 12) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        stack.Children.Add(title);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var canvas = new Canvas { Width = Size, Height = Size };
        double c = Size / 2;
        foreach (var w in PieGeometry.Wedges(spec.Slices, Radius, c, c))
        {
            var fill = Brush(w.Slice.Color);
            Shape shape;
            if (w.Full)
            {
                shape = new Ellipse { Width = 2 * Radius, Height = 2 * Radius, Fill = fill };
                Canvas.SetLeft(shape, c - Radius);
                Canvas.SetTop(shape, c - Radius);
            }
            else
            {
                var fig = new PathFigure { StartPoint = new Point(c, c), IsClosed = true };
                fig.Segments.Add(new LineSegment(new Point(w.X0, w.Y0), true));
                fig.Segments.Add(new ArcSegment(new Point(w.X1, w.Y1), new Size(Radius, Radius), 0, w.LargeArc, SweepDirection.Clockwise, true));
                shape = new System.Windows.Shapes.Path { Data = new PathGeometry([fig]), Fill = fill, StrokeThickness = 2 };
                shape.SetResourceReference(Shape.StrokeProperty, "SurfaceBrush");
            }
            shape.ToolTip = string.Format(CultureInfo.CurrentCulture, "{0}: {1} ({2:P0})", w.Slice.Label, w.Slice.Value, w.Share);
            canvas.Children.Add(shape);
        }
        var hole = new Ellipse { Width = Hole, Height = Hole };
        hole.SetResourceReference(Shape.FillProperty, "SurfaceBrush");
        Canvas.SetLeft(hole, c - Hole / 2);
        Canvas.SetTop(hole, c - Hole / 2);
        canvas.Children.Add(hole);
        var total = new TextBlock { Text = spec.Total.ToString("N0", CultureInfo.CurrentCulture), FontSize = 20, FontWeight = FontWeights.SemiBold, Width = Hole, TextAlignment = TextAlignment.Center };
        total.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Canvas.SetLeft(total, c - Hole / 2);
        Canvas.SetTop(total, c - 14);
        canvas.Children.Add(total);
        row.Children.Add(canvas);

        var legend = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var s in spec.Slices)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            line.Children.Add(new Rectangle { Width = 12, Height = 12, RadiusX = 2, RadiusY = 2, Margin = new Thickness(0, 0, 8, 0), Fill = Brush(s.Color) });
            var label = new TextBlock { Text = $"{s.Label}  ({s.Value:N0})" };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            line.Children.Add(label);
            legend.Children.Add(line);
        }
        row.Children.Add(legend);
        stack.Children.Add(row);
        Child = stack;
    }

    private static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
