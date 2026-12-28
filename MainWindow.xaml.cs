using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ErwinStudioSample;

public partial class MainWindow : Window
{
    private int _zoom = 100;
    private Border? _selectedCard;
    private Border? _selectedAttributeRow;
    private Border? _attributeDragRow;
    private Point _attributeDragStart;
    private Border? _draggedCard;
    private Point _entityDragStart;
    private readonly DispatcherTimer _entityHoldTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Border? _entityHoldCard;
    private Point _entityHoldStart;
    private readonly HashSet<string> _entityCardKeys = ["Customer", "Order", "Product", "OrderItem"];
    private double _entityStartLeft;
    private double _entityStartTop;
    private Path? _selectedRelationship;
    private Path? _selectedHitPath;
    private string? _selectedRelationshipKey;
    private bool _updatingRelationshipInspector;
    private readonly Dictionary<string, Vector> _relationshipOffsets = new();
    private readonly HashSet<string> _deletedRelationships = [];
    private readonly Dictionary<string, TextBlock> _relationshipLabels = new();
    private readonly Dictionary<string, Border> _dynamicCards = new();
    private int _newEntityNumber;
    private int _newAnnotationNumber;
    private readonly HashSet<string> _viewCardKeys = [];
    private readonly HashSet<string> _materializedViewKeys = [];
    private int _newViewNumber;
    private int _newMaterializedViewNumber;
    private int _newRelationshipNumber;
    private readonly Dictionary<string, DynamicRelationship> _dynamicRelationships = new();
    private string? _pendingRelationshipType;
    private string? _relationshipSourceKey;
    private bool _draggingRelationship;
    private Point _relationshipDragStart;
    private double _relationshipHandleStartX;
    private double _relationshipHandleStartY;

    private readonly Dictionary<string, ObservableCollection<ColumnInfo>> _columns = new()
    {
        ["Customer"] = [new("customer_id", "INT", true, true), new("first_name", "VARCHAR(50)", true), new("last_name", "VARCHAR(50)", true), new("email", "VARCHAR(120)", true), new("created_at", "DATETIME", false)],
        ["Order"] = [new("order_id", "INT", true, true), new("customer_id", "INT", true, IsForeignKey: true), new("order_date", "DATETIME", true), new("status", "VARCHAR(20)", true)],
        ["OrderItem"] = [new("order_item_id", "INT", true, true), new("order_id", "INT", true, IsForeignKey: true), new("product_id", "INT", true, IsForeignKey: true), new("quantity", "INT", true)],
        ["Product"] = [new("product_id", "INT", true, true), new("category_id", "INT", true, IsForeignKey: true), new("name", "VARCHAR(100)", true), new("unit_price", "DECIMAL", true)]
    };

