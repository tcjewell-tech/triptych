namespace Triptych;

internal sealed record Profile(string Name, DesktopLayout Layout);

internal sealed class RestorePoint
{
    public DesktopLayout Previous { get; set; } = new();
    public Dictionary<string, string> Before { get; set; } = [];
    public Dictionary<string, string> After { get; set; } = [];
    public Dictionary<string, Box> Bounds { get; set; } = [];
}

internal sealed class Workspace
{
    public int Version { get; set; } = 1;
    public DesktopLayout Applied { get; set; } = new();
    public Dictionary<string, string> LastFiles { get; set; } = [];
    public Dictionary<string, string[]> UnconfirmedFiles { get; set; } = [];
    public RestorePoint? Undo { get; set; }
    public RestorePoint? Pending { get; set; }
    public List<Profile> Profiles { get; set; } = [];
    public List<LibraryItem> Library { get; set; } = [];
    public List<string> Shortcuts { get; set; } = WebLinks.Defaults.Select(WebLinks.Community).ToList();
    public Dictionary<string, string> Favorites { get; set; } = [];
    // Names for saved museum search results, by link. Catalog links have built-in names.
    public Dictionary<string, string> LinkNames { get; set; } = [];

    public string Caption(string url) => LinkNames.GetValueOrDefault(url) ?? Catalog.Caption(url);

    public void SetShortcut(string url, bool saved, string? name = null)
    {
        url = WebLinks.Parse(url, false);
        if (saved)
        {
            if (!Shortcuts.Contains(url)) Shortcuts.Add(url);
            if (name != null) LinkNames[url] = name;
            return;
        }
        Shortcuts.RemoveAll(link => link == url);
        LinkNames.Remove(url);
        foreach (var key in Favorites.Where(p => p.Value == url).Select(p => p.Key).ToArray())
            Favorites.Remove(key);
    }

    public LibraryItem? Photo(string path) =>
        Library.FirstOrDefault(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase));

    public void RememberPhoto(string path)
    {
        if (Photo(path) == null) Library.Insert(0, new() { Path = path });
    }

    public void StoreProfile(string name, DesktopLayout layout, string? replaceName = null)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Give the profile a name between 1 and 80 characters.");
        if (Profiles.Any(p => p.Name != replaceName && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That profile name is already in use. Choose another name.");
        var index = Profiles.FindIndex(p => p.Name == replaceName);
        var profile = new Profile(name, layout.Copy());
        if (index == -1) Profiles.Add(profile);
        else Profiles[index] = profile;
    }

    // Preserve edits for known devices. Never match by position, enumeration order or model alone.
    public void Observe(Desktop desktop)
    {
        var changed = desktop.Displays.Where(d =>
            !LastFiles.TryGetValue(d.Id, out var path) || !string.Equals(path, d.Wallpaper, StringComparison.OrdinalIgnoreCase)
            || !Applied.Screens.ContainsKey(d.Id)).Select(d => d.Id).ToHashSet();
        foreach (var group in Applied.Panoramas.Where(p => p.Members.Any(changed.Contains)).ToList())
        {
            changed.UnionWith(group.Members);
            Applied.Panoramas.Remove(group);
        }
        foreach (var d in desktop.Displays)
        {
            if (changed.Contains(d.Id)) Applied.Screens[d.Id] = Assignment.Current(d, desktop);
            LastFiles[d.Id] = d.Wallpaper;
            UnconfirmedFiles.Remove(d.Id);
        }
        Applied.FitTo(desktop);
    }

    public IEnumerable<string> ReferencedFiles()
    {
        var layouts = Profiles.Select(p => p.Layout).Append(Applied);
        foreach (var p in layouts.SelectMany(l => l.Pictures())) yield return p.Path;
        foreach (var path in LastFiles.Values) yield return path;
        foreach (var path in UnconfirmedFiles.Values.SelectMany(paths => paths)) yield return path;
        foreach (var item in Library) yield return item.Path;
        foreach (var restore in new[] { Undo, Pending }.OfType<RestorePoint>())
        {
            foreach (var file in restore.Before.Values.Concat(restore.After.Values)) yield return file;
            foreach (var p in restore.Previous.Pictures()) yield return p.Path;
        }
    }
}
