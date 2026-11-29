using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed partial class StatusBarWindow
    {
        // Stored left to right, independent of the translated labels.
        private static readonly string[] DefaultOrder = { "Tray", "Language", "Network", "Sound", "Battery", "Notifications", "Clock" };
        private readonly Dictionary<string,Button> widgets = new Dictionary<string,Button>();
        private readonly Button editDone = Visuals.Button("StatusBar.Done", Loc.Get("StatusDone"));
        private readonly TextBlock editHelp = new TextBlock { Margin = new Thickness(8,0,8,0), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        private List<string> appliedOrder, appliedHidden;
        private string[] layout;
        private bool editingLayout;
        private Point dragStart;
        private Button armed, dragTarget;
        private IntPtr editReturnWindow;

        private static string ItemId(Button button) { return AutomationProperties.GetAutomationId(button).Substring("StatusBar.".Length); }

        internal static string[] NormalizeOrder(IEnumerable<string> stored)
        {
            return (stored ?? Enumerable.Empty<string>()).Where(id => DefaultOrder.Contains(id))
                .Concat(DefaultOrder).Distinct(StringComparer.Ordinal).ToArray();
        }

        private void ConfigureLayout()
        {
            editDone.Click += delegate { SetEditing(false); };
            editDone.Visibility = editHelp.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(editDone,Dock.Left);
            // Keep the help in the remaining centre column on narrow monitors.
            var centre = new Grid();
            centre.Children.Add(scroller);
            centre.Children.Add(editHelp);
            editHelp.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(editDone);
            row.Children.Add(centre);
            foreach (var button in actions) {
                widgets.Add(ItemId(button),button);
                DockPanel.SetDock(button,Dock.Right);
                WireDrag(button);
                button.ContextMenu = LayoutMenu(button);
            }
            frame.ContextMenu = LayoutMenu(null);
            PreviewKeyDown += (s,e) => {
                if (!editingLayout) return;
                if (e.Key == Key.Escape) { SetEditing(false); e.Handled = true; return; }
                var focused = Keyboard.FocusedElement as Button;
                if (focused == null || !actions.Contains(focused) || Keyboard.Modifiers != ModifierKeys.Control ||
                    (e.Key != Key.Left && e.Key != Key.Right)) return;
                int next = Array.IndexOf(layout,ItemId(focused)) + (e.Key == Key.Left ? -1 : 1);
                if (next >= 0 && next < layout.Length) { MoveItem(ItemId(focused),layout[next]); focused.Focus(); }
                e.Handled = true;
            };
            RefreshLayout();
        }

        private ContextMenu LayoutMenu(Button target)
        {
            var menu = Visuals.Menu();
            menu.Opened += delegate {
                menus.Close();
                menu.Items.Clear();
                if (editingLayout && target != null) {
                    var id = ItemId(target);
                    var index = Array.IndexOf(layout,id);
                    if (index > 0) menu.Items.Add(Visuals.MenuItem(Loc.Get("MoveLeft"), delegate { MoveItem(id,layout[index-1]); }));
                    if (index+1 < layout.Length) menu.Items.Add(Visuals.MenuItem(Loc.Get("MoveRight"), delegate { MoveItem(id,layout[index+1]); }));
                    menu.Items.Add(Visuals.MenuItem(Loc.Get(Hidden(id) ? "StatusShowItem" : "StatusHideItem"),delegate { ToggleItem(target); }));
                    menu.Items.Add(new Separator());
                }
                var toggle = Visuals.MenuItem(Loc.Get(editingLayout ? "StatusDone" : "StatusCustomize"),delegate { SetEditing(!editingLayout); });
                AutomationProperties.SetAutomationId(toggle,"StatusBar.Customize");
                menu.Items.Add(toggle);
            };
            return menu;
        }

        private void SetEditing(bool edit)
        {
            editingLayout = edit;
            if (edit) { editReturnWindow = WindowList.GetForegroundWindow(); SetExpanded(false); menus.Close(); }
            if (armed != null) { armed.ReleaseMouseCapture(); armed = null; }
            editDone.Visibility = editHelp.Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in actions) PaintItem(button);
            if (edit) { Activate(); editDone.Focus(); }
            else if (editReturnWindow != IntPtr.Zero && WindowList.GetForegroundWindow() == new WindowInteropHelper(this).Handle)
                ui.Platform.FocusWindow(editReturnWindow);
        }

        private void WireDrag(Button button)
        {
            button.PreviewMouseLeftButtonDown += (s,e) => {
                if (!editingLayout) return;
                dragStart = e.GetPosition(row); armed = button;
                button.CaptureMouse(); e.Handled = true;
            };
            button.PreviewMouseLeftButtonUp += (s,e) => {
                if (armed != button) return;
                armed = null; button.ReleaseMouseCapture(); e.Handled = true;
                if (Math.Abs(e.GetPosition(row).X-dragStart.X) < SystemParameters.MinimumHorizontalDragDistance) {
                    if (new Rect(button.RenderSize).Contains(e.GetPosition(button))) ToggleItem(button);
                    return;
                }
                var target = actions.FirstOrDefault(candidate => new Rect(candidate.RenderSize).Contains(e.GetPosition(candidate)));
                if (target != null) MoveItem(ItemId(button),ItemId(target));
            };
            button.PreviewMouseMove += (s,e) => {
                if (armed != button || Math.Abs(e.GetPosition(row).X-dragStart.X) < SystemParameters.MinimumHorizontalDragDistance) return;
                var next = actions.FirstOrDefault(item => item != button && new Rect(item.RenderSize).Contains(e.GetPosition(item)));
                if (dragTarget == next) return;
                if (dragTarget != null) dragTarget.Background = Brushes.Transparent;
                dragTarget = next;
                if (next != null) next.Background = Appearance.Selection;
            };
            button.LostMouseCapture += delegate {
                if (armed == button) armed = null;
                if (dragTarget != null) { dragTarget.Background = Brushes.Transparent; dragTarget = null; }
            };
        }

        private void MoveItem(string id, string target)
        {
            if (id == target) return;
            var next = layout.ToList();
            int index = next.IndexOf(target);
            next.Remove(id);
            next.Insert(index,id);
            ui.Settings.StatusBarOrder = next;
            ui.Changed();
        }

        private bool Hidden(string id) { return ui.Settings.HiddenStatusItems != null && ui.Settings.HiddenStatusItems.Contains(id); }

        private void ToggleItem(Button button)
        {
            var hidden = new HashSet<string>(ui.Settings.HiddenStatusItems ?? new List<string>());
            var id = ItemId(button);
            if (!hidden.Remove(id)) hidden.Add(id);
            ui.Settings.HiddenStatusItems = DefaultOrder.Where(hidden.Contains).ToList();
            ui.Changed();
        }

        private void PaintItem(Button button)
        {
            bool hidden = Hidden(ItemId(button));
            bool unavailable = button == battery && status.Battery < 0;
            button.Cursor = editingLayout ? Cursors.SizeWE : Cursors.Hand;
            button.Focusable = editingLayout;
            button.Visibility = editingLayout || (!hidden && !unavailable) ? Visibility.Visible : Visibility.Collapsed;
            button.Opacity = editingLayout && hidden ? .5 : 1;
            if (editingLayout && unavailable) batteryIndicator.SetCharge(-1);
        }

        private void RefreshLayout()
        {
            if (layout != null && appliedOrder == ui.Settings.StatusBarOrder && appliedHidden == ui.Settings.HiddenStatusItems) return;
            appliedOrder = ui.Settings.StatusBarOrder;
            appliedHidden = ui.Settings.HiddenStatusItems;
            layout = NormalizeOrder(appliedOrder);
            if (Hidden("Tray") && expanded) SetExpanded(false);
            foreach (var id in layout) {
                var item = widgets[id];
                row.Children.Remove(item);
                row.Children.Insert(1,item);
                PaintItem(item);
            }
        }
    }
}
