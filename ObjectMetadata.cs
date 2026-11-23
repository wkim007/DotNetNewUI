using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ErwinStudioSample.ModelJsonDocument;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private void ShowObjectMetadata(string key)
    {
        var model = ExportModelJson();
        var workspace = model["workspace"]!;
        var id = ObjectJsonId(key);
        var entity = Kinds.SelectMany(kind => Items(workspace[kind])).Single(obj => Text(obj, "id") == id);
        var attributes = Items(entity["attributes"]).ToArray();
        var relationships = Items(workspace["relationships"]).Where(r => Text(r, "parent") == id || Text(r, "child") == id).ToArray();
        var objects = Kinds.SelectMany(kind => Items(workspace[kind])).ToDictionary(obj => Text(obj, "id"));
        string ObjectName(string objectId) => objects.TryGetValue(objectId, out var obj) ? Text(obj, "name") : objectId;
        var dialog = new Window
        {
            Owner = this, Title = "Metadata — " + EntityDisplayName(key), Width = 780, Height = 640,
            MinWidth = 500, MinHeight = 350, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var root = new DockPanel { Margin = new Thickness(14) };
        dialog.Content = root;
        var close = new Button { Content = "Close", Padding = new Thickness(18, 6, 18, 6), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);
        var tabs = new TabControl();
        root.Children.Add(tabs);
        void Tab(string title, UIElement content) => tabs.Items.Add(new TabItem { Header = title, Content = content });
        var summary = new StackPanel { Margin = new Thickness(12) };
        void Property(string label, string value)
        {
            summary.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
            summary.Children.Add(new TextBox { Text = value, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent });
        }
        Property("Logical name", Text(entity, "name"));
        Property("Physical name", Text(entity, "physicalName"));
        Property("Object ID", id);
        Property("Object type", _materializedViewKeys.Contains(key) ? "Materialized view" : _viewCardKeys.Contains(key) ? "View" : "Entity");
        Property("Total attributes (including nested)", attributes.Length.ToString());
        Property("Total PK attributes", attributes.Count(a => Flag(a, "isPrimary")).ToString());
        Property("Total FK attributes", attributes.Count(a => Flag(a, "isFK")).ToString());
        Property("Total linked relationships", relationships.Length.ToString());
        Property("Total indexes", Items(entity["indexes"]).Count().ToString());
        Property("Definition", Text(entity, "definition"));
        Property("Comment", Text(entity, "comment"));
        Tab("General", new ScrollViewer { Content = summary, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        DataGrid Table(object rows) => new() { ItemsSource = (System.Collections.IEnumerable)rows, IsReadOnly = true, AutoGenerateColumns = true, CanUserAddRows = false };
        Tab("Attributes", Table(attributes.Select(a => new
        {
            Id = Text(a, "id"), Name = Text(a, "name"), PhysicalName = Text(a, "physicalName"),
            Datatype = Text(a, "datatype"), ParentId = Text(a, "parentId"), PK = Flag(a, "isPrimary"),
            FK = Flag(a, "isFK"), Nullable = Flag(a, "isNullable"), Definition = Text(a, "definition"), Comment = Text(a, "comment")
        }).ToArray()));
        Tab("Relationships", Table(relationships.Select(r => new
        {
            Id = Text(r, "id"), Name = Text(r, "name"), Parent = ObjectName(Text(r, "parent")),
            Child = ObjectName(Text(r, "child")), Cardinality = Text(r, "cardinality"), Definition = Text(r, "definition")
        }).ToArray()));
        var placements = new JsonArray();
        foreach (var area in Items(workspace["subjectAreas"]))
        foreach (var diagram in Items(area["diagrams"]))
        foreach (var shape in Kinds.SelectMany(kind => Items(diagram["modelShapes"]?[kind])).Where(shape => Text(shape, "id") == id))
            placements.Add(new JsonObject { ["subjectArea"] = Text(area, "name"), ["diagram"] = Text(diagram, "name"), ["placement"] = shape.DeepClone() });
        var detail = new JsonObject
        {
            ["object"] = entity.DeepClone(), ["relationships"] = new JsonArray(relationships.Select(r => r.DeepClone()).ToArray()), ["placements"] = placements
        };
        Tab("All metadata", new TextBox
        {
            Text = detail.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"), Padding = new Thickness(8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        dialog.ShowDialog();
    }
}
