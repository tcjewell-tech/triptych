using System.IO;

namespace Triptych;

/// <summary>Owns the draft. Only Apply and Restore may write to the Windows desktop.</summary>
internal sealed class EditorSession
{
    private readonly IDesktop _system;
    private readonly Storage _storage;
    public Workspace Data { get; private set; }
    public string ArtworkFolder => _storage.Artwork;
    public Desktop Snapshot { get; private set; }
    public DesktopLayout Draft { get; private set; }
    public string? Notice => Data.Pending != null
        ? "A change was interrupted. Choose Restore to recover the previous photos or keep the current ones."
        : _storage.Notice;

    public EditorSession(IDesktop system, Storage storage)
    {
        _system = system;
        _storage = storage;
        Snapshot = system.Read();
        Data = storage.Load();
        Data.Observe(Snapshot);
        Draft = Data.Applied.Copy();
        Draft.FitTo(Snapshot);
    }

    public void Update(Action<Workspace> edit)
    {
        var next = DesktopLayout.JsonCopy(Data);
        edit(next);
        _storage.Save(next);
        Data = next;
    }

    public void Load(DesktopLayout profile)
    {
        var next = profile.Copy();
        // A partial profile should leave other connected screens exactly as they are.
        var previous = Data.Applied.Copy();
        foreach (var screen in Snapshot.Displays)
            if (!next.Screens.ContainsKey(screen.Id) && previous.Group(screen.Id) == null)
                next.Screens[screen.Id] = previous.Screens[screen.Id];
        next.FitTo(Snapshot);
        _ = new Scene(next, Snapshot);
        Draft = next;
    }

    // A monitor can disappear while its draft is open. Keep those edits eligible for
    // saving or discarding, while only offering connected targets for Apply.
    private IEnumerable<string> ChangedIds() => Draft.Screens.Keys.Where(id => !Draft.SameTarget(Data.Applied, id));
    public bool HasEdits => ChangedIds().Any();

    public HashSet<string> Dirty()
    {
        var connected = Draft.Expand(ChangedIds(), Data.Applied);
        connected.RemoveWhere(id => Snapshot.Find(id) == null);
        return connected;
    }

    public HashSet<string> Selected(string id)
    {
        var dirty = Dirty();
        dirty.IntersectWith(Draft.Expand([id], Data.Applied));
        return dirty;
    }

    public void Discard(string? id = null)
    {
        if (id == null) Draft = Data.Applied.Copy();
        else Draft.ReplaceFrom(Data.Applied, Draft.Expand([id], Data.Applied));
        Draft.FitTo(Snapshot);
    }

    public void KeepCurrent(string id)
    {
        var ids = Draft.Expand([id], Data.Applied);
        var next = Data.Applied.Copy();
        var saved = new Scene(next, Snapshot).Pieces.Where(p => ids.Contains(p.Display.Id));
        if (saved.Any(p => p.Picture.Path.Length > 0 && !File.Exists(p.Picture.Path)))
        {
            // The original was moved after applying. Use the exact output Windows is still showing.
            Verify(ids.Where(i => Snapshot.Find(i) != null));
            foreach (var d in Snapshot.Displays.Where(d => ids.Contains(d.Id)))
            {
                if (d.Wallpaper.Length > 0 && !File.Exists(d.Wallpaper))
                    throw new IOException($"Locate the missing picture for {d.Name}. Windows no longer has a readable file.");
                next.Unlink(d.Id);
                next.Screens[d.Id] = Assignment.Current(d, Snapshot);
            }
            Update(state => state.Applied.ReplaceFrom(next, ids));
        }
        Draft.ReplaceFrom(next, ids);
    }

    public void Refresh()
    {
        var next = _system.Read();
        var keep = Draft.Expand(ChangedIds(), Data.Applied);
        var oldDraft = Draft;
        Data.Observe(next);
        var replacement = Data.Applied.Copy();
        keep = replacement.Expand(keep, oldDraft);
        replacement.ReplaceFrom(oldDraft, keep);
        // A disconnected profile assignment can be mapped explicitly when its device returns.
        foreach (var entry in oldDraft.Screens)
            if (!replacement.Screens.ContainsKey(entry.Key)) replacement.Screens.Add(entry.Key, entry.Value);
        replacement.FitTo(next);
        Snapshot = next;
        Draft = replacement;
    }

    private void Verify(IEnumerable<string> targets)
    {
        var current = _system.Read();
        if (current.BlockReason != null) throw new InvalidOperationException(current.BlockReason);
        if (!Snapshot.SameWallpaper(current, targets))
            throw new InvalidOperationException("Windows changed the layout or the wallpaper. Refresh the displays and review your draft.");
    }

    public async Task ApplyAsync(IEnumerable<string> requested)
    {
        if (Data.Pending != null) throw new InvalidOperationException("Use Restore before applying more changes.");
        var draft = Draft.Copy();
        var ids = draft.Expand(requested, Data.Applied);
        ids.RemoveWhere(id => Snapshot.Find(id) == null);
        if (ids.Count == 0) throw new InvalidOperationException("Select a connected display to apply.");
        Verify(ids);
        var desktop = Snapshot;
        using var batch = new RenderBatch(_storage);
        var point = await ImagingWorker.Run(() =>
        {
            var files = Renderer.Export(draft, desktop, ids, batch);
            return Prepare(desktop, files, batch);
        });
        Verify(ids);
        Commit(point, draft, batch, undo: false);
    }