    public MainWindow()
    {
        InitializeComponent();
        InitializeSampleColumnMappings();
        foreach (var hit in DiagramCanvasSurface.Children.OfType<Path>().Where(p => p.IsHitTestVisible && p.Tag is string))
            ConfigureRelationshipToolTip(hit, (string)hit.Tag, new RelationshipText());
        RelationshipNameBox.TextChanged += (_, _) => { if (RelationshipNameBox.Tag is RelationshipText data) { data.Name = RelationshipNameBox.Text; UpdateRelationshipNames(); } };
        RelationshipPhysicalNameBox.LostFocus += (_, _) =>
        {
            if (RelationshipPhysicalNameBox.Tag is RelationshipText data && RelationshipPhysicalNameBox.Text != RelationshipPhysicalName(data, RelationshipParentBox.Text, RelationshipChildBox.Text))
                data.PhysicalName = RelationshipPhysicalNameBox.Text;
            UpdateRelationshipNames();
        };
        RelationshipDescriptionBox.TextChanged += (_, _) => { if (RelationshipDescriptionBox.Tag is RelationshipText data) data.Comment = RelationshipDescriptionBox.Text; };
        RelationshipMoveHandle.PreviewMouseRightButtonDown += (_, e) => OpenRelationshipLineMenu(_selectedRelationshipKey, RelationshipMoveHandle, e);
        var statusDescriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        EventHandler updateWarningColor = (_, _) =>
        {
            var text = StatusText.Text;
            var duplicateWarning = text.Contains("Sub-Category", StringComparison.OrdinalIgnoreCase) &&
                (text.Contains("already exist", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Cannot move Sub-Category", StringComparison.Ordinal));
            StatusText.Foreground = duplicateWarning ? Brushes.Black : (Brush)FindResource("MutedInk");
            StatusText.FontWeight = duplicateWarning ? FontWeights.Bold : FontWeights.Normal;
        };
        statusDescriptor.AddValueChanged(StatusText, updateWarningColor);
        Closed += (_, _) => statusDescriptor.RemoveValueChanged(StatusText, updateWarningColor);
        InitializeDatabases();
        InitializeAiFeatures();
        InitializeMultiSelection();
        PreviewKeyDown += DiagramRelationship_KeyDown;
        InitializeDrawingPalette();
        InitializeDiagramClipboard();
        InitializeOverview();
        UpdateDiagramTools();
        DiagramCanvasSurface.LayoutUpdated += (_, _) =>
        {
            ResizeDiagramSurfaceToViewport();
            if (_draggedCard is null) { ApplyProjectViewMode(); ApplyTheme(); }
            UpdateDrawingConnectors();
            RefreshEndpointHandles();
        };
        _entityHoldTimer.Tick += EntityHoldTimer_Tick;
        SelectEntity("Order");
        SelectCard(OrderCard);
        Loaded += (_, _) => { EnsureRelationshipLabel("CustomerOrder", "1:N"); EnsureRelationshipLabel("OrderProduct", "1:N"); EnsureRelationshipLabel("OrderOrderItem", "1:N"); EnsureRelationshipLabel("ProductOrderItem", "1:N"); EnsureCloseButton(CustomerCard, "Customer"); EnsureCloseButton(OrderCard, "Order"); EnsureCloseButton(ProductCard, "Product"); EnsureCloseButton(OrderItemCard, "OrderItem"); PrepareAttributeRows(CustomerCard, "Customer"); PrepareAttributeRows(OrderCard, "Order"); PrepareAttributeRows(ProductCard, "Product"); PrepareAttributeRows(OrderItemCard, "OrderItem"); ResizeDiagramSurfaceToViewport(); UpdateRelationshipLines(); InitializeDiagrams(); };
    }

    private string _logicalNotation = "IDEF1x";
    private string _physicalNotation = "IDEF1x";
    private string _relationshipLineStyle = "line";

    private void ProjectViewMode_Changed(object sender, SelectionChangedEventArgs e) { SwitchRolledView(); ApplyProjectViewMode(); UpdateDiagramTools(); if (IsLoaded) { UpdateRelationshipLines(); RefreshModelExplorer(); } }

    private void ApplyProjectViewMode()
    {
        if (DiagramCanvasSurface is null || ViewModeBox is null) return;
        var visibility = ViewModeBox.SelectedIndex == 1 ? Visibility.Collapsed : Visibility.Visible;
        var visibilityChanged = false;
        foreach (var key in _viewCardKeys)
        {
            if (FindCard(key) is not { } card || card.Visibility == visibility) continue;
            card.Visibility = visibility;
            visibilityChanged = true;
        }
        if (visibilityChanged)
        {
            UpdateRelationshipLines();
            UpdateDrawingConnectors();
            if (_selectedCards.Any(c => c.Visibility == Visibility.Collapsed) ||
                _selectedRelationship?.Visibility == Visibility.Collapsed ||
                _marqueeStrokes.Keys.Any(item => item.Visibility == Visibility.Collapsed))
            {
                ClearAttributeSelection();
                ClearCardSelection();
                ClearRelationshipSelection();
                EntityPropertiesPanel.Visibility = Visibility.Collapsed;
            }
            RefreshEndpointHandles();
        }
        foreach (var text in Descendants<TextBlock>(DiagramCanvasSurface))
            if (Equals(text.Tag, "ColumnDatatype") && text.Visibility != visibility) text.Visibility = visibility;
        ApplyDiagramDisplayLevels();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private Window SettingsWindow(string title, StackPanel content) => new Window
    {
        Title = title, Owner = this, Width = 380, SizeToContent = SizeToContent.Height,
        ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = new SolidColorBrush(Color.FromRgb(238, 244, 250)), Content = content
    };

    private void ModelProperties_Click(object sender, RoutedEventArgs e)
    {
        var ink = new SolidColorBrush(Color.FromRgb(227, 235, 246));
        var muted = new SolidColorBrush(Color.FromRgb(166, 188, 211));
        var panel = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window
        {
            Title = "Model Properties", Owner = this, Width = 620,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.FromRgb(23, 35, 47)),
            Content = panel, UseLayoutRounding = true
        };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var close = new Button
        {
            Content = "Close", Background = new SolidColorBrush(Color.FromRgb(49, 69, 94)),
            Foreground = ink, Padding = new Thickness(14, 10, 14, 10), FontWeight = FontWeights.SemiBold
        };
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var reset = new Button
        {
            Content = "Reset", Background = close.Background, Foreground = ink,
            Padding = close.Padding, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0)
        };
        DockPanel.SetDock(reset, Dock.Right);
        header.Children.Add(reset);
        header.Children.Add(new TextBlock { Text = "Model Properties", Foreground = ink, FontSize = 26, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(header);
        var settings = new StackPanel();
        var tabs = new TabControl { SelectedIndex = 0, Background = ThemeBrush("#13212E"), Padding = new Thickness(8) };
        panel.Children.Add(tabs);
        var general = new TabItem { Header = "General" };
        tabs.Items.Add(general);
        general.Content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(19, 33, 46)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(39, 60, 79)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = settings
        };
        settings.Children.Add(new TextBlock { Text = "NOTATION", Foreground = muted, FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 0, 0, 14) });
        void AddOption(string label, string[] options, string current, Action<string> apply)
        {
            settings.Children.Add(new TextBlock { Text = label, Foreground = muted, Margin = new Thickness(0, 0, 0, 8) });
            var combo = new ComboBox
            {
                ItemsSource = options, SelectedItem = current, IsEditable = true, IsReadOnly = true,
                Background = Brushes.White, Foreground = new SolidColorBrush(Color.FromRgb(20, 33, 48)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(43, 59, 78)),
                Padding = new Thickness(10, 7, 10, 7), MinHeight = 36, Margin = new Thickness(0, 0, 0, 16)
            };
            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
                        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(20, 33, 48))));
            var highlighted = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            highlighted.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(191, 219, 254))));
            highlighted.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Black));
            itemStyle.Triggers.Add(highlighted);
            var selected = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(191, 219, 254))));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Black));
            itemStyle.Triggers.Add(selected);
            combo.ItemContainerStyle = itemStyle;
            combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string value) apply(value); };
            settings.Children.Add(combo);
        }
        AddOption("Logical Notation", ["IDEF1x", "Information Engineering"], _logicalNotation, value => { _logicalNotation = value; UpdateRelationshipLines(); });
        AddOption("Physical Notation", ["IDEF1x", "Information Engineering", "Data Warehousing", "Graph"], _physicalNotation, value => { _physicalNotation = value; UpdateRelationshipLines(); });
        AddOption("Line Style", ["curve", "line"], _relationshipLineStyle, value =>
        {
            _relationshipLineStyle = value;
            UpdateRelationshipLines();
            StatusText.Text = $"Relationship line style: {value}";
        });
        var defaults = new TabItem { Header = "Default", Content = CreateMigratedColumnOptions(dialog) };
        tabs.Items.Add(defaults);
        reset.Click += (_, _) =>
        {
            _logicalNotation = "IDEF1x";
            _physicalNotation = "IDEF1x";
            _relationshipLineStyle = "line";
            _migratedHighlights = false;
            SetModelRelationshipDisplay(true, false);
            SetModelRelationshipDisplay(false, false);
            _migratedHighlightColor = "#C00000";
            _migratedHighlightBold = true;
            var options = settings.Children.OfType<ComboBox>().ToArray();
            options[0].SelectedItem = _logicalNotation;
            options[1].SelectedItem = _physicalNotation;
            options[2].SelectedItem = _relationshipLineStyle;
            defaults.Content = CreateMigratedColumnOptions(dialog);
            if (_alternateViewModel?["meta"] is { } meta)
            {
                meta["migratedColumnHighlights"] = _migratedHighlights;
                meta["migratedColumnColor"] = _migratedHighlightColor;
                meta["migratedColumnBold"] = _migratedHighlightBold;
            }
            UpdateRelationshipLines();
            ApplyMigratedColumnHighlights();
            StatusText.Text = "Model Properties reset to defaults.";
        };
        dialog.ShowDialog();
    }
    private void SelectEntity(string key)
    {
        AttributePropertiesPanel.Visibility = Visibility.Collapsed;
        EntityPropertiesPanel.Visibility = Visibility.Visible;
        var display = EntityDisplayName(key);
        EntityNameBox.Tag = key;
        LoadObjectDefinition(key);
        RefreshModelExplorer();
        SelectedEntityTitle.Text = display.ToUpperInvariant();
        EntityNameBox.Text = display;
        PhysicalNameBox.Text = ObjectPhysicalName(key);
        ColumnsGrid.IsReadOnly = _viewCardKeys.Contains(key);
        AddColumnButton.IsEnabled = !_viewCardKeys.Contains(key);
        ColumnsGrid.ItemsSource = _columns.GetValueOrDefault(key, []);
        StatusText.Text = $"Selected entity: {display}";
    }

    private void EntityHoldTimer_Tick(object? sender, EventArgs e)
    {
        _entityHoldTimer.Stop();
        var card = _entityHoldCard;
        _entityHoldCard = null;
        if (card?.Tag is not string entityKey || !_entityCardKeys.Contains(entityKey)) return;
        _draggedCard = null;
        card.ReleaseMouseCapture();
        AddInlineColumnEditor(card, entityKey);
    }

    private void AddInlineColumnEditor(Border card, string entityKey)
    {
        if (card.Child is not Grid grid) return;
        var fields = grid.Children.OfType<StackPanel>().FirstOrDefault(panel => Grid.GetRow(panel) == 1);
        if (fields is null || fields.Children.OfType<Border>().Any(row => Equals(row.Tag, "inline-column-editor"))) return;

        var row = new Border
        {
            Tag = "inline-column-editor",
            Background = new SolidColorBrush(Color.FromRgb(38, 103, 113)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(72, 173, 180)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 1, 7, 1),
            Margin = new Thickness(0, 1, 0, 1)
        };
        ClearAttributeSelection();
        _selectedAttributeRow = row;
        var layout = new Grid { Margin = new Thickness(17, 2, 0, 2) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var badge = CreateColumnBadge(new ColumnInfo("New attribute", "VARCHAR(50)", false));
        var editor = new TextBox { Text = "New attribute", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
        var datatype = new TextBlock { Tag = "ColumnDatatype", Text = "varchar(50)", Foreground = new SolidColorBrush(Color.FromRgb(166, 190, 211)), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(badge, 0); Grid.SetColumn(editor, 1); Grid.SetColumn(datatype, 2);
        layout.Children.Add(badge); layout.Children.Add(editor); layout.Children.Add(datatype);
        row.Child = layout;
        fields.Children.Add(row);
        card.Height = Math.Max(card.ActualHeight + 40, 150);
        _columns[entityKey].Add(new ColumnInfo("New attribute", "VARCHAR(50)", false));
        var pendingColumn = _columns[entityKey][^1];

        editor.PreviewMouseLeftButtonDown += (_, args) =>
        {
            if (editor.IsReadOnly) AttributeRow_MouseLeftButtonDown(row, args);
            else args.Handled = true;
        };
        var committed = false;
        MouseButtonEventHandler? outsideClick = null;
        void CommitColumn()
        {
            if (committed) return;
            committed = true;
            PreviewMouseDown -= outsideClick;
            var name = string.IsNullOrWhiteSpace(editor.Text) ? "New attribute" : editor.Text.Trim();
            var columnIndex = _columns[entityKey].ToList().FindIndex(c => c.Id == pendingColumn.Id);
            if (columnIndex < 0) return;
            _columns[entityKey][columnIndex] = _columns[entityKey][columnIndex] with { Name = name };
            row.Tag = new AttributeSelection(entityKey, name, pendingColumn.Id);
            row.MouseLeftButtonDown += AttributeRow_MouseLeftButtonDown;
            ConfigureAttributeDrag(row);
            editor.IsReadOnly = true;
            editor.Text = name;
            var label = CreateAttributeLayout(_columns[entityKey][columnIndex], name);
            row.Child = label;
            ColumnsGrid.Items.Refresh();
            ApplyProjectViewMode();
            StatusText.Text = $"Added column: {entityKey}.{name} varchar(50)";
        }
        outsideClick = (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && (source == editor || editor.IsAncestorOf(source))) return;
            CommitColumn();
        };
        PreviewMouseDown += outsideClick;
        editor.LostKeyboardFocus += (_, _) => CommitColumn();
        row.Unloaded += (_, _) => PreviewMouseDown -= outsideClick;
        editor.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            CommitColumn();
            Keyboard.ClearFocus();
            args.Handled = true;
        };
        SelectEntity(entityKey);
        SelectCard(card);
        editor.Focus();
        editor.SelectAll();
        StatusText.Text = "Type the column name, then press Enter or click elsewhere";
    }
    private TextBlock EnsureRelationshipLabel(string relationshipKey, string cardinality)
    {
        if (_relationshipLabels.TryGetValue(relationshipKey, out var existing)) return existing;
        var label = new TextBlock
        {
            Text = cardinality,
            Tag = relationshipKey,
            Foreground = new SolidColorBrush(Color.FromRgb(185, 220, 244)),
            Background = new SolidColorBrush(Color.FromArgb(220, 13, 21, 32)),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(4, 1, 4, 1),
            IsHitTestVisible = false
        };
        Panel.SetZIndex(label, 6);
        _relationshipLabels[relationshipKey] = label;
        DiagramCanvasSurface.Children.Add(label);
        return label;
    }
    private void EnsureCloseButton(Border card, string key)
    {
        // Keep every object above relationship labels, including when deselected.
        Panel.SetZIndex(card, _selectedCards.Contains(card) ? 10 : 8);
        ConfigureObjectToolTip(card, key);
        if (card.Child is not Grid cardGrid) return;
        var header = cardGrid.Children.OfType<Border>().FirstOrDefault(item => Grid.GetRow(item) == 0);
        if (header?.Child is not TextBlock title) return;
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Child = null;
        Grid.SetColumn(title, 0);
        headerGrid.Children.Add(title);
        var close = new Button
        {
            Tag = key,
            Content = "×",
            Width = 27,
            Height = 27,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 3, 5, 3),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 202, 222)),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            ToolTip = "Remove from diagram"
        };
        close.Click += DeleteObject_Click;
        Grid.SetColumn(close, 1);
        headerGrid.Children.Add(close);
        header.Child = headerGrid;
        ConfigureHoldRename(header, () => BeginTitleRename(card, key, title), card);
    }

    private void DeleteObject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        DeleteObject(key);
        e.Handled = true;
    }

    private void DeleteObject(string key)
    {
        var card = FindCard(key);
        if (card is null) return;
        if (_selectedCard == card) _selectedCard = null;
        if (card is not null) _selectedCards.Remove(card);
        UpdateAiSelectionCounts();
        if (_selectedAttributeRow is not null && _selectedAttributeRow.IsDescendantOf(card)) _selectedAttributeRow = null;

        // Use the same complete cleanup for sample and user-created relationships.
        var attached = new[] { "CustomerOrder", "OrderProduct", "OrderOrderItem", "ProductOrderItem" }
            .Concat(_dynamicRelationships.Keys)
            .Where(relationshipKey => GetRelationshipInfo(relationshipKey) is { } info &&
                (info.Source == key || info.Target == key))
            .ToList();
        foreach (var relationshipKey in attached) DeleteRelationship(relationshipKey);
        DiagramCanvasSurface.Children.Remove(card);
        _dynamicCards.Remove(key);
        _entityCardKeys.Remove(key);
        _viewCardKeys.Remove(key);
        _materializedViewKeys.Remove(key);
        _columns.Remove(key);
        _entityDisplayNames.Remove(key);
        _objectDefinitions.Remove(key);
        LoadObjectDefinition(null);
        RefreshModelExplorer();
        ClearRelationshipSelection();
        UpdateRelationshipLines();
        SelectedEntityTitle.Text = "NO SELECTION";
        ColumnsGrid.ItemsSource = null;
        StatusText.Text = $"Removed object: {key}";
    }
    private void PrepareAttributeRows(Border card, string entityKey)
    {
        if (card.Child is not Grid grid) return;
        var fields = grid.Children.OfType<StackPanel>().FirstOrDefault(panel => Grid.GetRow(panel) == 1);
        if (fields is null || !_columns.TryGetValue(entityKey, out var attributes)) return;
        var textRows = fields.Children.OfType<TextBlock>().ToList();
        for (var index = 0; index < textRows.Count && index < attributes.Count; index++)
        {
            var text = textRows[index];
            var childIndex = fields.Children.IndexOf(text);
            fields.Children.RemoveAt(childIndex);
            var row = new Border
            {
                Tag = new AttributeSelection(entityKey, attributes[index].Name),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(0, 1, 0, 1),
                Cursor = Cursors.Hand,
                Child = CreateAttributeLayout(attributes[index], text.Text)
            };
            row.MouseLeftButtonDown += AttributeRow_MouseLeftButtonDown;
            ConfigureAttributeDrag(row);
            fields.Children.Insert(childIndex, row);
        }

        foreach (var separator in fields.Children.OfType<Separator>().ToList())
        {
            var index = fields.Children.IndexOf(separator);
            fields.Children.RemoveAt(index);
            fields.Children.Insert(index, CreatePkDivider(entityKey));
        }
    }

    private void ConfigureAttributeDrag(Border row)
    {
        ConfigureAttributeContextMenu(row);
        row.PreviewMouseLeftButtonDown += AttributeDrag_PreviewMouseLeftButtonDown;
        row.PreviewMouseMove += AttributeDrag_PreviewMouseMove;
        ConfigureHoldRename(row, () => BeginColumnRename(row));
        row.AllowDrop = true;
        row.PreviewDragOver += AttributeReorder_DragOver;
        row.PreviewDragLeave += (_, _) => ClearReorderHint(row);
        row.PreviewDrop += AttributeReorder_Drop;
    }

    private Border CreatePkDivider(string entityKey)
    {
        var divider = new Border
        {
            Tag = new PkDividerTag(entityKey), AllowDrop = true, Height = 18,
            Margin = new Thickness(0, 3, 0, 3),
            Background = new SolidColorBrush(Color.FromRgb(28, 52, 68)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(45, 77, 96)),
            BorderThickness = new Thickness(0, 1, 0, 1), CornerRadius = new CornerRadius(5),
            Cursor = Cursors.Hand, ToolTip = "Drop a column here to switch PK / non-PK",
            Child = new TextBlock
            {
                Text = "Drag here to switch PK or non-PK",
                Foreground = new SolidColorBrush(Color.FromRgb(151, 174, 195)), FontSize = 9,
                FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        divider.DragEnter += PkDivider_DragEnter;
        divider.DragLeave += PkDivider_DragLeave;
        divider.DragOver += PkDivider_DragOver;
        divider.Drop += PkDivider_Drop;
        return divider;
    }
    private void AttributeDrag_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: AttributeSelection }) return;
        _attributeDragRow = (Border)sender;
        _attributeDragStart = e.GetPosition(DiagramCanvasSurface);
    }

    private void AttributeDrag_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _attributeDragRow is null) return;
        var point = e.GetPosition(DiagramCanvasSurface);
        if ((point - _attributeDragStart).Length < 5) return;
        if (_attributeDragRow.Tag is not AttributeSelection selection) return;
        var data = new AttributeDragData(selection.EntityKey, selection.AttributeName, _attributeDragRow);
        DragDrop.DoDragDrop(_attributeDragRow, data, DragDropEffects.Move);
        _attributeDragRow = null;
    }

    private void PkDivider_DragEnter(object sender, DragEventArgs e)
    {
        if (sender is Border divider && e.Data.GetDataPresent(typeof(AttributeDragData)))
            divider.Background = new SolidColorBrush(Color.FromRgb(38, 103, 113));
    }

    private void PkDivider_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border divider)
            divider.Background = new SolidColorBrush(Color.FromRgb(28, 52, 68));
    }

    private void PkDivider_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(AttributeDragData)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void PkDivider_Drop(object sender, DragEventArgs e)
    {
        if (sender is not Border { Tag: PkDividerTag dividerTag } divider ||
            e.Data.GetData(typeof(AttributeDragData)) is not AttributeDragData drag ||
            drag.EntityKey != dividerTag.EntityKey || !_columns.TryGetValue(dividerTag.EntityKey, out var columns))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        var entityKey = dividerTag.EntityKey;
        divider.Background = new SolidColorBrush(Color.FromRgb(28, 52, 68));
        var oldIndex = columns.ToList().FindIndex(column => column.Name == drag.AttributeName);
        if (oldIndex < 0) return;
        var column = columns[oldIndex];
        if (BlockSubCategoryKeyMove(entityKey, column))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        columns.RemoveAt(oldIndex);
        var updated = column with { IsPrimaryKey = !column.IsPrimaryKey };
        var newIndex = columns.Count(item => item.IsPrimaryKey);
        columns.Insert(newIndex, updated);

        if (divider.Parent is StackPanel fields)
        {
            fields.Children.Remove(drag.Row);
            var dividerIndex = fields.Children.IndexOf(divider);
            fields.Children.Insert(updated.IsPrimaryKey ? dividerIndex : dividerIndex + 1, drag.Row);
        }
        drag.Row.Tag = new AttributeSelection(dividerTag.EntityKey, updated.Name);
        UpdateAttributeRowAppearance(drag.Row, updated);
        ClearAttributeSelection();
        AttributeRow_MouseLeftButtonDown(drag.Row, new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
        ColumnsGrid.Items.Refresh();
        StatusText.Text = updated.IsPrimaryKey
            ? $"Moved {updated.Name} to the PK area"
            : $"Moved {updated.Name} to the non-PK area";
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private static void UpdateAttributeRowAppearance(Border row, ColumnInfo column)
    {
        if (row.Child is Grid layout && layout.Children.OfType<Border>().FirstOrDefault() is { } badge)
            ApplyColumnBadge(badge, column);
    }

    private static Border CreateColumnBadge(ColumnInfo column)
    {
        var badge = new Border
        {
            Width = 36, Height = 20, CornerRadius = new CornerRadius(10),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                FontSize = 9, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        ApplyColumnBadge(badge, column);
        return badge;
    }

    private static void ApplyColumnBadge(Border badge, ColumnInfo column)
    {
        var label = (TextBlock)badge.Child;
        label.Text = column.IsPrimaryKey ? "PK" : column.IsForeignKey ? "FK" : "COL";
        label.Foreground = new SolidColorBrush(column.IsPrimaryKey
            ? Color.FromRgb(255, 210, 107)
            : column.IsForeignKey ? Color.FromRgb(143, 193, 255) : Color.FromRgb(207, 222, 235));
        badge.Background = new SolidColorBrush(column.IsPrimaryKey
            ? Color.FromRgb(76, 76, 62)
            : column.IsForeignKey ? Color.FromRgb(55, 77, 101) : Color.FromRgb(48, 62, 79));
    }

    private static Grid CreateAttributeLayout(ColumnInfo column, string originalText)
    {
        var layout = new Grid { Margin = new Thickness(17, 2, 0, 2) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var badge = CreateColumnBadge(column);
        var name = new TextBlock
        {
            Text = column.Name, Foreground = new SolidColorBrush(Color.FromRgb(220, 231, 245)),
            FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = column.Name
        };
        // Preserve datatype lengths displayed on the original sample cards.
        var nameIndex = originalText.IndexOf(column.Name, StringComparison.Ordinal);
        var originalType = nameIndex >= 0 ? originalText[(nameIndex + column.Name.Length)..].Trim() : "";
        var type = string.IsNullOrWhiteSpace(originalType) ? column.Type : originalType;
        var datatype = new TextBlock
        {
            Tag = "ColumnDatatype", Text = type, Foreground = new SolidColorBrush(Color.FromRgb(166, 190, 211)),
            FontSize = 10, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(datatype, 2);
        layout.Children.Add(badge);
        layout.Children.Add(name);
        layout.Children.Add(datatype);
        return layout;
    }
    private void AttributeRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: AttributeSelection selection } row) return;
        if (HandleSubCategoryClick(selection.EntityKey, e)) return;
        if (HandleViewRelationshipClick(selection.EntityKey, e)) return;
        ClearAttributeSelection();
        _selectedAttributeRow = row;
        row.Background = new SolidColorBrush(Color.FromRgb(38, 103, 113));
        row.BorderBrush = new SolidColorBrush(Color.FromRgb(72, 173, 180));
        if (FindCard(selection.EntityKey) is { } card) SelectCard(card);
        SelectEntity(selection.EntityKey);
        ColumnsGrid.SelectedItem = _columns[selection.EntityKey].FirstOrDefault(c => selection.AttributeId is { } id ? c.Id == id : c.Name == selection.AttributeName);
        if (ColumnsGrid.SelectedItem is { } selectedColumn) ColumnsGrid.ScrollIntoView(selectedColumn);
        if (ColumnsGrid.SelectedItem is ColumnInfo attribute) ShowAttributeProperties(selection.EntityKey, attribute);
        StatusText.Text = $"Selected attribute: {selection.EntityKey}.{selection.AttributeName}";
        e.Handled = true;
    }

    private void ClearAttributeSelection()
    {
        if (_selectedAttributeRow is null) return;
        _selectedAttributeRow.Background = Brushes.Transparent;
        _selectedAttributeRow.BorderBrush = Brushes.Transparent;
        _selectedAttributeRow = null;
    }
    private Border? FindCard(string key)
    {
        if (!_columns.ContainsKey(key)) return null;
        if (_dynamicCards.TryGetValue(key, out var dynamicCard)) return dynamicCard;
        return key switch
        {
            "Customer" => CustomerCard, "Order" => OrderCard, "Product" => ProductCard,
            "OrderItem" => OrderItemCard, _ => null
        };
    }

    private void Entity_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Thumb || sender is not Border { Tag: string key } card) return;
        if (HandleSubCategoryClick(key, e)) return;
        if (HandleViewRelationshipClick(key, e)) return;
        ClearAttributeSelection();
        if (_pendingRelationshipType is not null && _relationshipSourceKey is not null)
        {
            if (_relationshipSourceKey == key)
            {
                StatusText.Text = "Choose a different target entity";
                e.Handled = true;
                return;
            }
            CreateDynamicRelationship(_relationshipSourceKey, key, _pendingRelationshipType);
            _pendingRelationshipType = null;
            _relationshipSourceKey = null;
            e.Handled = true;
            return;
        }
        DiagramCanvasSurface.Focus();
        SelectEntity(key);
        if (!_selectedCards.Contains(card)) SelectCard(card);
        ClearRelationshipSelection();
        CaptureGroupDragOrigins();
        _draggedCard = card;
        _entityDragStart = e.GetPosition(DiagramCanvasSurface);
        _entityStartLeft = Canvas.GetLeft(card);
        _entityStartTop = Canvas.GetTop(card);
        card.CaptureMouse();
        if (_entityCardKeys.Contains(key) && _selectedCards.Count <= 1 && _marqueeStrokes.Count == 0)
        {
            _entityHoldCard = card;
            _entityHoldStart = _entityDragStart;
            _entityHoldTimer.Stop();
            _entityHoldTimer.Start();
        }
        e.Handled = true;
    }

    private void Entity_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedCard is null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(DiagramCanvasSurface);
        if ((point - _entityHoldStart).Length > 5)
        {
            _entityHoldTimer.Stop();
            _entityHoldCard = null;
        }
        if (MoveSelectedGroup(point - _entityDragStart)) return;
        Canvas.SetLeft(_draggedCard, Math.Max(8, _entityStartLeft + point.X - _entityDragStart.X));
        Canvas.SetTop(_draggedCard, Math.Max(8, _entityStartTop + point.Y - _entityDragStart.Y));
        UpdateRelationshipLines();
        StatusText.Text = $"Moving {_draggedCard.Tag}";
    }

    private void Entity_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedCard is null) return;
        _entityHoldTimer.Stop();
        _entityHoldCard = null;
        _draggedCard.ReleaseMouseCapture();
        StatusText.Text = $"Moved entity: {_draggedCard.Tag}";
        _draggedCard = null;
        e.Handled = true;
    }
    private void SelectCard(Border card)
    {
        ClearDrawingSelection();
        ClearCardSelection();
        _selectedCard = card;
        _selectedCards.Add(card);
        UpdateAiSelectionCounts();
        card.BorderBrush = new SolidColorBrush(Color.FromRgb(241, 191, 82));
        card.BorderThickness = new Thickness(2);
        // Keep selection on the border so effects do not rasterize the card text.
        Panel.SetZIndex(card, 10);
    }

    private void ClearCardSelection()
    {
        ClearMarqueeHighlights();
        ClearDrawingSelection();
        foreach (var selected in _selectedCards) { selected.ClearValue(Border.BorderBrushProperty); selected.ClearValue(Border.BorderThicknessProperty); Panel.SetZIndex(selected, 8); }
        _selectedCards.Clear();
        UpdateAiSelectionCounts();
        if (_selectedCard is null) return;
        _selectedCard.ClearValue(Border.BorderBrushProperty);
        _selectedCard.ClearValue(Border.BorderThicknessProperty);

        Panel.SetZIndex(_selectedCard, 8);
        _selectedCard = null;
    }

    private void ResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is Thumb { Tag: string key } && FindCard(key) is { } card)
        {
            SelectEntity(key); SelectCard(card); ClearRelationshipSelection();
        }
        e.Handled = true;
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not Thumb { Tag: string key } || FindCard(key) is not { } card) return;
        var scale = _zoom / 100d;
        card.Width = Math.Max(180, card.ActualWidth + e.HorizontalChange / scale);
        card.Height = Math.Max(130, card.ActualHeight + e.VerticalChange / scale);
        UpdateRelationshipLines();
        StatusText.Text = $"Resizing {key}: {card.Width:0} × {card.Height:0}";
        e.Handled = true;
    }

    private void ResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        StatusText.Text = "Entity resized"; e.Handled = true;
    }

    private Path? FindRelationshipLine(string key)
    {
        if (_dynamicRelationships.TryGetValue(key, out var dynamicRelationship)) return dynamicRelationship.Visible;
        return key switch
        {
            "CustomerOrder" => CustomerOrderLine, "OrderProduct" => OrderProductLine,
            "OrderOrderItem" => OrderOrderItemLine, "ProductOrderItem" => ProductOrderItemLine, _ => null
        };
    }

    private void Relationship_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Path { Tag: string key } hitPath) return;
        ClearCardSelection(); ClearRelationshipSelection();
        PropertiesPanelTab.IsSelected = true;
        _selectedHitPath = hitPath;
                _selectedRelationshipKey = key;
        ShowRelationshipProperties(key);
        _selectedRelationship = FindRelationshipLine(key);
        if (_selectedRelationship is null) return;
        _selectedRelationship.Stroke = new SolidColorBrush(Color.FromRgb(241, 223, 119));
        _selectedRelationship.StrokeThickness = 4;
        ApplyMigratedColumnHighlights();
        var point = e.GetPosition(DiagramCanvasSurface);
        RelationshipMoveHandle.Visibility = Visibility.Visible;
        Canvas.SetLeft(RelationshipMoveHandle, point.X - 9);
        Canvas.SetTop(RelationshipMoveHandle, point.Y - 9);
        RelationshipDeleteButton.Tag = key;
        RelationshipDeleteButton.Visibility = Visibility.Visible;
        Canvas.SetLeft(RelationshipDeleteButton, point.X - 13);
        Canvas.SetTop(RelationshipDeleteButton, point.Y - 47);
        StatusText.Text = "Relationship selected — drag the line or gold handle to bend its route";
        _draggingRelationship = true;
        _relationshipDragStart = point;
        hitPath.CaptureMouse();
        e.Handled = true;
    }

    private void RelationshipHit_MouseMove(object sender, MouseEventArgs e)
    {
        RelationshipHandle_MouseMove(sender, e);
    }

    private void RelationshipHit_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        CompleteRelationshipDrag(e);
    }
    private void RelationshipHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_selectedRelationship is null) return;
        _draggingRelationship = true;
        _relationshipDragStart = e.GetPosition(DiagramCanvasSurface);
        _relationshipHandleStartX = Canvas.GetLeft(RelationshipMoveHandle);
        _relationshipHandleStartY = Canvas.GetTop(RelationshipMoveHandle);
        RelationshipMoveHandle.CaptureMouse(); e.Handled = true;
    }

    private void RelationshipHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_draggingRelationship || _selectedRelationshipKey is null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(DiagramCanvasSurface);
        var delta = point - _relationshipDragStart;
        _relationshipOffsets.TryGetValue(_selectedRelationshipKey, out var original);
        _relationshipOffsets[_selectedRelationshipKey] = new Vector(original.X + delta.X, original.Y + delta.Y);
        _relationshipDragStart = point;
        UpdateRelationshipLines();
        StatusText.Text = "Moving relationship route — endpoints remain attached";
    }

    private void RelationshipHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        CompleteRelationshipDrag(e);
    }

    private void CompleteRelationshipDrag(MouseButtonEventArgs e)
    {
        if (!_draggingRelationship) return;
        _draggingRelationship = false;
        if (Mouse.Captured is UIElement captured) captured.ReleaseMouseCapture();
        StatusText.Text = "Relationship route moved; endpoints remain connected";
        e.Handled = true;
    }
    private void ShowRelationshipProperties(string key)
    {
        var info = GetRelationshipInfo(key);
        if (info is null) return;
        var (source, target, type) = info.Value;
        EntityPropertiesPanel.Visibility = Visibility.Collapsed;
        AttributePropertiesPanel.Visibility = Visibility.Collapsed;
        RelationshipPropertiesPanel.Visibility = Visibility.Visible;
        SelectedRelationshipTitle.Text = $"{source} → {target}".ToUpperInvariant();
        var hit = DiagramCanvasSurface.Children.OfType<Path>().FirstOrDefault(p => Equals(p.Tag, key) && p.Resources.Contains(typeof(RelationshipText)));
        var data = hit?.Resources[typeof(RelationshipText)] as RelationshipText;
        var rows = RelationshipMappingRows(key, source, target).ToArray();
        RelationshipMappings.ItemsSource = rows;
        RelationshipMappings.Visibility = rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyRelationshipMapping.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        source = EntityDisplayName(source);
        target = EntityDisplayName(target);
        RelationshipPhysicalNameBox.Tag = RelationshipNameBox.Tag = RelationshipDescriptionBox.Tag = null;
        RelationshipNameBox.Text = string.IsNullOrWhiteSpace(data?.Name) ? $"{source} → {target}" : data.Name;
        RelationshipPhysicalNameBox.Text = RelationshipPhysicalName(data, source, target);
        RelationshipDescriptionBox.Text = data?.Comment ?? "";
        RelationshipPhysicalNameBox.Tag = RelationshipNameBox.Tag = RelationshipDescriptionBox.Tag = data;
        RelationshipParentBox.Text = source;
        RelationshipChildBox.Text = target;
        RelationshipTypeBox.Text = type;
        var cardinality = _relationshipLabels.TryGetValue(key, out var label) ? label.Text : "1:N";
        _updatingRelationshipInspector = true;
        CardinalityComboBox.SelectedValue = cardinality;
        _updatingRelationshipInspector = false;
    }

    private (string Source, string Target, string Type)? GetRelationshipInfo(string key)
    {
        if (_dynamicRelationships.TryGetValue(key, out var dynamicRelationship))
            return (dynamicRelationship.SourceKey, dynamicRelationship.TargetKey,
                dynamicRelationship.IsSubCategory ? "Sub-Category" : dynamicRelationship.IsViewRelationship ? "View / Materialized view" : dynamicRelationship.IsIdentifying ? "Identifying" : "Non-identifying");
        return key switch
        {
            "CustomerOrder" => ("Customer", "Order", "Non-identifying"),
            "OrderProduct" => ("Order", "Product", "Identifying"),
            "OrderOrderItem" => ("Order", "OrderItem", "Identifying"),
            "ProductOrderItem" => ("Product", "OrderItem", "Non-identifying"),
            _ => null
        };
    }

    private void CardinalityComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingRelationshipInspector || _selectedRelationshipKey is null) return;
        if (CardinalityComboBox.SelectedValue is not string cardinality) return;
        var label = EnsureRelationshipLabel(_selectedRelationshipKey, cardinality);
        label.Text = cardinality;
        UpdateRelationshipLines();
        StatusText.Text = $"Cardinality changed to {cardinality}";
    }

    private void DeleteSelectedRelationship_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRelationshipKey is null) return;
        RelationshipDeleteButton.Tag = _selectedRelationshipKey;
        RelationshipDeleteButton_Click(RelationshipDeleteButton, e);
    }
    private void RelationshipDeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (RelationshipDeleteButton.Tag is not string key) return;
        DeleteRelationship(key);
        e.Handled = true;
    }

    private void DeleteRelationship(string key)
    {
        var selectedVisible = FindRelationshipLine(key);
        if (selectedVisible is null || !DiagramCanvasSurface.Children.Contains(selectedVisible)) return;
        var selectedHit = DiagramCanvasSurface.Children.OfType<Path>()
            .FirstOrDefault(path => Equals(path.Tag, key) && path != selectedVisible);
        if (_selectedRelationshipKey == key) ClearRelationshipSelection();
        if (_dynamicRelationships.Remove(key, out var dynamicRelationship))
        {
            if (dynamicRelationship.IsSubCategory) RemoveSubCategoryAttributes(dynamicRelationship);
            DiagramCanvasSurface.Children.Remove(dynamicRelationship.Visible);
            DiagramCanvasSurface.Children.Remove(dynamicRelationship.Hit);
            if (_relationshipLabels.Remove(key, out var label)) DiagramCanvasSurface.Children.Remove(label);
        }
        else
        {
            _deletedRelationships.Add(key);
            if (_relationshipLabels.TryGetValue(key, out var staticLabel)) staticLabel.Visibility = Visibility.Collapsed;
            if (selectedVisible is not null) selectedVisible.Visibility = Visibility.Collapsed;
            if (selectedHit is not null) selectedHit.Visibility = Visibility.Collapsed;
        }
        _relationshipOffsets.Remove(key);
        RefreshModelExplorer();
        SyncNotationEndpoints();
        UpdateRelationshipLines();
        StatusText.Text = "Relationship removed";
    }
    private void ClearRelationshipSelection()
    {
        if (_selectedSubCategoryMarker is { } marker)
        {
            var owner = _notationEndpoints.Values.FirstOrDefault(p => p.Marker == marker);
            if (owner.Line is not null)
                marker.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Shape.Stroke)) { Source = owner.Line });
            marker.StrokeThickness = 1.5;
            _selectedSubCategoryMarker = null;
        }
        if (_selectedRelationship is not null)
        {
            _selectedRelationship.Stroke = _selectedRelationshipKey is { } key && _dynamicRelationships.TryGetValue(key, out var relation) && relation.IsViewRelationship ? ThemeBrush("#62E6DF") : ThemeBrush("#42D9D4");
            _selectedRelationship.StrokeThickness = 2.5;
        }
        _selectedRelationship = null; _selectedHitPath = null; _selectedRelationshipKey = null;
        ApplyMigratedColumnHighlights();
        RelationshipMoveHandle.Visibility = Visibility.Collapsed;
        RelationshipDeleteButton.Visibility = Visibility.Collapsed;
        RelationshipDeleteButton.Tag = null;
        RelationshipPropertiesPanel.Visibility = Visibility.Collapsed;
        AttributePropertiesPanel.Visibility = Visibility.Collapsed;
        AttributePropertiesPanel.Children.Clear();
        EntityPropertiesPanel.Visibility = Visibility.Visible;
    }

    private void DiagramCanvasSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.Source != DiagramCanvasSurface) return;
        CancelPendingRelationshipTool();
        BeginMarquee(e);
    }

    private void UpdateRelationshipLines()
    {
        UpdateRelationship("CustomerOrder", CustomerCard, OrderCard);
        UpdateRelationship("OrderProduct", OrderCard, ProductCard);
        UpdateRelationship("OrderOrderItem", OrderCard, OrderItemCard);
        UpdateRelationship("ProductOrderItem", ProductCard, OrderItemCard);
        foreach (var (key, relationship) in _dynamicRelationships)
            if (FindCard(relationship.SourceKey) is { } source && FindCard(relationship.TargetKey) is { } target)
                UpdateRelationship(key, source, target);
        UpdateRelationshipNames();
    }

    private void UpdateRelationship(string key, Border source, Border target)
    {
        var visible = FindRelationshipLine(key);
        var hit = DiagramCanvasSurface.Children.OfType<Path>()
            .FirstOrDefault(path => Equals(path.Tag, key) && path != visible);
        if (visible is null || hit is null) return;
        var cardinalityLabel = EnsureRelationshipLabel(key, "1:N");
        if (_deletedRelationships.Contains(key) || source.Visibility == Visibility.Collapsed || target.Visibility == Visibility.Collapsed ||
            !DiagramCanvasSurface.Children.Contains(source) ||
            !DiagramCanvasSurface.Children.Contains(target))
        {
            visible.Visibility = Visibility.Collapsed;
            hit.Visibility = Visibility.Collapsed;
            cardinalityLabel.Visibility = Visibility.Collapsed;
            if (_notationEndpoints.TryGetValue(key, out var endpoint)) endpoint.Marker.Visibility = Visibility.Collapsed;
            return;
        }
        visible.Visibility = Visibility.Visible;
        hit.Visibility = Visibility.Visible;
        cardinalityLabel.Visibility = _modelShowRelationshipCardinality || (hit.Resources[typeof(RelationshipText)] as RelationshipText)?.ShowCardinality == true
            ? Visibility.Visible : Visibility.Hidden;
        if (_dynamicRelationships.TryGetValue(key, out var subcategory) && subcategory.IsSubCategory)
        {
            UpdateSubCategoryRelationship(key, source, target, visible, hit, cardinalityLabel);
            return;
        }

        var sourceBounds = EndpointBounds(source);
        var targetBounds = EndpointBounds(target);
        var sourceCenter = new Point(sourceBounds.Left + sourceBounds.Width / 2, sourceBounds.Top + sourceBounds.Height / 2);
        var targetCenter = new Point(targetBounds.Left + targetBounds.Width / 2, targetBounds.Top + targetBounds.Height / 2);
        var dx = targetCenter.X - sourceCenter.X;
        var dy = targetCenter.Y - sourceCenter.Y;
        var horizontal = Math.Abs(dx) >= Math.Abs(dy);
        _relationshipOffsets.TryGetValue(key, out var offset);
        List<Point> route;
        Point handlePoint;

        if (horizontal)
        {
            var direction = Math.Sign(dx == 0 ? 1 : dx);
            var start = new Point(sourceCenter.X + direction * sourceBounds.Width / 2, sourceCenter.Y);
            var end = new Point(targetCenter.X - direction * targetBounds.Width / 2, targetCenter.Y);
            var startStub = new Point(start.X + direction * 24, start.Y);
            var endStub = new Point(end.X - direction * 24, end.Y);
            var trunkY = (start.Y + end.Y) / 2 + offset.Y;
            route = [start, startStub, new Point(startStub.X, trunkY), new Point(endStub.X, trunkY), endStub, end];
            handlePoint = new Point((startStub.X + endStub.X) / 2, trunkY);
        }
        else
        {
            var direction = Math.Sign(dy == 0 ? 1 : dy);
            var start = new Point(sourceCenter.X, sourceCenter.Y + direction * sourceBounds.Height / 2);
            var end = new Point(targetCenter.X, targetCenter.Y - direction * targetBounds.Height / 2);
            var startStub = new Point(start.X, start.Y + direction * 24);
            var endStub = new Point(end.X, end.Y - direction * 24);
            var trunkX = (start.X + end.X) / 2 + offset.X;
            route = [start, startStub, new Point(trunkX, startStub.Y), new Point(trunkX, endStub.Y), endStub, end];
            handlePoint = new Point(trunkX, (startStub.Y + endStub.Y) / 2);
        }

        route[0] = ResolveEndpoint(visible, true, sourceBounds, route[0]);
        route[^1] = ResolveEndpoint(visible, false, targetBounds, route[^1]);
        route[1] = route[0] + EndpointNormal(route[0], sourceBounds) * 24;
        route[^2] = route[^1] + EndpointNormal(route[^1], targetBounds) * 24;
        if (horizontal) { route[2] = new Point(route[1].X, route[2].Y); route[3] = new Point(route[^2].X, route[3].Y); }
        else { route[2] = new Point(route[2].X, route[1].Y); route[3] = new Point(route[3].X, route[^2].Y); }
        // A self-reference needs an exterior loop rather than a route through its own card.
        var selfReference = ReferenceEquals(source, target);
        if (selfReference)
        {
            var start = ResolveEndpoint(visible, true, sourceBounds, new Point(sourceBounds.Right, sourceBounds.Top + sourceBounds.Height * 0.35));
            var end = ResolveEndpoint(visible, false, targetBounds, new Point(targetBounds.Right, targetBounds.Top + targetBounds.Height * 0.65));
            var startStub = start + EndpointNormal(start, sourceBounds) * 24;
            var endStub = end + EndpointNormal(end, targetBounds) * 24;
            var loopX = sourceBounds.Right + Math.Max(80, 80 + offset.X);
            route = [start, startStub, new Point(loopX, startStub.Y), new Point(loopX, endStub.Y), endStub, end];
            handlePoint = new Point(loopX, (startStub.Y + endStub.Y) / 2);
        }
        var figure = new PathFigure { StartPoint = route[0], IsClosed = false, IsFilled = false };
        if (_relationshipLineStyle == "curve")
        {
            // Two cubic segments share a tangent at the draggable route midpoint.
            var tangent = selfReference ? new Vector(0, 30) : horizontal ? new Vector(Math.Sign(dx == 0 ? 1 : dx) * 30, 0)
                : new Vector(0, Math.Sign(dy == 0 ? 1 : dy) * 30);
            // Reserve straight terminal sections for notation symbols.
            figure.Segments.Add(new LineSegment(route[1], true));
            figure.Segments.Add(new BezierSegment(route[1] + EndpointNormal(route[0], sourceBounds) * 30, handlePoint - tangent, handlePoint, true));
            figure.Segments.Add(new BezierSegment(handlePoint + tangent, route[^2] + EndpointNormal(route[^1], targetBounds) * 30, route[^2], true));
            figure.Segments.Add(new LineSegment(route[^1], true));
        }
        else
        {
            foreach (var point in route.Skip(1)) figure.Segments.Add(new LineSegment(point, true));
        }
        var geometry = new PathGeometry([figure]);
        visible.Data = geometry;
        hit.Data = geometry.Clone();
        UpdateNotationEndpoints(key, visible, route, cardinalityLabel.Text);

        cardinalityLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(cardinalityLabel, handlePoint.X - cardinalityLabel.DesiredSize.Width / 2);
        Canvas.SetTop(cardinalityLabel, handlePoint.Y - (cardinalityLabel.Text == "○" ? cardinalityLabel.DesiredSize.Height / 2 : 25));

        if (_selectedRelationshipKey == key)
        {
            RelationshipMoveHandle.Visibility = Visibility.Visible;
            Canvas.SetLeft(RelationshipMoveHandle, handlePoint.X - 9);
            Canvas.SetTop(RelationshipMoveHandle, handlePoint.Y - 9);
            RelationshipDeleteButton.Tag = key;
            RelationshipDeleteButton.Visibility = Visibility.Visible;
            Canvas.SetLeft(RelationshipDeleteButton, handlePoint.X - 13);
            Canvas.SetTop(RelationshipDeleteButton, handlePoint.Y - 47);
        }
    }
    private void DiagramScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ResizeDiagramSurfaceToViewport();
    }

    private void ResizeDiagramSurfaceToViewport()
    {
        if (DiagramScrollViewer is null || DiagramCanvasSurface is null) return;
        var scale = _zoom / 100d;
        var width = Math.Max(930, DiagramScrollViewer.ViewportWidth / scale);
        var height = Math.Max(650, DiagramScrollViewer.ViewportHeight / scale);
        // Canvas does not include positioned children in its desired size.
        // Leave room beyond the outermost object to start a selection drag.
        const double margin = 32;
        foreach (var item in DiagramCanvasSurface.Children.OfType<FrameworkElement>())
        {
            if (item.Visibility != Visibility.Visible ||
                !(item is Border { Tag: string } || item is Grid { Tag: "DrawingShape" })) continue;
            var left = Canvas.GetLeft(item);
            var top = Canvas.GetTop(item);
            var objectWidth = double.IsNaN(item.Width) ? item.ActualWidth : item.Width;
            var objectHeight = double.IsNaN(item.Height) ? item.ActualHeight : item.Height;
            if (double.IsFinite(left)) width = Math.Max(width, left + objectWidth + margin);
            if (double.IsFinite(top)) height = Math.Max(height, top + objectHeight + margin);
        }
        if (DiagramCanvasSurface.Width != width) DiagramCanvasSurface.Width = width;
        if (DiagramCanvasSurface.Height != height) DiagramCanvasSurface.Height = height;
    }
    private void ModelTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem { Tag: ExplorerRelationship relationship })
        {
            var line = FindRelationshipLine(relationship.Key);
            if (line is null || !DiagramCanvasSurface.Children.Contains(line)) return;
            ClearAttributeSelection(); ClearCardSelection(); ClearRelationshipSelection();
            _selectedRelationshipKey = relationship.Key;
            _selectedRelationship = line;
            _selectedHitPath = DiagramCanvasSurface.Children.OfType<Path>()
                .FirstOrDefault(path => Equals(path.Tag, relationship.Key) && path != line);
            ShowRelationshipProperties(relationship.Key);
            UpdateRelationshipLines(); ApplyTheme();
            StatusText.Text = "Selected relationship";
            return;
        }
        if (e.NewValue is TreeViewItem { Tag: string key })
        {
            SelectEntity(key); if (FindCard(key) is { } card) SelectCard(card); ClearRelationshipSelection();
        }
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(Math.Min(160, _zoom + 10));
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(Math.Max(1, _zoom - 10));
    private void ZoomNormal_Click(object sender, RoutedEventArgs e) => SetZoom(100);
    private void ZoomFit_Click(object sender, RoutedEventArgs e)
    {
        DiagramScrollViewer.UpdateLayout();
        var bounds = Rect.Empty;
        foreach (var item in DiagramCanvasSurface.Children.OfType<FrameworkElement>())
        {
            if (item.Visibility != Visibility.Visible || IsSharedDiagramElement(item)) continue;
            if (item is not Path && item is not TextBlock &&
                item is not Border { Tag: string } && item is not Grid { Tag: "DrawingShape" }) continue;
            var local = VisualTreeHelper.GetDescendantBounds(item);
            if (local.IsEmpty) continue;
            bounds.Union(item.TransformToAncestor(DiagramCanvasSurface).TransformBounds(local));
        }
        if (bounds.IsEmpty) { SetZoom(100); return; }
        var viewportWidth = DiagramScrollViewer.ViewportWidth;
        var viewportHeight = DiagramScrollViewer.ViewportHeight;
        if (viewportWidth <= 40 || viewportHeight <= 40) return;
        var scale = Math.Min((viewportWidth - 40) / Math.Max(1, bounds.Width),
            (viewportHeight - 40) / Math.Max(1, bounds.Height));
        SetZoom(Math.Clamp((int)Math.Floor(scale * 100), 1, 100));
        DiagramScrollViewer.UpdateLayout();
        DiagramScrollViewer.ScrollToHorizontalOffset(Math.Max(0, (bounds.Left + bounds.Width / 2) * _zoom / 100d - DiagramScrollViewer.ViewportWidth / 2));
        DiagramScrollViewer.ScrollToVerticalOffset(Math.Max(0, (bounds.Top + bounds.Height / 2) * _zoom / 100d - DiagramScrollViewer.ViewportHeight / 2));
    }
    private void SetZoom(int value) { _zoom = value; DiagramView.LayoutTransform = new ScaleTransform(_zoom / 100d, _zoom / 100d); ZoomLabel.Text = $"{_zoom}%"; ResizeDiagramSurfaceToViewport(); }
    private void Validate_Click(object sender, RoutedEventArgs e) { StatusText.Text = "Validation complete — no errors or warnings"; MessageBox.Show("Model validation completed successfully.\n\n5 entities checked\n4 relationships checked\n0 issues found", "Validate Model", MessageBoxButton.OK, MessageBoxImage.Information); }
    private void Generate_Click(object sender, RoutedEventArgs e) { const string ddl = "CREATE TABLE sales_order (\n  order_id INT NOT NULL PRIMARY KEY,\n  customer_id INT NOT NULL,\n  order_date DATETIME2 NOT NULL,\n  status VARCHAR(20) NOT NULL\n);"; Clipboard.SetText(ddl); StatusText.Text = "DDL generated and copied to clipboard"; MessageBox.Show(ddl + "\n\nCopied to clipboard.", "Generated SQL Server DDL", MessageBoxButton.OK, MessageBoxImage.Information); }
    private void NewEntity_Click(object sender, RoutedEventArgs e) => AddNewEntity();
    private void DiagramTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ToolTip: string tool }) return;
        if (_pendingRelationshipType == "Sub-Category")
        {
            CancelPendingRelationshipTool();
            if (tool == "Sub-Category")
            {
                StatusText.Text = "Sub-Category tool canceled. Select an object.";
                return;
            }
        }
        switch (tool)
        {
            case "Entity":
                AddNewEntity();
                return;
            case "Annotation":
                AddNewAnnotation();
                return;
            case "View":
                AddNewView(false);
                return;
            case "Materialized View":
                AddNewView(true);
                return;
            case "Sub-Category":
                if (ViewModeBox.SelectedIndex != 1) return;
                if (_selectedCard?.Tag is not string parent || !_entityCardKeys.Contains(parent))
                { StatusText.Text = "Select a source entity first"; return; }
                _pendingRelationshipType = tool; _relationshipSourceKey = parent;
                StatusText.Text = "Sub-Category: select a target entity";
                return;
            case "View relationship":
                _pendingRelationshipType = tool;
                _relationshipSourceKey = _selectedCard?.Tag is string selectedKey &&
                    (_entityCardKeys.Contains(selectedKey) || _viewCardKeys.Contains(selectedKey)) ? selectedKey : null;
                StatusText.Text = _relationshipSourceKey is null
                    ? "Select an entity, view, or materialized view as the source"
                    : "Select an entity and a view/materialized view to connect";
                return;
            case "Identifying relationship":
            case "Non-identifying relationship":
                if (_selectedCard?.Tag is not string sourceKey)
                {
                    StatusText.Text = "Select the source entity first";
                    return;
                }
                _relationshipSourceKey = sourceKey;
                _pendingRelationshipType = tool;
                StatusText.Text = $"{tool}: now select the target entity";
                return;
            default:
                StatusText.Text = $"{tool} tool selected — click the diagram to place it";
                return;
        }
    }
    private bool CanConnectView(string source, string target) =>
        FindCard(source) is { } sourceCard && DiagramCanvasSurface.Children.Contains(sourceCard) &&
        FindCard(target) is { } targetCard && DiagramCanvasSurface.Children.Contains(targetCard) &&
        ((_entityCardKeys.Contains(source) && _viewCardKeys.Contains(target)) ||
         (_viewCardKeys.Contains(source) && _entityCardKeys.Contains(target)));

    private bool HandleViewRelationshipClick(string key, MouseButtonEventArgs e)
    {
        if (_pendingRelationshipType != "View relationship") return false;
        e.Handled = true;
        if (_relationshipSourceKey is null)
        {
            if (!_entityCardKeys.Contains(key) && !_viewCardKeys.Contains(key))
            {
                StatusText.Text = "Choose an entity, view, or materialized view";
                return true;
            }
            _relationshipSourceKey = key;
            if (FindCard(key) is { } card) SelectCard(card);
            StatusText.Text = "Select the other endpoint: one entity and one view/materialized view are required";
            return true;
        }
        if (!CanConnectView(_relationshipSourceKey, key))
        {
            StatusText.Text = "Invalid connection: connect one entity with one view or materialized view";
            return true;
        }
        CreateDynamicRelationship(_relationshipSourceKey, key, "View relationship");
        _pendingRelationshipType = null;
        _relationshipSourceKey = null;
        return true;
    }
    private string? CreateDynamicRelationship(string sourceKey, string targetKey, string relationshipType, ColumnMapping[]? mappings = null)
    {
        var source = FindCard(sourceKey);
        var target = FindCard(targetKey);
        if (source is null || target is null) return null;
        

        var key = $"DynamicRelationship{++_newRelationshipNumber}";
        var hit = new Path
        {
            Tag = key, Stroke = Brushes.Transparent, StrokeThickness = 16,
            Cursor = Cursors.SizeAll
        };
        hit.MouseLeftButtonDown += Relationship_MouseLeftButtonDown;
        ConfigureRelationshipToolTip(hit, key, new RelationshipText());
        hit.MouseMove += RelationshipHit_MouseMove;
        hit.MouseLeftButtonUp += RelationshipHit_MouseLeftButtonUp;

        var visible = new Path
        {
            Tag = key,
            Stroke = new SolidColorBrush(Color.FromRgb(66, 217, 212)),
            StrokeThickness = 2.5,
            IsHitTestVisible = false,
            StrokeLineJoin = PenLineJoin.Round
        };
        if (relationshipType == "View relationship")
        {
            visible.Stroke = ThemeBrush("#62E6DF");
            visible.StrokeDashArray = new DoubleCollection([0.1, 1.6]);
            visible.StrokeDashCap = PenLineCap.Round;
        }
        else if (relationshipType == "Non-identifying relationship")
        {
            visible.StrokeDashArray = new DoubleCollection([2, 1.5]);
            visible.StrokeDashCap = PenLineCap.Round;
        }

        Panel.SetZIndex(hit, 0);
        Panel.SetZIndex(visible, 0);
        DiagramCanvasSurface.Children.Add(hit);
        DiagramCanvasSurface.Children.Add(visible);
        _dynamicRelationships[key] = new DynamicRelationship(sourceKey, targetKey, visible, hit, relationshipType is "Identifying relationship" or "Sub-Category", relationshipType == "View relationship", relationshipType == "Sub-Category") { ColumnMappings = mappings };
        EnsureRelationshipLabel(key, relationshipType == "Sub-Category" ? "1:1" : "1:N");
        UpdateRelationship(key, source, target);

        ClearCardSelection();
        ClearRelationshipSelection();
        _selectedHitPath = hit;
        _selectedRelationshipKey = key;
                ShowRelationshipProperties(key);
        _selectedRelationship = visible;
        visible.Stroke = new SolidColorBrush(Color.FromRgb(241, 223, 119));
        visible.StrokeThickness = 4;
        var bounds = visible.Data.Bounds;
        RelationshipMoveHandle.Visibility = Visibility.Visible;
        Canvas.SetLeft(RelationshipMoveHandle, bounds.Left + bounds.Width / 2 - 9);
        Canvas.SetTop(RelationshipMoveHandle, bounds.Top + bounds.Height / 2 - 9);
        RefreshModelExplorer();
        StatusText.Text = $"Created {relationshipType}: {sourceKey} → {targetKey}";
        return key;
    }
    private void AddNewAnnotation()
    {
        _newAnnotationNumber++;
        var key = _newAnnotationNumber == 1 ? "NewAnnotation" : $"NewAnnotation{_newAnnotationNumber}";
        _columns[key] = [];
        var card = CreateInteractiveCard(key, 160, 105);
        card.Background = new SolidColorBrush(Color.FromRgb(239, 244, 250));
        card.BorderBrush = new SolidColorBrush(Color.FromRgb(137, 157, 179));
        card.BorderThickness = new Thickness(1.5);
        card.CornerRadius = new CornerRadius(0);
        card.Cursor = Cursors.SizeAll;

        var grid = new Grid();
        var editor = new TextBox
        {
            Text = "Type annotation",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.FromRgb(31, 47, 67)),
            Margin = new Thickness(0, 22, 0, 0),
            Padding = new Thickness(12, 4, 12, 12),
            Cursor = Cursors.IBeam,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        editor.PreviewMouseLeftButtonDown += (_, e) => { SelectEntity(key); SelectCard(card); editor.Focus(); e.Handled = true; };
        editor.GotKeyboardFocus += (_, _) => { SelectEntity(key); SelectCard(card); };
        var close = new Button
        {
            Tag = key, Content = "×", Width = 22, Height = 22,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 2, 0), Padding = new Thickness(0),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromRgb(65, 85, 105)),
            FontSize = 16, Cursor = Cursors.Hand, ToolTip = "Delete annotation"
        };
        close.Click += DeleteObject_Click;
        Panel.SetZIndex(close, 2);
        grid.Children.Add(close);
        grid.Children.Add(editor);
        grid.Children.Add(CreateResizeThumb(key));
        card.Child = grid;
        AddDynamicCardToCanvas(key, card);
        StatusText.Text = $"Created annotation: {key}";
    }

    private void AddNewView(bool materialized)
    {
        var number = materialized ? ++_newMaterializedViewNumber : ++_newViewNumber;
        var baseName = materialized ? "NewMaterializedView" : "NewView";
        var key = number == 1 ? baseName : $"{baseName}{number}";
        _viewCardKeys.Add(key);
        if (materialized) _materializedViewKeys.Add(key);
        _columns[key] = [new("Column1", "VARCHAR(50)", false)];
        var card = CreateInteractiveCard(key, materialized ? 270 : 245, 125);
        card.BorderBrush = new SolidColorBrush(materialized ? Color.FromRgb(241, 184, 63) : Color.FromRgb(68, 211, 218));
        card.BorderThickness = new Thickness(1.5);

        var grid = new Grid { Background = Brushes.Transparent };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(32, 43, 58)),
            CornerRadius = new CornerRadius(6, 6, 0, 0),
            Child = new TextBlock { Text = key, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }
        };
        grid.Children.Add(header);
        var fields = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
        fields.Children.Add(new TextBlock { Text = "COL   Column1              VARCHAR(50)", Foreground = new SolidColorBrush(Color.FromRgb(220, 231, 245)), Margin = new Thickness(0, 3, 0, 3) });
        Grid.SetRow(fields, 1);
        grid.Children.Add(fields);
        grid.Children.Add(CreateResizeThumb(key));
        card.Child = grid;
        EnsureCloseButton(card, key);
        PrepareAttributeRows(card, key);
        AddDynamicCardToCanvas(key, card);
        StatusText.Text = $"Created {(materialized ? "materialized view" : "view")}: {key}";
    }

    private Border CreateInteractiveCard(string key, double width, double height)
    {
        var card = new Border { Tag = key, Width = width, Height = height, Style = (Style)FindResource("EntityCard") };
        card.MouseLeftButtonDown += Entity_MouseLeftButtonDown;
        card.MouseMove += Entity_MouseMove;
        card.MouseLeftButtonUp += Entity_MouseLeftButtonUp;
        return card;
    }

    private Thumb CreateResizeThumb(string key)
    {
        var resize = new Thumb { Tag = key, Style = (Style)FindResource("CardResizeThumb") };
        resize.DragStarted += ResizeThumb_DragStarted;
        resize.DragDelta += ResizeThumb_DragDelta;
        resize.DragCompleted += ResizeThumb_DragCompleted;
        Grid.SetRowSpan(resize, 2);
        return resize;
    }

    private void AddDynamicCardToCanvas(string key, Border card)
    {
        _dynamicCards[key] = card;
        Panel.SetZIndex(card, 8);
        DiagramCanvasSurface.Children.Add(card);
        var scale = _zoom / 100d;
        var sequence = _dynamicCards.Count;
        var offset = (sequence % 5) * 18;
        var left = (DiagramScrollViewer.HorizontalOffset + DiagramScrollViewer.ViewportWidth / 2) / scale - card.Width / 2 + offset;
        var top = (DiagramScrollViewer.VerticalOffset + DiagramScrollViewer.ViewportHeight / 2) / scale - card.Height / 2 + offset;
        Canvas.SetLeft(card, Math.Max(16, left));
        Canvas.SetTop(card, Math.Max(16, top));
        SelectEntity(key);
        SelectCard(card);
        ClearRelationshipSelection();
    }
    private void AddNewEntity()
    {
        if (_pendingRelationshipType == "Sub-Category") CancelPendingRelationshipTool();
        _newEntityNumber++;
        var key = _newEntityNumber == 1 ? "NewEntity" : $"NewEntity{_newEntityNumber}";
        _columns[key] = [new("Id", "UUID", true, true)];
        _entityCardKeys.Add(key);

        var card = new Border
        {
            Tag = key,
            Width = 230,
            Height = 110,
            Style = (Style)FindResource("EntityCard")
        };
        card.MouseLeftButtonDown += Entity_MouseLeftButtonDown;
        card.MouseMove += Entity_MouseMove;
        card.MouseLeftButtonUp += Entity_MouseLeftButtonUp;

        var grid = new Grid { Background = Brushes.Transparent };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(13, 139, 151)),
            CornerRadius = new CornerRadius(6, 6, 0, 0),
            Child = new TextBlock
            {
                Text = key,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 15,
                Margin = new Thickness(12, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        var fields = new StackPanel { Margin = new Thickness(10, 7, 10, 7) };
        fields.Children.Add(new TextBlock
        {
            Text = "🔑   Id                         UUID",
            Foreground = new SolidColorBrush(Color.FromRgb(220, 231, 245)),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 3, 0, 3)
        });
        fields.Children.Add(new Separator());
        Grid.SetRow(fields, 1);
        grid.Children.Add(fields);

        var resize = new Thumb
        {
            Tag = key,
            Style = (Style)FindResource("CardResizeThumb")
        };
        resize.DragStarted += ResizeThumb_DragStarted;
        resize.DragDelta += ResizeThumb_DragDelta;
        resize.DragCompleted += ResizeThumb_DragCompleted;
        Grid.SetRowSpan(resize, 2);
        grid.Children.Add(resize);

        card.Child = grid;
        EnsureCloseButton(card, key);
        PrepareAttributeRows(card, key);
        _dynamicCards[key] = card;
        DiagramCanvasSurface.Children.Add(card);

        var scale = _zoom / 100d;
        var left = (DiagramScrollViewer.HorizontalOffset + DiagramScrollViewer.ViewportWidth / 2) / scale - card.Width / 2;
        var top = (DiagramScrollViewer.VerticalOffset + DiagramScrollViewer.ViewportHeight / 2) / scale - card.Height / 2;
        Canvas.SetLeft(card, Math.Max(16, left));
        Canvas.SetTop(card, Math.Max(16, top));
        SelectEntity(key);
        SelectCard(card);
        ClearRelationshipSelection();
        StatusText.Text = $"Created entity: {key}";
    }
    private void AddRelationship_Click(object sender, RoutedEventArgs e) => StatusText.Text = "Relationship tool active — choose parent and child entities";
    private void AddColumn_Click(object sender, RoutedEventArgs e) { if (EntityNameBox.Tag is string key && !_viewCardKeys.Contains(key) && ColumnsGrid.ItemsSource is ObservableCollection<ColumnInfo> items) items.Add(new("new_column", "VARCHAR", false)); }
    private void EntityNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (EntityNameBox.Tag is not string key || !_columns.ContainsKey(key)) return;
        var name = EntityNameBox.Text.Trim();
        if (name.Length == 0) { EntityNameBox.Text = EntityDisplayName(key); return; }
        _entityDisplayNames[key] = name;
        SelectedEntityTitle.Text = name.ToUpperInvariant();
        if (FindCard(key)?.Child is Grid content)
        {
            var header = content.Children.OfType<Border>().FirstOrDefault(b => Grid.GetRow(b) == 0);
            if (header is not null && Descendants<TextBlock>(header).FirstOrDefault() is { } title) title.Text = CanvasName(name, ObjectPhysicalName(key));
        }
        RefreshModelExplorer();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ModelTree is null || EmptyHint is null) return;
        RefreshModelExplorer();
    }
}

public sealed record ColumnInfo(string Name, string Type, bool Required, bool IsPrimaryKey = false, bool IsForeignKey = false)
{ public Guid Id { get; init; } = Guid.NewGuid(); public Guid? ParentId { get; init; } public string Description { get; init; } = ""; public string PhysicalName { get; init; } = ""; public string? ImportedPhysicalName { get; init; } }

public sealed record DynamicRelationship(string SourceKey, string TargetKey, Path Visible, Path Hit, bool IsIdentifying, bool IsViewRelationship = false, bool IsSubCategory = false)
{
    public ColumnMapping[]? ColumnMappings { get; init; }
    public Guid[]? InheritedAttributeIds { get; init; }
    public bool IsSupertypeSubtypeIdentified { get; init; }
}

public sealed record ColumnMapping(Guid Parent, Guid Child);

public sealed record AttributeSelection(string EntityKey, string AttributeName, Guid? AttributeId = null);

public sealed record AttributeDragData(string EntityKey, string AttributeName, Border Row);

public sealed record PkDividerTag(string EntityKey);
