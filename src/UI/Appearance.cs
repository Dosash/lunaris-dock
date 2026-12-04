using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Lunaris
{
    internal static class Appearance
    {
        internal static bool Dark { get; private set; }
        internal static bool Custom { get; private set; }
        internal static bool Motion { get { return SystemParameters.ClientAreaAnimation; } }
        internal static SolidColorBrush Text { get; private set; }
        internal static SolidColorBrush Muted { get; private set; }
        internal static SolidColorBrush Surface { get; private set; }
        internal static SolidColorBrush Panel { get; private set; }
        internal static SolidColorBrush Border { get; private set; }
        internal static SolidColorBrush Accent { get; private set; }
        internal static SolidColorBrush Selection { get; private set; }
        internal static event Action PaletteChanged;
        internal static LiquidGlassMaterial Glass { get; private set; }
        internal static bool TransparencyEnabled { get; private set; }
        internal static double TextScale { get; private set; }
        private static bool highContrast;
        private static readonly Stopwatch sinceRead = Stopwatch.StartNew();
        private static string lastMode;
        private static string lastSurface, lastText, lastAccent;
        private static bool systemDark;

        static Appearance() { Refresh("system"); }

        internal static bool Refresh(string mode)
        {
            return RefreshAppearance(mode,UserSettings.DefaultCustomSurface,UserSettings.DefaultCustomText,UserSettings.DefaultCustomAccent,false);
        }

        internal static bool RefreshFor(UserSettings settings)
        {
            if (settings == null) return Refresh("system");
            return RefreshAppearance(settings.Theme,settings.CustomSurface,settings.CustomText,settings.CustomAccent,settings.LiquidGlass);
        }

        private static bool RefreshAppearance(string mode, string surface, string text, string accent, bool liquidGlass)
        {
            bool paletteChanged = RefreshPalette(mode, surface, text, accent);
            double textScale = ReadTextScale();
            bool transparency = LaunchGlass.Enabled();
            bool enabled = liquidGlass && transparency;
            if (!paletteChanged && textScale == TextScale && transparency == TransparencyEnabled && enabled == (Glass != null)) return false;
            TransparencyEnabled = transparency;
            TextScale = textScale;
            Glass = enabled ? new LiquidGlassMaterial(Surface.Color, Panel.Color, Accent.Color, Dark) : null;
            if (paletteChanged && PaletteChanged != null) PaletteChanged();
            return true;
        }

        private static double ReadTextScale()
        {
            try {
                object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility","TextScaleFactor",100);
                return value is int ? Math.Max(100, Math.Min(225,(int)value)) / 100.0 : 1;
            }
            catch (UnauthorizedAccessException) { return 1; }
            catch (System.Security.SecurityException) { return 1; }
        }

        private static bool RefreshPalette(string mode,string surface,string text,string accent)
        {
            if (SystemParameters.HighContrast)
            {
                bool changed = !highContrast || Surface.Color != SystemColors.WindowColor || Text.Color != SystemColors.WindowTextColor ||
                    Accent.Color != SystemColors.HighlightColor || Selection.Color != SystemColors.ControlColor;
                if (!changed) return false;
                highContrast = true;
                Custom = false;
                Surface = SystemColors.WindowBrush;
                Panel = SystemColors.WindowBrush;
                Text = Muted = SystemColors.WindowTextBrush;
                Border = SystemColors.WindowTextBrush;
                Accent = SystemColors.HighlightBrush;
                Selection = SystemColors.ControlBrush;
                Dark = Luminance(Surface.Color) < .179;
                return true;
            }
            bool wasHighContrast = highContrast;
            highContrast = false;
            mode = UserSettings.NormalizeTheme(mode);
            if (mode == "system" && (lastMode != mode || sinceRead.ElapsedMilliseconds >= 650))
            {
                try
                {
                    object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                                     "AppsUseLightTheme", 1);
                    systemDark = value is int && (int)value == 0;
                }
                catch (UnauthorizedAccessException) { systemDark = false; }
                catch (System.Security.SecurityException) { systemDark = false; }
                sinceRead.Restart();
            }
            lastMode = mode;
            if (mode == "custom")
            {
                surface = UserSettings.NormalizeColor(surface,UserSettings.DefaultCustomSurface);
                text = UserSettings.NormalizeColor(text,UserSettings.DefaultCustomText);
                accent = UserSettings.NormalizeColor(accent,UserSettings.DefaultCustomAccent);
                if (Custom && surface == lastSurface && text == lastText && accent == lastAccent) return false;
                lastSurface = surface; lastText = text; lastAccent = accent;
                Custom = true;
                Surface = Visuals.Brush(surface);
                Text = Visuals.Brush(text);
                Accent = Visuals.Brush(accent);
                // WPF supplies linearized sRGB channels. At 0.179, white and black
                // foregrounds have approximately equal contrast against the surface.
                Color color = Surface.Color;
                Dark = .2126 * color.ScR + .7152 * color.ScG + .0722 * color.ScB < .179;
                Panel = Solid(Visuals.Mix(color,Colors.White,Dark ? .07 : .55));
                Border = Solid(Visuals.Mix(color,Text.Color,Dark ? .27 : .23));
                Muted = LegibleMuted(Visuals.Mix(color,Text.Color,.74));
                Selection = Solid(Visuals.Mix(Panel.Color,Accent.Color,Dark ? .27 : .20));
                return true;
            }
            bool dark = mode == "dark" || (mode == "system" && systemDark);
            if (!wasHighContrast && !Custom && Text != null && dark == Dark) return false;
            Custom = false;
            Dark = dark;
            Text      = Tone("#202630", "#F5F6F9");
            Surface   = Tone("#EFF3F8", "#222730");
            Panel     = Tone("#FCFDFE", "#303642");
            Muted     = LegibleMuted(Tone("#526174", "#BCC6D2").Color);
            Border    = Tone("#CFD7E0", "#4D5663");
            Accent    = Tone("#1467B8", "#83C3FF");
            Selection = Tone("#D7EAFD", "#354E69");
            return true;
        }

        private static SolidColorBrush Tone(string light, string dark)
        {
            return Visuals.Brush(Dark ? dark : light);
        }

        private static double Luminance(Color c) { return .2126 * c.ScR + .7152 * c.ScG + .0722 * c.ScB; }

        internal static double Contrast(Color a, Color b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        private static SolidColorBrush LegibleMuted(Color candidate)
        {
            // The lunar preset lets a contrasting desktop show through the body of the dock.
            // Include the tinted surface as well as the opaque panel when selecting secondary ink.
            Color worst = Visuals.Mix(Surface.Color, Dark ? Colors.White : Colors.Black, .33);
            Color end = Contrast(Colors.Black,worst) >= Contrast(Colors.White,worst) ? Colors.Black : Colors.White;
            for (int step = 0; step <= 20; step++)
            {
                Color c = Visuals.Mix(candidate, end, step / 20.0);
                if (Contrast(c,Panel.Color) >= 4.5 && Contrast(c,Surface.Color) >= 4.5 && Contrast(c,worst) >= 4.5) return Solid(c);
            }
            return Solid(end);
        }

        internal static Brush DockBrush(double opacity)
        {
            if (!TransparencyEnabled) return Surface;
            byte alpha = (byte)Math.Round(255 * UserSettings.Clamp(opacity,.35,1,.90));
            if (Glass != null) return Glass.DockWithAlpha(alpha);
            var top = Visuals.Mix(Surface.Color,Panel.Color,.68);
            var bottom = Visuals.Mix(Surface.Color,Border.Color,.16);
            top.A = bottom.A = alpha;
            var brush = new LinearGradientBrush(top,bottom,90);
            brush.Freeze();
            return brush;
        }

        internal static SolidColorBrush Solid(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
