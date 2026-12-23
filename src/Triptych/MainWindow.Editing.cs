using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Triptych;

public partial class MainWindow
{
    private string? PickFile()
    {
        var open = new OpenFileDialog { Title = "Choose a saved photo", Filter = PhotoReader.Filter, CheckFileExists = true };
        return open.ShowDialog(this) == true ? open.FileName : null;
    }

    private void ChoosePhoto(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (!ChooseButton.IsEnabled) return;
        var file = PickFile();
        if (file != null) ChooseFile(file);
    });

    internal void ChooseFile(string file, Piece? destination = null)
    {
        var piece = destination ?? Selected;
        if (piece.Paused) throw new InvalidOperationException("Unlink the paused span before changing the photo.");
        _ = PhotoReader.Read(file, 1280);
        var previous = piece.Picture.Path;
        // Discover replaces only its explicit destination. The editor's Locate command
        // additionally repairs other references to the same missing original.
        bool locate = destination == null && Map.Cache.Error(previous) != null;
        _session.Update(data =>
        {
            var existing = data.Photo(previous);
            data.RememberPhoto(file);
            if (locate && existing != null && !string.Equals(previous, file, StringComparison.OrdinalIgnoreCase))
            {
                data.Photo(file)!.Link ??= existing.Link;
                data.Library.Remove(existing);
            }
        });
        piece.Picture.Path = file;
        if (locate)
        {
            foreach (var photo in Draft.Pictures().Where(p => string.Equals(p.Path, previous, StringComparison.OrdinalIgnoreCase)))
                photo.Path = file;
        }
        else piece.Picture.ResetCrop();
        Map.Multi.Clear();
        Rebuild(true, locate ? "Photo located in this draft. Save the profile to remember the new path." : null,
            destination?.Display.Id, destination?.Address);
    }

    private void FramingChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing) return;
        if (sender == Zoom) Selected.Picture.Zoom = e.NewValue / 100;
        if (sender == Dimmer) Selected.Picture.Dim = (int)Math.Round(e.NewValue);
        UpdateInspector();
    }

    private void SetFill(object sender, RoutedEventArgs e) { Selected.Picture.Mode = WallpaperPosition.Fill; UpdateInspector(); }
    private void SetFit(object sender, RoutedEventArgs e) { Selected.Picture.Mode = WallpaperPosition.Fit; UpdateInspector(); }
    private void ResetCrop(object sender, RoutedEventArgs e) { Selected.Picture.ResetCrop(); UpdateInspector(); }

    private void MatteSettings(object sender, RoutedEventArgs e)
    {
        var picture = Selected.Picture;
        picture.Matte = Ui.Color(this, "Matte color", picture.Matte);
        UpdateInspector();
    }

    private void PickTarget(object sender, RoutedEventArgs e) => Ui.OpenMenu(TargetPicker,
        Scene.Pieces.Select<Piece, (string, Action?)>(p => ($"{p.Label}    ·    {p.Area.Size}", () => { SelectPiece(p, false); Map.Focus(); })).ToArray());

    private void SplitVertical(object sender, RoutedEventArgs e) => Guard(() => Split(Axis.Vertical));
    private void SplitHorizontal(object sender, RoutedEventArgs e) => Guard(() => Split(Axis.Horizontal));

    internal void Split(Axis axis)
    {
        var piece = Selected;
        if (piece.Leaf == null || piece.Address.Length >= 20) return;
        int length = axis == Axis.Vertical ? piece.Area.Width : piece.Area.Height;
        piece.Leaf.Split(axis, length / 2, piece.Area);
        Rebuild(false, "Drag the divider or enter a pixel position. Each side has its own photo.", piece.Display.Id, piece.Address + "A");
    }

    private void ChooseEdge(object sender, RoutedEventArgs e) => Ui.OpenMenu(CutPicker, Scene.Edges
        .Where(edge => edge.Display == Selected.Display)
        .Select<Edge, (string, Action?)>(edge => ($"{edge.Display.Number}{edge.Address}   ·   {edge.Cut.Axis}   ·   {edge.At} px", () => SelectEdge(edge))).ToArray());

    private void CutMoved(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || Map.Divider is not { } edge) return;
        edge.Cut.Move((int)Math.Round(e.NewValue), edge.Area);
        Rebuild(false);
    }

    private void CutEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { CommitCut(); e.Handled = true; }
        if (e.Key == Key.Escape && Map.Divider != null) { CutAt.Text = Map.Divider.At.ToString(); Map.Focus(); e.Handled = true; }
    }

    private void CutExit(object sender, KeyboardFocusChangedEventArgs e) => CommitCut();

    private void CommitCut()
    {
        if (_syncing || Map.Divider is not { } edge || CutAt.Text == edge.At.ToString()) return;
        if (!int.TryParse(CutAt.Text, out int px) || px < edge.Cut.Minimum || px > edge.Cut.Maximum(edge.Area))
        {
            CutAt.Text = edge.At.ToString();
            UpdateActions($"Choose a position from {edge.Cut.Minimum} to {edge.Cut.Maximum(edge.Area)} pixels.");
            return;
        }
        edge.Cut.Move(px, edge.Area);
        Rebuild(false);
    }

    private void SeparatorSettings(object sender, RoutedEventArgs e)
    {
        if (Map.Divider == null) return;
        var cut = Map.Divider.Cut;
        var prompt = new Prompt(this, "Region separator", "Set the width to zero to hide the line in the wallpaper. The editor still shows a draggable guide.", "Done");
        var width = prompt.TextField("Width in pixels", cut.Width.ToString());
        var tone = Ui.Button("Change color");
        string hex = cut.Color;
        var swatch = new Border
        {
            Width = 42,
            Height = 24,
            Background = Renderer.Brush(hex),
            Margin = new Thickness(0, 0, 12, 0),
            BorderThickness = new Thickness(1),
            BorderBrush = Renderer.Brush("#70859A"),
            CornerRadius = new CornerRadius(4)
        };
        tone.Click += (_, _) => { hex = Ui.Color(prompt, "Separator color", hex); swatch.Background = Renderer.Brush(hex); };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        line.Children.Add(swatch);
        line.Children.Add(tone);
        prompt.Fields.Children.Add(line);
        prompt.Validate = () =>
        {
            if (!int.TryParse(width.Text, out var pixels) || pixels is < 0 or > 100)
                throw new ArgumentException("Enter a width between 0 and 100 pixels.");
            cut.Width = pixels;
            cut.Color = hex;
            return true;
        };
        if (prompt.ShowDialog() == true) UpdateInspector();
    }

    private void Merge(object sender, RoutedEventArgs e)
    {
        if (Map.Divider is not { } edge) return;
        var prompt = new Prompt(this, "Remove divider", "Choose which side to keep. The preview will expand that side to fill the combined area.", "Merge");
        var choices = new List<RadioButton>();
        foreach (var (node, index) in new[] { (edge.Cut.First, 0), (edge.Cut.Second, 1) })
        {
            var side = edge.Vertical ? (index == 0 ? "Left" : "Right") : (index == 0 ? "Top" : "Bottom");
            var name = node.Cut == null ? (node.Picture.Path.Length == 0 ? "Solid color" : Path.GetFileName(node.Picture.Path))
                : $"{node.Pictures().Count()} regions";
            var choice = new RadioButton
            {
                Content = new TextBlock { Text = $"{side}   ·   {name}", TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 350 },
                Margin = new Thickness(0, 12, 0, 0),
                IsChecked = Selected.Address.StartsWith(edge.Address + (index == 0 ? "A" : "B"), StringComparison.Ordinal)
            };
            prompt.Fields.Children.Add(choice);
            choices.Add(choice);
        }
        if (prompt.ShowDialog() != true) return;
        edge.Parent.Merge(choices[0].IsChecked == true);
        Rebuild(true, null, edge.Display.Id, edge.Address);
    }

    private void OpenScreenMenu(object sender, RoutedEventArgs e)
    {
        var choices = new List<(string, Action?)>
        {
            ("Reset selected screen or span", () => ResetScreen(this, new())),
            ("Match a disconnected display…", Draft.Screens.Keys.Any(id => Desktop.Find(id) == null) ? Reassign : null)
        };
        Ui.OpenMenu(ScreenMenu, choices.ToArray());
    }

    private void ResetScreen(object sender, RoutedEventArgs e)
    {
        var ids = Draft.Expand([Selected.Display.Id], _session.Data.Applied);
        if (ids.Count > 1 && !Prompt.Confirm(this, "Restore this group?", $"Reset the pending changes for displays {Numbers(ids)} together?", "Reset")) return;
        Guard(() =>
        {
            if (sender == KeepCurrent) _session.KeepCurrent(Selected.Display.Id);
            else _session.Discard(Selected.Display.Id);
            Map.Multi.Clear();
            Rebuild(true, "Restored the current screen settings in the preview.");
        });
    }

    private void Reassign()
    {
        var missing = Draft.Screens.Where(p => Desktop.Find(p.Key) == null).ToArray();
        var connected = Desktop.Displays.Where(d => Draft.Group(d.Id) == null).ToArray();
        if (connected.Length == 0) { Prompt.Alert(this, "Unlink the destination screen before matching it.", "No independent screens"); return; }
        var prompt = new Prompt(this, "Match a replacement display", "Match by name and resolution. This replaces the destination's draft. Windows stays unchanged until Apply.", "Match");
        var from = new ComboBox { ItemsSource = missing.Select(m => $"{m.Value.Name}   ·   {m.Value.Bounds.Size}").ToList(), SelectedIndex = 0 };
        var to = new ComboBox { ItemsSource = connected.Select(d => $"{d.Label}   ·   {d.Bounds.Size}").ToList(), SelectedIndex = 0 };
        prompt.Fields.Children.Add(Ui.Label("Missing display"));
        prompt.Fields.Children.Add(from);
        prompt.Fields.Children.Add(Ui.Label("Use instead"));
        prompt.Fields.Children.Add(to);
        if (prompt.ShowDialog() != true) return;
        var destination = connected[to.SelectedIndex];
        Guard(() =>
        {
            var draft = Draft.Copy();
            draft.Reassign(missing[from.SelectedIndex].Key, destination, Desktop);
            _session.Load(draft);
            Map.Multi.Clear();
            Rebuild(true, "Matched in the preview. Save the profile to remember this assignment.", destination.Id);
        });
    }
}
