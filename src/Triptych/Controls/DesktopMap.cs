using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Triptych;

internal sealed class DesktopMap : FrameworkElement
{
    private static readonly SolidColorBrush Blue = Renderer.Brush("#83D6FF");
    private static readonly SolidColorBrush Ink = Renderer.Brush("#10151B");
    private static readonly SolidColorBrush Quiet = Renderer.Brush("#A7B7C9");
    private static readonly SolidColorBrush Rim = Renderer.Brush("#4C5B6B");
    private static readonly SolidColorBrush Badge = new(Color.FromArgb(215, 13, 21, 32));
    private static readonly Typeface Regular = new("Segoe UI");
    private static readonly Typeface Medium = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public PreviewCache Cache { get; } = new();
    public Scene? Scene { get; set; }
    public Piece? Selected { get; set; }
    public Edge? Divider { get; set; }
    public HashSet<string> Multi { get; } = [];

    public event Action<Piece, bool>? Chosen;
    public event Action<Edge>? EdgeChosen;
    public event Action<bool>? Edited;
    public event Action<Piece, string>? FileDropped;
    public event Action? Browse;

    private readonly Dictionary<string, Vector> _offsets = [];
    private double _scale;
    private Edge? _dragging;
    private Piece? _panning;
    private Point _last;
    private static readonly DrawingBrush Hatch = HatchBrush();

    public DesktopMap()
    {
        Focusable = true;
        AllowDrop = true;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    private static DrawingBrush HatchBrush()
    {
        var drawing = new GeometryDrawing(null, new Pen(Renderer.Brush("#293340"), 1),
            new LineGeometry(new(0, 8), new(8, 0)));
        return new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute };
    }

    private void Position(Scene scene, Display[] displays)
    {
        // Add bezel space only outside the desktop coordinates used for cropping.
        const double gap = 10;
        var cols = displays.Select(d => d.Bounds.X).Distinct().Order().ToArray();
        var rows = displays.Select(d => d.Bounds.Y).Distinct().Order().ToArray();
        var rowsUsingGap = rows.Where(y => displays.Any(d => d.Bounds.Bottom == y)).ToArray();
        double padX = (cols.Length - 1) * gap;
        double padY = rowsUsingGap.Length * gap;
        var desk = scene.Bounds;
        bool compact = ActualHeight < 210;
        _scale = Math.Max(.001, Math.Min((ActualWidth - 72 - padX) / desk.Width, (ActualHeight - (compact ? 44 : 72) - padY) / desk.Height));
        double x0 = (ActualWidth - desk.Width * _scale - padX) / 2 - desk.X * _scale;
        double y0 = (ActualHeight - (compact ? 22 : 38) - desk.Height * _scale - padY) / 2 - desk.Y * _scale;
        _offsets.Clear();
        foreach (var d in displays)
            _offsets[d.Id] = new Vector(x0 + Array.IndexOf(cols, d.Bounds.X) * gap,
                y0 + rowsUsingGap.Count(y => y <= d.Bounds.Y) * gap);
    }

    private Rect Project(Display display, Box area)
    {
        var origin = _offsets[display.Id];
        return new(area.X * _scale + origin.X, area.Y * _scale + origin.Y,
            area.Width * _scale, area.Height * _scale);
    }

    private Point Unproject(Display display, Point p)
    {
        var origin = _offsets[display.Id];
        return new((p.X - origin.X) / _scale, (p.Y - origin.Y) / _scale);
    }

