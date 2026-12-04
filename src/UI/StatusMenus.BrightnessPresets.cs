using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Lunaris
{
    internal sealed partial class StatusMenus
    {
        private void ShowMonitorPresets(DesktopUi ui, MonitorListPanel monitors, Action back)
        {
            var container = body;
            var title = heading;
            var menu = popup;
            BrightnessPresetPage page = null;
            page = new BrightnessPresetPage(ui.Settings, monitors, caption => menu.Title = title.Text = caption, delegate {
                container.Children.Remove(page);
                back();
            });
            container.Children.Add(page);
            Place();
        }

        private sealed class BrightnessPresetPage : StackPanel
        {
            private readonly UserSettings settings;
            private readonly MonitorListPanel monitors;
            private readonly Action<string> setTitle;
            private readonly Action back;
            private TextBlock result;
            private TextBlock discovery;
            private readonly List<Button> applyButtons = new List<Button>();
            private TextBox nameField;
            private StackPanel displayFields;
            private BrightnessPreset editing;
            private readonly Dictionary<string, DraftDisplay> draft =
                new Dictionary<string, DraftDisplay>(StringComparer.OrdinalIgnoreCase);

            private sealed class DraftDisplay
            {
                internal StackPanel Row;
                internal CheckBox Include;
                internal TextBlock Label;
                internal Slider Level;
                internal string DisplayName;
                internal bool Initialized;
            }

            internal BrightnessPresetPage(UserSettings settings, MonitorListPanel monitors, Action<string> setTitle, Action back)
            {
                this.settings = settings;
                this.monitors = monitors;
                this.setTitle = setTitle;
                this.back = back;
                Loaded += delegate { monitors.Changed += SyncDisplays; SyncDisplays(); };
                Unloaded += delegate { monitors.Changed -= SyncDisplays; };
                ShowList();
            }

            private void AddResult()
            {
                result = StatusMenuChrome.Label("", DesignTokens.Caption, "MenuText");
                result.Margin = new Thickness(4,4,4,2);
                result.Visibility = Visibility.Collapsed;
                AutomationProperties.SetAutomationId(result, "StatusMenu.PresetResult");
                AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
                Children.Add(result);
            }

            private void Report(string message)
            {
                result.Text = message;
                result.Visibility = Visibility.Visible;
                result.BringIntoView();
            }

            private void ShowList()
            {
                nameField = null;
                draft.Clear();
                Children.Clear();
                applyButtons.Clear();
                setTitle(Loc.Get("BrightnessPresets"));
                Children.Add(Choice("PresetsBack", Loc.Get("PresetBack"), back));
                Children.Add(Choice("PresetCreate", Loc.Get("PresetCreate"), () => Edit(null)));
                discovery = StatusMenuChrome.Label(Loc.Get("MonitorChecking"), DesignTokens.Caption, "MenuMuted");
                Children.Add(discovery);
                AddResult();
                foreach (var preset in settings.BrightnessPresets) {
                    Children.Add(StatusMenuChrome.Rule());
                    var row = new DockPanel();
                    var edit = Choice("PresetEdit", Loc.Get("PresetEdit"), () => Edit(preset));
                    AutomationProperties.SetItemStatus(edit, preset.Name);
                    DockPanel.SetDock(edit, Dock.Right);
                    row.Children.Add(edit);
                    string caption = Loc.Format("PresetApply", preset.Name);
                    var apply = Choice("PresetApply", caption, () => Apply(preset));
                    applyButtons.Add(apply);
                    AutomationProperties.SetItemStatus(apply, preset.Name);
                    row.Children.Add(apply);
                    Children.Add(row);
                    var targets = StatusMenuChrome.Label(String.Join(" · ", preset.Displays.Select(d =>
                        DisplayName(d) + " " + d.Percent + "%")), DesignTokens.Caption, "MenuMuted");
                    targets.Margin = new Thickness(11,0,9,3);
                    Children.Add(targets);
                }
                SyncDisplays();
            }

            private static string DisplayName(BrightnessPresetDisplay display)
            {
                return String.IsNullOrWhiteSpace(display.Label) ? display.ScreenId : display.Label;
            }

            private async void Apply(BrightnessPreset preset)
            {
                if (!IsEnabled || !monitors.Discovered) return;
                IsEnabled = false;
                Report(Loc.Format("PresetApplying", preset.Name));
                try {
                    // Queue every selected target before yielding. The menu may close after the click.
                    var targets = preset.Displays.ToArray();
                    var rows = monitors.Rows;
                    var requests = targets.Select(target => {
                        var row = rows.FirstOrDefault(r =>
                            String.Equals(r.ScreenId, target.ScreenId, StringComparison.OrdinalIgnoreCase));
                        return row == null ? Task.FromResult(false) : row.ApplyAsync(target.Percent.Value);
                    }).ToArray();
                    bool[] applied = await Task.WhenAll(requests);
                    string message = Loc.Format("PresetResult", preset.Name, applied.Count(success => success), targets.Length);
                    var missed = targets.Where((target, i) => !applied[i]).Select(DisplayName).ToArray();
                    if (missed.Length != 0) message += " " + Loc.Format("PresetSkipped", String.Join(", ", missed));
                    if (IsLoaded) Report(message);
                } finally { IsEnabled = true; }
            }

            private void Edit(BrightnessPreset previous)
            {
                editing = previous;
                Children.Clear();
                draft.Clear();
                setTitle(Loc.Get(previous == null ? "PresetCreate" : "PresetEditTitle"));
                string label = Loc.Get("PresetName");
                Children.Add(StatusMenuChrome.Label(label, DesignTokens.Body, "MenuText"));
                nameField = new TextBox { Text = previous == null ? "" : previous.Name,
                    Padding = new Thickness(6,4,6,4), Margin = new Thickness(0,3,0,6) };
                nameField.SetResourceReference(Control.ForegroundProperty, "MenuText");
                nameField.SetResourceReference(TextBox.CaretBrushProperty, "MenuText");
                nameField.SetResourceReference(Control.BackgroundProperty, "MenuPanel");
                nameField.SetResourceReference(Control.BorderBrushProperty, "MenuBorder");
                Visuals.Identify(nameField, "StatusMenu.PresetName", label);
                Children.Add(nameField);
                displayFields = new StackPanel();
                Children.Add(displayFields);
                SyncDisplays();
                AddResult();
                Children.Add(Choice("PresetSave", Loc.Get("Save"), Save));
                Children.Add(Choice("PresetCancel", Loc.Get("Cancel"), ShowList));
                if (previous != null) Children.Add(Choice("PresetDelete", Loc.Get("PresetDelete"), () => Store(null)));
                nameField.Focus();
                nameField.SelectAll();
            }

            private void SyncDisplays()
            {
                if (nameField == null) {
                    discovery.Visibility = monitors.Discovered ? Visibility.Collapsed : Visibility.Visible;
                    foreach (var button in applyButtons) button.IsEnabled = monitors.Discovered;
                    return;
                }
                var online = monitors.Rows;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in online) {
                    seen.Add(row.ScreenId);
                    SyncDisplay(row.ScreenId, row.DisplayName, row.Current, row.Checking);
                }
                if (editing != null)
                    foreach (var saved in editing.Displays.Where(d => !seen.Contains(d.ScreenId)))
                        SyncDisplay(saved.ScreenId, DisplayName(saved), null, false);
                // A monitor can unplug while the user is editing its value.
                foreach (var entry in draft.Where(pair => !seen.Contains(pair.Key)).ToArray()) {
                    var d = entry.Value;
                    if (d.Include.IsChecked == true || (editing != null && editing.Displays.Any(saved =>
                        String.Equals(saved.ScreenId, entry.Key, StringComparison.OrdinalIgnoreCase))))
                        SyncDisplay(entry.Key, d.DisplayName, null, false);
                    else { displayFields.Children.Remove(d.Row); draft.Remove(entry.Key); }
                }
            }

            private void SyncDisplay(string id, string label, int? current, bool checking)
            {
                DraftDisplay d;
                if (!draft.TryGetValue(id, out d)) {
                    var saved = editing == null ? null : editing.Displays.FirstOrDefault(item =>
                        String.Equals(item.ScreenId, id, StringComparison.OrdinalIgnoreCase));
                    var field = new StackPanel { Margin = new Thickness(1,4,1,6) };
                    var include = new CheckBox { IsChecked = saved != null };
                    var text = StatusMenuChrome.Label("", DesignTokens.Body, "MenuText");
                    include.Content = text;
                    StatusMenuChrome.StyleSwitch(include);
                    var value = StatusMenuChrome.Label("", DesignTokens.Caption, "MenuMuted");
                    var level = new Slider { Minimum = 0, Maximum = 100, Value = saved == null ? current.GetValueOrDefault(50) : saved.Percent.Value,
                        TickFrequency = 1, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true };
                    level.SetResourceReference(FrameworkElement.StyleProperty, "MenuVolume");
                    level.IsEnabled = include.IsChecked == true;
                    value.Text = level.Value + "%";
                    level.ValueChanged += delegate { value.Text = ((int)Math.Round(level.Value)) + "%"; };
                    include.Checked += delegate { level.IsEnabled = true; };
                    include.Unchecked += delegate { level.IsEnabled = false; };
                    field.Children.Add(include);
                    var levels = new DockPanel();
                    value.MinWidth = 37;
                    value.TextAlignment = TextAlignment.Right;
                    DockPanel.SetDock(value, Dock.Right);
                    levels.Children.Add(value); levels.Children.Add(level);
                    field.Children.Add(levels);
                    displayFields.Children.Add(field);
                    d = new DraftDisplay { Row = field, Include = include, Label = text, Level = level, Initialized = saved != null || current.HasValue };
                    draft.Add(id,d);
                    AutomationProperties.SetItemStatus(include,id);
                    AutomationProperties.SetItemStatus(level,id);
                }
                d.DisplayName = label;
                d.Label.Text = current.HasValue ? label : label + " · " + Loc.Get(checking ? "MonitorChecking" : "QuickUnavailable");
                d.Include.IsEnabled = current.HasValue || d.Include.IsChecked == true ||
                    (editing != null && editing.Displays.Any(saved => String.Equals(saved.ScreenId, id, StringComparison.OrdinalIgnoreCase)));
                Visuals.Identify(d.Include, "StatusMenu.PresetDisplay", label);
                Visuals.Identify(d.Level, "StatusMenu.PresetLevel", label);
                if (!d.Initialized && current.HasValue) { d.Level.Value = current.Value; d.Initialized = true; }
            }

            private void Save()
            {
                string name = nameField.Text.Trim();
                if (name.Length == 0) { Report(Loc.Get("PresetNameRequired")); nameField.Focus(); return; }
                if (settings.BrightnessPresets.Any(p => p != editing && String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase))) {
                    Report(Loc.Get("PresetDuplicate")); nameField.Focus(); return;
                }
                var preset = new BrightnessPreset { Name = name };
                foreach (var pair in draft.Where(p => p.Value.Include.IsChecked == true)) {
                    var d = pair.Value;
                    preset.Displays.Add(new BrightnessPresetDisplay { ScreenId = pair.Key, Label = d.DisplayName,
                        Percent = (int)Math.Round(d.Level.Value) });
                }
                if (preset.Displays.Count == 0) { Report(Loc.Get("PresetChooseDisplay")); return; }
                Store(preset);
            }

            private void Store(BrightnessPreset replacement)
            {
                var previous = settings.BrightnessPresets;
                var next = new List<BrightnessPreset>(previous);
                if (editing == null) next.Add(replacement);
                else if (replacement == null) next.Remove(editing);
                else next[next.IndexOf(editing)] = replacement;
                settings.BrightnessPresets = next;
                try { SettingsStore.Save(settings); }
                catch (Exception ex) {
                    settings.BrightnessPresets = previous;
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
                    Report(Loc.Get("ChangesUnsaved") + " " + ex.Message);
                    return;
                }
                ShowList();
            }
        }
    }
}
