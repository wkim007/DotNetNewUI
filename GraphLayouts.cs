using System.Windows;
using System.Windows.Controls;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private void ArrangeGraphLayout(List<Border> cards, Dictionary<string, HashSet<string>> neighbors,
        Dictionary<string, HashSet<string>> children)
    {
        var keys = cards.Select(c => (string)c.Tag).ToArray();
        var sizes = cards.Select(c => {
            c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(double.IsFinite(c.Width) ? c.Width : Math.Max(c.ActualWidth, c.DesiredSize.Width),
                double.IsFinite(c.Height) ? c.Height : Math.Max(c.ActualHeight, c.DesiredSize.Height));
        }).ToArray();
        var cellWidth = sizes.Max(s => s.Width) + 140;
        var cellHeight = sizes.Max(s => s.Height) + 100;
        var points = new Dictionary<string, Point>();
        var incoming = keys.ToDictionary(k => k, _ => 0);
        foreach (var targets in children.Values)
            foreach (var target in targets) incoming[target]++;
        var roots = keys.OrderBy(k => incoming[k]).ThenBy(k => k, StringComparer.Ordinal).ToArray();

        if (_layoutStyle == "Tree")
        {
            // A spanning forest keeps cycles and multiple parents finite.
            var visited = new HashSet<string>();
            double leaf = 0;
            double Visit(string key, int depth)
            {
                visited.Add(key);
                var branches = new List<double>();
                foreach (var child in children[key].OrderBy(k => k, StringComparer.Ordinal))
                    if (!visited.Contains(child)) branches.Add(Visit(child, depth + 1));
                var x = branches.Count == 0 ? leaf++ : (branches[0] + branches[^1]) / 2;
                points[key] = new Point(x * cellWidth, depth * cellHeight);
                return x;
            }
            foreach (var root in roots)
                if (!visited.Contains(root)) { Visit(root, 0); leaf++; }
        }
        else if (_layoutStyle == "Hierarchical")
        {
            var levels = new Dictionary<string, int>();
            var queue = new Queue<string>();
            foreach (var key in roots.Where(k => incoming[k] == 0)) { levels[key] = 0; queue.Enqueue(key); }
            void Drain()
            {
                while (queue.TryDequeue(out var key))
                    foreach (var child in children[key].OrderBy(k => k, StringComparer.Ordinal))
                        if (levels.TryAdd(child, levels[key] + 1)) queue.Enqueue(child);
            }
            Drain();
            foreach (var key in roots)
                if (levels.TryAdd(key, 0)) { queue.Enqueue(key); Drain(); }
            var widest = levels.GroupBy(p => p.Value).Max(g => g.Count());
            foreach (var layer in levels.GroupBy(p => p.Value))
            {
                double x = (widest - layer.Count()) / 2d;
                foreach (var key in layer.Select(p => p.Key)) points[key] = new Point(x++ * cellWidth, layer.Key * cellHeight);
            }
        }
        else
        {
            var n = keys.Length;
            // Unit-distance nodes; scale by card sizes after the graph is arranged.
            var radius = n > 1 ? 1 / (2 * Math.Sin(Math.PI / n)) : 0;
            var positions = Enumerable.Range(0, n).Select(i => new Point(
                radius * Math.Cos(2 * Math.PI * i / n - Math.PI / 2),
                radius * Math.Sin(2 * Math.PI * i / n - Math.PI / 2))).ToArray();
            if (_layoutStyle == "Symmetric" && n > 1)
            {
                // Deterministic force-directed placement balances edge attraction
                // against repulsion, exposing symmetric graph structures.
                var index = keys.Select((key, i) => (key, i)).ToDictionary(p => p.key, p => p.i);
                var edges = keys.SelectMany(k => neighbors[k].Where(t => index[k] < index[t]).Select(t => (A: index[k], B: index[t]))).ToArray();
                for (var iteration = 0; iteration < 120; iteration++)
                {
                    var forces = new Vector[n];
                    for (var i = 0; i < n; i++)
                    for (var j = i + 1; j < n; j++)
                    {
                        var delta = positions[i] - positions[j];
                        var distance = Math.Max(delta.Length, .01);
                        var force = delta / (distance * distance);
                        forces[i] += force; forces[j] -= force;
                    }
                    foreach (var edge in edges)
                    {
                        var delta = positions[edge.A] - positions[edge.B];
                        var force = delta * delta.Length * .15;
                        forces[edge.A] -= force; forces[edge.B] += force;
                    }
                    var step = .2 * (1 - iteration / 120d);
                    for (var i = 0; i < n; i++)
                        if (forces[i].Length > .001) positions[i] += forces[i] / forces[i].Length * Math.Min(step, forces[i].Length);
                }
            }
            double scale = 1;
            for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++)
            {
                var delta = positions[i] - positions[j];
                scale = Math.Max(scale, 1 / Math.Max(.0001, Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y))));
            }
            for (var i = 0; i < n; i++) points[keys[i]] = new Point(positions[i].X * scale * cellWidth, positions[i].Y * scale * cellHeight);
        }
        var left = points.Values.Min(p => p.X);
        var top = points.Values.Min(p => p.Y);
        for (var i = 0; i < cards.Count; i++)
        {
            // Positions represent cell centers to preserve circular/symmetric geometry.
            Canvas.SetLeft(cards[i], 60 + points[keys[i]].X - left + (cellWidth - sizes[i].Width) / 2);
            Canvas.SetTop(cards[i], 60 + points[keys[i]].Y - top + (cellHeight - sizes[i].Height) / 2);
        }
    }
}
