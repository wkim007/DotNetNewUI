using System.Windows;
using System.Windows.Controls;
using Path = System.Windows.Shapes.Path;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private sealed record RelationshipNameLabel(Path Hit);

    private void UpdateRelationshipNames()
    {
        var labels = DiagramCanvasSurface.Children.OfType<TextBlock>()
            .Where(t => t.Tag is RelationshipNameLabel).ToList();
        foreach (var label in labels)
            label.Visibility = Visibility.Collapsed;

        foreach (var hit in DiagramCanvasSurface.Children.OfType<Path>().ToArray())
        {
            if (hit.Visibility != Visibility.Visible || hit.Tag is not string key ||
                hit.Resources[typeof(RelationshipText)] is not RelationshipText { ShowName: true } data ||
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
            Canvas.SetLeft(label, Canvas.GetLeft(cardinality) + cardinality.DesiredSize.Width / 2 - label.DesiredSize.Width / 2);
            Canvas.SetTop(label, Canvas.GetTop(cardinality) + cardinality.DesiredSize.Height + 8);
        }
    }
}
