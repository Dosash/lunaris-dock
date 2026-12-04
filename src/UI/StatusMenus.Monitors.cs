using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Lunaris
{
    internal sealed partial class StatusMenus
    {
        internal void OpenMonitors(Button button, ScreenInfo source, DesktopUi ui)
        {
            if (!Begin(button, "Monitors", "StatusMonitors", source)) return;
            var window = popup;
            var root = new StackPanel();
            var monitors = new MonitorListPanel();
            root.Children.Add(monitors);
            root.Children.Add(StatusMenuChrome.Rule());
            Button presets = null;
            presets = Choice("BrightnessPresets", Loc.Get("BrightnessPresets"), delegate {
                root.Visibility = Visibility.Collapsed;
                ShowMonitorPresets(ui, monitors, delegate {
                    if (popup != window) return;
                    heading.Text = window.Title = Loc.Get("StatusMonitors");
                    root.Visibility = Visibility.Visible;
                    Place();
                    presets.Focus();
                });
            });
            root.Children.Add(presets);
            body.Children.Add(root);
            window.Closed += delegate { monitors.Stop(); };
            Show();
        }
    }

    internal sealed class MonitorListPanel : StackPanel
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private readonly TextBlock state = StatusMenuChrome.Label(Loc.Get("MonitorChecking"), DesignTokens.Caption, "MenuMuted");
        private bool busy, stopped;

        internal event Action Changed;
        internal bool Discovered { get; private set; }
        internal QuickBrightnessPanel[] Rows { get { return Children.OfType<QuickBrightnessPanel>().ToArray(); } }

        internal MonitorListPanel()
        {
            Children.Add(state);
            timer.Tick += delegate { Refresh(); };
            Loaded += delegate { if (!stopped) { timer.Start(); Refresh(); } };
        }

        private void Notify() { if (Changed != null) Changed(); }

        private async void Refresh()
        {
            if (busy || stopped) return;
            busy = true;
            try {
                var displays = await Task.Run(() => ConnectedDisplay.Read());
                if (stopped) return;
                bool changed = !Discovered;
                var old = Rows;
                foreach (var row in old) {
                    if (displays.Any(d => String.Equals(d.Screen.Id, row.ScreenId, StringComparison.OrdinalIgnoreCase) && row.Matches(d))) continue;
                    row.Detach(true);
                    Children.Remove(row);
                    changed = true;
                }
                for (int i = 0; i < displays.Length; i++) {
                    var display = displays[i];
                    var row = old.FirstOrDefault(r => Children.Contains(r) && String.Equals(r.ScreenId, display.Screen.Id, StringComparison.OrdinalIgnoreCase));
                    if (row == null) {
                        row = new QuickBrightnessPanel(display, Notify);
                        Children.Insert(i + 1, row);
                        changed = true;
                    } else if (Children.IndexOf(row) != i + 1) {
                        Children.Remove(row);
                        Children.Insert(i + 1, row);
                        changed = true;
                    }
                    row.Refresh();
                }
                state.Text = Loc.Get("MonitorNone");
                state.Visibility = displays.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Discovered = true;
                if (changed) Notify();
            } finally { busy = false; }
        }

        internal void Stop()
        {
            stopped = true;
            timer.Stop();
            foreach (var row in Rows) row.Detach(false);
        }
    }
}
