using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed class QuickBrightnessPanel : GroupBox
    {
        private readonly ConnectedDisplay display;
        private readonly Slider slider;
        private readonly TextBlock amount, caption;
        private readonly Action changed;
        private DisplayBrightness target;
        private bool busy, closed, removed, applying;
        private DateTime retryAfter;
        private Request pending;

        private sealed class Request
        {
            internal int Percent;
            internal readonly TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        internal string ScreenId { get { return display.Screen.Id; } }
        internal string DisplayName { get { return display.Name; } }
        internal int? Current { get; private set; }
        internal bool Checking { get; private set; }

        internal QuickBrightnessPanel(ConnectedDisplay display, Action changed)
        {
            this.display = display; this.changed = changed;
            Header = StatusMenuChrome.Label(display.Name, DesignTokens.Body, "MenuText");
            Margin = new Thickness(0,0,0,8);
            Visuals.Identify(this, "StatusMenu.Monitor", display.Name);
            AutomationProperties.SetItemStatus(this, ScreenId);
            var levels = new StackPanel { Margin = new Thickness(4,0,4,0) };
            var line = new DockPanel();
            amount = StatusMenuChrome.Label("", DesignTokens.Caption, "MenuText");
            DockPanel.SetDock(amount, Dock.Right);
            line.Children.Add(amount);
            Checking = display.Screen.Handle != IntPtr.Zero && !display.Mirrored;
            string status = display.Mirrored ? "MonitorMirrored" : Checking ? "MonitorChecking" : "MonitorInactive";
            caption = StatusMenuChrome.Label(Loc.Get(status),
                DesignTokens.Caption, "MenuMuted");
            line.Children.Add(caption);
            levels.Children.Add(line);
            slider = new Slider { Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 5,
                TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, Visibility = Visibility.Collapsed };
            slider.SetResourceReference(FrameworkElement.StyleProperty, "MenuVolume");
            Visuals.Identify(slider, "StatusMenu.Brightness", Loc.Get("QuickBrightness") + " · " + display.Name);
            slider.ValueChanged += delegate {
                if (!closed && !applying && Current.HasValue) Queue((int)Math.Round(slider.Value));
            };
            levels.Children.Add(slider);
            Content = levels;
        }

        internal bool Matches(ConnectedDisplay next)
        {
            return display.Screen.Handle == next.Screen.Handle && display.Mirrored == next.Mirrored && display.Name == next.Name;
        }

        internal void Refresh()
        {
            if (!busy && !closed && !display.Mirrored && display.Screen.Handle != IntPtr.Zero &&
                !slider.IsMouseCaptureWithin && DateTime.UtcNow >= retryAfter) Exchange();
        }

        internal Task<bool> ApplyAsync(int percent)
        {
            if (closed || (!Checking && !Current.HasValue) || percent < 0 || percent > 100) return Task.FromResult(false);
            return Queue(percent);
        }

        private Task<bool> Queue(int percent)
        {
            if (pending != null) pending.Done.TrySetResult(false);
            var request = new Request { Percent = percent };
            pending = request;
            amount.Text = percent + "%";
            Exchange();
            return request.Done.Task;
        }

        private async void Exchange()
        {
            if (busy || closed) return;
            busy = true;
            try {
                do {
                    var request = pending;
                    pending = null;
                    if (target == null) target = await Task.Run(() => DisplayBrightness.Open(display.Screen));
                    var device = target;
                    int? level = request == null ? (int?)null : request.Percent;
                    int actual = -1;
                    if (!removed && device != null)
                        actual = await Task.Run(() => device.Exchange(display.Screen, level));
                    if (request != null) request.Done.TrySetResult(!removed && actual >= 0 && actual == device.Represented(request.Percent));
                    if (removed) return;
                    if (actual < 0) {
                        if (pending != null) pending.Done.TrySetResult(false);
                        pending = null;
                        Release();
                        // Reprobe an unavailable monitor in case DDC/CI is enabled in its OSD.
                        retryAfter = DateTime.UtcNow.AddSeconds(15);
                    }
                    if (!closed) ShowReading(actual);
                } while (pending != null);
            } finally {
                busy = false;
                if (closed) Release();
            }
        }

        private void ShowReading(int actual)
        {
            int? reading = actual < 0 ? (int?)null : actual;
            bool notify = Checking || Current != reading;
            Checking = false;
            Current = reading;
            caption.Text = Loc.Get(reading.HasValue ? "QuickBrightness" : "MonitorUnavailable");
            applying = true;
            try {
                if (reading.HasValue) {
                    if (slider.Visibility != Visibility.Visible && target.Levels != null) {
                        slider.Minimum = target.Levels.First();
                        slider.Maximum = target.Levels.Last();
                        slider.Ticks = new DoubleCollection(target.Levels.Select(level => (double)level));
                    }
                    if (pending == null) {
                        if (!slider.IsMouseCaptureWithin) slider.Value = actual;
                        amount.Text = actual + "%";
                    }
                } else amount.Text = "";
                slider.Visibility = reading.HasValue ? Visibility.Visible : Visibility.Collapsed;
            } finally { applying = false; }
            if (notify) changed();
        }

        internal void Detach(bool disconnected)
        {
            closed = true;
            removed = disconnected;
            // A dismissed popup still owns its last gesture. Losing the physical
            // target, on the other hand, invalidates the queued write immediately.
            if (disconnected && pending != null) {
                pending.Done.TrySetResult(false);
                pending = null;
            }
            if (!busy) Release();
        }

        private void Release()
        {
            var device = target;
            target = null;
            if (device != null) Task.Run((Action)device.Dispose);
        }
    }
}
