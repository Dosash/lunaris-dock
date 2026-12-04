using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace Lunaris
{
    internal sealed class ConnectedDisplay
    {
        internal readonly ScreenInfo Screen;
        internal readonly string Name;
        internal readonly bool Mirrored;

        private ConnectedDisplay(ScreenInfo screen, string name, bool mirrored)
        {
            Screen = screen; Name = name; Mirrored = mirrored;
        }

        internal static ConnectedDisplay[] Read()
        {
            var surfaces = ScreenInfo.Read();
            var paths = ReadPaths();
            var list = new List<ConnectedDisplay>();
            foreach (var surface in surfaces.Where(s => s.Handle != IntPtr.Zero)) {
                var matching = paths.Where(p => p.Source != null && String.Equals(p.Source, surface.DeviceName, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matching.Length == 0) {
                    list.Add(new ConnectedDisplay(surface, surface.Label, false));
                    continue;
                }
                foreach (var target in matching) {
                    // Mirroring exposes one desktop rectangle for multiple physical targets.
                    // Give each target its own row, without offering ambiguous DDC/CI writes.
                    var physical = new ScreenInfo(target.Path, surface.Label, surface.Primary, surface.Bounds,
                        surface.WorkArea, surface.Scale) { Handle = surface.Handle, DeviceName = surface.DeviceName };
                    string label = surface.Label;
                    if (!String.IsNullOrWhiteSpace(target.FriendlyName)) label += " · " + target.FriendlyName;
                    list.Add(new ConnectedDisplay(physical, label, matching.Length > 1));
                }
            }
            foreach (var target in paths.Where(p => p.Source == null)) {
                string label = String.IsNullOrWhiteSpace(target.FriendlyName) ? Loc.Get("MonitorInactiveName") : target.FriendlyName;
                var inactive = new ScreenInfo(target.Path, label, false, Rect.Empty, Rect.Empty, 1);
                list.Add(new ConnectedDisplay(inactive, label, false));
            }
            return list.ToArray();
        }

        private sealed class DisplayPath { internal string Source, Path, FriendlyName; }

        private static List<DisplayPath> ReadPaths()
        {
            const uint allPaths = 1;
            var result = new List<DisplayPath>();
            // The path count can change between the two CCD calls during docking.
            for (int attempt = 0; attempt < 3; attempt++) {
                uint paths, modes;
                if (GetDisplayConfigBufferSizes(allPaths, out paths, out modes) != 0) break;
                var pathInfo = new PathInfo[paths];
                var modeInfo = new ModeInfo[modes];
                int error = QueryDisplayConfig(allPaths, ref paths, pathInfo, ref modes, modeInfo, IntPtr.Zero);
                if (error == 122) continue;
                if (error != 0) break;
                // Inactive sources can route to many targets. Keep each currently
                // attached target once, preferring its active path when present.
                var attached = pathInfo.Take((int)paths).Where(p => p.Available != 0)
                    .GroupBy(p => new { p.TargetAdapter, p.TargetId })
                    .Select(g => g.OrderByDescending(p => p.Active).First());
                foreach (var path in attached) {
                    var source = new SourceName { Header = Header.For<SourceName>(1, path.SourceAdapter, path.SourceId) };
                    var target = new TargetName { Header = Header.For<TargetName>(2, path.TargetAdapter, path.TargetId) };
                    if (DisplayConfigGetDeviceInfo(ref target) != 0 || (path.Active && DisplayConfigGetDeviceInfo(ref source) != 0)) continue;
                    string id = target.MonitorPath;
                    if (String.IsNullOrWhiteSpace(id))
                        id = "target:" + path.TargetAdapter.High + ":" + path.TargetAdapter.Low + ":" + path.TargetId;
                    result.Add(new DisplayPath { Source = source.Name, Path = id, FriendlyName = target.FriendlyName });
                }
                break;
            }
            return result;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
        // Only source and target identities are needed from DISPLAYCONFIG_PATH_INFO.
        [StructLayout(LayoutKind.Explicit, Size=72)] private struct PathInfo
        {
            [FieldOffset(0)] public Luid SourceAdapter;
            [FieldOffset(8)] public uint SourceId;
            [FieldOffset(20)] public Luid TargetAdapter;
            [FieldOffset(28)] public uint TargetId;
            [FieldOffset(60)] public int Available;
            [FieldOffset(68)] public uint Flags;
            internal bool Active { get { return (Flags & 1) != 0; } }
        }
        [StructLayout(LayoutKind.Sequential, Size=64)] private struct ModeInfo { }
        [StructLayout(LayoutKind.Sequential)] private struct Header
        {
            public uint Type, Size;
            public Luid Adapter;
            public uint Id;
            internal static Header For<T>(uint type, Luid adapter, uint id)
            {
                return new Header { Type = type, Size = (uint)Marshal.SizeOf(typeof(T)), Adapter = adapter, Id = id };
            }
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct SourceName
        {
            public Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct TargetName
        {
            public Header Header;
            public uint Flags, Technology;
            public ushort ManufacturerId, ProductCode;
            public uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string FriendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string MonitorPath;
        }
        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] PathInfo[] pathInfo,
            ref uint modes, [Out] ModeInfo[] modeInfo, IntPtr topologyId);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SourceName source);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref TargetName target);
    }
}
