using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Triptych;

internal sealed record LibraryTile(string Path, BitmapSource? Thumbnail, string Detail, string FitText, bool Enlarged, double Visible)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string FitColor => Thumbnail == null || Enlarged ? "#FFD09A" : "#86D6FF";

    public static LibraryTile Read(string path, DiscoverTarget destination)
    {
        try
        {
            var photo = PhotoReader.Read(path, 368);
            var frame = Framing.Calculate(new Picture(), photo.Width, photo.Height, destination.Bounds, destination.Visible);
            var enlarged = frame.Scale > 1.005;
            var info = $"{Math.Round(frame.Visible * 100)}% visible" + (enlarged ? $"   ·   +{Math.Round(100 * (frame.Scale - 1))}% enlarged" : "");
            return new(path, photo.Image, $"{photo.Width} × {photo.Height}", info, enlarged, frame.Visible);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(path, null, "Unavailable", ex.Message, true, -1);
        }
    }
}

public partial class PhotoLibrary : Window
{
    private readonly EditorSession _session;
    private readonly DiscoverTarget _target;
    private readonly CancellationTokenSource _closing = new();
    private readonly List<LibraryTile> _tiles = [];
    private bool _loading;
    public string? ChosenPath { get; private set; }

    internal PhotoLibrary(Window owner, EditorSession session, DiscoverTarget target)
    {
        Owner = owner;
        _session = session;
        _target = target;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 32);
        Destination.Text = $"Fill preview for {target.Label}   ·   Photos needing enlargement appear last.";
        Loaded += async (_, _) => await ReadFiles(_session.Data.Library.Select(x => x.Path).ToArray(), false);
        Closed += (_, _) => _closing.Cancel();
    }

    private async Task ReadFiles(string[] files, bool import)
    {
        if (_loading) return;
        _loading = true;
        Use.IsEnabled = Link.IsEnabled = Remove.IsEnabled = Import.IsEnabled = false;
        Info.Text = "Reading selected pictures…";
        EmptyTitle.Text = "";
        var stop = _closing.Token;
        try
        {
            var result = await ImagingWorker.Run(() =>
            {
                var items = new List<LibraryTile>();
                foreach (var path in files)
                {
                    if (stop.IsCancellationRequested) break;
                    items.Add(LibraryTile.Read(path, _target));
                }
                return items;
            });
            if (stop.IsCancellationRequested) return;
            int invalid = result.Count(x => x.Thumbnail == null);
            if (import)
            {
                result.RemoveAll(x => x.Thumbnail == null);
                _session.Update(data =>
                {
                    foreach (var tile in result.AsEnumerable().Reverse()) data.RememberPhoto(tile.Path);
                });
                _tiles.RemoveAll(t => result.Any(r => string.Equals(t.Path, r.Path, StringComparison.OrdinalIgnoreCase)));
                Filter.Clear();
            }
            _tiles.InsertRange(0, result);
            Info.Text = invalid > 0 ? $"{invalid} unavailable picture(s). Check the original file or choose a JPEG or PNG." :
                "Only pictures you choose are included. Removing an entry leaves the original file in place.";
            _loading = false;
            Populate(import ? result.FirstOrDefault()?.Path : _target.Piece?.Picture.Path);
        }
        catch (Exception ex) { if (!stop.IsCancellationRequested) Info.Text = ex.Message; }
        finally { _loading = false; Import.IsEnabled = true; UpdateButtons(); }
    }

    private void Populate(string? pick = null)
    {
        if (Gallery == null || _loading || Empty == null) return;
        pick ??= (Gallery.SelectedItem as LibraryTile)?.Path;
        var filter = Filter.Text.Trim();
        var available = _tiles.Where(t => t.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        available = SortBy.SelectedIndex switch
        {
            0 => available.OrderBy(t => t.Enlarged).ThenByDescending(t => t.Visible),
            2 => available.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => available
        };
        var tiles = available.ToList();
        Gallery.ItemsSource = tiles;
        Gallery.SelectedItem = tiles.FirstOrDefault(x => x.Path == pick) ?? tiles.FirstOrDefault();
        if (Gallery.SelectedItem != null) Gallery.ScrollIntoView(Gallery.SelectedItem);
        Empty.Visibility = tiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = _tiles.Count == 0 ? "Add your first photo" : "No matches";
        EmptyHint.Text = _tiles.Count == 0 ? "Choose files you’ve saved on this PC. You can add several at once." : "Try another file name.";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (Use == null) return;
        var selected = Gallery.SelectedItem as LibraryTile;
        Link.IsEnabled = Remove.IsEnabled = selected != null && !_loading;
        Use.IsEnabled = selected?.Thumbnail != null && _target.CanUse && !_loading;
    }

    private async void AddPhotos(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Multiselect = true, Title = "Add selected photos", Filter = PhotoReader.Filter };
        if (picker.ShowDialog(this) == true) await ReadFiles(picker.FileNames, true);
    }

    private void SourceLink(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is LibraryTile tile) MainWindow.EditLink(this, _session, tile.Path);
    }

    private void RemovePhoto(object sender, RoutedEventArgs e)
    {
        if (Gallery.SelectedItem is not LibraryTile tile) return;
        try
        {
            _session.Update(data => data.Library.RemoveAll(item => item.Path == tile.Path));
            _tiles.Remove(tile);
            Populate();
            Info.Text = "Removed from this library. The original file and any profiles using it are unchanged.";
        }
        catch (Exception ex) { Info.Text = ex.Message; }
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (!Use.IsEnabled || Gallery.SelectedItem is not LibraryTile tile) return;
        ChosenPath = tile.Path;
        DialogResult = true;
    }

    private void UseOnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Gallery, e.OriginalSource as DependencyObject) is ListBoxItem)
            Choose(sender, new());
    }
    private void FilterChanged(object sender, TextChangedEventArgs e) => Populate();
    private void SortChanged(object sender, SelectionChangedEventArgs e) => Populate();
    private void SelectPhoto(object sender, SelectionChangedEventArgs e) => UpdateButtons();
}
