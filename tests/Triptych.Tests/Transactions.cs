using System.IO;

namespace Triptych.Tests;

internal static partial class Program
{
    private sealed class FakeDesktop(Desktop desk) : IDesktop
    {
        public Desktop Live { get; set; } = desk;
        public List<string> Writes { get; } = [];
        public HashSet<int> FailAt { get; set; } = [];
        public Desktop Read() => Live;

        public void SetWallpaper(string monitorId, string path)
        {
            Writes.Add(monitorId);
            if (FailAt.Contains(Writes.Count)) throw new IOException("Simulated transaction failure");
            Check(!string.IsNullOrEmpty(monitorId) && File.Exists(path), "Every write requires an ID and prepared image.");
            Live = Live with { Displays = Live.Displays.Select(d => d.Id == monitorId ? d with { Wallpaper = path } : d).ToList() };
        }
    }

    private static void Transactions()
    {
        var file = Pattern("original", 320, 180);
        var desktop = new Desktop([
            new("hp",3,"HP",new(-90,-29,90,160),file),
            new("acer",1,"Acer",new(0,0,160,90),file),
            new("wide",2,"Wide",new(160,0,220,90),file)
        ]);
        var system = new FakeDesktop(desktop);
        var store = new Storage(Path.Combine(Root, "transaction"));
        var session = new EditorSession(system, store);
        Check(session.Dirty().Count == 0, "First launch must not mark anything for apply.");
        session.Draft.Screens["hp"].Root.Picture.Dim = 28;
        session.Draft.Screens["wide"].Root.Picture.Dim = 40;
        session.Update(data =>
        {
            data.StoreProfile("Weekend", session.Draft);
            data.RememberPhoto(file);
            data.Photo(file)!.Link = WebLinks.Parse("https://example.com/post/1", false);
            data.RememberPhoto(file.ToUpperInvariant());
        });
        Check(system.Writes.Count == 0, "Saving profiles or adding sources must not apply.");
        Check(store.Load().Library.Count == 1 && store.Load().Photo(file)?.Link != null, "Source retained after duplicate import.");
        Check(WebLinks.Parse("r/multiwall") == "https://www.reddit.com/r/multiwall/", "Community normalization.");
        foreach (var bad in new[] { "file:///C:/a.exe", "http://example.com", "https://user:secret@example.com", "shell:appsFolder" })
            Throws<ArgumentException>(() => WebLinks.Parse(bad), "Non-HTTPS or credential link accepted.");
        Throws<ArgumentException>(() => session.Update(s => s.StoreProfile("WEEKEND", session.Draft)), "Duplicate profile name.");
        session.ApplyAsync(session.Selected("hp")).GetAwaiter().GetResult();
        Check(system.Writes.SequenceEqual(["hp"]), "Partial apply touched only HP.");
        Check(session.Dirty().SetEquals(["wide"]), "Unrelated draft lost.");
        Check(File.Exists(store.Load().LastFiles["hp"]), "Expected output missing.");
        session = new EditorSession(system, store);
        Check(!session.Dirty().Any() && session.Data.Undo != null, "Relaunch recovery and clean state.");
        session.RestoreAsync().GetAwaiter().GetResult();
        Check(system.Live.Find("hp")?.Wallpaper == file && session.Data.Undo == null, "Undo across launches.");
        session.Load(session.Data.Profiles.Single().Layout);
        Check(system.Writes.Count == 2 && session.Dirty().SetEquals(["hp", "wide"]), "Load is preview-only.");
        session.Draft.Screens["wide"].Root.Picture.Path = Path.Combine(Root, "moved.jpg");
        var priorFiles = Directory.GetFiles(store.Output).ToHashSet();
        Throws<FileNotFoundException>(() => session.ApplyAsync(session.Dirty()).GetAwaiter().GetResult(), "Moved source wasn't rejected.");
        Check(system.Writes.Count == 2, "Preparation failed after a wallpaper had changed.");
        Check(priorFiles.SetEquals(Directory.GetFiles(store.Output)), "Aborted render leaked new files or deleted existing ones.");
        session.Draft.Screens["wide"].Root.Picture.Path = file;
        system.Writes.Clear();
        system.FailAt = [2];
        Throws<InvalidOperationException>(() => session.ApplyAsync(session.Dirty()).GetAwaiter().GetResult(), "Injected failure was ignored.");
        Check(system.Live.Displays.All(d => d.Wallpaper == file) && system.Writes.Count == 3, "Rollback failed.");
        Check(store.Load().Pending == null, "Unexpected journal after successful rollback.");
        system.Writes.Clear();
        system.FailAt = [2, 3];
        Throws<InvalidOperationException>(() => session.ApplyAsync(session.Dirty()).GetAwaiter().GetResult(), "Failed rollback not reported.");
        Check(store.Load().Pending != null, "Restore point should be durable.");
        system.FailAt.Clear();
        session = new EditorSession(system, store);
        session.RestoreAsync().GetAwaiter().GetResult();
        Check(system.Live.Displays.All(d => d.Wallpaper == file) && store.Load().Pending == null, "Interrupted transaction restoration failed.");
        InterruptedChange(desktop, file);

        system.Writes.Clear();
        session.Draft.Link(desktop, ["acer", "wide"], new() { Path = file });
        session.Update(s => s.StoreProfile("Panorama", session.Draft));
        session.ApplyAsync(session.Selected("acer")).GetAwaiter().GetResult();
        Check(system.Writes.ToHashSet().SetEquals(["acer", "wide"]), "Linked screens applied together.");
        session.Draft.Unlink("wide");
        Check(session.Selected("wide").Count == 2, "Unlink must include both former members.");
        system.Live = system.Live with { Displays = system.Live.Displays.Take(2).ToArray() };
        Throws<InvalidOperationException>(() => session.ApplyAsync(session.Dirty()).GetAwaiter().GetResult(), "Topology race.");
        session.Refresh();
        session.Load(session.Data.Profiles.Single(p => p.Name == "Panorama").Layout);
        Check(new Scene(session.Draft, session.Snapshot).Pieces[1].Paused, "Detached span wasn't suspended.");
        system.Live = desktop;
        session.Refresh();
        Check(session.Draft.Screens.ContainsKey("hp"), "Existing screen lost on reattach.");
        session.Load(session.Data.Profiles.Single(p => p.Name == "Panorama").Layout);
        Check(new Scene(session.Draft, session.Snapshot).Pieces.All(p => !p.Paused), "Reconnected span wasn't usable.");
        var renamed = desktop with { Displays = desktop.Displays.Select(d => d.Id == "wide" ? d with { Id = "new" } : d).ToArray() };
        session.Draft.FitTo(renamed);
        Check(session.Draft.Group("new") == null, "Device names must not auto-match.");
        session.Draft.Reassign("wide", renamed.Find("new")!, renamed);
        Check(session.Draft.Group("new")?.Active(renamed) == true && !session.Draft.Screens.ContainsKey("wide"), "Explicit mapping.");

        system.Live = desktop with { Slideshow = true };
        session = new EditorSession(system, store);
        Throws<InvalidOperationException>(() => session.ApplyAsync(["hp"]).GetAwaiter().GetResult(), "Windows slideshow conflict.");
        system.Live = desktop with { Position = WallpaperPosition.Span };
        session = new EditorSession(system, store);
        Throws<InvalidOperationException>(() => session.ApplyAsync(["acer"]).GetAwaiter().GetResult(), "Native span conflict.");
        Check(File.Exists(file), "Original was deleted.");

        system.Live = desktop;
        session = new EditorSession(system, store);
        session.Draft.Screens["hp"].Root.Picture.Dim = 49;
        system.Live = desktop with { Displays = desktop.Displays.Skip(1).ToArray() };
        session.Refresh();
        session.Refresh();
        Check(session.HasEdits && session.Dirty().Count == 0, "Disconnected edits should remain savable without being applicable.");
        system.Live = desktop with
        {
            Displays = desktop.Displays.Select(d => d.Id == "hp"
            ? d with { Bounds = d.Bounds with { Y = -40 } } : d).ToArray()
        };
        session.Refresh();
        Check(session.Draft.Screens["hp"].Root.Picture.Dim == 49 && session.Dirty().SetEquals(["hp"]), "Reconnect lost an offline draft.");
        session.Discard();
        Check(session.Dirty().Count == 0, "Repositioning left a permanent dirty flag.");
        var before = store.Load();
        store.Save(before);
        File.WriteAllText(store.StatePath, "{");
        Check(store.Load().Profiles.Count == 2 && store.Notice != null, "Backup recovery.");
        Check(new Storage(Path.Combine(Root, "transaction")).Load().Profiles.Count == 2, "Restored backup vanished on second launch.");
        var damaged = store.Load();
        damaged.Profiles[0].Layout.Screens["hp"].Root.Picture.Matte = "broken";
        store.Save(damaged);
        Check(store.Load().Profiles[0].Layout.Screens["hp"].Root.Picture.Matte == desktop.Color,
            "Invalid nested photo settings must trigger backup recovery.");
        var relocated = Pattern("later-moved", 300, 170);
        var repairStore = new Storage(Path.Combine(Root, "repair"));
        session = new EditorSession(system, repairStore);
        session.Draft.Screens["hp"].Root.Picture.Path = relocated;
        session.Update(data => data.StoreProfile("Photo", session.Draft));
        session.ApplyAsync(["hp"]).GetAwaiter().GetResult();
        string actual = system.Live.Find("hp")!.Wallpaper;
        File.Move(relocated, relocated + ".moved");
        session = new EditorSession(system, repairStore);
        session.KeepCurrent("hp");
        Check(session.Draft.Screens["hp"].Root.Picture.Path == actual && !session.Dirty().Any(),
            "Keep current must recover the visible wallpaper after the source was moved.");
        Check(repairStore.Load().Profiles.Single().Layout.Screens["hp"].Root.Picture.Path == relocated,
            "Keep current must not overwrite a saved profile.");
        Console.WriteLine("PASS   Profiles, local library, apply scopes, rollback, relaunch, unplug and recovery");
    }

