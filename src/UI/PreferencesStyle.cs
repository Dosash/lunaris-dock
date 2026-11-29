using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed partial class Preferences
    {
        private readonly Dictionary<string, Button> styleButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Slider> styleSliders = new Dictionary<string, Slider>();
        private readonly Dictionary<string, TextBlock> styleReadouts = new Dictionary<string, TextBlock>();
        private DockStyle originalLook;
        private bool syncStyle, darkSample;

        private void BuildStyleControls()
        {
            originalLook = DockStyle.Capture(ui.Settings);
            AddAction("PreviewActions", "Preview.Background", "PreviewDark", delegate {
                darkSample = !darkSample;
                RefreshStylePreview();
            });
            AddAction("PreviewActions", "Style.Undo", "UndoLook", delegate { ApplyLook(originalLook); });
            foreach (string id in new[] { "Compact", "Matte", "Lunar" })
                AddAction("StyleChoices", "Style." + id, "Style" + id, delegate { ApplyLook(DockStyle.Preset(id,ui.Settings)); });
            AddAction("StyleChoices", "Style.Saved", "SavedLook", delegate {
                if (ui.Settings.SavedDockStyle != null) ApplyLook(ui.Settings.SavedDockStyle);
            });
            AddAction("StyleActions", "Style.Save", "SaveLook", delegate {
                ui.Settings.SavedDockStyle = DockStyle.Capture(ui.Settings);
                ui.Persist();
                RefreshStylePreview();
            });
            AddAction("StyleActions", "Style.Reset", "ResetLook", delegate {
                if (MessageBox.Show(this, Loc.Get("ResetLookConfirm"), Loc.Get("ResetLook"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    ApplyLook(DockStyle.Capture(new UserSettings()));
            });
            AddStyleSlider("DockSpacing", 0, 24, 1, v => ui.Settings.DockSpacing = v);
            AddStyleSlider("DockOpacity", 35, 100, 1, v => ui.Settings.DockOpacity = v / 100.0);
            AddStyleSlider("MagnifyScale", 100, 160, 1, v => ui.Settings.MagnifyScale = v / 100.0);
        }

        private void AddAction(string container, string id, string key, Action action)
        {
            var button = Visuals.Button(id, Loc.Get(key));
            var label = new TextBlock { Margin = new Thickness(8, 4, 8, 4), TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.TextProperty, "Strings." + key);
            label.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            button.SetResourceReference(AutomationProperties.NameProperty, "Strings." + key);
            button.SetResourceReference(ToolTipProperty, "Strings." + key);
            button.Margin = new Thickness(2);
            button.Content = label;
            button.Click += delegate { action(); };
            Part<Panel>(container).Children.Add(button);
            styleButtons[id] = button;
        }

        private void AddStyleSlider(string key, int min, int max, int step, Action<double> set)
        {
            var row = new Grid { MinHeight = 40, Margin = new Thickness(12,0,12,0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.TextProperty, "Strings." + key);
            var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 4,
                TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            Visuals.Identify(slider, key, Loc.Get(key));
            slider.SetResourceReference(AutomationProperties.NameProperty, "Strings." + key);
            var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            value.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Grid.SetColumn(slider,1); Grid.SetColumn(value,2);
            row.Children.Add(label); row.Children.Add(slider); row.Children.Add(value);
            Part<Panel>("StyleSliders").Children.Add(row);
            styleSliders.Add(key,slider); styleReadouts.Add(key,value);
            slider.ValueChanged += delegate {
                if (syncStyle) return;
                set(slider.Value);
                ui.UpdateDockStyle();
                RefreshStylePreview();
            };
        }

        private void ApplyLook(DockStyle look)
        {
            if (look == null) return;
            syncStyle = true;
            try {
                look.Apply(ui.Settings);
                Part<Slider>("DockSize").Value = ui.Settings.Size;
                Part<CheckBox>("Magnify").IsChecked = ui.Settings.Magnify;
                Part<CheckBox>("LiquidGlass").IsChecked = ui.Settings.LiquidGlass;
                foreach (RadioButton choice in Part<Panel>("ThemeOptions").Children)
                    choice.IsChecked = (string)choice.Tag == ui.Settings.Theme;
                Part<Panel>("ColorFields").Children.Clear();
                BuildColorEditor();
                ui.Changed();
            }
            finally { syncStyle = false; }
            UpdateColorEditor();
            RefreshStylePreview();
        }

        private void RefreshStylePreview()
        {
            if (originalLook == null || syncStyle) return;
            var s = ui.Settings;
            syncStyle = true;
            try {
                Part<TextBlock>("SizeValue").Text = Loc.Format("SizePoints", Math.Round(s.Size));
                styleSliders["DockSpacing"].Value = s.DockSpacing;
                styleSliders["DockOpacity"].Value = s.DockOpacity * 100;
                styleSliders["MagnifyScale"].Value = s.MagnifyScale * 100;
                styleSliders["MagnifyScale"].IsEnabled = s.Magnify;
                styleSliders["DockOpacity"].IsEnabled = Appearance.TransparencyEnabled;
                foreach (var entry in styleSliders)
                    styleReadouts[entry.Key].Text = Math.Round(entry.Value.Value) + (entry.Key == "DockSpacing" ? "" : "%");
                var background = styleButtons["Preview.Background"];
                string backdrop = darkSample ? "PreviewLight" : "PreviewDark";
                ((TextBlock)background.Content).SetResourceReference(TextBlock.TextProperty, "Strings." + backdrop);
                background.SetResourceReference(AutomationProperties.NameProperty, "Strings." + backdrop);
                background.SetResourceReference(ToolTipProperty, "Strings." + backdrop);
                styleButtons["Style.Undo"].IsEnabled = !originalLook.Matches(s);
                styleButtons["Style.Saved"].IsEnabled = s.SavedDockStyle != null;
                bool saved = s.SavedDockStyle != null && s.SavedDockStyle.Matches(s);
                styleButtons["Style.Save"].IsEnabled = !saved;
                foreach (string id in new[] { "Compact", "Matte", "Lunar", "Saved" }) {
                    bool chosen = id == "Saved" ? saved : DockStyle.Preset(id,s).Matches(s);
                    var button = styleButtons["Style." + id];
                    button.Background = chosen ? Appearance.Selection : Brushes.Transparent;
                    ((TextBlock)button.Content).FontWeight = chosen ? FontWeights.SemiBold : FontWeights.Normal;
                }
                Part<Border>("PreviewBackdrop").Background = new LinearGradientBrush(
                    Visuals.Brush(darkSample ? "#18253A" : "#B7D8EA").Color, Visuals.Brush(darkSample ? "#415979" : "#E9E9F4").Color, 20);
                var plate = Part<Border>("PreviewPlate");
                plate.Background = Appearance.DockBrush(s.DockOpacity);
                plate.BorderBrush = Appearance.Glass == null ? (Brush)Appearance.Border : Appearance.Glass.Rim;
                var stack = Part<Panel>("SampleIcons");
                stack.Children.Clear();
                // Use the same icon renderer and any personal artwork when these apps are installed.
                var explorer = ui.Catalog.FirstOrDefault(a => String.Equals(a.Id, "Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase) ||
                    (a.Id ?? "").EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase));
                var browser = ui.Catalog.FirstOrDefault(a => (a.Id ?? "").IndexOf("MSEdge", StringComparison.OrdinalIgnoreCase) >= 0);
                double art = s.Size * .85;
                double lift = Math.Max(8, art * .13) * (s.MagnifyScale - 1) / .28;
                plate.Margin = new Thickness(0, s.Magnify ? Math.Ceiling(art * (s.MagnifyScale - 1) + lift) : 4, 0, 0);
                AddSample(stack,ui.IconArt(ui.IconFor(null,null,null),art),false,art);
                AddSample(stack,explorer == null ? SampleArt("folder","archive","#DBA238",art) : ui.IconArt(ui.IconFor(explorer,null,null),art),false,art);
                AddSample(stack,browser == null ? SampleArt("tile","globe","#147EBA",art) : ui.IconArt(ui.IconFor(browser,null,null),art),true,art);
                AddSample(stack,Visuals.FolderIcon(art,null,null),false,art);
            }
            finally { syncStyle = false; }
        }

        private static UIElement SampleArt(string shape,string glyph,string color,double size)
        {
            var design = IconDesign.Default("preview",shape == "folder");
            design.Glyph = glyph; design.BaseColor = color;
            return design.Render(size);
        }

        private void AddSample(Panel stack, UIElement art, bool active, double size)
        {
            var cell = new Grid { Width = Math.Ceiling(size * 1.18 + ui.Settings.DockSpacing), Height = size + 8,
                Background = Brushes.Transparent };
            var scale = new ScaleTransform(1,1);
            var lift = new TranslateTransform();
            var transform = new TransformGroup();
            transform.Children.Add(scale);
            transform.Children.Add(lift);
            var icon = new Border { Child = art, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
                RenderTransformOrigin = new Point(.5,1), RenderTransform = transform };
            cell.Children.Add(icon);
            if (active) cell.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(2),
                Background = Appearance.Text, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center });
            Action<double> animate = factor => {
                Visuals.Animate(scale,ScaleTransform.ScaleXProperty,factor,DesignTokens.MotionShort);
                Visuals.Animate(scale,ScaleTransform.ScaleYProperty,factor,DesignTokens.MotionShort);
                Visuals.Animate(lift,TranslateTransform.YProperty,-Math.Max(8,size * .13) * (factor - 1) / .28,DesignTokens.MotionShort);
            };
            cell.MouseEnter += delegate { Panel.SetZIndex(cell,1); if (ui.Settings.Magnify) animate(ui.Settings.MagnifyScale); };
            cell.MouseLeave += delegate { Panel.SetZIndex(cell,0); animate(1); };
            stack.Children.Add(cell);
        }
    }
}
