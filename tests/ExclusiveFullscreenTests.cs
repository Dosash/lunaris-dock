using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

internal static partial class PreviewTests
{
    // Native D3D11 and DXGI are included with Windows. Use the monitor's current
    // resolution and always leave exclusive mode before releasing the swap chain.
    [StructLayout(LayoutKind.Sequential)]
    struct SwapDescription {
        public uint Width, Height, RefreshNumerator, RefreshDenominator, Format, Scanline, Scaling;
        public uint Samples, Quality, Usage, Count;
        public IntPtr Window;
        public int Windowed;
        public uint Effect, Flags;
    }
    [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software,
        uint flags, IntPtr levels, uint levelCount, uint sdk, ref SwapDescription description,
        out IntPtr chain, out IntPtr device, out int level, out IntPtr context);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetFullscreen(IntPtr chain,int exclusive, IntPtr output);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetFullscreen(IntPtr chain,out int exclusive, IntPtr output);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PresentFrame(IntPtr chain,uint interval,uint flags);
    static T SwapMethod<T>(IntPtr chain, int index) where T : class {
        var address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(chain),index*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }

    static void CheckExclusiveFullscreen()
    {
        var existing = Window("Dock") ?? Window("StatusBar");
        var screen = existing == null ? Screen.PrimaryScreen : Screen.FromHandle(new IntPtr(existing.Current.NativeWindowHandle));
        var cursor = Cursor.Position;
        var previous = GetForegroundWindow();
        using (var form = new Form { Text = "Lunaris Direct3D fullscreen fixture", StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(screen.WorkingArea.Left + 80,screen.WorkingArea.Top + 90,540,320) }) {
            IntPtr chain = IntPtr.Zero, device = IntPtr.Zero, context = IntPtr.Zero;
            SetFullscreen set = null;
            try {
                form.Show(); form.Activate();
                Until(delegate { Application.DoEvents(); return GetForegroundWindow()==form.Handle; },"Direct3D fixture has keyboard focus");
                var description = new SwapDescription { Width=(uint)screen.Bounds.Width, Height=(uint)screen.Bounds.Height, Format=28,
                    Samples=1, Usage=0x20, Count=1, Window=form.Handle, Windowed=1 }; // R8G8B8A8_UNORM, RENDER_TARGET_OUTPUT
                int level;
                Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(IntPtr.Zero,1,IntPtr.Zero,0,IntPtr.Zero,0,7,
                    ref description,out chain,out device,out level,out context));
                set = SwapMethod<SetFullscreen>(chain,10);
                var get = SwapMethod<GetFullscreen>(chain,11);
                var present = SwapMethod<PresentFrame>(chain,8);
                for (int cycle=1; cycle<=3; cycle++) {
                    form.Activate();
                    Until(delegate { Application.DoEvents(); return GetForegroundWindow()==form.Handle; },"fixture is focused before entering fullscreen");
                    var lower = WaitFor(()=>DockAt(screen),"Dock recovered before the next mode switch");
                    var dockHandle = new IntPtr(lower.Current.NativeWindowHandle);
                    var status = Roots().FirstOrDefault(item=>item.Current.AutomationId=="StatusBar" &&
                        Visible(item) && Screen.FromHandle(new IntPtr(item.Current.NativeWindowHandle)).DeviceName==screen.DeviceName);
                    var barHandle = status == null ? IntPtr.Zero : new IntPtr(status.Current.NativeWindowHandle);
                    IntPtr launcherHandle = IntPtr.Zero;
                    if (cycle==2) {
                        var launcher = Control(lower,"OpenLaunchpad");
                        ((InvokePattern)launcher.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                        var open = WaitFor(()=>Window("Launchpad"),"Start is visible immediately before a fullscreen switch");
                        launcherHandle = new IntPtr(open.Current.NativeWindowHandle);
                        form.Activate();
                        if (GetForegroundWindow()!=form.Handle) ClickFixtureClient(form.Handle,Owner(form.Handle));
                        Until(delegate { Application.DoEvents(); return GetForegroundWindow()==form.Handle; },"the game fixture takes focus from Start");
                    }
                    Marshal.ThrowExceptionForHR(set(chain,1,IntPtr.Zero));
                    int exclusive;
                    Marshal.ThrowExceptionForHR(get(chain,out exclusive,IntPtr.Zero));
                    if (exclusive==0) throw new Exception("DXGI did not enter fullscreen mode.");
                    var probe = Stopwatch.StartNew();
                    bool hidden = false;
                    SetCursorPos(screen.Bounds.Left+screen.Bounds.Width/2,screen.Bounds.Bottom-1);
                    while (probe.ElapsedMilliseconds<1900) {
                        Application.DoEvents();
                        Marshal.ThrowExceptionForHR(present(chain,1,0));
                        bool surface = IsWindowVisible(dockHandle) || (barHandle!=IntPtr.Zero && IsWindowVisible(barHandle)) ||
                            (launcherHandle!=IntPtr.Zero && IsWindowVisible(launcherHandle));
                        if (!surface) hidden = true;
                        if ((hidden || probe.ElapsedMilliseconds>750) && surface)
                            throw new Exception("A Dock surface became visible during a DXGI fullscreen presentation.");
                        Thread.Sleep(12);
                    }
                    Marshal.ThrowExceptionForHR(get(chain,out exclusive,IntPtr.Zero));
                    if (!hidden || exclusive==0 || GetForegroundWindow()!=form.Handle || Window("Launchpad")!=null)
                        throw new Exception("The fullscreen fixture lost exclusive state or a launcher appeared.");
                    Marshal.ThrowExceptionForHR(set(chain,0,IntPtr.Zero));
                    var recovered = WaitFor(()=>DockAt(screen),"Dock returns after leaving exclusive fullscreen");
                    var start = WaitFor(()=>Control(recovered,"OpenLaunchpad"),"Start is available on the recovered Dock");
                    ((InvokePattern)start.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    WaitFor(()=>Window("Launchpad"),"Start opens after leaving exclusive fullscreen");
                    Keys("{ESC}");
                    Until(()=>Window("Launchpad")==null,"Start closes after the mode switch");
                    Console.WriteLine("PASS Direct3D 11 fullscreen transition "+cycle+" with exclusive state confirmed by DXGI");
                }
            } finally {
                if (set!=null) set(chain,0,IntPtr.Zero);
                if (context!=IntPtr.Zero) Marshal.Release(context);
                if (chain!=IntPtr.Zero) Marshal.Release(chain);
                if (device!=IntPtr.Zero) Marshal.Release(device);
                form.Close();
                SetCursorPos(cursor.X,cursor.Y);
                if (previous!=IntPtr.Zero) SetForegroundWindow(previous);
            }
        }
    }
}
