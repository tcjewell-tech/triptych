using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Triptych;

public partial class MainWindow
{
    private void OpenPresets(object sender, RoutedEventArgs e)
    {
        var screens = Desktop.Displays;
        var wide = screens.MaxBy(d => (double)d.Bounds.Width / d.Bounds.Height)!;
        var tall = screens.FirstOrDefault(d => d.Bounds.Height > d.Bounds.Width);
        var landscapes = screens.Where(d => d.Bounds.Width >= d.Bounds.Height).ToArray();
        var pair = landscapes.Length == 2 && DesktopLayout.Connected(landscapes);
        var actions = new List<(string, Action?)>
        {
            ("One picture per display", Independent),
            ($"Split {wide.Name} in two", () => SplitPreset(wide)),
        };
        if (pair && landscapes.Length < screens.Count)
            actions.Add(($"Span displays {Numbers(landscapes.Select(d => d.Id))}", () => SpanDialog(landscapes, false)));
        if (screens.Count > 1)
            actions.Add(("Span all displays…", () => SpanDialog(screens, false)));
        if (tall != null && screens.Count == 3 && pair)
            actions.Add(($"Mixed  ·  Split {tall.Name} and span the others…", () => SpanDialog(landscapes, false, tall)));
        Ui.OpenMenu(Presets, actions.ToArray());
    }

    private void Independent()
    {
        if (Desktop.Displays.Any(d => Draft.Screens[d.Id].Root.Cut != null) &&
            !Prompt.Confirm(this, "Use a single picture per display?",
                "Unlink spans and keep the first region on each split display. Save a profile first if you want to keep this arrangement.", "Preview")) return;
        foreach (var d in Desktop.Displays)
        {
            Draft.Unlink(d.Id);
            var assignment = Draft.Screens[d.Id];
            if (assignment.Root.Cut != null)
                assignment.Root = new() { Picture = assignment.Root.Pictures().First().Copy() };
        }
        Map.Multi.Clear();
        Rebuild(true, "Each display now has its own picture.");
    }

    private void SplitPreset(Display d)
    {
        if (Draft.Screens[d.Id].Root.Cut != null &&
            !Prompt.Confirm(this, "Replace the existing split?", "Start with two equal regions using the first region's photo.", "Replace")) return;
        if (Draft.Group(d.Id) != null &&
            !Prompt.Confirm(this, "Unlink the current span?", "This will restore the independent pictures before splitting the screen.", "Unlink")) return;
        Draft.Unlink(d.Id);
        var screen = Draft.Screens[d.Id];
        screen.Root = new() { Picture = screen.Root.Pictures().First().Copy() };
        screen.Root.Split(Axis.Vertical, d.Bounds.Width / 2, d.Bounds);
        Map.Multi.Clear();
        Rebuild(true, "Pick a photo for each half or adjust the divider.", d.Id, "A");
    }

    private void Span(object sender, RoutedEventArgs e)
    {
        var screens = Desktop.Displays.Where(d => Draft.Group(d.Id) == null).ToArray();
        var initial = Map.Multi.Count >= 2 ? screens.Where(d => Map.Multi.Contains(d.Id)).ToArray() :
            screens.Where(d => d.Id == Selected.Display.Id).Concat(screens
                .Where(d => d.Bounds.Touches(Selected.Display.Bounds))
                .OrderBy(d => Math.Abs(d.Bounds.Height - Selected.Display.Bounds.Height))
                .Take(1)).ToArray();
        SpanDialog(initial, true);
    }

