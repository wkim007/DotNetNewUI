using System.Windows;
using System.Windows.Controls;
using Path = System.Windows.Shapes.Path;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private string _layoutStyle = "Orthogonal";

    private void AutoLayout_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var style in new[] { "Hierarchical", "Orthogonal", "Tree", "Circular", "Symmetric" })
        {
            var item = new MenuItem { Header = style, IsCheckable = true, IsChecked = _layoutStyle == style };
            item.Click += (_, _) => { _layoutStyle = style; AutoLayoutAllDiagrams(); };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void AutoLayoutAllDiagrams()
    {
        InitializeDiagrams();
        var original = _activeDiagram!;
        SaveActiveDiagram();
        ClearAttributeSelection(); ClearCardSelection(); ClearRelationshipSelection();
        try
        {
            foreach (var diagram in _diagrams.ToArray())
            {
                SwitchDiagram(diagram);
                ApplyProjectViewMode();
                DiagramCanvasSurface.UpdateLayout();
                ArrangeCurrentDiagram();
                UpdateRelationshipLines();
                UpdateDrawingConnectors();
                SaveActiveDiagram();
            }
        }
        finally
        {
            SwitchDiagram(original);
        }
        StatusText.Text = $"{_layoutStyle} layout completed for {_diagrams.Count} diagram(s).";
    }

    private void ArrangeCurrentDiagram()
    {
        var cards = DiagramCanvasSurface.Children.OfType<Border>()
            .Where(c => c.Visibility == Visibility.Visible && c.Tag is string key && _columns.ContainsKey(key))
            .ToDictionary(c => (string)c.Tag);
        if (cards.Count == 0) return;

        var neighbors = cards.Keys.ToDictionary(k => k, _ => new HashSet<string>());
        var children = cards.Keys.ToDictionary(k => k, _ => new HashSet<string>());
        foreach (var path in DiagramCanvasSurface.Children.OfType<Path>())
        {
            if (path.Tag is not string key || path != FindRelationshipLine(key) || _deletedRelationships.Contains(key) ||
                GetRelationshipInfo(key) is not { } info || !cards.ContainsKey(info.Source) || !cards.ContainsKey(info.Target)) continue;
            neighbors[info.Source].Add(info.Target);
            neighbors[info.Target].Add(info.Source);
            if (info.Source != info.Target) children[info.Source].Add(info.Target);
            _endpointPositions.Remove(path);
        }
        _relationshipOffsets.Clear();

        // Visit connected objects together; use stable ordering for repeatable layouts,
        // including cycles, disconnected objects and self-references.
        var ordered = new List<Border>();
        var visited = new HashSet<string>();
        foreach (var start in cards.Keys.OrderByDescending(k => neighbors[k].Count).ThenBy(k => k, StringComparer.Ordinal))
        {
            if (!visited.Add(start)) continue;
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var key))
            {
                ordered.Add(cards[key]);
                foreach (var next in neighbors[key].OrderBy(k => k, StringComparer.Ordinal))
                    if (visited.Add(next)) queue.Enqueue(next);
            }
        }

        if (_layoutStyle != "Orthogonal")
        {
            ArrangeGraphLayout(ordered, neighbors, children);
            ResizeDiagramSurfaceToViewport();
            return;
        }
        var across = (int)Math.Ceiling(Math.Sqrt(ordered.Count));
        var widths = new double[across];
        var heights = new double[(ordered.Count + across - 1) / across];
        for (var i = 0; i < ordered.Count; i++)
        {
            var card = ordered[i];
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var width = double.IsFinite(card.Width) ? card.Width : Math.Max(card.ActualWidth, card.DesiredSize.Width);
            var height = double.IsFinite(card.Height) ? card.Height : Math.Max(card.ActualHeight, card.DesiredSize.Height);
            widths[i % across] = Math.Max(widths[i % across], width);
            heights[i / across] = Math.Max(heights[i / across], height);
        }
        double y = 60;
        for (var row = 0; row < heights.Length; row++)
        {
            double x = 60;
            for (var col = 0; col < across && row * across + col < ordered.Count; col++)
            {
                var card = ordered[row * across + col];
                Canvas.SetLeft(card, x);
                Canvas.SetTop(card, y);
                x += widths[col] + 140;
            }
            y += heights[row] + 100;
        }
        ResizeDiagramSurfaceToViewport();
    }
}