    private FormattedText Text(string text, double size, Brush color, bool bold = false) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Medium : Regular,
            size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private bool IsSelected(Piece piece) => (Multi.Count > 1 && Multi.Contains(piece.Display.Id))
        || piece.Key == Selected?.Key || (piece.Span != null && piece.Span == Selected?.Span);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Scene is not { } scene || ActualHeight < 20 || ActualWidth < 20) return;
        var displays = scene.Pieces.Select(p => p.Display).Distinct().ToArray();
        Position(scene, displays);
        foreach (var group in scene.Pieces.Where(p => p.Span != null && !p.Paused).GroupBy(p => p.Span))
        {
            var outline = Rect.Empty;
            foreach (var member in group) outline.Union(Project(member.Display, member.Area));
            dc.DrawRectangle(Hatch, null, outline);
        }

        foreach (var d in displays)
        {
            var body = Project(d, d.Bounds);
            var offset = _offsets[d.Id];
            var parts = scene.Pieces.Where(p => p.Display == d).ToArray();
            var selected = parts.Any(IsSelected);
            var surround = body;
            surround.Inflate(2.5, 2.5);
            dc.DrawRoundedRectangle(Ink, new Pen(selected ? Blue : Rim, selected ? 2 : 1), surround, 5, 5);
            dc.PushClip(new RectangleGeometry(body, 3, 3));
            dc.PushTransform(new MatrixTransform(_scale, 0, 0, _scale, offset.X, offset.Y));
            foreach (var piece in parts)
                Renderer.Paint(dc, piece.Picture, Cache.Get(piece.Picture.Path), piece.Target, piece.Area, piece.Visible);
            foreach (var edge in scene.Edges.Where(e => e.Display == d && e.Cut.Width > 0))
                dc.DrawRectangle(Renderer.Brush(edge.Cut.Color), null, Framing.RectOf(edge.Separator));
            dc.Pop();

            foreach (var edge in scene.Edges.Where(e => e.Display == d))
            {
                var rect = Project(d, edge.Area);
                var width = edge.At * _scale;
                Point first = edge.Vertical ? new(rect.X + width, rect.Y) : new(rect.X, rect.Y + width);
                Point last = edge.Vertical ? new(rect.X + width, rect.Bottom) : new(rect.Right, rect.Y + width);
                dc.DrawLine(new Pen(Badge, 3), first, last);
                dc.DrawLine(new Pen(edge == Divider ? Blue : Quiet, 1), first, last);
                if (edge == Divider)
                {
                    double cx = (first.X + last.X) / 2, cy = (first.Y + last.Y) / 2;
                    double w = edge.Vertical ? 8 : 26, h = edge.Vertical ? 26 : 8;
                    dc.DrawRoundedRectangle(Blue, new Pen(Ink, 1), new Rect(cx - w / 2, cy - h / 2, w, h), 4, 4);
                }
            }
            foreach (var piece in parts)
            {
                var area = Project(d, piece.Area);
                var active = IsSelected(piece);
                if (active && parts.Length > 1 && area.Width > 3 && area.Height > 3)
                {
                    var inset = area;
                    inset.Inflate(-1.15, -1.15);
                    dc.DrawRectangle(null, new Pen(Blue, 2.3), inset);
                }
                if (area.Width < 24 || area.Height < 24) continue;
                var label = Text(piece.Number, 12, active ? Ink : Brushes.White, true);
                double badgeWidth = Math.Max(label.Width + 12, 24);
                if (badgeWidth + 8 < area.Width && area.Height >= 31)
                {
                    var badge = new Rect(area.X + 7, area.Y + 7, badgeWidth, 23);
                    dc.DrawRoundedRectangle(active ? Blue : Badge, null, badge, 5, 5);
                    dc.DrawText(label, new Point(badge.X + (badge.Width - label.Width) / 2, badge.Y + (23 - label.Height) / 2));
                }
                var unavailable = Cache.Error(piece.Picture.Path) != null;
                if ((unavailable || piece.Paused || piece.Picture.Path == "") && area.Width > 79 && area.Height > 66)
                {
                    var message = Text(piece.Paused ? "Span paused" : unavailable ? "Locate photo" : "Choose photo", 12, Brushes.White);
                    var pill = new Rect(area.X + (area.Width - message.Width - 14) / 2, area.Y + area.Height / 2 - 12, message.Width + 14, 24);
                    dc.DrawRoundedRectangle(Badge, null, pill, 4, 4);
                    dc.DrawText(message, new(pill.X + 7, pill.Y + 3));
                }
            }
            dc.Pop();
            if (displays.Any(other => other != d && Project(other, other.Bounds).IntersectsWith(new Rect(body.X, body.Bottom, body.Width, 46))))
                continue;
            var name = Text(d.Name, 12.5, selected ? Blue : Brushes.White, true);
            var resolution = Text(d.Bounds.Size, 11.5, Quiet);
            name.MaxTextWidth = Math.Max(1, body.Width + 6);
            name.Trimming = TextTrimming.CharacterEllipsis;
            name.MaxLineCount = 1;
            name.TextAlignment = TextAlignment.Center;
            dc.DrawText(name, new(body.X - 3, body.Bottom + 10));
            if (ActualHeight >= 210 && body.Width > resolution.Width - 6)
                dc.DrawText(resolution, new(body.X + (body.Width - resolution.Width) / 2, body.Bottom + 28));
        }
    }

    private Piece? Hit(Point point) =>
        Scene?.Pieces.FirstOrDefault(p => _offsets.ContainsKey(p.Display.Id) && Project(p.Display, p.Area).Contains(point));

    private Edge? DividerAt(Point point) => Scene?.Edges.FirstOrDefault(e =>
    {
        if (!_offsets.ContainsKey(e.Display.Id)) return false;
        var area = Project(e.Display, e.Area);
        if (!area.Contains(point)) return false;
        return Math.Abs((e.Vertical ? point.X - area.X : point.Y - area.Y) - e.At * _scale) <= 5;
    });

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _last = e.GetPosition(this);
        if (DividerAt(_last) is { } edge)
        {
            _dragging = edge;
            EdgeChosen?.Invoke(edge);
            CaptureMouse();
        }
        else if (Hit(_last) is { } piece)
        {
            bool multi = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            Chosen?.Invoke(piece, multi);
            if (!multi && e.ClickCount == 2 && !piece.Paused) Browse?.Invoke();
            else if (!multi && !piece.Paused)
            {
                _panning = piece;
                CaptureMouse();
            }
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        var edge = _dragging ?? DividerAt(point);
        Cursor = edge != null ? (edge.Vertical ? Cursors.SizeWE : Cursors.SizeNS)
            : Hit(point) != null ? Cursors.Hand : Cursors.Arrow;
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        if (_dragging != null && _offsets.ContainsKey(_dragging.Display.Id))
        {
            var p = Unproject(_dragging.Display, point);
            var n = _dragging.Vertical ? p.X - _dragging.Area.X : p.Y - _dragging.Area.Y;
            int value = Math.Clamp((int)Math.Round(n), _dragging.Cut.Minimum, _dragging.Cut.Maximum(_dragging.Area));
            if (_dragging.At != value)
            {
                _dragging.Cut.Move(value, _dragging.Area);
                Edited?.Invoke(true);
            }
        }
        else if (_panning != null)
        {
            var delta = point - _last;
            Move(_panning, delta.X / _scale, delta.Y / _scale);
        }
        _last = point;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        base.OnMouseLeftButtonUp(e);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _dragging = null;
        _panning = null;
        base.OnLostMouseCapture(e);
    }

    private void Move(Piece piece, double dx, double dy)
    {
        if (!piece.Paused && Cache.Get(piece.Picture.Path) is { } source &&
            source.For(piece).Pan(piece.Picture, piece.Target, dx, dy))
            Edited?.Invoke(false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Selected == null) return;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 40 : 4;
        switch (e.Key)
        {
            case Key.Up: Move(Selected, 0, -step); break;
            case Key.Down: Move(Selected, 0, step); break;
            case Key.Left: Move(Selected, -step, 0); break;
            case Key.Right: Move(Selected, step, 0); break;
            case Key.Enter: if (!Selected.Paused) Browse?.Invoke(); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        e.Effects = Hit(e.GetPosition(this)) is { Paused: false } && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 }
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        if (Hit(e.GetPosition(this)) is { Paused: false } piece && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
            FileDropped?.Invoke(piece, paths[0]);
        e.Handled = true;
    }
}
