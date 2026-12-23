using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Triptych;

public partial class MainWindow : Window
{
    private readonly EditorSession _session;
    private readonly DispatcherTimer _topologyTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private readonly bool _observeDisplays;
    private bool _busy;
    private bool _syncing = true;
    private CancellationTokenSource? _download;
    internal Downloads Artwork { get; set; }
    private string? _profile;
    private string? _profileBaseline;
    private DesktopLayout Draft => _session.Draft;
    private Desktop Desktop => _session.Snapshot;
    private Piece Selected => Map.Selected!;
    private Scene Scene => Map.Scene!;

    internal MainWindow(EditorSession session, bool observeDisplays = true)
    {
        _session = session;
        _observeDisplays = observeDisplays;
        InitializeComponent();
        Discover.Browse += url => LaunchLink(this, url);
        Discover.Choose += SelectSavedPhoto;
        Discover.Use += UseArtwork;
        Discover.Cancel += () => _download?.Cancel();
        Artwork = new Downloads(session.ArtworkFolder);
        var work = SystemParameters.WorkArea;
        Height = Math.Min(Height, Math.Max(MinHeight, work.Height - 44));
        Width = Math.Min(Width, Math.Max(MinWidth, work.Width - 44));
        Map.Chosen += SelectPiece;
        Map.Edited += geometry => { if (geometry) Rebuild(false); else UpdateInspector(); };
        Map.EdgeChosen += SelectEdge;
        Map.FileDropped += (piece, file) => Guard(() => { SelectPiece(piece, false); ChooseFile(file); });
        Map.Browse += () => ChoosePhoto(this, new());
        _topologyTimer.Tick += (_, _) =>
        {
            if (_busy || !IsEnabled) return;
            _topologyTimer.Stop();
            RefreshDesktop(this, new());
        };
        if (_observeDisplays)
        {
            SystemEvents.DisplaySettingsChanged += OnSystemChange;
            SystemEvents.PowerModeChanged += OnPowerChange;
        }
        Rebuild(true, _session.Notice, Desktop.Primary.Id);
    }

    private void OnSystemChange(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() => { _topologyTimer.Stop(); _topologyTimer.Start(); });

