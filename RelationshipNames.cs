using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private sealed record RelationshipNameLabel(Path Hit);
    private bool _modelShowRelationshipNames;
    private bool _modelShowRelationshipCardinality;

    private void SetModelRelationshipDisplay(bool names, bool show)
    {
        if (names) _modelShowRelationshipNames = show;
        else _modelShowRelationshipCardinality = show;
        var property = names ? "showName" : "showCardinality";
        var setting = names ? "showRelationshipNames" : "showRelationshipCardinality";
        SaveActiveDiagram();
        foreach (var hit in _diagrams.SelectMany(d => d.Elements).OfType<Path>())
            if (hit.Resources[typeof(RelationshipText)] is RelationshipText data)
            {
                if (names) data.ShowName = show;
                else data.ShowCardinality = show;
            }
        foreach (var model in new[] { _modelJsonSource, _alternateViewModel })
        {
            if (model?["meta"] is System.Text.Json.Nodes.JsonObject meta) meta[setting] = show;
            foreach (var relation in ModelJsonDocument.Items(model?["workspace"]?["relationships"])) relation[property] = show;
        }
        UpdateRelationshipLines();
        SaveActiveDiagram();
    }

    private void PositionSubCategoryCardinality(Path hit, TextBlock label, Point point)
    {
        label.Text = "1:1";
        label.Visibility = _modelShowRelationshipCardinality || (hit.Resources[typeof(RelationshipText)] as RelationshipText)?.ShowCardinality == true
            ? Visibility.Visible : Visibility.Hidden;
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, point.X - label.DesiredSize.Width / 2);
        Canvas.SetTop(label, point.Y - 25);
    }

    private void UpdateRelationshipNames()
    {
        var labels = DiagramCanvasSurface.Children.OfType<TextBlock>()
            .Where(t => t.Tag is RelationshipNameLabel).ToList();
        foreach (var label in labels)
            label.Visibility = Visibility.Collapsed;
        var lines = DiagramCanvasSurface.Children.OfType<Path>()
            .Where(p => p.Visibility == Visibility.Visible && p.Tag is string key && p == FindRelationshipLine(key))
            .ToArray();

        foreach (var hit in DiagramCanvasSurface.Children.OfType<Path>().ToArray())
        {
            if (hit.Visibility != Visibility.Visible || hit.Tag is not string key ||
                hit.Resources[typeof(RelationshipText)] is not RelationshipText data || (!data.ShowName && !_modelShowRelationshipNames) ||
                !_relationshipLabels.TryGetValue(key, out var cardinality) ||
                GetRelationshipInfo(key) is not { } info) continue;

            var label = labels.FirstOrDefault(t => t.Tag is RelationshipNameLabel tag && tag.Hit == hit);
            if (label is null)
            {
                label = new TextBlock {
                    Tag = new RelationshipNameLabel(hit), IsHitTestVisible = false,
                    FontSize = cardinality.FontSize, FontWeight = cardinality.FontWeight,
                    Padding = cardinality.Padding
                };
                Panel.SetZIndex(label, 6);
                DiagramCanvasSurface.Children.Add(label);
            }
            var source = EntityDisplayName(info.Source);
            var target = EntityDisplayName(info.Target);
            label.Text = ViewModeBox.SelectedIndex == 0
                ? RelationshipPhysicalName(data, source, target)
                : string.IsNullOrWhiteSpace(data.Name) ? $"{source} → {target}" : data.Name;
            label.Foreground = cardinality.Foreground;
            label.Background = cardinality.Background;
            label.Visibility = Visibility.Visible;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var preferred = new Point(Canvas.GetLeft(cardinality) + cardinality.DesiredSize.Width / 2 - label.DesiredSize.Width / 2,
                Canvas.GetTop(cardinality) + cardinality.DesiredSize.Height + 8);
            var position = FindRelationshipNamePosition(preferred, label.DesiredSize, lines);
            Canvas.SetLeft(label, position.X);
            Canvas.SetTop(label, position.Y);
        }
    }

    private static Point FindRelationshipNamePosition(Point preferred, Size size, Path[] lines)
    {
        bool Clear(Point point)
        {
            var bounds = new Rect(point, size);
            bounds.Inflate(6, 6);
            var area = new RectangleGeometry(bounds);
            return lines.All(line => line.Data is null || line.Data.StrokeContainsWithDetail(
                new Pen(Brushes.Black, Math.Max(4, line.StrokeThickness)), area) == IntersectionDetail.Empty);
        }

        if (Clear(preferred)) return preferred;
        // Search around the route midpoint, including sideways for vertical segments.
        for (var distance = 8; distance <= 512; distance += 8)
            foreach (var offset in new[] { new Vector(0, distance), new Vector(distance, 0),
                new Vector(-distance, 0), new Vector(0, -distance), new Vector(distance, distance),
                new Vector(-distance, distance), new Vector(distance, -distance), new Vector(-distance, -distance) })
            {
                var candidate = preferred + offset;
                if (Clear(candidate)) return candidate;
            }
        return preferred;
    }
}
