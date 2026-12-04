using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Lunaris
{
    // One instance belongs to one open menu. All hardware I/O runs on a worker.
    internal abstract class DisplayBrightness : IDisposable
    {
        internal byte[] Levels { get; private set; }
        protected abstract int Read();
        protected abstract bool Set(int percent);
        internal virtual int Represented(int percent) { return Levels.OrderBy(level => Math.Abs(level - percent)).First(); }
        public virtual void Dispose() { }

        internal static DisplayBrightness Open(ScreenInfo screen)
        {
            if (!screen.HasSingleMonitor()) return null;
            try {
                var panel = WmiPanel.Find(screen.Id);
                if (panel != null) return panel;
            } catch (Exception ex) { if (!IsDeviceError(ex)) throw; }
            return DdcMonitor.Open(screen);
        }

        internal int Exchange(ScreenInfo screen, int? requested)
        {
            try {
                if (!screen.HasSingleMonitor()) return -1;
                if (requested.HasValue && !Set(requested.Value)) return -1;
                int actual = Read();
                // Some panels acknowledge a write before the new level can be read.
                for (int retry = 0; retry < 3 && requested.HasValue && actual >= 0 &&
                    actual != Represented(requested.Value); retry++) {
                    Thread.Sleep(100);
                    actual = Read();
                }
                return actual;
            } catch (Exception ex) {
                if (!IsDeviceError(ex)) throw;
                return -1;
            }
        }

        private static bool IsDeviceError(Exception ex)
        {
            return ex is ManagementException || ex is COMException || ex is UnauthorizedAccessException ||
                ex is SecurityException || ex is System.IO.IOException || ex is TimeoutException;
        }

        private sealed class WmiPanel : DisplayBrightness
        {
            private readonly string brightnessPath, methodsPath;

            private WmiPanel(string brightnessPath, string methodsPath, byte[] levels)
            {
                this.brightnessPath = brightnessPath;
                this.methodsPath = methodsPath;
                Levels = levels;
            }

            internal static WmiPanel Find(string deviceInterface)
            {
                var key = new PropertyKey { Format = new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"), Id = 256 };
                var instance = new StringBuilder(256);
                uint size = (uint)instance.Capacity * 2, type;
                if (CM_Get_Device_Interface_PropertyW(deviceInterface, ref key, out type, instance, ref size, 0) != 0 ||
                    type != 0x12) return null; // DEVPKEY_Device_InstanceId, DEVPROP_TYPE_STRING
                string pnp = instance.ToString();
                using (var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE"))
                using (var results = search.Get()) {
                    foreach (ManagementObject item in results) using (item) {
                        string name = (string)item["InstanceName"];
                        // Monitor WMI providers append a numeric instance suffix to the PnP ID.
                        int suffix = name.LastIndexOf('_');
                        uint index;
                        if (suffix >= 0 && UInt32.TryParse(name.Substring(suffix + 1), out index)) name = name.Substring(0, suffix);
                        if (!String.Equals(name, pnp, StringComparison.OrdinalIgnoreCase)) continue;
                        byte[] levels = item["Level"] as byte[];
                        if (levels == null) return null;
                        levels = levels.Where(v => v <= 100).Distinct().OrderBy(v => v).ToArray();
                        if (levels.Length < 2) return null;
                        string target = (string)item["InstanceName"];
                        using (var methods = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                        using (var writers = methods.Get()) {
                            foreach (ManagementObject writer in writers) using (writer) {
                                if (String.Equals((string)writer["InstanceName"], target, StringComparison.OrdinalIgnoreCase))
                                    return new WmiPanel(item.Path.Path, writer.Path.Path, levels);
                            }
                        }
                    }
                }
                return null;
            }

            protected override int Read()
            {
                using (var item = new ManagementObject(brightnessPath)) {
                    item.Get();
                    int value = Convert.ToInt32(item["CurrentBrightness"]);
                    return (bool)item["Active"] && value >= 0 && value <= 100 ? value : -1;
                }
            }

            protected override bool Set(int percent)
            {
                byte nearest = (byte)Represented(percent);
                using (var writer = new ManagementObject(methodsPath))
                using (var input = writer.GetMethodParameters("WmiSetBrightness")) {
                    input["Timeout"] = 0u;
                    input["Brightness"] = nearest;
                    using (var result = writer.InvokeMethod("WmiSetBrightness", input, null))
                        return result != null && Convert.ToUInt32(result["ReturnValue"]) == 0;
                }
            }

            [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Format; public uint Id; }
            [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
            private static extern int CM_Get_Device_Interface_PropertyW(string path, ref PropertyKey key, out uint type,
                StringBuilder value, ref uint bytes, uint flags);
        }

        private sealed class DdcMonitor : DisplayBrightness
        {
            private readonly PhysicalHandle handle;
            private readonly bool useVcp;
            private uint minimum, maximum;
            private const byte Luminance = 0x10;

            private DdcMonitor(PhysicalHandle handle, bool useVcp)
            {
                this.handle = handle; this.useVcp = useVcp;
            }

            internal new static DdcMonitor Open(ScreenInfo screen)
            {
                uint count;
                PhysicalMonitor physical;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(screen.Handle, out count) || count != 1 ||
                    !GetPhysicalMonitorsFromHMONITOR(screen.Handle, 1, out physical)) return null;
                var handle = new PhysicalHandle(physical.Handle);
                try {
                    if (!screen.HasSingleMonitor()) return null;
                    uint caps, temperatures;
                    var target = new DdcMonitor(handle, false);
                    if (!GetMonitorCapabilities(handle, out caps, out temperatures) || (caps & 2) == 0 || target.Read() < 0) {
                        // Some DDC/CI monitors omit brightness in the capabilities string.
                        // Verify the actual continuous luminance feature before offering it.
                        target = new DdcMonitor(handle, true);
                        if (target.Read() < 0) return null;
                    }
                    handle = null; // Ownership passes to the menu.
                    return target;
                } finally { if (handle != null) handle.Dispose(); }
            }

            protected override int Read()
            {
                uint current;
                if (useVcp) {
                    uint type;
                    if (!GetVCPFeatureAndVCPFeatureReply(handle, Luminance, out type, out current, out maximum) ||
                        type != 1) return -1; // MC_SET_PARAMETER
                    minimum = 0;
                } else if (!GetMonitorBrightness(handle, out minimum, out current, out maximum)) return -1;
                if (maximum <= minimum || current < minimum || current > maximum) return -1;
                return (int)Math.Round((current - minimum) * 100.0 / (maximum - minimum));
            }

            protected override bool Set(int percent)
            {
                uint value = RawLevel(percent);
                return useVcp ? SetVCPFeature(handle, Luminance, value) : SetMonitorBrightness(handle, value);
            }

            private uint RawLevel(int percent) { return minimum + (uint)Math.Round((maximum - minimum) * (percent / 100.0)); }
            internal override int Represented(int percent)
            {
                return (int)Math.Round((RawLevel(percent) - minimum) * 100.0 / (maximum - minimum));
            }

            public override void Dispose() { handle.Dispose(); }

            [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
            private struct PhysicalMonitor
            {
                public IntPtr Handle;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Description;
            }

            private sealed class PhysicalHandle : SafeHandleZeroOrMinusOneIsInvalid
            {
                internal PhysicalHandle(IntPtr value) : base(true) { SetHandle(value); }
                protected override bool ReleaseHandle() { return DestroyPhysicalMonitor(handle); }
            }

            [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
            [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, out PhysicalMonitor physical);
            [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitor(IntPtr handle);
            [DllImport("dxva2.dll")] private static extern bool GetMonitorCapabilities(PhysicalHandle handle, out uint capabilities, out uint temperatures);
            [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(PhysicalHandle handle, out uint min, out uint current, out uint max);
            [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(PhysicalHandle handle, uint value);
            [DllImport("dxva2.dll")] private static extern bool GetVCPFeatureAndVCPFeatureReply(PhysicalHandle handle, byte code, out uint type, out uint current, out uint max);
            [DllImport("dxva2.dll")] private static extern bool SetVCPFeature(PhysicalHandle handle, byte code, uint value);
        }
    }
}
