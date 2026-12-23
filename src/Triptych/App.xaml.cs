using System.Windows;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Triptych;

public partial class App : Application
{
    private Mutex? _instance;

    // Normal startup opens a window on the real desktop, or quits when Triptych is already open.
    internal bool Testing { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Testing) return;
        _instance = new Mutex(false, @"Local\Triptych.WallpaperEditor.1", out bool first);
        if (!first)
        {
            var current = Environment.ProcessId;
            foreach (var process in Process.GetProcessesByName("Triptych"))
            {
                using (process)
                {
                    if (process.Id == current || process.MainWindowHandle == 0) continue;
                    if (IsIconic(process.MainWindowHandle)) ShowWindow(process.MainWindowHandle, 9);
                    SetForegroundWindow(process.MainWindowHandle);
                    break;
                }
            }
            Shutdown();
            return;
        }
        try
        {
            var session = new EditorSession(new WindowsDesktop(), new Storage(Storage.DefaultRoot));
            MainWindow = new MainWindow(session);
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Triptych couldn't open the desktop.\n\n{ex.GetBaseException().Message}",
                "Triptych", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int mode);
}