    private void ShellSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Height < 730;
        double margin = compact ? 14 : 22;
        HeaderPanel.Padding = new Thickness(margin, compact ? 8 : 14, margin, compact ? 8 : 14);
        FooterPanel.Padding = new Thickness(margin, compact ? 8 : 13, margin, compact ? 8 : 13);
        Editor.Margin = new Thickness(margin, 0, margin, compact ? 9 : 16);
        MapRow.MinHeight = compact ? 150 : 205;
        LayoutHeading.Margin = compact ? new Thickness(0, 4, 0, 4) : new Thickness(0, 11, 0, 10);
        LayoutTools.Padding = compact ? new Thickness(9, 5, 9, 5) : new Thickness(12, 10, 12, 10);
        DividerTools.Padding = compact ? new Thickness(12, 4, 12, 4) : new Thickness(16, 10, 16, 10);
        DividerTools.Margin = new Thickness(0, compact ? 7 : 12, 0, 0);
        Inspector.Padding = compact ? new Thickness(12, 8, 12, 8) : new Thickness(18, 16, 18, 16);
        Inspector.Margin = new Thickness(0, compact ? 8 : 14, 0, 0);
        GuidePanel.Height = compact ? 100 : 126;
    }

    private void OnPowerChange(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) OnSystemChange(sender, e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _topologyTimer.Stop();
        if (_observeDisplays)
        {
            SystemEvents.DisplaySettingsChanged -= OnSystemChange;
            SystemEvents.PowerModeChanged -= OnPowerChange;
        }
        base.OnClosed(e);
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            if (IsVisible) Prompt.Alert(this, ex.Message);
            else throw;
        }
    }

    private void Rebuild(bool refreshPhotos, string? message = null, string? display = null, string? address = null)
    {
        var key = display == null ? Map.Selected?.Key : display + "|" + (address ?? "");
        var previousEdge = Map.Divider;
        var scene = new Scene(Draft, Desktop);
        var piece = scene.Select(key, display ?? Map.Selected?.Display.Id ?? Desktop.Primary.Id);
        Map.Scene = scene;
        Map.Selected = piece;
        Map.Multi.RemoveWhere(id => Desktop.Find(id) == null);
        if (refreshPhotos) Map.Cache.Refresh(scene);
        Map.Divider = previousEdge == null || display != null ? piece.Parent :
            scene.Edges.FirstOrDefault(edge => edge.Parent == previousEdge.Parent) ?? piece.Parent;
        UpdateInspector(message);
        if (Discovering) Discover.ShowFor(_session, Scene, Selected, Map.Multi);
    }

    private void SelectPiece(Piece piece, bool ctrl)
    {
        if (ctrl && Selected.Span == null && piece.Span == null)
        {
            if (Map.Multi.Count == 0) Map.Multi.Add(Selected.Display.Id);
            if (!Map.Multi.Add(piece.Display.Id) && Map.Multi.Count > 1) Map.Multi.Remove(piece.Display.Id);
            if (!Map.Multi.Contains(piece.Display.Id))
                piece = Scene.Pieces.First(p => Map.Multi.Contains(p.Display.Id));
        }
        else Map.Multi.Clear();
        Map.Selected = piece;
        Map.Divider = piece.Parent;
        UpdateInspector();
    }

    private void SelectEdge(Edge edge)
    {
        Map.Multi.Clear();
        Map.Divider = edge;
        if (Selected.Display != edge.Display || !Selected.Address.StartsWith(edge.Address, StringComparison.Ordinal))
            Map.Selected = Scene.Pieces.First(p => p.Display == edge.Display && p.Address.StartsWith(edge.Address, StringComparison.Ordinal));
        UpdateInspector();
    }

    private void UpdateInspector(string? message = null)
    {
        _syncing = true;
        try
        {
            var piece = Selected;
            var settings = piece.Picture;
            var photo = Map.Cache.Get(settings.Path);
            var error = Map.Cache.Error(settings.Path);
            var group = piece.Span;
            bool multiple = Map.Multi.Count > 1;
            bool free = group == null && !multiple;
            bool edit = !multiple && !piece.Paused;
            var edge = Map.Divider;
            Map.InvalidateVisual();
            Guide.Piece = piece;
            Guide.Source = photo;
            Guide.InvalidateVisual();
            DisplayCount.Text = Desktop.Displays.Count == 1 ? "1 display" : $"{Desktop.Displays.Count} displays";
            ProfileName.Text = _profile ?? "Current desktop";
            ProfileName.ToolTip = ProfileName.Text;
            LibraryCount.Text = _session.Data.Library.Count.ToString();
            TargetName.Text = multiple ? $"{Map.Multi.Count} selected" : piece.Label;
            TargetPicker.ToolTip = "Select a screen or region. Ctrl-click screens to span.";
            VerticalSplit.IsEnabled = free && piece.Area.Width > 1 && piece.Address.Length < 20;
            HorizontalSplit.IsEnabled = free && piece.Area.Height > 1 && piece.Address.Length < 20;
            MergeButton.IsEnabled = free && edge != null;
            UnlinkButton.Visibility = group != null ? Visibility.Visible : Visibility.Collapsed;
            SpanButton.Visibility = group == null ? Visibility.Visible : Visibility.Collapsed;
            SpanButton.IsEnabled = Desktop.Displays.Count(d => Draft.Group(d.Id) == null) >= 2;
            SpanCaption.Text = multiple ? "Span selected…" : "Span displays…";
            SelectionTitle.Text = group == null ? $"Region {piece.Number}   ·   {piece.Area.Size}" :
                piece.Paused ? "Span paused" : $"Panorama   ·   {piece.Target.Size}";
            SelectionTitle.ToolTip = SelectionTitle.Text;
            PhotoName.Text = settings.Path == "" ? "Solid background" : Path.GetFileName(settings.Path);
            PhotoName.ToolTip = settings.Path;
            PhotoSize.Foreground = (Brush)FindResource("Dim");
            if (photo != null)
            {
                var frame = photo.For(piece);
                var enlarged = frame.Scale > 1.005;
                PhotoSize.Text = $"{photo.Width} × {photo.Height}   ·   {Math.Round(frame.Visible * 100)}% visible" +
                    (enlarged ? $"   ·   +{Math.Round((frame.Scale - 1) * 100)}% enlarged" : "");
                if (enlarged) PhotoSize.Foreground = (Brush)FindResource("Amber");
            }
            else
            {
                PhotoSize.Text = error ?? "Pick a photo or change the matte color";
                if (error != null) PhotoSize.Foreground = (Brush)FindResource("Amber");
            }
            PhotoSize.ToolTip = PhotoSize.Text;
            ChooseButton.IsEnabled = edit;
            ChooseCaption.Text = error != null ? "Locate…" : "Choose photo";
            KeepCurrent.Visibility = error != null ? Visibility.Visible : Visibility.Collapsed;
            LinkButton.Visibility = error != null ? Visibility.Collapsed : Visibility.Visible;
            LinkButton.IsEnabled = photo != null && edit;
            LinkButton.ToolTip = _session.Data.Photo(settings.Path)?.Link ?? "Attach an optional link to the original post";
            FramingTools.IsEnabled = edit;
            FillButton.Style = (Style)FindResource(settings.Mode == WallpaperPosition.Fill ? "Subtle" : "Action");
            FitButton.Style = (Style)FindResource(settings.Mode == WallpaperPosition.Fit ? "Subtle" : "Action");
            FillButton.IsEnabled = FitButton.IsEnabled = photo != null;
            Zoom.IsEnabled = settings.Mode == WallpaperPosition.Fill && photo != null;
            Zoom.Value = Zoom.IsEnabled ? settings.Zoom * 100 : 100;
            Dimmer.Value = settings.Dim;
            ZoomValue.Text = $"{Zoom.Value:0}%";
            DimValue.Text = $"{settings.Dim}%";
            MatteColor.Background = Renderer.Brush(settings.Matte);
            DividerTools.Visibility = edge != null && free ? Visibility.Visible : Visibility.Collapsed;
            if (edge != null)
            {
                CutPicker.Content = $"{edge.Display.Number}{edge.Address}  ·  {(edge.Vertical ? "Vertical" : "Horizontal")}   ⌄";
                CutSlider.Minimum = edge.Cut.Minimum;
                CutSlider.Maximum = edge.Cut.Maximum(edge.Area);
                CutSlider.Value = edge.At;
                CutAt.Text = edge.At.ToString();
                CutDimensions.Text = $"{edge.At} + {edge.Length - edge.At} px";
            }
            UpdateActions(message);
        }
        finally { _syncing = false; }
    }

    private string Numbers(IEnumerable<string> ids) =>
        string.Join(", ", Desktop.Displays.Where(d => ids.Contains(d.Id)).Select(d => d.Number).Order());

    private void UpdateActions(string? message = null)
    {
        var dirty = _session.Dirty();
        var suspended = Scene.Pieces.Any(p => p.Paused && dirty.Contains(p.Display.Id));
        var unresolved = Scene.Pieces.FirstOrDefault(p => dirty.Contains(p.Display.Id) && Map.Cache.Error(p.Picture.Path) != null);
        var pending = _session.Data.Pending != null;
        DiscardButton.IsEnabled = dirty.Count > 0 || _session.HasEdits;
        UndoButton.IsEnabled = _session.Data.Undo != null || pending;
        UndoButton.Content = pending ? "Restore" : "Undo apply";
        ApplyButton.Content = dirty.Count == 0 ? "Apply" : $"Apply ({dirty.Count})";
        ApplyButton.ToolTip = dirty.Count == 0 ? "No changes to apply" : $"Apply to display {Numbers(dirty)}";
        ApplyButton.IsEnabled = dirty.Count > 0 && !pending && !suspended && unresolved == null && Desktop.BlockReason == null;
        ScopeButton.IsEnabled = dirty.Count > 0 && !pending && Desktop.BlockReason == null;
        string? warning = pending ? _session.Notice : Desktop.BlockReason;
        if (Selected.Paused || suspended) warning ??= "Span paused. Reconnect the missing screen, match it in display actions, or unlink.";
        if (unresolved != null) warning ??= $"Region {unresolved.Number} needs a photo. Choose Locate or Keep current.";
        if (Map.Multi.Count > 1) message ??= $"Displays {Numbers(Map.Multi)} selected. Choose Span selected to link them.";
        var missing = Draft.Screens.Keys.Count(id => Desktop.Find(id) == null);
        if (missing > 0 && message == null)
            message = $"{missing} disconnected. Saved choices are retained. Use display actions to match a replacement.";
        Status.Text = warning ?? message ?? (dirty.Count == 0
            ? "Double-click a screen to choose a photo, or drop a file onto it."
            : $"Previewing changes on {(dirty.Count == 1 ? "display" : "displays")} {Numbers(dirty)}. Drag a photo to frame it.");
        Status.ToolTip = Status.Text;
        StatusDot.Fill = (Brush)FindResource(warning != null ? "Amber" : dirty.Count > 0 ? "Sky" : "Dim");
        Status.Foreground = (Brush)FindResource(warning != null ? "Amber" : "Dim");
    }

    private void RefreshDesktop(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_busy) return;
        _session.Refresh();
        Map.Multi.Clear();
        Rebuild(true, "Displays and local photos refreshed.");
    });

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (_busy) return;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (ctrl && e.Key is Key.D1 or Key.D2)
        {
            Sections.SelectedItem = e.Key == Key.D1 ? EditorTab : DiscoverTab;
            if (Discovering) Discover.Query.Focus(); else Map.Focus();
            e.Handled = true;
            return;
        }
        if (Discovering)
        {
            if (ctrl && e.Key == Key.F) { Discover.Query.Focus(); Discover.Query.SelectAll(); }
            else if (e.Key == Key.F5) RefreshDesktop(this, new());
            else if (ctrl && e.Key == Key.O && Discover.Target is { } target) SelectSavedPhoto(target);
            else if (ctrl && e.Key == Key.L) OpenLibrary(this, new());
            else return;
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBox) return;
        switch (e.Key)
        {
            case Key.F5: RefreshDesktop(this, new()); break;
            case Key.O when ctrl: ChoosePhoto(this, new()); break;
            case Key.L when ctrl: OpenLibrary(this, new()); break;
            case Key.S when ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift): SaveAs(this, new()); break;
            case Key.S when ctrl: SaveProfile(); break;
            case Key.Enter when ctrl && ApplyButton.IsEnabled: ApplyAll(this, new()); break;
            case Key.Escape when Map.Multi.Count > 1: SelectPiece(Selected, false); break;
            default: return;
        }
        e.Handled = true;
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_download != null) _download.Cancel();
        else if (_busy) { e.Cancel = true; return; }
        if (!_observeDisplays || !_session.HasEdits || MatchesSavedProfile()) return;
        var dialog = new Prompt(this, "Keep this layout?", "The preview has unapplied changes. Save a profile to keep its photos and framing for later.", "Save as…");
        var discard = Ui.Button("Discard", "Quiet");
        bool leave = false;
        discard.Click += (_, _) => { leave = true; dialog.DialogResult = false; };
        dialog.Extras.Children.Add(discard);
        e.Cancel = dialog.ShowDialog() == true ? !SaveNewProfile() : !leave;
    }
}
