using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Triptych;

// Shared native dialog shell. Validation keeps the dialog open, including typed values.
internal sealed class Prompt : Window
{
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    public StackPanel Fields { get; } = new();
    public Button Accept { get; }
    public Button CancelAction { get; }
    public StackPanel Extras { get; } = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
    public Func<bool>? Validate { get; set; }

    public Prompt(Window owner, string title, string message, string action = "Save", int width = 470)
    {
        Owner = owner;
        Title = "Triptych";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("Panel");
        Foreground = (Brush)FindResource("Ink");
        FontFamily = owner.FontFamily;
        FontSize = 13;
        Width = width;
        MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 32);
        SizeToContent = SizeToContent.Height;
        var root = new DockPanel { Margin = new Thickness(23, 20, 23, 20), Background = Background };
        var heading = new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        var foot = new DockPanel { Margin = new Thickness(0, 22, 0, 0) };
        Accept = Ui.Button(action, "Primary");
        Accept.IsDefault = true;
        Accept.MinWidth = 92;
        Accept.Click += (_, _) =>
        {
            try { if (Validate?.Invoke() != false) DialogResult = true; }
            catch (Exception ex) { Error(ex.Message); }
        };
        CancelAction = Ui.Button("Cancel");
        CancelAction.IsCancel = true;
        CancelAction.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(Accept, Dock.Right);
        DockPanel.SetDock(CancelAction, Dock.Right);
        foot.Children.Add(Accept);
        foot.Children.Add(CancelAction);
        foot.Children.Add(Extras);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);
        _error.Margin = new Thickness(0, 12, 0, 0);
        _error.Foreground = (Brush)FindResource("Amber");
        DockPanel.SetDock(_error, Dock.Bottom);
        root.Children.Add(_error);
        if (message != "") Fields.Children.Add(Ui.Description(message));
        root.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = Fields,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        Content = root;
    }

    public void Error(string message)
    {
        _error.Text = message;
        _error.Visibility = Visibility.Visible;
    }

    public TextBox TextField(string label, string value)
    {
        Fields.Children.Add(Ui.Label(label));
        var input = new TextBox { Text = value, VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 34 };
        System.Windows.Automation.AutomationProperties.SetName(input, label);
        Fields.Children.Add(input);
        return input;
    }

    public static string? Text(Window owner, string title, string label, string initial, string action,
        Func<string, string>? validate = null, string message = "")
    {
        var dialog = new Prompt(owner, title, message, action);
        var field = dialog.TextField(label, initial);
        string? answer = null;
        dialog.Validate = () =>
        {
            answer = validate != null ? validate(field.Text.Trim()) : field.Text.Trim();
            if (string.IsNullOrWhiteSpace(answer)) throw new ArgumentException("Enter a value to continue.");
            return true;
        };
        dialog.Loaded += (_, _) => { field.Focus(); field.SelectAll(); };
        return dialog.ShowDialog() == true ? answer : null;
    }

    public static bool Confirm(Window owner, string title, string message, string action) =>
        new Prompt(owner, title, message, action).ShowDialog() == true;

    public static void Alert(Window owner, string message, string title = "Triptych couldn't finish that")
    {
        var prompt = new Prompt(owner, title, message, "OK");
        prompt.CancelAction.Visibility = Visibility.Collapsed;
        prompt.ShowDialog();
    }
}

internal static class Ui
{
    public static Button Button(string text, string style = "Action") => new()
    {
        Content = text,
        Style = (Style)Application.Current.FindResource(style)
    };

    public static TextBlock Label(string text) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 14, 0, 6)
    };

    public static TextBlock Description(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)Application.Current.FindResource("Dim")
    };

    public static void OpenMenu(FrameworkElement button, params (string Text, Action? Action)[] choices) =>
        CreateMenu(button, choices).IsOpen = true;

    internal static ContextMenu CreateMenu(FrameworkElement button, params (string Text, Action? Action)[] choices)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = button,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth = Math.Max(170, button.ActualWidth),
            VerticalOffset = 3
        };
        foreach (var (text, execute) in choices)
        {
            if (text.Length == 0) { menu.Items.Add(new Separator()); continue; }
            var item = new MenuItem
            {
                // Popups can inherit an icon font from an ellipsis or chevron button.
                Header = new TextBlock
                {
                    Text = text,
                    FontFamily = SystemFonts.MenuFontFamily,
                    FontSize = SystemFonts.MenuFontSize,
                    MaxWidth = 470,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                IsEnabled = execute != null
            };
            if (execute != null) item.Click += (_, _) => execute();
            menu.Items.Add(item);
        }
        return menu;
    }

    public static string Color(Window owner, string title, string current)
    {
        var picker = new Prompt(owner, title, "Choose a swatch or enter a six-digit hex color.", "Done");
        var field = picker.TextField("Color", current);
        var swatches = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var hex in new[] { "#000000", "#10151C", "#243343", "#4F5866", "#D6DDE8", "#FFFFFF", "#78CFFF", "#A5ADFC", "#5EC8AC", "#F5BA85", "#DB8585" })
        {
            var button = Button("");
            button.MinWidth = 30;
            button.MinHeight = 30;
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Background = Renderer.Brush(hex);
            button.ToolTip = hex;
            System.Windows.Automation.AutomationProperties.SetName(button, hex);
            button.Click += (_, _) => field.Text = hex;
            swatches.Children.Add(button);
        }
        picker.Fields.Children.Add(swatches);
        picker.Validate = () => { _ = Renderer.ColorOf(field.Text.Trim()); return true; };
        return picker.ShowDialog() == true ? field.Text.Trim().ToUpperInvariant() : current;
    }
}
