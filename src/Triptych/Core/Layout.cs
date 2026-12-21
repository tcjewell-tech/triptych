using System.Text.Json;

namespace Triptych;

internal sealed class Picture
{
    public string Path { get; set; } = "";
    public WallpaperPosition Mode { get; set; } = WallpaperPosition.Fill;
    public double X { get; set; } = .5;
    public double Y { get; set; } = .5;
    public double Zoom { get; set; } = 1;
    public int Dim { get; set; }
    public string Matte { get; set; } = "#10151C";

    public Picture Copy() => (Picture)MemberwiseClone();

    public void ResetCrop()
    {
        X = Y = .5;
        Zoom = 1;
        Mode = WallpaperPosition.Fill;
    }

    public static Picture Current(Display screen, Desktop desktop) => new()
    {
        Path = screen.Wallpaper,
        Mode = desktop.Position == WallpaperPosition.Span ? WallpaperPosition.Fill : desktop.Position,
        Matte = desktop.Color
    };
}

internal enum Axis { Vertical, Horizontal }

internal sealed class Region
{
    public Picture Picture { get; set; } = new();
    public Divider? Cut { get; set; }

    public IEnumerable<Picture> Pictures()
    {
        if (Cut == null) yield return Picture;
        else
        {
            foreach (var photo in Cut.First.Pictures()) yield return photo;
            foreach (var photo in Cut.Second.Pictures()) yield return photo;
        }
    }

    public void Split(Axis axis, int at, Box bounds)
    {
        if (Cut != null) throw new InvalidOperationException("Select one region before splitting.");
        var cut = new Divider { Axis = axis };
        cut.Move(at, bounds);
        cut.First.Picture = Picture;
        cut.Second.Picture = Picture.Copy();
        Cut = cut;
        Picture = new Picture();
    }

    public int Minimum(Axis axis)
    {
        if (Cut == null) return 1;
        int a = Cut.First.Minimum(axis), b = Cut.Second.Minimum(axis);
        return Cut.Axis == axis ? a + b : Math.Max(a, b);
    }

    public void Merge(bool keepFirst)
    {
        if (Cut is not { } cut) throw new InvalidOperationException("There is no divider here.");
        var kept = keepFirst ? cut.First : cut.Second;
        Picture = kept.Picture;
        Cut = kept.Cut;
    }
}

internal sealed class Divider
{
    public Axis Axis { get; set; }
    public double Ratio { get; set; } = .5;
    public Region First { get; set; } = new();
    public Region Second { get; set; } = new();
    public int Width { get; set; }
    public string Color { get; set; } = "#10151C";

    public int Length(Box bounds) => Axis == Axis.Vertical ? bounds.Width : bounds.Height;
    public int Minimum => First.Minimum(Axis);
    public int Maximum(Box bounds) => Length(bounds) - Second.Minimum(Axis);

    public int At(Box bounds)
    {
        var length = Length(bounds);
        if (Maximum(bounds) < Minimum) throw new InvalidOperationException("This saved split is too small for the current display. Reset that screen.");
        return Math.Clamp((int)Math.Round(Ratio * length, MidpointRounding.AwayFromZero), Minimum, Maximum(bounds));
    }

    public void Move(int at, Box bounds)
    {
        int length = Length(bounds);
        if (at < Minimum || at > Maximum(bounds))
            throw new ArgumentOutOfRangeException(nameof(at), $"Enter a divider position from {Minimum} to {Maximum(bounds)} pixels.");
        Ratio = (double)at / length;
    }

    public (Box First, Box Second, Box Separator) Rectangles(Box area)
    {
        int edge = At(area);
        int width = Math.Clamp(Width, 0, Length(area));
        int start = Math.Clamp(edge - width / 2, 0, Length(area) - width);
        if (Axis == Axis.Vertical)
            return (area with { Width = edge }, area with { X = area.X + edge, Width = area.Width - edge },
                area with { X = area.X + start, Width = width });
        return (area with { Height = edge }, area with { Y = area.Y + edge, Height = area.Height - edge },
            area with { Y = area.Y + start, Height = width });
    }
}

internal sealed class Assignment
{
    public string Name { get; set; } = "";
    public Box Bounds { get; set; }
    public Region Root { get; set; } = new();

    public static Assignment Current(Display display, Desktop desktop) =>
        new() { Name = display.Name, Bounds = display.Bounds, Root = new Region { Picture = Picture.Current(display, desktop) } };
}

