using System.Windows;
using System.Windows.Media;

namespace Triptych;

internal sealed class CropGuide : FrameworkElement
{
    public Piece? Piece { get; set; }
    public Photo? Source { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        if (Source == null || Piece == null || ActualHeight < 1 || ActualWidth < 1) return;
        var ratio = Math.Min(ActualWidth / Source.Width, ActualHeight / Source.Height);
        double w = Source.Width * ratio, h = Source.Height * ratio;
        var preview = new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        var full = Source.For(Piece).Destination;
        var visible = new GeometryGroup { FillRule = FillRule.Nonzero };
        dc.DrawImage(Source.Image, preview);
        foreach (var panel in Piece.Visible)
        {
            var area = Rect.Intersect(Framing.RectOf(panel), full);
            if (area.IsEmpty) continue;
            var portion = new Rect(preview.X + (area.X - full.X) / full.Width * w,
                preview.Y + (area.Y - full.Y) / full.Height * h, area.Width / full.Width * w, area.Height / full.Height * h);
            visible.Children.Add(new RectangleGeometry(portion));
        }
        var mask = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(preview), visible);
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(165, 8, 14, 22)), null, mask);
        dc.DrawGeometry(null, new Pen(Renderer.Brush("#9DDFFF"), 1.3), visible);
    }
}
