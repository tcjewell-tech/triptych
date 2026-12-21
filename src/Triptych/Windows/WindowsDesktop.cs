using System.IO;
using System.Runtime.InteropServices;

namespace Triptych;

internal sealed class WindowsDesktop : IDesktop
{
    private static ShellWallpaper Open() => (ShellWallpaper)Activator.CreateInstance(
        Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), true)!)!;

    public Desktop Read()
    {
        var names = DisplayNames.Read();
        var shell = Open();
        try
        {
            var displays = new List<Display>();
            shell.GetMonitorDevicePathCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                shell.GetMonitorDevicePathAt(i, out string id);
                int hr = shell.GetMonitorRECT(id, out var rect);
                if (hr == 1) continue; // Windows remembers wallpapers of detached displays.
                Marshal.ThrowExceptionForHR(hr);
                var bounds = new Box(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                if (bounds.Width <= 0 || bounds.Height <= 0) continue;
                shell.GetWallpaper(id, out string path);
                names.TryGetValue(id, out var display);
                var number = display.Number > 0 ? display.Number : (int)i + 1;
                var name = string.IsNullOrWhiteSpace(display.Name) ? $"Display {number}" : display.Name;
                displays.Add(new Display(id.ToUpperInvariant(), number, name, bounds, path ?? ""));
            }
            if (displays.Count == 0)
                throw new InvalidOperationException("Windows has no active desktop displays. Reconnect a display and try again.");
            shell.GetPosition(out var position);
            shell.GetStatus(out uint status);
            shell.GetBackgroundColor(out uint color);
            return new Desktop(displays.OrderBy(d => d.Bounds.X).ThenBy(d => d.Bounds.Y).ToArray(),
                position, (status & 2) != 0, $"#{color & 255:X2}{(color >> 8) & 255:X2}{(color >> 16) & 255:X2}");
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    public void SetWallpaper(string monitorId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(monitorId);
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new FileNotFoundException("The prepared wallpaper is missing.", path);
        var shell = Open();
        try
        {
            string? original = null;
            shell.GetMonitorDevicePathCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                shell.GetMonitorDevicePathAt(i, out var pathId);
                if (StringComparer.OrdinalIgnoreCase.Equals(pathId, monitorId)) { original = pathId; break; }
            }
            if (original == null) throw new InvalidOperationException("The selected display is no longer connected.");
            int hr = shell.GetMonitorRECT(original, out _);
            if (hr != 0) throw new InvalidOperationException("A display was disconnected. Refresh the layout and try again.");
            shell.SetWallpaper(original, path);
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    // shobjidl_core.h, in vtable order. Never set a null ID or change the global position.
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ShellWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId, [MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] out string file);
        void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out NativeRect rect);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(WallpaperPosition position);
        void GetPosition(out WallpaperPosition position);
        void SetSlideshow(nint items);
        void GetSlideshow(out nint items);
        void SetSlideshowOptions(uint options, uint ticks);
        void GetSlideshowOptions(out uint options, out uint ticks);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitorId, uint direction);
        void GetStatus(out uint status);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
    }
}
