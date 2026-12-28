using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using ErwinStudioSample;

internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private sealed class TestPresentationSource : PresentationSource
    {
        public override System.Windows.Media.Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() => null!;
    }
    [STAThread]
    private static void Main(string[] args)
    {
        var app = new App(); app.InitializeComponent();
        var window = new MainWindow();
        object? Call(string name, params object[] values)
        {
            try { return typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, values); }
            catch (TargetInvocationException ex) { throw ex.InnerException!; }
        }
        JsonObject Parse(string text)
        {
            try { return (JsonObject)typeof(MainWindow).Assembly.GetType("ErwinStudioSample.ModelJsonDocument")!.GetMethod("Parse", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [text])!; }
            catch (TargetInvocationException ex) { throw ex.InnerException!; }
        }
        void Check(bool value, string message) { if (!value) throw new Exception(message); }
        Call("InitializeDiagrams");
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Private | BindingFlags.Public)!.GetValue(window)!;
        var displayBox = Field<System.Windows.Controls.ComboBox>("DiagramDisplayLevelBox");
        var viewBox = Field<System.Windows.Controls.ComboBox>("ViewModeBox");
        var databaseBox = Field<System.Windows.Controls.ComboBox>("ProjectDatabaseBox");
        Check(databaseBox.Items.Count == 34, "Database catalog is incomplete.");
        var versionBox = Field<System.Windows.Controls.ComboBox>("ProjectVersionBox");
        versionBox.Text = "Azure";
        var databaseMeta = new JsonObject();
        Call("ExportDatabase", databaseMeta);
        Check(databaseMeta["db"]!.ToString() == "1075859016" && databaseMeta["dbMajorVersion"]!.ToString() == "16", "SQL Server Azure mapping failed.");
        Call("RestoreDatabase", new JsonObject { ["db"] = "1075859196", ["dbMajorVersion"] = "6", ["dbMinorVersion"] = "0" });
        Call("ExportDatabase", databaseMeta);
        Check(databaseBox.Text == "MongoDB" && versionBox.Text == "6.x" && databaseMeta["db"]!.ToString() == "1075859196", "Database ID import or export failed.");
        databaseMeta["modelType"] = "1";
        Call("ExportDatabase", databaseMeta);
        Check(!databaseMeta.ContainsKey("db") && !databaseMeta.ContainsKey("dbMajorVersion") && !databaseMeta.ContainsKey("dbMinorVersion"), "Logical-only model exported database metadata.");
        Call("RestoreDatabase", new JsonObject { ["databaseName"] = "SQL Server", ["databaseVersion"] = "2022" });
        var orderCard = (System.Windows.Controls.Border)Call("FindCard", "Order")!;
        Call("PrepareAttributeRows", orderCard, "Order");
        var orderFields = ((System.Windows.Controls.Grid)orderCard.Child).Children.OfType<System.Windows.Controls.StackPanel>().First();
        void SetLevel(int level)
        {
            displayBox.SelectedItem = displayBox.Items.Cast<object>().First(o => (int)o.GetType().GetProperty("Value")!.GetValue(o)! == level);
        }
        void CheckConnected()
        {
            foreach (var (key, sourceKey, targetKey) in new[] {
                ("CustomerOrder", "Customer", "Order"), ("OrderProduct", "Order", "Product"),
                ("OrderOrderItem", "Order", "OrderItem"), ("ProductOrderItem", "Product", "OrderItem") })
            {
                var line = (System.Windows.Shapes.Path)Call("FindRelationshipLine", key)!;
                var geometry = (System.Windows.Media.PathGeometry)line.Data;
                var figure = geometry.Figures[0];
                var end = ((System.Windows.Media.LineSegment)figure.Segments[^1]).Point;
                void OnBoundary(string objectKey, Point point)
                {
                    var card = (System.Windows.Controls.Border)Call("FindCard", objectKey)!;
                    var left = System.Windows.Controls.Canvas.GetLeft(card); var top = System.Windows.Controls.Canvas.GetTop(card);
                    var right = left + card.Width; var bottom = top + card.Height;
                    const double epsilon = 0.01;
                    Check(point.X >= left - epsilon && point.X <= right + epsilon && point.Y >= top - epsilon && point.Y <= bottom + epsilon &&
                        (Math.Abs(point.X - left) < epsilon || Math.Abs(point.X - right) < epsilon || Math.Abs(point.Y - top) < epsilon || Math.Abs(point.Y - bottom) < epsilon),
                        key + " disconnected from " + objectKey);
                }
                OnBoundary(sourceKey, figure.StartPoint);
                OnBoundary(targetKey, end);
            }
        }
        int VisibleRows() => orderFields.Children.OfType<System.Windows.Controls.Border>().Count(b => b.Tag?.GetType().Name == "AttributeSelection" && b.Visibility == Visibility.Visible);
        Call("ApplyProjectViewMode");
        Check((string)displayBox.SelectedItem!.GetType().GetProperty("Name")!.GetValue(displayBox.SelectedItem)! == "Column", "Default display is not Column.");
        SetLevel(5); Check(VisibleRows() == 1, "PrimaryKey must show only primary keys.");
        SetLevel(12); Check(VisibleRows() == 2, "Key must show PK and FK.");
        SetLevel(0); CheckConnected(); Check(orderFields.Visibility == Visibility.Collapsed && orderCard.Height == 40, "Table mode must hide attributes.");
        SetLevel(1); CheckConnected(); Check(VisibleRows() == 4 && orderFields.Visibility == Visibility.Visible, "Column mode did not restore rows.");
        SetLevel(3); CheckConnected(); Check(orderFields.Visibility == Visibility.Collapsed, "Comment mode must hide columns.");
        viewBox.SelectedIndex = 1;
        Check((string)displayBox.SelectedItem!.GetType().GetProperty("Name")!.GetValue(displayBox.SelectedItem)! == "Attribute", "Logical level must be independent.");
        SetLevel(7); Check(orderFields.Visibility == Visibility.Collapsed, "Icon mode must hide rows.");
        Check(!displayBox.Items.Cast<object>().Any(o => (int)o.GetType().GetProperty("Value")!.GetValue(o)! is 6 or 13), "Logical SQL options include Order or Graph.");
        viewBox.SelectedIndex = 0;
        Check((int)displayBox.SelectedItem!.GetType().GetProperty("Value")!.GetValue(displayBox.SelectedItem)! == 3, "Physical level not remembered.");
        databaseBox.Text = "Neo4j"; Call("ApplyProjectViewMode");
        SetLevel(13); CheckConnected(); Check(orderCard.Width == 120 && orderCard.Height == 120, "Graph mode must render a node.");
        databaseBox.Text = "SQL Server"; Call("ApplyProjectViewMode");
        Check(!displayBox.Items.Cast<object>().Any(o => (int)o.GetType().GetProperty("Value")!.GetValue(o)! == 13), "Graph visible outside Neo4j.");
        SetLevel(1);
        var current = (JsonObject)Call("ExportModelJson")!;
        Parse(current.ToJsonString());
        Check(((JsonArray)current["workspace"]!["entities"]!).Count == 4, "Default entities not exported.");
        Check(((JsonArray)current["workspace"]!["relationships"]!).Count == 4, "Default relationships not exported.");
        var defaultIds = ((JsonArray)current["workspace"]!["entities"]!).Select(o => o!["id"]!.ToString()).ToArray();
        Check(defaultIds.All(id => id.All(char.IsAsciiDigit)) && defaultIds.Distinct().Count() == defaultIds.Length, "Object IDs must be unique numeric strings.");
        var names = (Dictionary<string, string>)typeof(MainWindow).GetField("_entityDisplayNames", Private)!.GetValue(window)!;
        names["Customer"] = "SameName"; names["Order"] = "SameName";
        var renamed = (JsonObject)Call("ExportModelJson")!;
        Check(defaultIds.SequenceEqual(((JsonArray)renamed["workspace"]!["entities"]!).Select(o => o!["id"]!.ToString())), "Renaming changed IDs.");
        Parse(renamed.ToJsonString()); // Checks numeric relationship and placement references.
        var legacy = (JsonObject)current.DeepClone();
        var firstId = legacy["workspace"]!["entities"]![0]!["id"]!.ToString();
        legacy["workspace"]!["entities"]![0]!["id"] = "LegacyCustomer";
        foreach (var r in ((JsonArray)legacy["workspace"]!["relationships"]!).OfType<JsonObject>())
            foreach (var field in new[] { "parent", "child" })
                if (r[field]!.ToString() == firstId) r[field] = "LegacyCustomer";
        foreach (var a in ((JsonArray)legacy["workspace"]!["subjectAreas"]!).OfType<JsonObject>())
        foreach (var d in ((JsonArray)a["diagrams"]!).OfType<JsonObject>())
        foreach (var shape in ((JsonArray)d["modelShapes"]!["entities"]!).OfType<JsonObject>())
            if (shape["id"]!.ToString() == firstId) shape["id"] = "LegacyCustomer";
        var migrated = Parse(legacy.ToJsonString());
        Check(migrated["workspace"]!["entities"]![0]!["id"]!.ToString().All(char.IsAsciiDigit), "Legacy text ID not migrated.");
        var source = Parse(System.IO.File.ReadAllText(args[0]));
        Call("ImportModelJson", source);
        if (args.Contains("--mongodb"))
        {
            Check(databaseBox.Text == "MongoDB", "MongoDB selection lost.");
            var mongo = (JsonObject)Call("ExportModelJson")!;
            Check(mongo["meta"]!["activeSubjectAreaId"]!.ToString() == "0", "Default subject area was not normalized.");
            Check(((JsonArray)mongo["workspace"]!["subjectAreas"]!).Count == 1, "Duplicate default subject area created.");
            var users = ((JsonArray)mongo["workspace"]!["entities"]!).OfType<JsonObject>().Single(o => o["name"]!.ToString() == "users");
            var attributes = ((JsonArray)users["attributes"]!).OfType<JsonObject>().ToArray();
            Check(attributes.Length == 12 && attributes.Single(a => a["id"]!.ToString() == "17")["parentId"]!.ToString() == "16", "MongoDB nested tokens lost.");
            Check(((JsonArray)mongo["workspace"]!["relationships"]!).Count == 1, "MongoDB relationship lost.");
            Call("ImportModelJson", Parse(mongo.ToJsonString()));
            Console.WriteLine("PASS: MongoDB default subject area, two collections, nested tokens and relationship import/export.");
            window.Close(); app.Shutdown();
            return;
        }
        if (args.Contains("--nested"))
        {
            var nestedSource = (JsonArray)source["workspace"]!["entities"]![0]!["attributes"]!;
            Check(nestedSource.Count > 30 && nestedSource.OfType<JsonObject>().Any(a => a["parentId"] != null), "Nested attributes were not imported.");
            var nestedExport = (JsonObject)Call("ExportModelJson")!;
            var savedAttributes = (JsonArray)nestedExport["workspace"]!["entities"]![0]!["attributes"]!;
            foreach (var attribute in nestedSource.OfType<JsonObject>())
            {
                var saved = savedAttributes.OfType<JsonObject>().Single(a => a["id"]!.ToString() == attribute["id"]!.ToString());
                Check(saved["parentId"]?.ToString() == attribute["parentId"]?.ToString() &&
                    saved["datatype"]?.ToString() == attribute["datatype"]?.ToString(), "Nested parent or datatype changed.");
            }
            Call("ImportModelJson", Parse(nestedExport.ToJsonString()));
            Check(databaseBox.Text == "JSON", "JSON database was not restored.");
            Call("ApplyProjectViewMode");
            var nestedKey = "Imported_" + source["workspace"]!["entities"]![0]!["id"]!.ToString();
            var nestedCard = (System.Windows.Controls.Border)Call("FindCard", nestedKey)!;
            nestedCard.Measure(new Size(nestedCard.Width, nestedCard.Height));
            nestedCard.Arrange(new Rect(0, 0, nestedCard.Width, nestedCard.Height));
            var nestedGrid = (System.Windows.Controls.Grid)nestedCard.Child;
            var nestedFields = nestedGrid.Children.OfType<System.Windows.Controls.StackPanel>().First();
            foreach (var row in nestedFields.Children.OfType<System.Windows.Controls.Border>().Where(r => r.Tag is AttributeSelection))
            {
                var layout = (System.Windows.Controls.Grid)row.Child;
                var label = layout.Children.OfType<System.Windows.Controls.TextBlock>().Single(t => System.Windows.Controls.Grid.GetColumn(t) == 1);
                var measured = new System.Windows.Controls.TextBlock { Text = label.Text, FontFamily = label.FontFamily, FontSize = label.FontSize, FontWeight = label.FontWeight };
                measured.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Check(label.ActualWidth + 1 >= measured.DesiredSize.Width, "Nested attribute label is clipped.");
                var datatype = layout.Children.OfType<System.Windows.Controls.TextBlock>().Single(t => Equals(t.Tag, "ColumnDatatype"));
                Check(datatype.TranslatePoint(new Point(datatype.ActualWidth, 0), nestedCard).X <= nestedCard.Width, "Nested datatype extends outside card.");
                Check(row.TranslatePoint(new Point(0, row.ActualHeight), nestedCard).Y <= nestedCard.Height, "Nested row extends below card.");
            }
            Console.WriteLine($"PASS: {savedAttributes.Count} nested attributes imported and round-tripped with parent IDs and datatypes.");
            window.Close(); app.Shutdown();
            return;
        }
        var levelSource = (JsonObject)source.DeepClone();
        var firstDiagram = levelSource["workspace"]!["subjectAreas"]![0]!["diagrams"]![0]!;
        firstDiagram["displayLevelPhysical"] = 5; firstDiagram["displayLevelLogical"] = 3;
        firstDiagram["modelShapes"]!["entities"]![0]!["displayLevelPhysical"] = 0;
        Call("ImportModelJson", Parse(levelSource.ToJsonString()));
        var levelsExport = (JsonObject)Call("ExportModelJson")!;
        var levelsDiagram = levelsExport["workspace"]!["subjectAreas"]![0]!["diagrams"]![0]!;
        Check(levelsDiagram["displayLevelPhysical"]!.GetValue<int>() == 5 && levelsDiagram["displayLevelLogical"]!.GetValue<int>() == 3, "Diagram display levels lost.");
        Check(levelsDiagram["modelShapes"]!["entities"]![0]!["displayLevelPhysical"]!.GetValue<int>() == 0, "Object override lost.");
        Call("ImportModelJson", source);
        var exported = (JsonObject)Call("ExportModelJson")!;
        Parse(exported.ToJsonString());
        foreach (var kind in new[] { "entities", "views", "cachedViews", "relationships", "subjectAreas", "schemas" })
            Check(((JsonArray)source["workspace"]![kind]!).Count == ((JsonArray)exported["workspace"]![kind]!).Count, kind + " count changed.");
        foreach (var obj in ((JsonArray)source["workspace"]!["entities"]!).OfType<JsonObject>())
        {
            var copy = ((JsonArray)exported["workspace"]!["entities"]!).OfType<JsonObject>().First(o => o["id"]!.ToString() == obj["id"]!.ToString());
            Check(JsonNode.DeepEquals(obj["indexes"], copy["indexes"]), "Index metadata changed.");
            Check(JsonNode.DeepEquals(obj["props"], copy["props"]), "Object metadata changed.");
            Check(((JsonArray)obj["attributes"]!).Count == ((JsonArray)copy["attributes"]!).Count, "Attributes lost.");
        }
        var diagrams = (System.Collections.IEnumerable)typeof(MainWindow).GetField("_diagrams", Private)!.GetValue(window)!;
        foreach (var diagram in diagrams) Call("SwitchDiagram", diagram);
        // The UI dropdown normally sets the active subject; switch back through import for round-trip assertions.
        Call("ImportModelJson", Parse(exported.ToJsonString()));
        var second = (JsonObject)Call("ExportModelJson")!;
        Check(JsonNode.DeepEquals(exported["workspace"], second["workspace"]), "Import/export round trip changed the workspace.");
        var savedPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "model-json-test-" + Guid.NewGuid() + ".erwin_json");
        try
        {
            System.IO.File.WriteAllText(savedPath, second.ToJsonString());
            Check(JsonNode.DeepEquals(Parse(System.IO.File.ReadAllText(savedPath)), second), "Saved file changed JSON.");
        }
        finally { System.IO.File.Delete(savedPath); }
        var badShape = (JsonObject)source.DeepClone();
        badShape["workspace"]!["subjectAreas"]![0]!["diagrams"]![0]!["modelShapes"]!["entities"]![0]!["id"] = "missing";
        try { Parse(badShape.ToJsonString()); throw new Exception("Missing placement reference accepted."); }
        catch (InvalidOperationException) { }
        var bad = (JsonObject)source.DeepClone();
        bad["workspace"]!["relationships"]![0]!["parent"] = "missing";
        try { Parse(bad.ToJsonString()); throw new Exception("Missing reference accepted."); }
        catch (InvalidOperationException) { }
        Check(JsonNode.DeepEquals(second["workspace"], ((JsonObject)Call("ExportModelJson")!)["workspace"]), "Validation failure changed model.");
        // Exercise materialized-view reconstruction and metadata preservation.
        var materialized = (JsonObject)source.DeepClone();
        var mv = (JsonObject)materialized["workspace"]!["views"]![0]!.DeepClone(); mv["id"] = "test-mv";
        ((JsonArray)materialized["workspace"]!["cachedViews"]!).Add(mv);
        ((JsonArray)materialized["workspace"]!["subjectAreas"]![0]!["diagrams"]![0]!["modelShapes"]!["cachedViews"]!).Add(new JsonObject { ["id"] = "test-mv", ["x"] = 400, ["y"] = 100, ["width"] = 300, ["height"] = 200 });
        Call("ImportModelJson", Parse(materialized.ToJsonString()));
        var mvOutput = (JsonObject)Call("ExportModelJson")!;
        Check(((JsonArray)mvOutput["workspace"]!["cachedViews"]!).Count == 1, "Materialized view lost.");
        Call("ImportModelJson", source);
        JsonObject CurrentModel() => (JsonObject)Call("ExportModelJson")!;
        JsonObject AreaDiagram(JsonObject model, string areaName) =>
            ((JsonArray)model["workspace"]!["subjectAreas"]!).OfType<JsonObject>()
                .First(a => a["name"]!.ToString() == areaName)["diagrams"]!.AsArray()[0]!.AsObject();
        bool HasMovieCopy(JsonObject model, string areaName) =>
            AreaDiagram(model, areaName)["modelShapes"]!["entities"]!.AsArray().OfType<JsonObject>().Any(s => s["id"]!.ToString() == "160");
        bool SameDefinitions(JsonObject a, JsonObject b)
        {
            var left = a["workspace"]!["entities"]!.AsArray().OfType<JsonObject>().ToDictionary(o => o["id"]!.ToString());
            var right = b["workspace"]!["entities"]!.AsArray().OfType<JsonObject>().ToDictionary(o => o["id"]!.ToString());
            return left.Count == right.Count && left.All(p => right.TryGetValue(p.Key, out var obj) && JsonNode.DeepEquals(p.Value, obj));
        }
        var beforeCopy = CurrentModel();
        Check((bool)Call("TryApplySubjectAreaTransfer", "copy \"MOVIE COPY\" table in Subject Area \"Accounting\"")!, "Copy command not recognized.");
        var copied = CurrentModel();
        Check(HasMovieCopy(copied, "Accounting") && HasMovieCopy(copied, "<model>"), "Copy must preserve source and add destination placement.");
        Check(SameDefinitions(beforeCopy, copied), "Copy changed existing definitions or indexes.");
        Check(copied["workspace"]!["relationships"]!.AsArray().Count == source["workspace"]!["relationships"]!.AsArray().Count, "Copy lost relationships.");
        Check((bool)Call("TryApplySubjectAreaTransfer", "move \"MOVIE COPY\" table to Subject Area \"Employee\"")!, "Move command not recognized.");
        var moved = CurrentModel();
        Check(HasMovieCopy(moved, "Employee") && !HasMovieCopy(moved, "Accounting") && HasMovieCopy(moved, "<model>"), "Move removed the wrong placement.");
        Check(SameDefinitions(copied, moved), "Move changed model identity or properties.");
        Call("TryApplySubjectAreaTransfer", "copy table MOVIE COPY to Subject Area Employee");
        var repeated = CurrentModel();
        Check(JsonNode.DeepEquals(moved["workspace"], repeated["workspace"]), "Repeated copy duplicated an object.");
        Call("TryApplySubjectAreaTransfer", "move \"MOVIE COPY\" to Subject Area \"Missing\"");
        Check(JsonNode.DeepEquals(repeated["workspace"], CurrentModel()["workspace"]), "Missing target changed the workspace.");
        Call("TryApplySubjectAreaTransfer", "copy \"MOVIE COPY\" from Subject Area \"<model>\" to Subject Area \"Accounting\" in diagram \"Display1\"");
        Check(HasMovieCopy(CurrentModel(), "Accounting"), "Qualified source and destination diagram failed.");
        Call("TryApplySubjectAreaTransfer", "move \"MOVIE COPY\" table from \"Accounting\" subject area to \"Employee\" subject Area");
        var naturalMove = CurrentModel();
        Check(!HasMovieCopy(naturalMove, "Accounting") && HasMovieCopy(naturalMove, "Employee") && HasMovieCopy(naturalMove, "<model>"), "Source-name-first move failed or removed an unrelated placement.");
        Check(SameDefinitions(copied, naturalMove), "Source-name-first move changed object properties.");
        Call("TryApplySubjectAreaTransfer", "copy \"MOVIE COPY\" table from Subject Area \"Employee\" to \"Accounting\" subject area in diagram \"Display1\"");
        Check(HasMovieCopy(CurrentModel(), "Accounting") && HasMovieCopy(CurrentModel(), "Employee"), "Mixed prefix/suffix copy failed.");
        Parse(CurrentModel().ToJsonString());
        Call("ImportModelJson", source);
        viewBox.SelectedIndex = 1;
        var columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        const string parentKey = "Imported_139", childA = "Imported_141", childB = "Imported_143", conflictChild = "Imported_158";
        columns[parentKey].Clear();
        columns[parentKey].Add(new ColumnInfo("aa", "INT", true, true) { PhysicalName = "AA", Description = "First parent key" });
        columns[parentKey].Add(new ColumnInfo("bb", "VARCHAR(30)", true, true) { PhysicalName = "BB", Description = "Second parent key" });
        foreach (var child in new[] { childA, childB, conflictChild }) columns[child].Clear();
        columns[childA].Add(new ColumnInfo("cc", "INT", false));
        columns[childB].Add(new ColumnInfo("dd", "INT", false));
        columns[conflictChild].Add(new ColumnInfo("AA", "INT", true, true));
        foreach (var entity in new[] { parentKey, childA, childB, conflictChild }) Call("RebuildNestedRows", entity);
        Check((bool)Call("TryCreateSubCategory", parentKey, childA)!, "First Sub-Category creation failed.");
        Check((bool)Call("TryCreateSubCategory", parentKey, childB)!, "Second Sub-Category creation failed.");
        Check((bool)Call("BlockSubCategoryKeyMove", childA, columns[childA].First(c => c.IsPrimaryKey))!, "Subtype PK demotion was allowed.");
        Check(Field<System.Windows.Controls.TextBlock>("StatusText").Text.Contains("non-PK area"), "PK demotion warning missing.");
        Check((bool)Call("BlockSubCategoryKeyMove", childA, columns[childA].First(c => !c.IsPrimaryKey))!, "Subtype non-PK promotion was allowed.");
        Check(Field<System.Windows.Controls.TextBlock>("StatusText").Text.Contains("to the PK area"), "PK promotion warning missing.");
        Check(!(bool)Call("BlockSubCategoryKeyMove", parentKey, columns[parentKey][0])!, "Ordinary parent key move was blocked.");
        foreach (var child in new[] { childA, childB })
        {
            Check(columns[child].Count == 3, "Inherited attributes missing or other attributes removed.");
            foreach (var pk in columns[parentKey])
            {
                var inherited = columns[child].Single(c => c.Name == pk.Name);
                Check(inherited.IsPrimaryKey && inherited.IsForeignKey && inherited.Required && inherited.Id != pk.Id &&
                    inherited.Type == pk.Type && inherited.PhysicalName == pk.PhysicalName && inherited.Description == pk.Description,
                    "Inherited key identity, flags, type, or documentation incorrect.");
            }
        }
        var dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        var countBeforeReject = dynamicRelations.Count;
        Check(!(bool)Call("TryCreateSubCategory", parentKey, conflictChild)!, "Existing child primary key was accepted.");
        Check(columns[conflictChild].Count == 1 && dynamicRelations.Count == countBeforeReject, "Duplicate rejection partially changed model.");
        Check(Field<System.Windows.Controls.TextBlock>("StatusText").Text.Contains("already exist"), "Duplicate error message missing.");
        columns[conflictChild][0] = columns[conflictChild][0] with { Name = "UnrelatedChildKey" };
        Check(!(bool)Call("TryCreateSubCategory", parentKey, conflictChild)!, "Differently named child PK was accepted.");
        Check(columns[conflictChild].Count == 1 && dynamicRelations.Count == countBeforeReject, "Existing PK rejection mutated the model.");
        Check(Field<System.Windows.Controls.TextBlock>("StatusText").Text.Contains("UnrelatedChildKey") &&
            Field<System.Windows.Controls.TextBlock>("StatusText").FontWeight == FontWeights.Bold, "Existing PK warning is missing or not bold.");
        Check(!(bool)Call("TryCreateSubCategory", parentKey, childA)!, "Duplicate Sub-Category accepted.");
        Check(!(bool)Call("TryCreateSubCategory", childA, parentKey)!, "Sub-Category cycle accepted.");
        var subtypes = dynamicRelations.Where(p => p.Value.IsSubCategory).ToArray();
        Check(subtypes.Length == 2 && subtypes.All(p => p.Value.IsIdentifying), "Sub-Category flags incorrect.");
        var junctions = subtypes.Select(p => ((System.Windows.Media.PathGeometry)p.Value.Visible.Data).Figures[1].StartPoint).ToArray();
        Check(junctions[0] == junctions[1], "Children do not share a Sub-Category junction.");
        var markers = Field<Dictionary<string, (System.Windows.Shapes.Path Line, System.Windows.Shapes.Path Marker)>>("_notationEndpoints");
        Check(subtypes.Count(p => !markers[p.Key].Marker.Data.IsEmpty()) == 1, "A parent must have exactly one shared junction marker.");
        viewBox.SelectedIndex = 0;
        Call("UpdateRelationshipLines"); // The smoke window is intentionally never loaded/shown.
        Check(subtypes.All(p => ((System.Windows.Media.PathGeometry)p.Value.Visible.Data).Figures.Count == 1), "Physical subtype still has a shared junction route.");
        Check(subtypes.All(p => markers[p.Key].Marker.Data.IsEmpty() && !markers[p.Key].Marker.IsHitTestVisible), "Physical subtype symbol remains visible or clickable.");
        Check(subtypes.Select(p => ((System.Windows.Media.PathGeometry)p.Value.Visible.Data).Figures[0].StartPoint).Distinct().Count() == 2, "Physical subtype parent anchors overlap.");
        viewBox.SelectedIndex = 1;
        Call("UpdateRelationshipLines");
        Check(subtypes.All(p => ((System.Windows.Media.PathGeometry)p.Value.Visible.Data).Figures.Count == 2) &&
            subtypes.Count(p => !markers[p.Key].Marker.Data.IsEmpty()) == 1, "Logical subtype junction did not return.");
        var subcategoryJson = CurrentModel();
        Check(subcategoryJson["workspace"]!["relationships"]!.AsArray().OfType<JsonObject>().Count(r => r["isSubCategory"]?.ToString().Equals("true", StringComparison.OrdinalIgnoreCase) == true) == 2,
            "Sub-Category type not exported.");
        Call("ImportModelJson", Parse(subcategoryJson.ToJsonString()));
        dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        Check(dynamicRelations.Values.Count(r => r.IsSubCategory) == 2, "Sub-Category type lost on import.");
        columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        Check(columns[childA].Count(c => c.IsPrimaryKey && c.IsForeignKey) == 2, "Import duplicated or lost inherited keys.");
        void ArmSubCategory(string parent)
        {
            typeof(MainWindow).GetField("_pendingRelationshipType", Private)!.SetValue(window, "Sub-Category");
            typeof(MainWindow).GetField("_relationshipSourceKey", Private)!.SetValue(window, parent);
        }
        bool IsToolArmed() => typeof(MainWindow).GetField("_pendingRelationshipType", Private)!.GetValue(window) is not null ||
            typeof(MainWindow).GetField("_relationshipSourceKey", Private)!.GetValue(window) is not null;
        System.Windows.Input.MouseButtonEventArgs Click() =>
            new(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent };
        ArmSubCategory(parentKey);
        Check((bool)Call("HandleSubCategoryClick", childA, Click())!, "Armed Sub-Category click was not handled.");
        Check(!IsToolArmed(), "Rejected Sub-Category keeps intercepting selection.");
        Check((string)Field<System.Windows.Controls.Border>("_selectedCard").Tag == childA, "Rejected child cannot be selected.");
        Check(Field<System.Windows.Controls.TextBlock>("StatusText").Text.Contains("already exist"), "Selection cleared the validation message.");
        Check(!(bool)Call("HandleSubCategoryClick", childB, Click())!, "Subsequent ordinary click is still intercepted.");
        ArmSubCategory(parentKey);
        Check(!(bool)Call("HandleSubCategoryClick", parentKey, Click())! && !IsToolArmed(), "Clicking the source should cancel and allow selection.");
        Call("SelectCard", Call("FindCard", parentKey)!);
        var subtypeTool = Field<System.Windows.Controls.Button>("SubCategoryToolButton");
        Call("DiagramTool_Click", subtypeTool, new RoutedEventArgs());
        Check(IsToolArmed(), "Sub-Category tool did not activate.");
        Call("DiagramTool_Click", subtypeTool, new RoutedEventArgs());
        Check(!IsToolArmed(), "Clicking Sub-Category again did not cancel.");
        ArmSubCategory(parentKey);
        var escape = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, new TestPresentationSource(), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent };
        Call("DiagramRelationship_KeyDown", window, escape);
        Check(!IsToolArmed() && escape.Handled, "Escape did not cancel the pending relationship.");
        var firstSubtype = dynamicRelations.First(p => p.Value.IsSubCategory).Key;
        Call("DeleteRelationship", firstSubtype);
        markers = Field<Dictionary<string, (System.Windows.Shapes.Path Line, System.Windows.Shapes.Path Marker)>>("_notationEndpoints");
        Check(dynamicRelations.Where(p => p.Value.IsSubCategory).All(p => !markers[p.Key].Marker.Data.IsEmpty()), "Deleting a child removed the remaining child's junction.");
        Check(columns[childA].All(c => !c.IsForeignKey), "Individual subtype deletion left inherited keys.");
        Call("ImportModelJson", Parse(subcategoryJson.ToJsonString()));
        dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        System.Windows.Controls.Border AttributeRow(string entityKey, string attributeName)
        {
            var card = (System.Windows.Controls.Border)Call("FindCard", entityKey)!;
            var fields = ((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.StackPanel>().First();
            return fields.Children.OfType<System.Windows.Controls.Border>().First(r =>
                r.Tag?.GetType().GetProperty("AttributeName")?.GetValue(r.Tag)?.ToString() == attributeName);
        }
        Call("SelectEntity", parentKey);
        Field<System.Windows.Controls.DataGrid>("ColumnsGrid").SelectedItem = columns[parentKey][0];
        var clickedAttribute = columns[childA].Single(c => c.Name == "aa");
        var attributeRow = AttributeRow(childA, clickedAttribute.Name);
        Check(attributeRow.ContextMenu is not null, "Attribute context menu missing.");
        attributeRow.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right)
            { RoutedEvent = UIElement.PreviewMouseRightButtonDownEvent });
        Check(Field<System.Windows.Controls.DataGrid>("ColumnsGrid").SelectedItem is ColumnInfo selected && selected.Id == clickedAttribute.Id,
            "Right-click did not select the clicked attribute.");
        var attributeIndex = columns[childA].IndexOf(clickedAttribute);
        columns[childA][attributeIndex] = clickedAttribute with { Name = "RenamedBeforeDelete" };
        var deleteColumnMenu = (System.Windows.Controls.MenuItem)attributeRow.ContextMenu!.Items[0];
        deleteColumnMenu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(columns[childA].All(c => c.Id != clickedAttribute.Id) && columns[parentKey].Any(c => c.Name == "aa"),
            "Context Delete removed the wrong attribute or failed after rename.");
        Check(Field<System.Windows.Controls.StackPanel>("AttributePropertiesPanel").Visibility == Visibility.Collapsed &&
            Field<System.Windows.Controls.StackPanel>("AttributePropertiesPanel").Children.Count == 0, "Deleted attribute properties remain visible.");
        const string viewKey = "Imported_276";
        var viewCount = columns[viewKey].Count;
        var viewRow = AttributeRow(viewKey, columns[viewKey][0].Name);
        viewRow.ContextMenu!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
        Check(!((System.Windows.Controls.MenuItem)viewRow.ContextMenu.Items[0]).IsEnabled, "Readonly view deletion menu is enabled.");
        ((System.Windows.Controls.MenuItem)viewRow.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(columns[viewKey].Count == viewCount, "Readonly view attribute deleted.");
        var nestedParent = new ColumnInfo("Nested", "object", false);
        var nestedChild = new ColumnInfo("NestedChild", "string", false) { ParentId = nestedParent.Id };
        columns[childB].Add(nestedParent); columns[childB].Add(nestedChild);
        Call("RebuildNestedRows", childB);
        var nestedRow = AttributeRow(childB, "Nested");
        ((System.Windows.Controls.MenuItem)nestedRow.ContextMenu!.Items[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(columns[childB].All(c => c.Id != nestedParent.Id && c.Id != nestedChild.Id), "Nested descendants were left behind after Delete.");
        Parse(CurrentModel().ToJsonString());
        Call("ImportModelJson", Parse(subcategoryJson.ToJsonString()));
        dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        markers = Field<Dictionary<string, (System.Windows.Shapes.Path Line, System.Windows.Shapes.Path Marker)>>("_notationEndpoints");
        var group = dynamicRelations.Where(p => p.Value.IsSubCategory).ToArray();
        var circle = group.Select(p => markers[p.Key].Marker).Single(m => !m.Data.IsEmpty());
        Check(circle.IsHitTestVisible && circle.ContextMenu is not null, "Sub-Category circle is not interactive.");
        circle.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Check(Field<System.Windows.Shapes.Path>("_selectedSubCategoryMarker") == circle, "Circle click did not select it.");
        circle.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right)
            { RoutedEvent = UIElement.MouseRightButtonDownEvent });
        var unrelatedCount = dynamicRelations.Values.Count(r => !r.IsSubCategory);
        var inheritedIds = group.SelectMany(p => p.Value.InheritedAttributeIds!).ToHashSet();
        var circleDelete = circle.ContextMenu!.Items.OfType<System.Windows.Controls.MenuItem>().Single(m => Equals(m.Header, "Delete"));
        Check(circleDelete.Template is not null && deleteColumnMenu.Template is not null, "Text-only Delete template missing.");
        circleDelete.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(!dynamicRelations.Values.Any(r => r.IsSubCategory), "Circle Delete left Sub-Category branches behind.");
        Check(dynamicRelations.Values.Count(r => !r.IsSubCategory) == unrelatedCount, "Circle Delete removed unrelated relationships.");
        columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        Check(columns.Values.SelectMany(c => c).All(c => !inheritedIds.Contains(c.Id)), "Circle Delete left inherited columns.");
        Check(columns[parentKey].Count(c => c.IsPrimaryKey) == 2 && columns[childA].Any(c => !c.IsPrimaryKey), "Deletion removed parent keys or child-owned columns.");
        Check(!markers.Values.Any(p => p.Marker == circle), "Deleted circle remains on the canvas.");
        Parse(CurrentModel().ToJsonString());
        var rollJson = (JsonObject)subcategoryJson.DeepClone();
        var rollRelations = rollJson["workspace"]!["relationships"]!.AsArray();
        foreach (var r in rollRelations.OfType<JsonObject>().Where(r => r["isSubCategory"]?.ToString().Equals("true", StringComparison.OrdinalIgnoreCase) != true).ToArray())
            rollRelations.Remove(r);
        Call("ImportModelJson", Parse(rollJson.ToJsonString()));
        columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        var childNames = columns[childA].Concat(columns[childB]).Select(c => c.Name).Distinct().ToArray();
        Check((bool)Call("RollSubCategory", parentKey, true)!, "RollUp failed.");
        Check(!columns.ContainsKey(childA) && !columns.ContainsKey(childB), "RollUp kept children.");
        Check(childNames.All(n => columns[parentKey].Any(c => c.Name == n)), "RollUp lost attributes.");
        Parse(CurrentModel().ToJsonString());
        Call("ImportModelJson", Parse(rollJson.ToJsonString()));
        columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        columns[parentKey].Add(new ColumnInfo("ParentDetail", "VARCHAR(80)", false) { Description = "Preserved description" });
        Check((bool)Call("RollSubCategory", parentKey, false)!, "RollDown failed.");
        Check(!columns.ContainsKey(parentKey), "RollDown kept parent.");
        foreach (var child in new[] { childA, childB })
        {
            Check(columns[child].Single(c => c.Name == "ParentDetail").Description == "Preserved description", "RollDown lost metadata.");
            Check(columns[child].Count(c => c.IsPrimaryKey) == 2 && columns[child].Where(c => c.IsPrimaryKey).All(c => !c.IsForeignKey), "RollDown did not retain standalone keys.");
        }
        Parse(CurrentModel().ToJsonString());
        Call("ImportModelJson", Parse(subcategoryJson.ToJsonString()));
        var identifyBefore = CurrentModel()["workspace"]!["entities"]!.ToJsonString();
        Call("IdentifySubCategory", parentKey);
        dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        markers = Field<Dictionary<string, (System.Windows.Shapes.Path Line, System.Windows.Shapes.Path Marker)>>("_notationEndpoints");
        var identified = dynamicRelations.Where(p => p.Value.IsSubCategory).ToArray();
        Check(identified.Length == 2 && identified.All(p => p.Value.IsSupertypeSubtypeIdentified), "Identify did not update every branch.");
        Check(identified.All(p => ((System.Windows.Media.PathGeometry)p.Value.Visible.Data).Figures.Count == 1), "Identify retained shared routing.");
        foreach (var p in identified)
        {
            var glyphs = (System.Windows.Media.GeometryGroup)markers[p.Key].Marker.Data;
            Check(glyphs.Children.OfType<System.Windows.Media.LineGeometry>().Count() == 2 &&
                glyphs.Children.OfType<System.Windows.Media.EllipseGeometry>().Count() == 1, "Identify endpoint shapes incorrect.");
        }
        Check(CurrentModel()["workspace"]!["entities"]!.ToJsonString() == identifyBefore, "Identify modified attributes.");
        viewBox.SelectedIndex = 0;
        Call("UpdateRelationshipLines");
        Call("SyncNotationEndpoints");
        foreach (var p in identified)
        {
            Check(markers[p.Key].Marker.Data is System.Windows.Media.EllipseGeometry { RadiusX: 4.5, RadiusY: 4.5 }, "Physical Identify must show only a small child circle.");
            Check(((System.Windows.Media.SolidColorBrush)markers[p.Key].Marker.Fill).Color == System.Windows.Media.Color.FromRgb(145, 163, 178), "Physical child circle is not filled.");
        }
        viewBox.SelectedIndex = 1;
        Call("UpdateRelationshipLines");
        Check(identified.All(p => markers[p.Key].Marker.Data is System.Windows.Media.GeometryGroup), "Logical Identify notation not restored.");
        Call("ImportModelJson", Parse(CurrentModel().ToJsonString()));
        Check(Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships").Values.Where(r => r.IsSubCategory).All(r => r.IsSupertypeSubtypeIdentified), "Identify lost on JSON round trip.");
        foreach (var rollUpBranch in new[] { true, false })
        {
            Call("ImportModelJson", Parse(rollJson.ToJsonString()));
            Call("IdentifySubCategory", parentKey);
            dynamicRelations = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            var branch = dynamicRelations.Single(p => p.Value.IsSubCategory && p.Value.TargetKey == childA);
            Check(branch.Value.Hit.ContextMenu!.Items.Count == 8, "Logical identified line menu missing.");
            viewBox.SelectedIndex = 0; Call("UpdateRelationshipLines");
            Check(branch.Value.Hit.ContextMenu!.Items.Count == 4 && !(bool)Call("RollIdentifiedBranch", branch.Key, rollUpBranch)!, "Physical branch roll is available.");
            viewBox.SelectedIndex = 1; Call("UpdateRelationshipLines");
            Check((bool)Call("RollIdentifiedBranch", branch.Key, rollUpBranch)!, "Selected branch roll failed.");
            Check(columns.ContainsKey(childB), "Branch roll removed sibling.");
            var remaining = dynamicRelations.Single(p => p.Value.IsSubCategory).Value;
            Check(remaining.TargetKey == childB && remaining.SourceKey == (rollUpBranch ? parentKey : childA), "Sibling connection was not preserved or redirected.");
            Check(rollUpBranch ? !columns.ContainsKey(childA) && columns[parentKey].Any(c => c.Name == "cc")
                : !columns.ContainsKey(parentKey) && columns[childA].Count(c => c.IsPrimaryKey) == 2, "Branch roll attributes incorrect.");
            Parse(CurrentModel().ToJsonString());
        }
        foreach (var operation in new[] { "rollup", "rolldown" })
        {
            Call("ImportModelJson", Parse(rollJson.ToJsonString()));
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            var command = "do " + operation + " operation in current diagram for " +
                string.Join(", ", new[] { parentKey, childA, childB }.Select(k => Call("EntityDisplayName", k)));
            viewBox.SelectedIndex = 0;
            Check((bool)Call("TryApplyAiSubCategoryRoll", command)! && columns.ContainsKey(parentKey) && columns.ContainsKey(childA), "AI roll changed physical model.");
            viewBox.SelectedIndex = 1;
            Check((bool)Call("TryApplyAiSubCategoryRoll", command)!, "AI roll command not handled.");
            Check(operation == "rollup" ? columns.ContainsKey(parentKey) && !columns.ContainsKey(childA) && !columns.ContainsKey(childB)
                : !columns.ContainsKey(parentKey) && columns.ContainsKey(childA) && columns.ContainsKey(childB), "AI roll did not apply expected operation.");
        }
        foreach (var physicalUp in new[] { true, false })
        {
            Call("ImportModelJson", Parse(rollJson.ToJsonString()));
            viewBox.SelectedIndex = 1;
            var logicalBefore = CurrentModel()["workspace"]!["entities"]!.ToJsonString();
            Call("RollPhysicalSubCategory", parentKey, physicalUp, null!);
            Check(viewBox.SelectedIndex == 1, "Physical roll changed current logical view.");
            Check(CurrentModel()["workspace"]!["entities"]!.ToJsonString() == logicalBefore, "Physical roll modified logical attributes.");
            viewBox.SelectedIndex = 0;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            Check(physicalUp ? columns.ContainsKey(parentKey) && !columns.ContainsKey(childA)
                : !columns.ContainsKey(parentKey) && columns.ContainsKey(childA), "Physical result missing.");
            var dualModel = CurrentModel();
            Call("ImportModelJson", Parse(dualModel.ToJsonString()));
            viewBox.SelectedIndex = 1;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            Check(columns.ContainsKey(parentKey) && columns.ContainsKey(childA) && columns.ContainsKey(childB), "Logical objects not restored after reopen.");
            Check(Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships").Values.Count(r => r.IsSubCategory) == 2, "Logical subtype relationships lost.");
        }
        Call("ImportModelJson", Parse(rollJson.ToJsonString()));
        viewBox.SelectedIndex = 1;
        var repeatedLogical = CurrentModel()["workspace"]!["entities"]!.ToJsonString();
        foreach (var physicalUp in new[] { false, true, false, true, true })
        {
            Call("RollPhysicalSubCategory", parentKey, physicalUp, null!);
            Check(CurrentModel()["workspace"]!["entities"]!.ToJsonString() == repeatedLogical, "Repeated physical roll changed logical model.");
            viewBox.SelectedIndex = 0;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            Check(physicalUp ? columns.ContainsKey(parentKey) && !columns.ContainsKey(childA) && !columns.ContainsKey(childB)
                : !columns.ContainsKey(parentKey) && columns.ContainsKey(childA) && columns.ContainsKey(childB), "Repeated physical roll reused previous result.");
            Call("ImportModelJson", Parse(CurrentModel().ToJsonString()));
            viewBox.SelectedIndex = 1;
        }
        foreach (var physicalUp in new[] { false, true })
        foreach (var regularUp in new[] { false, true })
        foreach (var identifiedBranch in new[] { false, true })
        {
            Call("ImportModelJson", Parse(rollJson.ToJsonString()));
            viewBox.SelectedIndex = 1;
            Call("RollPhysicalSubCategory", parentKey, physicalUp, null!);
            if (identifiedBranch)
            {
                Call("IdentifySubCategory", parentKey);
                var branchKey = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships").Single(p => p.Value.IsSubCategory && p.Value.TargetKey == childA).Key;
                Check((bool)Call("RollIdentifiedBranch", branchKey, regularUp)!, "Regular branch roll after physical roll failed.");
            }
            else Check((bool)Call("RollSubCategory", parentKey, regularUp)!, "Regular roll after physical roll failed.");
            var logicalResult = CurrentModel();
            Check(logicalResult["alternateViewModel"] is null, "Regular roll retained stale physical projection.");
            viewBox.SelectedIndex = 0;
            Check(CurrentModel()["workspace"]!["entities"]!.ToJsonString() == logicalResult["workspace"]!["entities"]!.ToJsonString(), "Views differ after regular roll.");
            Call("ImportModelJson", Parse(CurrentModel().ToJsonString()));
            viewBox.SelectedIndex = 1;
            Check(CurrentModel()["workspace"]!["entities"]!.ToJsonString() == logicalResult["workspace"]!["entities"]!.ToJsonString(), "Reopen restored stale physical result.");
        }
        foreach (var physicalUp in new[] { false, true })
        {
            Call("ImportModelJson", Parse(rollJson.ToJsonString()));
            viewBox.SelectedIndex = 1;
            Call("RollPhysicalSubCategory", parentKey, physicalUp, null!);
            var keysBefore = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns").Keys.ToHashSet();
            Call("AddNewEntity");
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            var newKey = columns.Keys.Single(k => !keysBefore.Contains(k));
            columns[newKey].Add(new ColumnInfo("NewDetail", "VARCHAR(80)", false) { Description = "Shared new entity" });
            Call("RebuildNestedRows", newKey);
            var addedId = (string)Call("ObjectJsonId", newKey)!;
            var newCard = (System.Windows.Controls.Border)Call("FindCard", newKey)!;
            System.Windows.Controls.Canvas.SetLeft(newCard, 850);
            System.Windows.Controls.Canvas.SetTop(newCard, 325);
            viewBox.SelectedIndex = 0;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            var importedKey = "Imported_" + addedId;
            Check(columns.ContainsKey(importedKey) && columns[importedKey].Any(c => c.Description == "Shared new entity"), "New entity/attributes missing from physical view.");
            Check(physicalUp ? !columns.ContainsKey(childA) : !columns.ContainsKey(parentKey), "Sync restored rolled-away objects.");
            Check(System.Windows.Controls.Canvas.GetLeft((System.Windows.Controls.Border)Call("FindCard", importedKey)!) == 850, "New entity position lost.");
            Call("ImportModelJson", Parse(CurrentModel().ToJsonString()));
            viewBox.SelectedIndex = 1;
            Check(Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns").ContainsKey(importedKey), "New entity lost after reopen.");
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            var detailIndex = columns[importedKey].ToList().FindIndex(c => c.Name == "NewDetail");
            columns[importedKey][detailIndex] = columns[importedKey][detailIndex] with { Name = "RenamedDetail", Type = "VARCHAR(125)", Description = "Edited after switching" };
            columns[importedKey].Add(new ColumnInfo("LaterAttribute", "INT", false));
            Call("RebuildNestedRows", importedKey);
            viewBox.SelectedIndex = 0;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            Check(columns[importedKey].Any(c => c.Name == "RenamedDetail" && c.Type == "VARCHAR(125)" && c.Description == "Edited after switching") &&
                columns[importedKey].Any(c => c.Name == "LaterAttribute"), "Later edits were not synced to physical view.");
            columns[importedKey].Remove(columns[importedKey].Single(c => c.Name == "LaterAttribute"));
            viewBox.SelectedIndex = 1;
            columns = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
            Check(columns[importedKey].All(c => c.Name != "LaterAttribute"), "Physical attribute deletion was not synced back.");
        }
        Call("ImportModelJson", Parse(subcategoryJson.ToJsonString()));
        typeof(MainWindow).GetField("_migratedHighlights", Private)!.SetValue(window, true);
        typeof(MainWindow).GetField("_migratedHighlightBold", Private)!.SetValue(window, true);
        typeof(MainWindow).GetField("_migratedHighlightColor", Private)!.SetValue(window, "#FF3300");
        Call("ApplyTheme");
        System.Windows.Controls.TextBlock AttributeNameText(string k, string n) =>
            ((System.Windows.Controls.Grid)AttributeRow(k, n).Child).Children.OfType<System.Windows.Controls.TextBlock>()
                .Single(t => System.Windows.Controls.Grid.GetColumn(t) == 1);
        Check(AttributeNameText(parentKey, "aa").FontWeight == FontWeights.SemiBold, "Unselected relationships highlighted columns.");
        var highlightKey = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships").Single(p => p.Value.IsSubCategory && p.Value.TargetKey == childA).Key;
        var inspected = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships")[highlightKey];
        Check(inspected.ColumnMappings?.Length == 2, "Composite mapping lost during JSON round trip.");
        var mappedChild = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns")[childA];
        var originalColumn = mappedChild.Single(c => c.Id == inspected.ColumnMappings![0].Child);
        var mappedIndex = mappedChild.IndexOf(originalColumn);
        mappedChild[mappedIndex] = originalColumn with { Name = "Renamed FK" };
        Call("ShowRelationshipProperties", highlightKey);
        var gridRows = Field<System.Windows.Controls.DataGrid>("RelationshipMappings").Items.Cast<object>().ToArray();
        Check(gridRows.Length == 2 && gridRows[0].GetType().GetProperty("Child")!.GetValue(gridRows[0]) as string == "Renamed FK", "Renamed composite FK not resolved by ID.");
        mappedChild[mappedIndex] = originalColumn;
        typeof(MainWindow).GetField("_selectedRelationshipKey", Private)!.SetValue(window, highlightKey);
        Call("ApplyMigratedColumnHighlights");
        Check(AttributeNameText(childB, "aa").FontWeight == FontWeights.SemiBold, "Unselected sibling relationship was highlighted.");
        foreach (var k in new[] { parentKey, childA })
        {
            var name = AttributeNameText(k, "aa");
            Check(name.FontWeight == FontWeights.Bold && ((System.Windows.Media.SolidColorBrush)name.Foreground).Color == System.Windows.Media.Color.FromRgb(255, 51, 0), "Migrated key highlight missing.");
        }
        Check(AttributeNameText(childA, "cc").FontWeight == FontWeights.SemiBold, "Unrelated column highlighted.");
        Call("ClearRelationshipSelection");
        Check(AttributeNameText(childA, "aa").FontWeight == FontWeights.SemiBold, "Clearing relationship selection left highlighting.");
        var highlightedModel = CurrentModel();
        Call("ImportModelJson", Parse(highlightedModel.ToJsonString()));
        Check(Field<bool>("_migratedHighlights") && Field<string>("_migratedHighlightColor") == "#FF3300", "Highlight settings lost on reopen.");
        typeof(MainWindow).GetField("_migratedHighlights", Private)!.SetValue(window, false);
        Call("ApplyMigratedColumnHighlights");
        Check(AttributeNameText(childA, "aa").FontWeight == FontWeights.SemiBold, "Disabled highlighting not restored.");
        Console.WriteLine("PASS: display levels, endpoints, JSON round trips, metadata/index preservation, materialized views, subject-area transfers, Sub-Category composite PK inheritance, duplicates, cycles, shared junctions and persistence.");
        var tipRelation = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships").First();
        Call("ShowRelationshipProperties", tipRelation.Key);
        Field<System.Windows.Controls.TextBox>("RelationshipNameBox").Text = "receives";
        var descriptionEditor = Field<System.Windows.Controls.TextBox>("RelationshipDescriptionBox");
        descriptionEditor.Text = "Payment received";
        var relationTip = (System.Windows.Controls.ToolTip)tipRelation.Value.Hit.ToolTip;
        relationTip.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.OpenedEvent));
        var tipRows = ((System.Windows.Controls.StackPanel)relationTip.Content).Children.OfType<System.Windows.Controls.TextBlock>().ToArray();
        Check(tipRows[0].Text.StartsWith("receives") && tipRows[1].Text == "Parent: " + Call("EntityDisplayName", tipRelation.Value.SourceKey)
            && tipRows[2].Text == "Child: " + Call("EntityDisplayName", tipRelation.Value.TargetKey) && tipRows[3].Text.Contains("Payment received"), "Relationship tooltip details incorrect.");
        descriptionEditor.Clear();
        relationTip.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.OpenedEvent));
        Check(tipRows[3].Visibility == Visibility.Collapsed, "Empty relationship comment should be hidden.");
        var showNameCommand = tipRelation.Value.Hit.ContextMenu!.Items.OfType<System.Windows.Controls.MenuItem>().Single(item => item.Header is System.Windows.Controls.CheckBox box && Equals(box.Content, "Show Name"));
        var showCardinalityCommand = tipRelation.Value.Hit.ContextMenu!.Items.OfType<System.Windows.Controls.MenuItem>().Single(item => item.Header is System.Windows.Controls.CheckBox box && Equals(box.Content, "Show Cardinality"));
        var cardinalityText = Field<Dictionary<string, System.Windows.Controls.TextBlock>>("_relationshipLabels")[tipRelation.Key];
        Call("UpdateRelationshipLines");
        Check(!showCardinalityCommand.IsChecked && cardinalityText.Visibility != Visibility.Visible, "Cardinality must be hidden by default.");
        var savedCardinality = cardinalityText.Text;
        showCardinalityCommand.IsChecked = true;
        showCardinalityCommand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(cardinalityText.Visibility == Visibility.Visible && CurrentModel().ToJsonString().Contains("\"showCardinality\":true"), "Cardinality was not displayed or exported.");
        showCardinalityCommand.IsChecked = false;
        showCardinalityCommand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(cardinalityText.Visibility != Visibility.Visible && cardinalityText.Text == savedCardinality, "Hiding cardinality changed its value.");
        Check(!showNameCommand.IsChecked, "Relationship name should be hidden by default.");
        Field<System.Windows.Controls.ComboBox>("ViewModeBox").SelectedIndex = 1;
        showNameCommand.IsChecked = true;
        showNameCommand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        var nameCanvas = Field<System.Windows.Controls.Canvas>("DiagramCanvasSurface");
        var nameLabel = nameCanvas.Children.OfType<System.Windows.Controls.TextBlock>().Single(t => t.Tag?.GetType().Name == "RelationshipNameLabel" && t.Text == "receives");
        Check(nameLabel.Visibility == Visibility.Visible, "Show Name did not display the relationship name.");
        var nameBounds = new Rect(new Point(System.Windows.Controls.Canvas.GetLeft(nameLabel), System.Windows.Controls.Canvas.GetTop(nameLabel)), nameLabel.DesiredSize);
        nameBounds.Inflate(5, 5);
        Check(tipRelation.Value.Visible.Data.StrokeContainsWithDetail(
            new System.Windows.Media.Pen(System.Windows.Media.Brushes.Black, 4),
            new System.Windows.Media.RectangleGeometry(nameBounds)) == System.Windows.Media.IntersectionDetail.Empty,
            "Relationship name overlaps the line or lacks clearance.");
        var physicalNameEditor = Field<System.Windows.Controls.TextBox>("RelationshipPhysicalNameBox");
        physicalNameEditor.Text = "FK_receives";
        physicalNameEditor.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
        Field<System.Windows.Controls.ComboBox>("ViewModeBox").SelectedIndex = 0;
        Call("UpdateRelationshipNames");
        Check(nameLabel.Text == "FK_receives", "Physical view did not display the physical relationship name.");
        physicalNameEditor.Text = "FK_receives_updated";
        physicalNameEditor.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
        Check(nameLabel.Text == "FK_receives_updated", "Editing physical relationship name did not refresh the label.");
        Field<System.Windows.Controls.ComboBox>("ViewModeBox").SelectedIndex = 1;
        Call("UpdateRelationshipNames");
        Check(nameLabel.Text == "receives", "Logical view did not restore the logical relationship name.");
        Check(CurrentModel().ToJsonString().Contains("\"showName\":true"), "Show Name was not exported.");
        showNameCommand.IsChecked = false;
        showNameCommand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Check(nameLabel.Visibility == Visibility.Collapsed, "Unchecking Show Name did not hide the relationship name.");
        foreach (var (label, destination) in new[] { ("Go to Parent", tipRelation.Value.SourceKey), ("Go to Child", tipRelation.Value.TargetKey) })
        {
            var command = tipRelation.Value.Hit.ContextMenu!.Items.OfType<System.Windows.Controls.MenuItem>().Single(item => Equals(item.Header, label));
            command.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            Check(Equals(Field<System.Windows.Controls.Border>("_selectedCard").Tag, destination), "Navigation selected wrong endpoint.");
        }
        var sourceCard = Field<System.Windows.Controls.Border>("_selectedCard");
        var sourceKey = (string)sourceCard.Tag;
        Check((bool)Call("CopyDiagramObject", sourceCard)!, "Could not copy entity.");
        Call("PasteDiagramObject", new Point(200, 300));
        var pasted = Field<System.Windows.Controls.Border>("_selectedCard");
        var copiedFields = Field<Dictionary<string, System.Collections.ObjectModel.ObservableCollection<ColumnInfo>>>("_columns");
        Check(!Equals(pasted.Tag, sourceKey) && copiedFields[(string)pasted.Tag].Select(c => c.Name).SequenceEqual(copiedFields[sourceKey].Select(c => c.Name))
            && !copiedFields[(string)pasted.Tag].Select(c => c.Id).Intersect(copiedFields[sourceKey].Select(c => c.Id)).Any(), "Paste did not create independent attributes.");
        Call("HighlightCard", sourceCard);
        var beforeGroupPaste = copiedFields.Count;
        Call("CopyDiagramObject", sourceCard);
        Call("PasteDiagramObject", new Point(410, 320));
        var pastedGroup = Field<HashSet<System.Windows.Controls.Border>>("_selectedCards");
        Check(copiedFields.Count == beforeGroupPaste + 2 && pastedGroup.Count == 2 &&
            !pastedGroup.Contains(sourceCard) && !pastedGroup.Contains(pasted), "Group paste did not duplicate and select both entities.");
        var originalSpacing = Math.Abs(System.Windows.Controls.Canvas.GetLeft(sourceCard) - System.Windows.Controls.Canvas.GetLeft(pasted));
        var positions = pastedGroup.Select(System.Windows.Controls.Canvas.GetLeft).Order().ToArray();
        Check(positions[0] == 410 && Math.Abs(positions[1] - positions[0] - originalSpacing) < .001, "Group paste lost relative placement.");
        Call("ClearCardSelection");
        var relationMap = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships");
        var originalLink = relationMap.Values.First(r => r.ColumnMappings?.Length > 0);
        var parentCard = (System.Windows.Controls.Border)Call("FindCard", originalLink.SourceKey)!;
        Call("HighlightCard", parentCard);
        Call("HighlightCard", Call("FindCard", originalLink.TargetKey)!);
        var selectedKeys = pastedGroup.Select(c => (string)c.Tag).ToHashSet();
        var expectedLinks = relationMap.Values.Count(r => selectedKeys.Contains(r.SourceKey) && selectedKeys.Contains(r.TargetKey));
        var oldLinks = relationMap.Keys.ToHashSet();
        Call("CopyDiagramObject", parentCard);
        Call("PasteDiagramObject", new Point(400, 280));
        var addedLinks = relationMap.Where(p => !oldLinks.Contains(p.Key)).Select(p => p.Value).ToArray();
        Check(addedLinks.Length == expectedLinks, $"Expected {expectedLinks} pasted relationships, got {addedLinks.Length}.");
        var newLink = addedLinks.First(r => r.ColumnMappings?.Length > 0);
        Check(pastedGroup.Any(c => Equals(c.Tag, newLink.SourceKey)) && pastedGroup.Any(c => Equals(c.Tag, newLink.TargetKey)) &&
            newLink.ColumnMappings?.Length == originalLink.ColumnMappings!.Length &&
            newLink.ColumnMappings!.All(m => copiedFields[newLink.SourceKey].Any(c => c.Id == m.Parent) &&
                copiedFields[newLink.TargetKey].Any(c => c.Id == m.Child)), "Pasted relationship must reference the copied endpoints and columns.");
        var surface = Field<System.Windows.Controls.Canvas>("DiagramCanvasSurface");
        var farCard = pastedGroup.First();
        System.Windows.Controls.Canvas.SetLeft(farCard, 1900);
        System.Windows.Controls.Canvas.SetTop(farCard, 1100);
        foreach (var zoom in new[] { 75, 100, 150 })
        {
            Call("SetZoom", zoom);
            Call("ResizeDiagramSurfaceToViewport");
            surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            surface.Arrange(new Rect(surface.DesiredSize));
            var blank = new Point(1900 + farCard.Width + 10, 1100 + farCard.Height + 10);
            Check(ReferenceEquals(System.Windows.Media.VisualTreeHelper.HitTest(surface, blank)?.VisualHit, surface), $"Blank space {blank} past the far card cannot start marquee selection (canvas {surface.RenderSize}, width {surface.Width}, hit {System.Windows.Media.VisualTreeHelper.HitTest(surface, blank)?.VisualHit}).");
            var inside = System.Windows.Media.VisualTreeHelper.HitTest(surface, new Point(1910, 1110))?.VisualHit;
            Check(inside != null && (inside == farCard || farCard.IsAncestorOf(inside)), "Far card cannot receive selection.");
        }
        var star = (System.Windows.Controls.Grid)Call("AddDrawingShape", "Star")!;
        System.Windows.Controls.Canvas.SetLeft(star, 400);
        System.Windows.Controls.Canvas.SetTop(star, 300);
        Call("ClearCardSelection");
        Call("UpdateRelationshipLines");
        surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        surface.Arrange(new Rect(surface.DesiredSize));
        Call("SelectMarqueeObjects", new Rect(-100, -100, 10000, 10000));
        Call("ApplyTheme");
        var selectedExtras = Field<System.Collections.IDictionary>("_marqueeStrokes");
        Check(selectedExtras.Contains(star) && selectedExtras.Contains(newLink.Visible) && pastedGroup.Count >= 2,
            "Marquee did not include drawings, relationships and cards together.");
        Check(!selectedExtras.Contains(newLink.Hit), "Marquee selected an invisible relationship hit target.");
        Call("SelectMarqueeObjects", new Rect(9000, 9000, 5, 5));
        Check(selectedExtras.Count == 0 && pastedGroup.Count == 0, "Empty marquee retained old selection.");
        Call("SelectEntity", sourceKey);
        var physicalBox = Field<System.Windows.Controls.TextBox>("PhysicalNameBox");
        physicalBox.Text = "CUST";
        Call("ObjectPhysicalName_LostFocus", physicalBox, new RoutedEventArgs());
        var namedColumn = copiedFields[sourceKey][0] with { PhysicalName = "CUST_ID" };
        copiedFields[sourceKey][0] = namedColumn;
        foreach (var mode in new[] { 0, 1, 0 })
        {
            viewBox.SelectedIndex = mode;
            Call("ApplyProjectViewMode");
            var header = ((System.Windows.Controls.Grid)sourceCard.Child).Children.OfType<System.Windows.Controls.Border>().First();
            var title = ((System.Windows.Controls.Grid)header.Child).Children.OfType<System.Windows.Controls.TextBlock>().First();
            Check(title.Text == (mode == 0 ? "CUST" : (string)Call("EntityDisplayName", sourceKey)!) &&
                AttributeNameText(sourceKey, namedColumn.Name).Text == (mode == 0 ? "CUST_ID" : namedColumn.Name),
                "Diagram labels did not follow the active naming mode.");
        }
        Call("AddNewView", false);
        var plainView = Field<System.Windows.Controls.Border>("_selectedCard");
        Call("AddNewView", true);
        var materializedView = Field<System.Windows.Controls.Border>("_selectedCard");
        var viewLinkKey = (string)Call("CreateDynamicRelationship", sourceKey, (string)plainView.Tag, "View relationship", null!)!;
        var viewLink = Field<Dictionary<string, DynamicRelationship>>("_dynamicRelationships")[viewLinkKey];
        foreach (var mode in new[] { 1, 0 })
        {
            viewBox.SelectedIndex = mode;
            var expected = mode == 1 ? Visibility.Collapsed : Visibility.Visible;
            Check(plainView.Visibility == expected && materializedView.Visibility == expected &&
                viewLink.Visible.Visibility == expected && viewLink.Hit.Visibility == expected &&
                Field<Dictionary<string, System.Windows.Controls.TextBlock>>("_relationshipLabels")[viewLinkKey].Visibility == (mode == 1 ? Visibility.Collapsed : Visibility.Hidden),
                "Views and their connections must appear only in Physical View.");
            Check(sourceCard.Visibility == Visibility.Visible, "Switching modes hid a table.");
        }
        var profiles = Field<List<NsmProfile>>("_standards");
        var complianceProfile = new NsmProfile();
        complianceProfile.Glossary.Add(new NsmTerm { Words = "aaa", Abbreviation = "a123", Alternate = "a125", Prime = true, Modifier1 = true, Modifier2 = true });
        var entityRule = complianceProfile.Logical.Single(r => r.Type == "Entity");
        entityRule.Part1 = "Prime";
        var verifyName = typeof(NsmProfile).GetMethod("CheckStandard", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool Pass(string name, bool positions = true, bool physical = false) =>
            (string)verifyName.Invoke(complianceProfile, [name, physical ? "Table" : "Entity", physical, positions])! == "";
        Check(Pass("aaa") && !Pass("aaa aaa") && Pass("aaa aaa", false) && !Pass("bbb", false), "Single-part naming compliance failed.");
        entityRule.Part2 = "Modifier 1"; entityRule.Part3 = "Modifier 2";
        Check(Pass("aaa aaa aaa") && !Pass("a123") && Pass("a125", physical: true), "Multi-role or abbreviation compliance failed.");
        var nsm = profiles.Single(p => p.IsActive);
        var toggle = Field<System.Windows.Controls.CheckBox>("UseNsmToggle");
        var inheritedColumn = new ColumnInfo("Employee Date of Birth", "DATE", false);
        Check((string)Call("ColumnPhysicalName", inheritedColumn)! == "", "NSM should start disabled.");
        toggle.IsChecked = true;
        foreach (var (input, expected) in new[] { ("Customer Identifier","CUST_ID"),("Customer First Name","CUST_FIRST_NM"),
            ("Employee Date of Birth","EMP_DOB"),("Order Amount","ORD_AMT"),("Product Description","PROD_DESC"),("CustomerAccountNumber","CUST_ACCT_NBR") })
            Check((string)Call("ColumnPhysicalName", inheritedColumn with { Name = input })! == expected, "NSM conversion failed: " + input);
        Check((string)Call("ColumnPhysicalName", inheritedColumn with { PhysicalName = "CUSTOM_OVERRIDE" })! == "CUSTOM_OVERRIDE",
            "NSM replaced a manual override.");
        var csvType = typeof(MainWindow).Assembly.GetType("ErwinStudioSample.NsmCsv")!;
        var readCsv = csvType.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)!;
        var writeCsv = csvType.GetMethod("Write", BindingFlags.NonPublic | BindingFlags.Static)!;
        var importedNsm = (NsmProfile)readCsv.Invoke(null, ["CUSTOMER,CUST,,X,,,,\r\nMOVIE RENTAL RECORD,MO RENT REC,,X,X,X,,\r\n",nsm])!;
        Check(importedNsm.Glossary.Count == 2 && importedNsm.Glossary[1].Modifier2, "Headerless glossary CSV import failed.");
        var merged = (NsmProfile)readCsv.Invoke(null, ["customer,CLIENT\nRegion,REG,,X,,,,,\n", importedNsm])!;
        typeof(NsmProfile).GetMethod("MergeGlossary", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(merged, [importedNsm]);
        Check(merged.Glossary.Select(term => term.Abbreviation).SequenceEqual(new[] { "CLIENT", "MO RENT REC", "REG" })
            && importedNsm.Glossary[0].Abbreviation == "CUST", "Glossary merge lost or duplicated entries.");
        importedNsm.Name = "Shared standard";
        importedNsm.Glossary[0].Definition = "A customer, also called a \"client\".";
        importedNsm.Physical[0].Part1 = "Prime";
        var csvCopy = (NsmProfile)readCsv.Invoke(null, [writeCsv.Invoke(null,[importedNsm]),nsm])!;
        Check(csvCopy.Name == importedNsm.Name && csvCopy.Physical[0].Part1 == "Prime" &&
            csvCopy.Glossary[0].Definition == importedNsm.Glossary[0].Definition, "CSV settings or quoted definition lost.");
        importedNsm.IsActive = false; profiles.Add(importedNsm);
        var importedColumn = inheritedColumn with { Name = "Customer", ImportedPhysicalName = "customer_db" };
        Check((string)Call("ColumnPhysicalName", importedColumn)! == "CUST", "Default standard missed an imported name.");
        nsm.IsActive = false;
        importedNsm.IsActive = true;
        importedNsm.Glossary[0].Abbreviation = "client";
        Call("RefreshNsm");
        Check((string)Call("ColumnPhysicalName", importedColumn)! == "client", "Second standard did not replace the first mapping.");
        Check((string)Call("ColumnPhysicalName", inheritedColumn with { Name = "first_name" })! == "first_name",
            "The second standard changed a column absent from its glossary.");
        Check((string)Call("ColumnPhysicalName", inheritedColumn with { Name = "customer_id" })! == "client_id",
            "The second standard changed the case of an unmatched word in a partially mapped column.");
        Check((string)Call("ColumnPhysicalName", importedColumn with { Name = "Unlisted" })! == "customer_db", "Unmatched imported name lost.");
        nsm.IsActive = true;
        importedNsm.IsActive = false;
        Call("RefreshNsm");
        var savedNsm = CurrentModel();
        Call("ImportModelJson", Parse(savedNsm.ToJsonString()));
        Check(toggle.IsChecked == true && Field<List<NsmProfile>>("_standards").Count == 2 &&
            (string)Call("ColumnPhysicalName", inheritedColumn)! == "EMP_DOB", "NSM model persistence failed.");
        toggle.IsChecked = false;
        Check((string)Call("ColumnPhysicalName", inheritedColumn)! == "", "Turning off NSM kept applying the glossary.");
        Call("SaveActiveDiagram");
        var layoutDiagrams = Field<System.Collections.IList>("_diagrams").Cast<object>().ToArray();
        var layoutActive = Field<object>("_activeDiagram");
        System.Windows.Controls.Border[] LayoutCards(object diagram) =>
            ((IEnumerable<UIElement>)diagram.GetType().GetProperty("Elements")!.GetValue(diagram)!)
            .OfType<System.Windows.Controls.Border>().Where(c => c.Tag is string && c.Visibility == Visibility.Visible).ToArray();
        foreach (var diagram in layoutDiagrams)
            foreach (var card in LayoutCards(diagram))
            {
                System.Windows.Controls.Canvas.SetLeft(card, 0);
                System.Windows.Controls.Canvas.SetTop(card, 0);
            }
        Check(Field<string>("_layoutStyle") == "Orthogonal", "Default layout is not Orthogonal.");
        foreach (var layoutStyle in new[] { "Orthogonal", "Hierarchical", "Tree", "Circular", "Symmetric" })
        {
        typeof(MainWindow).GetField("_layoutStyle", Private)!.SetValue(window, layoutStyle);
        Call("AutoLayoutAllDiagrams");
        Check(ReferenceEquals(layoutActive, Field<object>("_activeDiagram")), "Auto-layout changed the active diagram.");
        foreach (var diagram in layoutDiagrams)
        {
            var bounds = LayoutCards(diagram).Select(c => new Rect(System.Windows.Controls.Canvas.GetLeft(c),
                System.Windows.Controls.Canvas.GetTop(c), c.Width, c.Height)).ToArray();
            Check(bounds.All(b => b.X >= 60 && b.Y >= 60), "Auto-layout missed a diagram object.");
            for (var i = 0; i < bounds.Length; i++)
                for (var j = i + 1; j < bounds.Length; j++)
                    Check(!bounds[i].IntersectsWith(bounds[j]), "Auto-layout left overlapping objects.");
        }
        Check(layoutDiagrams.Length == Field<System.Collections.IList>("_diagrams").Count, "Auto-layout changed the diagram count.");
        }
        Console.WriteLine("PASS: all-diagram auto-layout, non-overlapping cards and active diagram preservation.");
        var namingParser = typeof(MainWindow).GetMethod("ParseNamingSuggestions", BindingFlags.NonPublic | BindingFlags.Static)!;
        var namingPreview = typeof(MainWindow).GetMethod("PreviewNamingSuggestions", BindingFlags.NonPublic | BindingFlags.Static)!;
        var assistantProfile = new NsmProfile { Name = "Assistant test", IsActive = true };
        assistantProfile.Glossary.Add(new NsmTerm { Words = "Customer", Abbreviation = "CUST", Prime = true });
        var assistantRows = (List<MainWindow.NamingSuggestion>)namingParser.Invoke(null, [
            "```json\n[{\"term\":{\"words\":\"Region\",\"abbreviation\":\"REG\",\"prime\":true},\"reason\":\"Unmapped word\"}]\n```", assistantProfile])!;
        var assistantPreview = (NsmProfile)namingPreview.Invoke(null, [assistantProfile, assistantRows])!;
        Check(assistantProfile.Glossary.Count == 1 && assistantPreview.Glossary.Count == 2, "AI naming preview mutated the active glossary.");
        Check(assistantPreview.Glossary[0].Abbreviation == "CUST" && assistantPreview.Glossary[1].Abbreviation == "REG", "AI naming preview lost existing entries.");
        assistantRows[0].Selected = false;
        Check(((NsmProfile)namingPreview.Invoke(null, [assistantProfile, assistantRows])!).Glossary.Count == 1, "Unchecked naming suggestion was applied.");
        var duplicates = (List<MainWindow.NamingSuggestion>)namingParser.Invoke(null, [
            "[{\"term\":{\"words\":\"CUSTOMER\",\"abbreviation\":\"CLIENT\"}},{\"term\":{\"words\":\"Postal Code\",\"abbreviation\":\"ZIP\"}},{\"term\":{\"words\":\"postal_code\",\"abbreviation\":\"POST\"}}]", assistantProfile])!;
        Check(duplicates.Count == 1 && duplicates[0].Term.Abbreviation == "ZIP" && assistantProfile.Glossary[0].Abbreviation == "CUST",
            "Duplicate filtering did not preserve the existing glossary and first new suggestion.");
        Check((int)duplicates.GetType().GetProperty("SkippedDuplicates")!.GetValue(duplicates)! == 2, "Duplicate count is incorrect.");
        var onlyDuplicates = (List<MainWindow.NamingSuggestion>)namingParser.Invoke(null, [
            "[{\"term\":{\"words\":\"Customer\",\"abbreviation\":\"CLIENT\"}}]", assistantProfile])!;
        Check(onlyDuplicates.Count == 0, "All-duplicate response should produce an empty suggestion list.");
        foreach (var badResponse in new[] { "not JSON", "[{\"term\":{\"words\":\"Region\"}}]" })
        {
            var rejected = false;
            try { namingParser.Invoke(null, [badResponse, assistantProfile]); }
            catch (TargetInvocationException) { rejected = true; }
            Check(rejected && assistantProfile.Glossary.Count == 1, "Invalid AI naming response was accepted or mutated the glossary.");
        }
        Console.WriteLine("PASS: AI naming suggestion validation, preview isolation, selection and existing glossary preservation.");
        var connectorRoute = typeof(MainWindow).GetMethod("DrawingConnectorRoute", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var (start, end, fromNormal, toNormal) in new[] {
            (new Point(200, 60), new Point(500, 190), new Vector(1, 0), new Vector(-1, 0)),
            (new Point(100, 120), new Point(420, 300), new Vector(0, 1), new Vector(0, -1)),
            (new Point(200, 60), new Point(500, 190), new Vector(1, 0), new Vector(0, -1)),
            (new Point(200, 60), new Point(700, 190), new Vector(1, 0), new Vector(1, 0)) })
        {
            var route = (Point[])connectorRoute.Invoke(null, [start, end, fromNormal, toNormal, new Rect(0, 0, 200, 120), new Rect(500, 130, 200, 120)])!;
            Check(route[0] == start && route[^1] == end && route.Length > 2, "Drawing connector lost its endpoints or bends.");
            for (var i = 1; i < route.Length; i++)
                Check(route[i].X == route[i - 1].X || route[i].Y == route[i - 1].Y, "Drawing connector has a diagonal segment.");
        }
        Console.WriteLine("PASS: orthogonal drawing connector routes and endpoint preservation.");
        var overviewToggle = Field<System.Windows.Controls.CheckBox>("ShowOverviewToggle");
        var overviewPanel = Field<System.Windows.Controls.Border>("OverviewPanel");
        Check(overviewToggle.IsChecked == true && overviewPanel.Visibility == Visibility.Visible, "Overview should be visible by default.");
        overviewToggle.IsChecked = false;
        Check(overviewPanel.Visibility == Visibility.Collapsed, "Overview toggle did not hide the panel.");
        overviewToggle.IsChecked = true;
        Check(overviewPanel.Visibility == Visibility.Visible, "Overview toggle did not restore the panel.");
        var overlay = Field<System.Windows.Controls.Canvas>("OverviewOverlay");
        overlay.Measure(new Size(800, 600)); overlay.Arrange(new Rect(0, 0, 800, 600));
        Call("PositionOverview");
        var overviewX = System.Windows.Controls.Canvas.GetLeft(overviewPanel);
        Call("OverviewHeader_DragDelta", overviewPanel, new System.Windows.Controls.Primitives.DragDeltaEventArgs(-50, -40));
        Check(System.Windows.Controls.Canvas.GetLeft(overviewPanel) == overviewX - 50, "Overview header drag did not move the panel.");
        Console.WriteLine("PASS: overview default visibility, toggle and repositioning.");
        Call("SetModelRelationshipDisplay", true, true);
        Call("SetModelRelationshipDisplay", false, true);
        var displayModel = CurrentModel();
        Check(displayModel["meta"]!["showRelationshipNames"]!.GetValue<bool>() && displayModel["meta"]!["showRelationshipCardinality"]!.GetValue<bool>(), "Model relationship display settings were not saved.");
        Call("ImportModelJson", Parse(displayModel.ToJsonString()));
        Check(Field<bool>("_modelShowRelationshipNames") && Field<bool>("_modelShowRelationshipCardinality"), "Model relationship display settings were not restored.");
        Call("SetModelRelationshipDisplay", true, false);
        Call("SetModelRelationshipDisplay", false, false);
        Check(Field<Dictionary<string, System.Windows.Controls.TextBlock>>("_relationshipLabels").Values.All(l => l.Visibility != Visibility.Visible), "Model setting did not hide cardinality labels.");
        Console.WriteLine("PASS: model-wide relationship display settings and persistence.");
        window.Close(); app.Shutdown();
    }
}