internal sealed class Panorama
{
    public string[] Members { get; set; } = [];
    public Picture Picture { get; set; } = new();

    public bool Active(Desktop desktop)
    {
        var attached = desktop.Displays.Where(d => Members.Contains(d.Id)).ToArray();
        return attached.Length == Members.Length && DesktopLayout.Connected(attached);
    }
}

// Each display owns its tree even while it participates in a panorama. Unlinking is lossless.
internal sealed class DesktopLayout
{
    public Dictionary<string, Assignment> Screens { get; set; } = [];
    public List<Panorama> Panoramas { get; set; } = [];

    public DesktopLayout Copy() => JsonCopy(this);
    internal static T JsonCopy<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Storage.Json), Storage.Json)!;

    public Panorama? Group(string id) => Panoramas.FirstOrDefault(g => g.Members.Contains(id));

    public IEnumerable<Picture> Pictures() =>
        Screens.Values.SelectMany(s => s.Root.Pictures()).Concat(Panoramas.Select(p => p.Picture));

    public void FitTo(Desktop desktop)
    {
        foreach (var d in desktop.Displays)
        {
            if (!Screens.TryGetValue(d.Id, out var screen))
                Screens.Add(d.Id, Assignment.Current(d, desktop));
            else
            {
                screen.Name = d.Name;
                screen.Bounds = d.Bounds;
            }
        }
    }

    public static bool Connected(IReadOnlyList<Display> displays)
    {
        if (displays.Count < 2) return false;
        var reached = new HashSet<Display> { displays[0] };
        for (int i = 1; i < displays.Count; i++)
            foreach (var d in displays)
                if (reached.Any(a => a.Bounds.Touches(d.Bounds))) reached.Add(d);
        return reached.Count == displays.Count;
    }

    public void Link(Desktop desktop, IEnumerable<string> ids, Picture picture)
    {
        var members = ids.Distinct().ToArray();
        var screens = desktop.Displays.Where(d => members.Contains(d.Id)).ToArray();
        if (screens.Length != members.Length || !Connected(screens))
            throw new InvalidOperationException("Pick at least two connected displays that share an edge.");
        if (members.Any(id => Group(id) != null))
            throw new InvalidOperationException("Unlink the existing span before creating another.");
        if (string.IsNullOrEmpty(picture.Path)) throw new InvalidOperationException("Choose a photo for the span.");
        Panoramas.Add(new() { Members = members, Picture = picture.Copy() });
    }

    public void Unlink(string id) => Panoramas.RemoveAll(p => p.Members.Contains(id));

    public void Reassign(string missingId, Display destination, Desktop desktop)
    {
        if (desktop.Find(missingId) != null || !Screens.ContainsKey(missingId) || Group(destination.Id) != null)
            throw new InvalidOperationException("Pick a missing display and an independent connected display.");
        var span = Group(missingId);
        if (span != null) span.Members = span.Members.Select(m => m == missingId ? destination.Id : m).ToArray();
        Screens[destination.Id] = Screens[missingId];
        Screens.Remove(missingId);
        FitTo(desktop);
    }

    public bool SameTarget(DesktopLayout other, string id)
    {
        if (!Screens.TryGetValue(id, out var a) || !other.Screens.TryGetValue(id, out var b)) return false;
        return JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b) &&
               JsonSerializer.Serialize(Group(id)) == JsonSerializer.Serialize(other.Group(id));
    }

    // A partial apply must cover the entire old and new span, even when unlinking or regrouping.
    public HashSet<string> Expand(IEnumerable<string> requested, DesktopLayout other)
    {
        var targets = requested.ToHashSet();
        var groups = Panoramas.Concat(other.Panoramas).ToArray();
        int previous;
        do
        {
            previous = targets.Count;
            foreach (var group in groups)
                if (group.Members.Any(targets.Contains)) targets.UnionWith(group.Members);
        } while (targets.Count != previous);
        return targets;
    }

    public void ReplaceFrom(DesktopLayout source, HashSet<string> ids)
    {
        var copy = source.Copy();
        Panoramas.RemoveAll(group => group.Members.Any(ids.Contains));
        Panoramas.AddRange(copy.Panoramas.Where(group => group.Members.Any(ids.Contains)));
        foreach (var id in ids)
        {
            if (copy.Screens.TryGetValue(id, out var assignment)) Screens[id] = assignment;
            else Screens.Remove(id);
        }
    }
}
