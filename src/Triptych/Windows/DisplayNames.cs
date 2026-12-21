using System.Runtime.InteropServices;

namespace Triptych;

// DisplayConfig joins the wallpaper device path to both the model and Windows display number.
internal static class DisplayNames
{
    public static Dictionary<string, (string Name, int Number)> Read()
    {
        const uint active = 2;
        var result = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(active, out uint count, out uint modeCount) != 0) break;
            var paths = new DisplayPath[count];
            var modes = new ModeInfo[modeCount];
            int error = QueryDisplayConfig(active, ref count, paths, ref modeCount, modes, 0);
            if (error == 122) continue; // Topology changed between buffer sizing and the read.
            if (error != 0) break;
            for (int i = 0; i < count; i++)
            {
                var path = paths[i];
                var target = new TargetName { Header = new(2, (uint)Marshal.SizeOf<TargetName>(), path.Target.Adapter, path.Target.Id) };
                var source = new SourceName { Header = new(1, (uint)Marshal.SizeOf<SourceName>(), path.Source.Adapter, path.Source.Id) };
                if (GetTargetName(ref target) != 0 || GetSourceName(ref source) != 0 ||
                    string.IsNullOrEmpty(target.Path)) continue;
                int.TryParse(source.GdiName.Replace(@"\\.\DISPLAY", "", StringComparison.OrdinalIgnoreCase), out int number);
                result[target.Path] = (target.FriendlyName.Trim(), number);
            }
            break;
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PathSource { public Luid Adapter; public uint Id, Mode, Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PathTarget
    {
        public Luid Adapter;
        public uint Id, Mode, Output, Rotation, Scaling, RefreshNum, RefreshDen, Scan, Available, Flags;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayPath { public PathSource Source; public PathTarget Target; public uint Flags; }
    // DISPLAYCONFIG_MODE_INFO has a 16-byte header and a 48-byte union. No mode payload is needed.
    [StructLayout(LayoutKind.Sequential, Size = 64)] private struct ModeInfo { }
    [StructLayout(LayoutKind.Sequential)]
    private record struct Header(uint Type, uint Size, Luid Adapter, uint Id);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        public Header Header;
        public uint Flags, Output;
        public ushort Manufacturer, Product;
        public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string GdiName;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, nint topology);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetTargetName(ref TargetName name);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetSourceName(ref SourceName name);
}