    private RestorePoint Prepare(Desktop desktop, Dictionary<string, string> outputs, RenderBatch batch)
    {
        var point = new RestorePoint { After = outputs, Previous = Data.Applied.Copy() };
        foreach (var id in outputs.Keys)
        {
            var display = desktop.Find(id) ?? throw new InvalidOperationException("Reconnect the missing display.");
            point.Bounds[id] = display.Bounds;
            var old = display.Wallpaper;
            if (old.Length == 0) old = Renderer.Solid(batch, display, desktop.Color);
            if (!File.Exists(old))
                throw new IOException($"The current picture for {display.Name} is unavailable. Restore the original file before applying so Undo can work.");
            point.Before[id] = old;
        }
        return point;
    }

    public async Task RestoreAsync()
    {
        var restore = Data.Pending ?? Data.Undo ?? throw new InvalidOperationException("There is no earlier wallpaper set to restore.");
        var ids = restore.Before.Keys.ToHashSet();
        Verify(ids);
        foreach (var id in ids)
        {
            var display = Snapshot.Find(id);
            if (display == null || display.Bounds != restore.Bounds[id])
                throw new InvalidOperationException("Reconnect the original displays and restore their previous arrangement to undo this change.");
            if (!string.Equals(display.Wallpaper, restore.After[id], StringComparison.OrdinalIgnoreCase) &&
                !(Data.Pending != null && string.Equals(display.Wallpaper, restore.Before[id], StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Windows changed the picture on {display.Name} outside Triptych. It will be left alone.");
            if (!File.Exists(restore.Before[id]))
                throw new IOException($"The previous file for {display.Name} is missing. Nothing was changed.");
        }
        var desktop = Snapshot;
        using var batch = new RenderBatch(_storage);
        var point = await ImagingWorker.Run(() => Prepare(desktop, restore.Before, batch));
        Verify(ids);
        Commit(point, restore.Previous, batch, undo: true);
    }

    // If the old hardware or files are permanently unavailable, allow the user to
    // accept the actual desktop. Never push a stale restore point into Windows.
    public void KeepAfterInterruption()
    {
        var point = Data.Pending ?? throw new InvalidOperationException("There is no interrupted change.");
        Refresh();
        var affected = Draft.Expand(point.Before.Keys, Data.Applied);
        Update(state =>
        {
            state.Pending = null;
            state.Undo = null;
            foreach (var id in point.Before.Keys)
            {
                // Re-read the exact Windows file, even for a display that reconnects later.
                state.Applied.Unlink(id);
                state.LastFiles.Remove(id);
                if (Snapshot.Find(id) == null)
                    state.UnconfirmedFiles[id] = [point.Before[id], point.After[id]];
            }
            state.Observe(Snapshot);
        });
        Draft.ReplaceFrom(Data.Applied, affected);
        Draft.FitTo(Snapshot);
    }

    private void Commit(RestorePoint point, DesktopLayout nextLayout, RenderBatch batch, bool undo)
    {
        var ids = point.After.Keys.ToHashSet();
        var oldData = Data;
        var staged = DesktopLayout.JsonCopy(Data);
        staged.Pending = point;
        _storage.Save(staged); // Crash recovery is durable before the first Windows write.
        batch.Retain();
        var written = new List<string>();
        try
        {
            foreach (var (id, file) in point.After)
            {
                written.Add(id);
                _system.SetWallpaper(id, file);
            }
            var actual = _system.Read();
            if (!Snapshot.SameLayout(actual) || point.After.Any(pair =>
                !string.Equals(actual.Find(pair.Key)?.Wallpaper, pair.Value, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Windows did not retain all requested pictures.");
            var finished = DesktopLayout.JsonCopy(oldData);
            finished.Pending = null;
            finished.Undo = undo ? null : point;
            finished.Applied.ReplaceFrom(nextLayout, ids);
            foreach (var pair in point.After) finished.LastFiles[pair.Key] = pair.Value;
            var draft = Draft.Copy();
            draft.ReplaceFrom(finished.Applied, ids);
            _storage.Save(finished);
            Data = finished;
            Draft = draft;
            Snapshot = actual;
        }
        catch (Exception failure)
        {
            var errors = new List<string>();
            foreach (var id in written.AsEnumerable().Reverse())
            {
                try
                {
                    var current = _system.Read().Find(id) ?? throw new InvalidOperationException("Disconnected");
                    if (string.Equals(current.Wallpaper, point.After[id], StringComparison.OrdinalIgnoreCase))
                        _system.SetWallpaper(id, point.Before[id]);
                    var restored = _system.Read().Find(id)?.Wallpaper;
                    if (!string.Equals(restored, point.Before[id], StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(restored, Snapshot.Find(id)?.Wallpaper, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Windows did not restore the previous picture.");
                }
                catch (Exception) { errors.Add(Snapshot.Find(id)!.Name); }
            }
            if (errors.Count == 0)
            {
                _storage.Save(oldData);
                throw new InvalidOperationException($"The previous wallpapers are in place. {failure.Message}", failure);
            }
            Data = staged;
            Refresh();
            throw new InvalidOperationException($"Use Restore to recover {string.Join(", ", errors)}. {failure.Message}", failure);
        }
        _storage.Clean(Data, Draft);
    }
}
