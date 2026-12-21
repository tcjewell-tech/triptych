namespace Triptych;

internal sealed record Edge(Display Display, Region Parent, string Address, Box Area)
{
    public Divider Cut => Parent.Cut!;
    public int At => Cut.At(Area);
    public int Length => Cut.Length(Area);
    public bool Vertical => Cut.Axis == Axis.Vertical;
    public Box Separator => Cut.Rectangles(Area).Separator;
}

internal sealed record Piece(Display Display, string Address, Box Area, Picture Picture,
    Box Target, Box[] Visible, Region? Leaf, Panorama? Span, Edge? Parent, bool Paused)
{
    public string Key => Display.Id + "|" + Address;
    public string Label => $"{Display.Number}{Address}  {Display.Name}";
    public string Number => Display.Number.ToString() + Address;
}

internal sealed class Scene
{
    public List<Piece> Pieces { get; } = [];
    public List<Edge> Edges { get; } = [];
    public Box Bounds { get; }

    public Scene(DesktopLayout layout, Desktop desktop)
    {
        Bounds = Box.Union(desktop.Displays.Select(d => d.Bounds));
        foreach (var d in desktop.Displays)
        {
            var group = layout.Group(d.Id);
            if (group == null)
            {
                Walk(d, layout.Screens[d.Id].Root, "", d.Bounds, null);
                continue;
            }
            var active = group.Active(desktop);
            var areas = active ? group.Members.Select(id => desktop.Find(id)!.Bounds).ToArray() : [d.Bounds];
            Pieces.Add(new Piece(d, "", d.Bounds, active ? group.Picture : Picture.Current(d, desktop),
                Box.Union(areas), areas, null, group, null, !active));
        }
    }

    public Piece Select(string? key, string defaultId) =>
        Pieces.FirstOrDefault(p => p.Key == key) ??
        Pieces.FirstOrDefault(p => p.Display.Id == defaultId) ?? Pieces[0];

    private void Walk(Display screen, Region node, string address, Box area, Edge? parent)
    {
        if (node.Cut == null)
        {
            Pieces.Add(new Piece(screen, address, area, node.Picture, area, [area], node, null, parent, false));
            return;
        }
        var edge = new Edge(screen, node, address, area);
        var (a, b, _) = edge.Cut.Rectangles(area);
        Walk(screen, edge.Cut.First, address + "A", a, edge);
        Walk(screen, edge.Cut.Second, address + "B", b, edge);
        Edges.Add(edge);
    }
}