    private static void InterruptedChange(Desktop desktop, string photo)
    {
        var store = new Storage(Path.Combine(Root, "interrupted"));
        var system = new FakeDesktop(desktop) { FailAt = [2, 3] };
        var session = new EditorSession(system, store);
        session.Draft.Link(desktop, ["acer", "wide"], new Picture { Path = photo });
        session.Update(data => data.StoreProfile("Saved span", session.Draft));
        Throws<InvalidOperationException>(() => session.ApplyAsync(["acer"]).GetAwaiter().GetResult(),
            "Expected an interrupted write.");
        var after = system.Live;
        var offline = after.Find("acer")!;
        Check(offline.Wallpaper != photo && File.Exists(offline.Wallpaper), "Expected a partially applied panorama.");
        system.Live = after with { Displays = after.Displays.Where(d => d.Id != "acer").ToArray() };
        session = new EditorSession(system, store);
        system.Writes.Clear();
        session.Draft.Screens["hp"].Root.Picture.Dim = 41;
        Throws<InvalidOperationException>(() => session.RestoreAsync().GetAwaiter().GetResult(),
            "Restoring onto missing hardware must be blocked.");
        session.KeepAfterInterruption();
        Check(system.Writes.Count == 0 && session.Dirty().SetEquals(["hp"]), "Keeping the desktop must preserve unrelated edits and avoid writes.");
        Check(store.Load().Pending == null && store.Load().Profiles.Count == 1, "Recovery damaged the profile or failed to clear the journal.");
        session.Update(data => data.RememberPhoto(photo));
        store.Clean(session.Data, session.Draft);
        Check(File.Exists(offline.Wallpaper), "An offline screen's output was removed during recovery.");
        system.Live = after;
        session.Refresh();
        Check(session.Draft.Screens["acer"].Root.Picture.Path == offline.Wallpaper && !session.Data.UnconfirmedFiles.Any(),
            "Recovery must pick up the actual picture when a missing screen reconnects.");
    }
}
