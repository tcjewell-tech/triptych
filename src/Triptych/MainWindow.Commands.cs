using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Triptych;

public partial class MainWindow
{
    private static string Fingerprint(DesktopLayout layout) => JsonSerializer.Serialize(layout, Storage.Json);
    private bool MatchesSavedProfile() => _profile != null && _profileBaseline == Fingerprint(Draft);

    private void ShowProfiles(object sender, RoutedEventArgs e)
    {
        var choices = new List<(string, Action?)> { ("Current desktop", () => DiscardChanges(this, new())) };
        foreach (var profile in _session.Data.Profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            choices.Add((profile.Name, () => LoadProfile(profile)));
        choices.Add(("", null));
        choices.Add(("Save as new profile…", () => SaveNewProfile()));
        Ui.OpenMenu(ProfilePicker, choices.ToArray());
    }

    private void LoadProfile(Profile profile)
    {
        if (_session.HasEdits && !MatchesSavedProfile() &&
            !Prompt.Confirm(this, "Replace the current draft?", "The saved profile will open in preview. Unapplied edits in the current draft will be discarded.", "Load")) return;
        Guard(() =>
        {
            _session.Load(profile.Layout);
            _profile = profile.Name;
            _profileBaseline = Fingerprint(Draft);
            Map.Multi.Clear();
            Rebuild(true, $"Previewing {profile.Name}. Apply when you're ready.", Desktop.Primary.Id);
        });
    }

    private void ManageProfiles(object sender, RoutedEventArgs e)
    {
        bool saved = _profile != null;
        Ui.OpenMenu(ProfileMenu,
            ("Save profile     Ctrl+S", SaveProfile),
            ("Save as new profile…", () => SaveNewProfile()),
            ("Rename…", saved ? RenameProfile : null),
            ("Duplicate…", saved ? () => SaveNewProfile(_profile + " copy") : null),
            ("", null), ("Delete profile…", saved ? DeleteProfile : null));
    }

    private void SaveAs(object sender, RoutedEventArgs e) => SaveNewProfile();

    private bool SaveNewProfile(string suggestion = "")
    {
        var name = Prompt.Text(this, "Save a profile", "Name", suggestion, "Save", value =>
        {
            _session.Update(data => data.StoreProfile(value, Draft));
            return value;
        }, "Keep the display layout, chosen files, framing and dividers together. The original photos stay where you saved them.");
        if (name == null) return false;
        _profile = name;
        _profileBaseline = Fingerprint(Draft);
        UpdateInspector($"Saved “{name}”. Your desktop hasn't changed.");
        return true;
    }

    private void SaveProfile()
    {
        if (_profile == null) { SaveNewProfile(); return; }
        Guard(() =>
        {
            _session.Update(data => data.StoreProfile(_profile, Draft, _profile));
            _profileBaseline = Fingerprint(Draft);
            UpdateInspector($"Updated “{_profile}”.");
        });
    }

    private void RenameProfile()
    {
        var current = _session.Data.Profiles.Single(p => p.Name == _profile);
        var name = Prompt.Text(this, "Rename profile", "Name", current.Name, "Rename", value =>
        {
            _session.Update(data => data.StoreProfile(value, current.Layout, current.Name));
            return value;
        });
        if (name == null) return;
        _profile = name;
        UpdateInspector();
    }

    private void DeleteProfile()
    {
        if (!Prompt.Confirm(this, "Delete this profile?", $"Remove “{_profile}” from Triptych? Your original pictures and desktop won't change.", "Delete")) return;
        Guard(() =>
        {
            _session.Update(data => data.Profiles.RemoveAll(p => p.Name == _profile));
            _profile = _profileBaseline = null;
            UpdateInspector("Profile removed. The preview is still available.");
        });
    }

    private void DiscardChanges(object sender, RoutedEventArgs e)
    {
        if (_session.HasEdits && !MatchesSavedProfile() &&
            !Prompt.Confirm(this, "Discard changes?", "Return the preview to the current desktop. Your saved profiles will stay available.", "Discard")) return;
        _session.Discard();
        Map.Multi.Clear();
        _profile = _profileBaseline = null;
        Rebuild(true, "Preview reset to the applied desktop.");
    }

    private void ApplyChoice(object sender, RoutedEventArgs e)
    {
        var ids = _session.Selected(Selected.Display.Id);
        if (Map.Multi.Count > 1)
            foreach (var id in Map.Multi) ids.UnionWith(_session.Selected(id));
        var selected = ids.Count == 0 ? "No changes on selection" : $"Only displays {Numbers(ids)}";
        var dirty = _session.Dirty();
        var valid = ids.Count > 0 && !Scene.Pieces.Any(p => ids.Contains(p.Display.Id) &&
            (p.Paused || Map.Cache.Error(p.Picture.Path) != null));
        Ui.OpenMenu(ScopeButton, (selected, valid ? () => Apply(ids) : null),
            ($"All changes    ·    {Numbers(dirty)}", ApplyButton.IsEnabled ? () => Apply(dirty) : null));
    }

    private void ApplyAll(object sender, RoutedEventArgs e)
    {
        if (ApplyButton.IsEnabled) Apply(_session.Dirty());
    }

    private void UndoApply(object sender, RoutedEventArgs e)
    {
        var restore = _session.Data.Pending ?? _session.Data.Undo;
        if (restore == null) return;
        string warning = _session.Dirty().Overlaps(restore.Before.Keys) ?
            " This will also replace pending edits on those screens." : "";
        var names = restore.Before.Keys.Select(id => Desktop.Find(id)?.Label ??
            (restore.Previous.Screens.GetValueOrDefault(id)?.Name ?? "Display") + " (disconnected)");
        var dialog = new Prompt(this, "Restore the previous wallpapers?",
            $"Restore the previous pictures on {string.Join(", ", names)}.{warning}", "Restore", 540);
        bool keep = false;
        if (_session.Data.Pending != null)
        {
            var accept = Ui.Button("Keep current…", "Quiet");
            accept.Click += (_, _) => { keep = true; dialog.DialogResult = false; };
            dialog.Extras.Children.Add(accept);
        }
        if (dialog.ShowDialog() != true)
        {
            if (keep && Prompt.Confirm(this, "Keep the current wallpapers?",
                "Leave Windows as it is and clear the interrupted change and Undo history. The affected screens will use the files Windows is showing. Saved profiles stay available.",
                "Keep current"))
                Guard(() =>
                {
                    _session.KeepAfterInterruption();
                    _profile = _profileBaseline = null;
                    Map.Multi.Clear();
                    Rebuild(true, "Kept the current Windows wallpapers.");
                });
            return;
        }
        Apply(restore.Before.Keys.ToHashSet(), true);
    }

    private async void Apply(HashSet<string> ids, bool restore = false)
    {
        if (_busy || ids.Count == 0) return;
        _busy = true;
        Shell.IsEnabled = false;
        Mouse.OverrideCursor = Cursors.Wait;
        Status.Text = restore ? "Restoring previous wallpapers…" : "Rendering at full resolution…";
        try
        {
            if (restore) await _session.RestoreAsync();
            else await _session.ApplyAsync(ids);
            Map.Multi.Clear();
            if (restore) _profile = _profileBaseline = null;
            Rebuild(true, $"{(restore ? "Restored" : "Applied")} on {(ids.Count == 1 ? "display" : "displays")} {Numbers(ids)}." +
                (_session.Dirty().Count > 0 ? " Other edits are still in preview." : ""));
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;
            Prompt.Alert(this, ex.Message, restore ? "Couldn’t restore all wallpapers" : "Couldn’t apply the layout");
            Guard(() => Rebuild(true));
        }
        finally
        {
            Mouse.OverrideCursor = null;
            Shell.IsEnabled = true;
            _busy = false;
        }
    }

    private void Identify(object sender, RoutedEventArgs e)
    {
        foreach (var d in Desktop.Displays)
        {
            var overlay = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowActivated = false,
                Topmost = true,
                ShowInTaskbar = false,
                Owner = this,
                Width = 238,
                Height = 138,
                WindowStartupLocation = WindowStartupLocation.Manual,
                IsHitTestVisible = false
            };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = d.Number.ToString(),
                FontSize = 62,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                Foreground = (Brush)FindResource("Sky")
            });
            stack.Children.Add(new TextBlock
            {
                Text = d.Name,
                FontSize = 17,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Brushes.White
            });
            overlay.Content = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(235, 15, 21, 29)),
                Child = stack
            };
            overlay.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(overlay).Handle;
                PlaceOverlay(hwnd, d.Bounds);
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.7) };
            timer.Tick += (_, _) => { timer.Stop(); overlay.Close(); };
            overlay.Closed += (_, _) => timer.Stop();
            overlay.Show();
            timer.Start();
        }
    }

    private static void PlaceOverlay(nint hwnd, Box bounds)
    {
        const uint noActivate = 0x10, noZOrder = 4;
        SetWindowPos(hwnd, 0, bounds.X + (bounds.Width - 238) / 2, bounds.Y + (bounds.Height - 138) / 2, 238, 138, noActivate | noZOrder);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
