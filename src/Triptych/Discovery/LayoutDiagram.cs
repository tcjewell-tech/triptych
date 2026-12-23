using System.Windows;
using System.Windows.Media;

namespace Triptych;

// Original layout diagrams for community links. No third-party images are
// requested or presented as examples of what an artist has published.
internal sealed class LayoutDiagram(LayoutExample example) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        var (count, aspect, sky, ground) = example switch
        {
            LayoutExample.Dual => (2, 16 / 9d, "#D9896C", "#293750"),
            LayoutExample.Triple => (3, 16 / 9d, "#7889CA", "#14274C"),
            LayoutExample.Ultrawide => (1, 21 / 9d, "#5199A0", "#143C51"),
            _ => (1, 16 / 9d, "#7073A9", "#342445")
        };
        double width = Math.Min(ActualWidth, ActualHeight * count * aspect);
        if (width <= 2 * count) return;
        double height = width / (count * aspect);
        var panels = new GeometryGroup();
        for (int i = 0; i < count; i++)
            panels.Children.Add(new RectangleGeometry(new Rect(i * width / count + 1, 0, width / count - 2, height), 3, 3));

        dc.PushTransform(new TranslateTransform((ActualWidth - width) / 2, (ActualHeight - height) / 2));
        dc.PushClip(panels);
        dc.DrawRectangle(new LinearGradientBrush(Renderer.ColorOf(sky), Renderer.ColorOf("#FCE0B1"), 90),
            null, new Rect(0, 0, width, height));
        dc.DrawEllipse(Renderer.Brush("#FFEDC4"), null, new Point(width * .61, height * .42), height * .15, height * .15);
        for (int i = 0; i < 3; i++)
        {
            var range = new StreamGeometry();
            using (var path = range.Open())
            {
                path.BeginFigure(new Point(0, height), true, true);
                for (int j = 0; j <= 24; j++)
                {
                    double y = .52 + i * .135 + .102 * Math.Cos(j * .64 + 4 * i) + .042 * Math.Sin(j * 2.1);
                    path.LineTo(new Point(width * j / 24d, height * y), true, false);
                }
                path.LineTo(new Point(width, height), true, false);
            }
            dc.PushOpacity(.38 + .30 * i);
            dc.DrawGeometry(Renderer.Brush(ground), null, range);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }
}