    private void SpanDialog(IReadOnlyList<Display> initial, bool chooseScreens, Display? alsoSplit = null)
    {
        var candidates = chooseScreens ? Desktop.Displays.Where(d => Draft.Group(d.Id) == null).ToList() : initial.ToList();
        var message = alsoSplit == null
            ? "Frame a single picture across neighboring displays. Unlink to return to the independent pictures and splits."
            : $"Split {alsoSplit.Name} into two stacked regions and span the two horizontal displays.";
        var modal = new Prompt(this, alsoSplit == null ? "Span displays" : "Mixed layout", message, "Preview", 540);
        var checks = new Dictionary<Display, CheckBox>();
        modal.Fields.Children.Add(Ui.Label("Displays in the panorama"));
        var summary = Ui.Description("");
        summary.Margin = new Thickness(0, 8, 0, 4);
        Display[] Members() => checks.Where(c => c.Value.IsChecked == true).Select(c => c.Key).ToArray();
        void Describe()
        {
            var current = Members();
            var connected = DesktopLayout.Connected(current);
            summary.Text = connected
                ? $"Panorama   ·   {Box.Union(current.Select(d => d.Bounds)).Size} pixels"
                : "Select two or more displays with a shared edge.";
            summary.Foreground = (Brush)FindResource(connected ? "Sky" : "Amber");
        }

        foreach (var d in candidates)
        {
            var check = new CheckBox
            {
                Content = $"{d.Label}   ·   {d.Bounds.Size}",
                IsChecked = initial.Contains(d),
                Margin = new Thickness(0, 2, 0, 0),
                IsEnabled = chooseScreens
            };
            check.Click += (_, _) => Describe();
            checks.Add(d, check);
            modal.Fields.Children.Add(check);
        }
        modal.Fields.Children.Add(summary);
        Describe();

        var pictures = Scene.Pieces.OrderByDescending(p => p == Selected)
            .Where(p => Map.Cache.Get(p.Picture.Path) != null && !p.Paused)
            .Select(p => p.Picture.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        modal.Fields.Children.Add(Ui.Label("Photo to use"));
        var photo = new Image { Width = 116, Height = 72, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 12, 0) };
        var choices = new ComboBox { MinWidth = 120, MaxWidth = 322, HorizontalAlignment = HorizontalAlignment.Stretch };
        var choose = Ui.Button("Choose another photo…");
        choose.Margin = new Thickness(0, 7, 0, 0);
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(choices);
        stack.Children.Add(choose);
        var row = new DockPanel();
        row.Children.Add(photo);
        row.Children.Add(stack);
        modal.Fields.Children.Add(row);
        choices.SelectionChanged += (_, _) =>
        {
            int index = choices.SelectedIndex;
            if (index < 0 || index >= pictures.Count) return;
            var path = pictures[index];
            try
            {
                photo.Source = (Map.Cache.Get(path) ?? PhotoReader.Read(path, 320)).Image;
                choices.ToolTip = path;
            }
            catch (Exception ex) { modal.Error(ex.Message); photo.Source = null; }
        };
        void Populate()
        {
            choices.ItemsSource = pictures.Select(path => Path.GetFileName(path)).ToList();
            if (pictures.Count != 0) choices.SelectedIndex = 0;
        }
        Populate();
        choose.Click += (_, _) =>
        {
            var open = new Microsoft.Win32.OpenFileDialog { Title = "Choose panorama photo", Filter = PhotoReader.Filter };
            if (open.ShowDialog(modal) != true) return;
            try
            {
                _ = PhotoReader.Read(open.FileName, 320);
                pictures.RemoveAll(p => string.Equals(p, open.FileName, StringComparison.OrdinalIgnoreCase));
                pictures.Insert(0, open.FileName);
                Populate();
            }
            catch (Exception ex) { modal.Error(ex.Message); }
        };
        if (alsoSplit != null && Draft.Screens[alsoSplit.Id].Root.Cut != null)
        {
            var extra = Ui.Description($"The existing split on {alsoSplit.Name} will be retained.");
            extra.Margin = new Thickness(0, 12, 0, 0);
            modal.Fields.Children.Add(extra);
        }

        var changed = Draft.Copy();
        modal.Validate = () =>
        {
            var members = Members();
            if (!DesktopLayout.Connected(members)) throw new InvalidOperationException("Choose adjacent displays for this span.");
            if (choices.SelectedIndex < 0 || photo.Source == null) throw new InvalidOperationException("Choose a local photo to continue.");
            var file = pictures[choices.SelectedIndex];
            changed = Draft.Copy();
            foreach (var d in members) changed.Unlink(d.Id);
            changed.Link(Desktop, members.Select(d => d.Id), new Picture { Path = file });
            if (alsoSplit != null)
            {
                changed.Unlink(alsoSplit.Id);
                var root = changed.Screens[alsoSplit.Id].Root;
                if (root.Cut == null) root.Split(Axis.Horizontal, alsoSplit.Bounds.Height / 2, alsoSplit.Bounds);
            }
            if (!Scene.Pieces.Any(p => p.Picture.Path == file)) _session.Update(data => data.RememberPhoto(file));
            return true;
        };
        if (modal.ShowDialog() != true) return;
        _session.Load(changed);
        Map.Multi.Clear();
        Rebuild(true, "Drag the picture on either screen to move the entire panorama.", Members()[0].Id);
    }

    private void Unlink(object sender, RoutedEventArgs e)
    {
        Draft.Unlink(Selected.Display.Id);
        Map.Multi.Clear();
        Rebuild(true, "Restored the independent photos and splits.", Selected.Display.Id);
    }
}
