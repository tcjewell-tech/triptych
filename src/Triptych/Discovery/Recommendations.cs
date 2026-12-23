using System.Globalization;

namespace Triptych;

internal enum SizeFilter { All, Native, FourK, SixK, EightK }

internal sealed record DiscoverTarget(string Key, string Name, Box Bounds, Box[] Visible, string[]? ProposedSpan = null, Piece? Piece = null)
{
    public string Label => $"{Name}   ·   {Bounds.Size}";
    public string[]? Members => ProposedSpan ?? Piece?.Span?.Members;
    public string SourceKey => Members == null ? Piece!.Display.Id : string.Join("|", Members.Order());
    public bool CanUse => Piece?.Paused != true;

    public LayoutExample BestLayout => Visible.Length switch
    {
        >= 3 => LayoutExample.Triple,
        2 => LayoutExample.Dual,
        _ => Bounds.Width >= 2 * Bounds.Height ? LayoutExample.Ultrawide : LayoutExample.Landscape
    };

    public static DiscoverTarget FromPiece(Piece piece, Desktop desktop)
    {
        var label = piece.Span == null || piece.Paused ? piece.Label :
            "Span " + string.Join(" + ", desktop.Displays.Where(d => piece.Span.Members.Contains(d.Id)).Select(d => d.Number));
        return new(ForSelection(piece), label, piece.Target, piece.Visible, Piece: piece);
    }

    public static List<DiscoverTarget> Build(Scene scene, Desktop desktop, IReadOnlySet<string>? selection = null)
    {
        var targets = new List<DiscoverTarget>();
        foreach (var piece in scene.Pieces)
        {
            if (!piece.Paused && piece.Span != null && piece.Display.Id != piece.Span.Members[0]) continue;
            targets.Add(FromPiece(piece, desktop));
        }

        var free = desktop.Displays.Where(d => scene.Pieces.Any(p => p.Display == d && p.Span == null)).ToList();
        void AddSpan(Display[] screens)
        {
            if (!DesktopLayout.Connected(screens)) return;
            var boxes = screens.Select(d => d.Bounds).ToArray();
            var ids = screens.Select(d => d.Id).ToArray();
            targets.Add(new("span|" + string.Join("|", ids), $"Span {Numbers(ids)}", Box.Union(boxes), boxes, ids));
        }
        string Numbers(string[] ids) => string.Join(" + ", desktop.Displays.Where(d => ids.Contains(d.Id)).Select(d => d.Number));
        for (int i = 0; i < free.Count; i++)
            foreach (var neighbor in free.Skip(i + 1)) AddSpan([free[i], neighbor]);
        if (selection is { Count: > 2 } && selection.Count < free.Count)
            AddSpan(free.Where(d => selection.Contains(d.Id)).ToArray());
        if (free.Count >= 3) AddSpan(free.ToArray());
        return targets;
    }

    public static string ForSelection(Piece selected) =>
        selected.Span == null || selected.Paused ? selected.Key : selected.Span.Members[0] + "|";
}

internal sealed record Recommendation(Artwork Work, Framing Frame, bool Featured)
{
    public string Caption => $"{Work.Title} · {Work.Gallery.Name} · {Work.Dimensions} · {Fit}";
    public string Fit => FitOf(Frame);
    public static string FitOf(Framing frame) => frame.Scale > 1
        ? $"{Math.Ceiling((frame.Scale - 1) * 100)}% enlargement"
        : $"{Math.Round(frame.Visible * 100)}% visible";

    // Prefer the smallest file that fills the screen. Stay under the large-download limit
    // unless that would stretch the picture noticeably.
    public static ArtFile BestFile(Artwork work, DiscoverTarget target)
    {
        double Scale(ArtFile f) => Framing.Calculate(new Picture(), f.Width, f.Height, target.Bounds, target.Visible).Scale;
        return work.Files.FirstOrDefault(f => Scale(f) <= 1 && f.Bytes <= ArtFile.Large)
            ?? work.Files.LastOrDefault(f => Scale(f) <= 1.5 && f.Bytes <= ArtFile.Large)
            ?? work.Files.FirstOrDefault(f => Scale(f) <= 1) ?? work.Files[^1];
    }

    public static bool Matches(string query, params string[] fields)
    {
        var haystack = string.Join(" ", fields);
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => CultureInfo.CurrentCulture.CompareInfo.IndexOf(haystack, word,
                CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreCase) >= 0);
    }

    private static bool EnoughPixels(Artwork work, SizeFilter filter, Framing frame)
    {
        int longer = Math.Max(work.Width, work.Height), shorter = Math.Min(work.Width, work.Height);
        return filter switch
        {
            SizeFilter.Native => frame.Scale <= 1,
            SizeFilter.FourK => longer >= 3840 && shorter >= 2160,
            SizeFilter.SixK => longer >= 5760 && shorter >= 3240,
            SizeFilter.EightK => longer >= 7680 && shorter >= 4320,
            _ => true
        };
    }

    public static Recommendation[] Find(DiscoverTarget target, IEnumerable<Artwork> works, string query, SizeFilter filter)
    {
        // Prioritize the five editorial picks only when their composition suits this screen.
        // All other work follows the same visible-area calculation as the editor and library.
        var aspect = (double)target.Bounds.Width / target.Bounds.Height;
        var pick = aspect switch
        {
            >= 3.6 => "atacama",
            >= 2.65 => "paranal",
            >= 2 => "mist",
            >= 1.25 => "wave",
            < .82 => "shower",
            _ => null
        };
        return works.Where(w => Matches(query, w.Title, w.Credit, w.Gallery.Name, w.Gallery.Description, w.Keywords))
            .Select(w => new Recommendation(w,
                Framing.Calculate(new Picture(), w.Width, w.Height, target.Bounds, target.Visible), w.Key == pick))
            .Where(r => EnoughPixels(r.Work, filter, r.Frame))
            .OrderByDescending(r => string.Equals(r.Work.Title, query, StringComparison.CurrentCultureIgnoreCase))
            .ThenBy(r => r.Frame.Scale > 1)
            .ThenByDescending(r => r.Featured)
            .ThenByDescending(r => r.Frame.Visible).ToArray();
    }
}
