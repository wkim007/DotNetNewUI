using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace ErwinStudioSample;

public partial class MainWindow
{
    private OverviewMap? _overviewMap;
    private DispatcherTimer? _overviewTimer;
    private bool _overviewMoved;

    private void InitializeOverview()
    {
        _overviewMap = new OverviewMap(this);
        OverviewMapHost.Child = _overviewMap;
        // Render simplified geometry rather than duplicating every attribute visual.
        _overviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _overviewTimer.Tick += (_, _) => _overviewMap.InvalidateVisual();
        Loaded += (_, _) => { PositionOverview(); OverviewVisibilityChanged(this, new RoutedEventArgs()); };
        Closed += (_, _) => _overviewTimer.Stop();
    }

    private void OverviewClose_Click(object sender, RoutedEventArgs e) => ShowOverviewToggle.IsChecked = false;

    private void OverviewVisibilityChanged(object sender, RoutedEventArgs e)
    {
        if (OverviewPanel is null) return;
        var show = ShowOverviewToggle.IsChecked == true;
        OverviewPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show && IsLoaded) { _overviewTimer?.Start(); _overviewMap?.InvalidateVisual(); }
        else _overviewTimer?.Stop();
    }

    private void OverviewOverlay_SizeChanged(object sender, SizeChangedEventArgs e) => PositionOverview();

    private void PositionOverview()
    {
        if (OverviewPanel is null || OverviewOverlay is null) return;
        var maxX = Math.Max(0, OverviewOverlay.ActualWidth - OverviewPanel.Width - 12);
        var maxY = Math.Max(0, OverviewOverlay.ActualHeight - OverviewPanel.Height - 12);
        var x = Canvas.GetLeft(OverviewPanel); var y = Canvas.GetTop(OverviewPanel);
        Canvas.SetLeft(OverviewPanel, !_overviewMoved || !double.IsFinite(x) ? maxX : Math.Clamp(x, 0, maxX));
        Canvas.SetTop(OverviewPanel, !_overviewMoved || !double.IsFinite(y) ? maxY : Math.Clamp(y, 0, maxY));
    }

    private void OverviewHeader_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _overviewMoved = true;
        Canvas.SetLeft(OverviewPanel, Canvas.GetLeft(OverviewPanel) + e.HorizontalChange);
        Canvas.SetTop(OverviewPanel, Canvas.GetTop(OverviewPanel) + e.VerticalChange);
        PositionOverview(); e.Handled = true;
    }

    private void OverviewResize_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _overviewMoved = true;
        OverviewPanel.Width = Math.Clamp(OverviewPanel.Width + e.HorizontalChange, 160,
            Math.Max(160, OverviewOverlay.ActualWidth - 24));
        OverviewPanel.Height = Math.Clamp(OverviewPanel.Height + e.VerticalChange, 120,
            Math.Max(120, OverviewOverlay.ActualHeight - 24));
        PositionOverview();
        _overviewMap?.InvalidateVisual();
        e.Handled = true;
    }

    private sealed class OverviewMap(MainWindow owner) : FrameworkElement
    {
        private double _scale = 1;
        private Point _origin;

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(14, 24, 36)), null, new Rect(RenderSize));
            if (owner is null || ActualWidth <= 0 || ActualHeight <= 0) return;
            var canvas = owner.DiagramCanvasSurface;
            var width = Math.Max(1, canvas.ActualWidth);
            var height = Math.Max(1, canvas.ActualHeight);
            _scale = Math.Min(ActualWidth / width, ActualHeight / height);
            _origin = new Point((ActualWidth - width * _scale) / 2, (ActualHeight - height * _scale) / 2);
            dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
            dc.PushTransform(new TranslateTransform(_origin.X, _origin.Y));
            dc.PushTransform(new ScaleTransform(_scale, _scale));
            foreach (var item in canvas.Children.OfType<FrameworkElement>())
            {
                if (item.Visibility != Visibility.Visible || owner.IsSharedDiagramElement(item)) continue;
                if (item is Path path && path.Data is not null && path.Stroke is { } stroke &&
                    stroke is not SolidColorBrush { Color.A: 0 })
                    dc.DrawGeometry(null, new Pen(stroke, 1 / _scale), path.Data);
                else if (item is Border { Tag: string } || item is Grid { Tag: "DrawingShape" })
                {
                    var x = Canvas.GetLeft(item); var y = Canvas.GetTop(item);
                    if (!double.IsFinite(x) || !double.IsFinite(y)) continue;
                    var bounds = new Rect(x, y, Math.Max(1, item.ActualWidth), Math.Max(1, item.ActualHeight));
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(8, 139, 151)), new Pen(Brushes.LightCyan, .7 / _scale), bounds);
                }
            }
            var zoom = owner._zoom / 100d;
            var viewport = new Rect(owner.DiagramScrollViewer.HorizontalOffset / zoom,
                owner.DiagramScrollViewer.VerticalOffset / zoom,
                Math.Max(0, owner.DiagramScrollViewer.ViewportWidth / zoom), Math.Max(0, owner.DiagramScrollViewer.ViewportHeight / zoom));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 255, 212, 90)), new Pen(Brushes.Gold, 1.5 / _scale), viewport);
            dc.Pop(); dc.Pop(); dc.Pop();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            CaptureMouse(); Navigate(e.GetPosition(this)); e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) { Navigate(e.GetPosition(this)); e.Handled = true; }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e); ReleaseMouseCapture(); e.Handled = true;
        }
        private void Navigate(Point point)
        {
            if (owner is null || _scale <= 0) return;
            var zoom = owner._zoom / 100d;
            owner.DiagramScrollViewer.ScrollToHorizontalOffset(Math.Max(0, (point.X - _origin.X) / _scale * zoom - owner.DiagramScrollViewer.ViewportWidth / 2));
            owner.DiagramScrollViewer.ScrollToVerticalOffset(Math.Max(0, (point.Y - _origin.Y) / _scale * zoom - owner.DiagramScrollViewer.ViewportHeight / 2));
            InvalidateVisual();
        }
    }
}
