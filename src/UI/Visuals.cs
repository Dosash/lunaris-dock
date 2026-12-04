using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Shapes;

namespace Lunaris
{
    internal static class Visuals
    {
        private sealed class IconContrast
        {
            internal readonly bool NeedsLightBacking;
            internal readonly bool NeedsDarkBacking;
            internal readonly bool Solid;

            internal IconContrast(BitmapSource source)
            {
                // Sample the present artwork, regardless of app name or image format.
                double scale = Math.Min(1.0, 32.0 / Math.Max(source.PixelWidth, source.PixelHeight));
                BitmapSource thumbnail = scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
                var rgba = new FormatConvertedBitmap(thumbnail, PixelFormats.Bgra32, null, 0);
                int count = rgba.PixelWidth * rgba.PixelHeight;
                var pixels = new byte[count * 4];
                rgba.CopyPixels(pixels, rgba.PixelWidth * 4, 0);
                int clear = 0, visible = 0, nearBlack = 0, nearWhite = 0;
                for (int i = 0; i < pixels.Length; i += 4) {
                    if (pixels[i + 3] < 32) clear++;
                    if (pixels[i + 3] < 128) continue;
                    visible++;
                    if (Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) < 68) nearBlack++;
                    if (Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2])) > 198) nearWhite++;
                }
                Solid = clear <= count / 10;
                NeedsLightBacking = !Solid && visible > 0 && nearBlack >= visible * .72;
                NeedsDarkBacking = !Solid && visible > 0 && nearWhite >= visible * .72;
            }
        }

        private static readonly ConditionalWeakTable<BitmapSource, IconContrast> IconContrasts =
            new ConditionalWeakTable<BitmapSource, IconContrast>();

        internal static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        internal static Color Mix(Color a, Color b, double amount)
        {
            return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*amount), (byte)Math.Round(a.G+(b.G-a.G)*amount),
                                 (byte)Math.Round(a.B+(b.B-a.B)*amount));
        }

        internal static TextBlock Label(string value, double size, string color)
        {
            return new TextBlock { Text = value, FontFamily = size >= 20 ? UiFonts.Display : UiFonts.Text,
                FontSize = size, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center };
        }

        internal static void Identify(DependencyObject element, string id, string name)
        {
            AutomationProperties.SetAutomationId(element, id);
            AutomationProperties.SetName(element, name);
        }

        internal static Button Button(string id, string name, bool keyboardOnlyFocus = false)
        {
            var button = new Button { Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = Tip(name),
                FontFamily = UiFonts.Text,
                VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var root = new FrameworkElementFactory(typeof(Grid));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(DesignTokens.RadiusControl));
            root.AppendChild(border);
            var wash = new FrameworkElementFactory(typeof(Border), "wash");
            wash.SetValue(Border.CornerRadiusProperty, new CornerRadius(DesignTokens.RadiusControl));
            wash.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            wash.SetValue(UIElement.OpacityProperty, 0.0);
            wash.SetValue(UIElement.IsHitTestVisibleProperty, false);
            root.AppendChild(wash);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            root.AppendChild(content);
            var ring = new FrameworkElementFactory(typeof(Border), "ring");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(DesignTokens.RadiusControl));
            ring.SetResourceReference(Border.BorderBrushProperty, SystemColors.HighlightBrushKey);
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(UIElement.IsHitTestVisibleProperty, false);
            ring.SetValue(UIElement.OpacityProperty, 0.0);
            root.AppendChild(ring);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
            template.Triggers.Add(ButtonState(UIElement.IsMouseOverProperty,true,.06,"wash"));
            template.Triggers.Add(ButtonState(System.Windows.Controls.Button.IsPressedProperty,true,.10,"wash"));
            if (keyboardOnlyFocus) {
                // WPF can retain its Tab adorner when clicking an already focused button.
                button.FocusVisualStyle = null;
                Action<bool> showRing = visible => {
                    var outline = button.Template.FindName("ring", button) as Border;
                    if (outline != null) outline.Opacity = visible ? 1 : 0;
                };
                button.IsKeyboardFocusedChanged += delegate {
                    showRing(button.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
                };
                button.PreviewKeyDown += delegate { showRing(true); };
                button.PreviewMouseDown += delegate { showRing(false); };
                button.PreviewStylusDown += delegate { showRing(false); };
                button.PreviewTouchDown += delegate { showRing(false); };
            } else {
                template.Triggers.Add(ButtonState(UIElement.IsKeyboardFocusedProperty,true,1,"ring"));
            }
            template.Triggers.Add(ButtonState(UIElement.IsEnabledProperty,false,.4,null));
            button.Template = template;
            button.Foreground = Appearance.Text;
            Identify(button, id, name);
            ToolTipService.SetInitialShowDelay(button, 450);
            ToolTipService.SetBetweenShowDelay(button, 75);
            return button;
        }

        private static Trigger ButtonState(DependencyProperty property, bool value, double opacity, string target)
        {
            var trigger = new Trigger { Property = property, Value = value };
            var setter = new Setter(UIElement.OpacityProperty,opacity);
            if (target != null) setter.TargetName = target;
            trigger.Setters.Add(setter);
            return trigger;
        }

        internal static ToolTip Tip(string value)
        {
            var tip = new ToolTip { Content = value, FontFamily = UiFonts.Text, Padding = new Thickness(9,5,9,5) };
            Action paint = delegate {
                tip.Background = Appearance.Panel; tip.Foreground = Appearance.Text; tip.BorderBrush = Appearance.Border;
            };
            tip.Opened += delegate { paint(); Appearance.PaletteChanged += paint; };
            tip.Closed += delegate { Appearance.PaletteChanged -= paint; };
            return tip;
        }

        private static readonly Lazy<ResourceDictionary> MenuStyles = new Lazy<ResourceDictionary>(() => {
            using (var stream = typeof(Visuals).Assembly.GetManifestResourceStream("Lunaris.ContextMenuStyles.xaml"))
                return (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
        });

        internal static ContextMenu Menu()
        {
            var menu = new ContextMenu { FontFamily = UiFonts.Text, Padding = new Thickness(3), FontSize = 13 };
            menu.Resources.MergedDictionaries.Add(MenuStyles.Value);
            menu.Template = (ControlTemplate)MenuStyles.Value["ContextMenuFrame"];
            Action paint = delegate {
                bool hc = SystemParameters.HighContrast;
                menu.Background = hc ? SystemColors.MenuBrush : Appearance.Panel;
                menu.Foreground = hc ? SystemColors.MenuTextBrush : Appearance.Text;
                menu.BorderBrush = hc ? SystemColors.WindowTextBrush : Appearance.Border;
                menu.Resources["MenuEdge"] = menu.BorderBrush;
                menu.Resources[SystemColors.MenuBrushKey] = menu.Background;
                menu.Resources[SystemColors.MenuTextBrushKey] = menu.Foreground;
                menu.Resources[SystemColors.HighlightBrushKey] = hc ? SystemColors.HighlightBrush : Appearance.Selection;
                menu.Resources[SystemColors.HighlightTextBrushKey] = hc ? SystemColors.HighlightTextBrush : menu.Foreground;
                menu.Resources[SystemColors.GrayTextBrushKey] = hc ? SystemColors.GrayTextBrush : Appearance.Muted;
                menu.Resources[SystemColors.ControlTextBrushKey] = menu.Foreground;
            };
            menu.Opened += delegate { paint(); Appearance.PaletteChanged += paint; };
            menu.Closed += delegate { Appearance.PaletteChanged -= paint; };
            return menu;
        }

        internal static UIElement FolderIcon(double size, LibraryItem folder, IEnumerable<LibraryItem> contents,
            Func<AppEntry,double,UIElement> childArt = null)
        {
            var icon = new Grid { Width = size, Height = size, IsHitTestVisible = false };
            string top = folder == null ? "#FFE3A0" : folder.IsSystem ? "#95DDF9" : "#ADBCFC";
            string bottom = folder == null ? "#DFAB43" : folder.IsSystem ? "#449EDB" : "#788AD7";
            icon.Children.Add(new Border { Width = size * .56, Height = size * .30,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(1,size*.10,0,0), CornerRadius = new CornerRadius(size*.09),
                Background = Brush(bottom) });
            var preview = new UniformGrid { Rows = 2, Columns = 2, Margin = new Thickness(size*.12,size*.07,size*.12,size*.07) };
            if (contents != null)
                foreach (var child in contents.Where(i => !i.IsFolder).Take(4))
                    preview.Children.Add(childArt == null ? Icon(child.App, size*.25) : childArt(child.App, size*.25));
            icon.Children.Add(new Border { Margin = new Thickness(0,size*.24,0,size*.07),
                Background = new LinearGradientBrush(Brush(top).Color,Brush(bottom).Color,90),
                BorderBrush = Brush("#50FFFFFF"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(size*.10), Child = preview });
            return icon;
        }

        internal static UIElement Icon(AppEntry app, double size)
        {
            if (app != null && app.DirectoryPath != null) return FolderIcon(size, null, null);
            if (app != null && app.Icon != null)
            {
                var image = new Image { Source = app.Icon, Width = size, Height = size, Stretch = Stretch.Uniform,
                    HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center, IsHitTestVisible = false };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                var bitmap = app.Icon as BitmapSource;
                var frame = new Border { Width = size, Height = size, Child = image, IsHitTestVisible = false };
                if (bitmap!=null) {
                    var contrast=IconContrasts.GetValue(bitmap, source=>new IconContrast(source));
                    Color backing=Mix(Appearance.Surface.Color,Appearance.Panel.Color,.58);
                    double brightness=(.2126*backing.R+.7152*backing.G+.0722*backing.B)/255;
                    if(contrast.NeedsLightBacking && brightness<.60) {
                        backing=Mix(backing,Colors.White,(.60-brightness)/(1-brightness));
                    } else if(contrast.NeedsDarkBacking && brightness>.40) {
                        backing=Mix(backing,Colors.Black,1-.40/brightness);
                    } else {
                        if (contrast.Solid && size >= 24 && !SystemParameters.HighContrast)
                            image.Effect = Shadow(2, 1, .24);
                        return frame;
                    }
                    image.Width = image.Height = size * .86;
                    frame.Background = new SolidColorBrush(backing);
                    frame.CornerRadius = new CornerRadius(size*.22);
                    frame.BorderBrush = new SolidColorBrush(Mix(backing,Appearance.Muted.Color,.26));
                    frame.BorderThickness = new Thickness(Math.Min(.75,size*.035));
                }
                return frame;
            }
            var text = Label(app == null || String.IsNullOrWhiteSpace(app.Name) ? "•" :
                System.Globalization.StringInfo.GetNextTextElement(app.Name.Trim()), size * .52, "#F7FAFF");
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Foreground=Appearance.Text;
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * .22),
                Background = Appearance.Selection, BorderBrush=Appearance.Border, BorderThickness=new Thickness(.75),
                Child = text, IsHitTestVisible = false };
        }

        internal static Image LaunchIcon(double size)
        {
            var image = new Image { Source = LaunchArtwork.AtSize(size), Width = size, Height = size, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        internal static MenuItem MenuItem(string title, Action action)
        {
            var item = new MenuItem { Header = title, FontFamily = UiFonts.Text, FontSize = 13,
                Padding = new Thickness(9, 5, 15, 5) };
            item.Click += delegate { action(); };
            return item;
        }

        internal const int BounceMilliseconds = DesignTokens.MotionLong;

        internal static void Bounce(TranslateTransform offset, double size)
        {
            double height = Math.Max(4, Math.Min(9, size * .14));
            var motion = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            var smooth = DesignTokens.EaseInOut();
            motion.KeyFrames.Add(new LinearDoubleKeyFrame(offset.Y, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            motion.KeyFrames.Add(new EasingDoubleKeyFrame(-height, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(DesignTokens.MotionShort)), smooth));
            motion.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(BounceMilliseconds)), smooth));
            offset.BeginAnimation(TranslateTransform.YProperty, motion);
        }

        internal static void Animate(Animatable target, DependencyProperty property, double to, int ms)
        {
            if (!Appearance.Motion) {
                target.BeginAnimation(property, null);
                target.SetValue(property, to);
                return;
            }
            var animation = new DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(ms),
                EasingFunction = DesignTokens.EaseOut() };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        internal static DropShadowEffect Shadow(double blur, double depth, double opacity)
        {
            return new DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270,
                Opacity = opacity, Color = Colors.Black };
        }

        internal static Rect Primary(Window window, bool work)
        {
            var monitor = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromPoint(new NativePoint(), 1), ref monitor))
                return work ? SystemParameters.WorkArea : new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            var source = PresentationSource.FromVisual(window);
            var convert = source != null && source.CompositionTarget != null ? source.CompositionTarget.TransformFromDevice :
                new Matrix(96.0 / VisualTreeHelper.GetDpi(window).PixelsPerInchX, 0, 0, 96.0 / VisualTreeHelper.GetDpi(window).PixelsPerInchY, 0, 0);
            var r = work ? monitor.work : monitor.screen;
            return new Rect(convert.Transform(new Point(r.left, r.top)), convert.Transform(new Point(r.right, r.bottom)));
        }

        internal static void ToolWindow(Window window, bool noActivate)
        {
            var h = new WindowInteropHelper(window).Handle;
            var value = GetWindowLong(h, -20);
            SetWindowLong(h, -20, value | 0x80 | (noActivate ? 0x08000000 : 0));
        }

        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int size; public NativeRect screen, work; public uint flags; }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo info);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    }
}
