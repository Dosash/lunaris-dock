using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed partial class StatusBarWindow
    {
        // Stored left to right, independent of the translated labels.
        private static readonly string[] DefaultOrder = { "Tray", "Language", "Network", "Monitors", "Sound", "Battery", "Notifications", "Clock" };
        private readonly Dictionary<string,Button> widgets = new Dictionary<string,Button>();
        private readonly Button editDone = Visuals.Button("StatusBar.Done", Loc.Get("StatusDone"));
        private readonly TextBlock editHelp = new TextBlock { Margin = new Thickness(8,0,8,0), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        private List<string> appliedOrder, appliedHidden;
        private string[] layout;
        private bool editingLayout;
        private Point dragStart;
        private double grabOffset;
        private bool dragging;
        private int insertionIndex;
        private Button armed;
        private readonly Border insertionSlot = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,2,0,2),
            CornerRadius = new CornerRadius(DesignTokens.RadiusControl), BorderThickness = new Thickness(1.5),
            RenderTransform = new TranslateTransform() };
        private IntPtr editReturnWindow;

        private static string ItemId(Button button) { return AutomationProperties.GetAutomationId(button).Substring("StatusBar.".Length); }

        internal static string[] NormalizeOrder(IEnumerable<string> stored)
        {
            return (stored ?? Enumerable.Empty<string>()).Where(id => DefaultOrder.Contains(id))
                .Concat(DefaultOrder).Distinct(StringComparer.Ordinal).ToArray();
        }

        private void ConfigureLayout()
        {
            var layers = new Grid { ClipToBounds = true };
            layers.Children.Add(insertionSlot);
            layers.Children.Add(row);
            frame.Child = layers;
            IsVisibleChanged += delegate { if (!IsVisible) EndGesture(); };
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
                if (e.Key == Key.Escape) {
                    if (armed != null) EndGesture(); else SetEditing(false);
                    e.Handled = true; return;
                }
                if (armed != null) return;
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
                EndGesture();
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
            EndGesture();
            editDone.Visibility = editHelp.Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in actions) PaintItem(button);
            if (edit) { Activate(); editDone.Focus(); }
            else if (editReturnWindow != IntPtr.Zero && WindowList.GetForegroundWindow() == new WindowInteropHelper(this).Handle)
                ui.Platform.FocusWindow(editReturnWindow);
        }

        private void WireDrag(Button button)
        {
            button.RenderTransform = new TranslateTransform();
            button.PreviewMouseLeftButtonDown += (s,e) => {
                if (!editingLayout) return;
                EndGesture();
                button.Focus();
                dragStart = e.GetPosition(row);
                grabOffset = e.GetPosition(button).X;
                if (button.CaptureMouse()) armed = button;
                e.Handled = true;
            };
            button.PreviewMouseLeftButtonUp += (s,e) => {
                if (armed != button) return;
                TrackGesture(e.GetPosition(row));
                bool toggle = !dragging && new Rect(button.RenderSize).Contains(e.GetPosition(button));
                int drop = dragging ? insertionIndex : -1;
                EndGesture();
                e.Handled = true;
                if (toggle) ToggleItem(button);
                else if (drop >= 0) MoveToIndex(ItemId(button),drop);
            };
            button.PreviewMouseMove += (s,e) => {
                if (armed != button) return;
                TrackGesture(e.GetPosition(row)); e.Handled = true;
            };
            button.LostMouseCapture += delegate { if (armed == button) EndGesture(); };
        }

        private void TrackGesture(Point pointer)
        {
            if (!dragging) {
                if (Math.Abs(pointer.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(pointer.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragging = true;
                Panel.SetZIndex(armed, 1);
                ToolTipService.SetIsEnabled(armed, false);
                armed.SetResourceReference(Control.BackgroundProperty, "StatusSelection");
                editHelp.Visibility = Visibility.Hidden;
            }
            double width = armed.ActualWidth;
            double wanted = pointer.X - grabOffset;
            double left = Math.Max(0, Math.Min(wanted, row.ActualWidth - width));
            Shift(armed, left - LayoutInformation.GetLayoutSlot(armed).Left, false);

            // Use resting layout slots, never an animated button's current bounds:
            // reversing a drag mid-animation must produce the same insertion point.
            int original = Array.IndexOf(layout, ItemId(armed));
            double slotLeft = LayoutInformation.GetLayoutSlot(widgets[layout[0]]).Left;
            int slot = 0;
            foreach (var id in layout) {
                var other = widgets[id];
                if (other == armed) continue;
                if (wanted < slotLeft + other.ActualWidth / 2) break;
                slotLeft += other.ActualWidth;
                slot++;
            }
            bool inside = new Rect(row.RenderSize).Contains(pointer);
            insertionIndex = inside ? slot : -1;
            insertionSlot.Visibility = inside ? Visibility.Visible : Visibility.Collapsed;
            insertionSlot.Width = width;
            ((TranslateTransform)insertionSlot.RenderTransform).X = slotLeft;
            for (int i = 0; i < layout.Length; i++) {
                var other = widgets[layout[i]];
                if (other == armed) continue;
                double offset = 0;
                if (inside && i > original && i <= slot) offset = -width;
                else if (inside && i >= slot && i < original) offset = width;
                Shift(other, offset, Appearance.Motion);
            }
        }

        private static void Shift(Button button, double offset, bool animate)
        {
            var shift = (TranslateTransform)button.RenderTransform;
            if (animate && (double)shift.GetAnimationBaseValue(TranslateTransform.XProperty) == offset) return;
            double from = shift.X;
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            shift.X = offset;
            if (animate && from != offset)
                shift.BeginAnimation(TranslateTransform.XProperty, StatusMenuChrome.Motion(from, offset, DesignTokens.MotionShort));
        }

        private void EndGesture()
        {
            if (armed == null) return;
            var button = armed;
            armed = null;
            if (button.IsMouseCaptured) button.ReleaseMouseCapture();
            if (!dragging) return;
            dragging = false;
            insertionSlot.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(button, 0);
            ToolTipService.SetIsEnabled(button, true);
            if (button.IsMouseOver) button.SetResourceReference(Control.BackgroundProperty, "StatusSelection");
            else button.Background = Brushes.Transparent;
            editHelp.Visibility = editingLayout ? Visibility.Visible : Visibility.Collapsed;
            foreach (var item in actions) Shift(item, 0, false);
        }

        private void MoveItem(string id, string target)
        {
            MoveToIndex(id, Array.IndexOf(layout,target));
        }

        private void MoveToIndex(string id, int index)
        {
            if (index < 0 || index >= layout.Length || layout[index] == id) return;
            var next = layout.ToList();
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
            EndGesture();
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
