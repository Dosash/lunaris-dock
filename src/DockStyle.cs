using System;
using System.Runtime.Serialization;

namespace Lunaris
{
    // Only visual preferences travel with a look; pins, shell behaviour and monitor stay independent.
    [DataContract]
    public sealed class DockStyle
    {
        [DataMember] public double Size, DockSpacing, DockOpacity, MagnifyScale;
        [DataMember] public bool Magnify, LiquidGlass;
        [DataMember] public string Theme, CustomSurface, CustomText, CustomAccent;

        internal static DockStyle Capture(UserSettings settings)
        {
            return new DockStyle { Size = settings.Size, DockSpacing = settings.DockSpacing, DockOpacity = settings.DockOpacity,
                MagnifyScale = settings.MagnifyScale, Magnify = settings.Magnify, LiquidGlass = settings.LiquidGlass,
                Theme = settings.Theme, CustomSurface = settings.CustomSurface, CustomText = settings.CustomText, CustomAccent = settings.CustomAccent };
        }

        internal void Normalize()
        {
            Size = UserSettings.Clamp(Size, 28, 80, 48);
            DockSpacing = UserSettings.Clamp(DockSpacing, 0, 24, 4);
            DockOpacity = UserSettings.Clamp(DockOpacity, .35, 1, .90);
            MagnifyScale = UserSettings.Clamp(MagnifyScale, 1, 1.60, 1.28);
            Theme = UserSettings.NormalizeTheme(Theme);
            CustomSurface = UserSettings.NormalizeColor(CustomSurface, UserSettings.DefaultCustomSurface);
            CustomText = UserSettings.NormalizeColor(CustomText, UserSettings.DefaultCustomText);
            CustomAccent = UserSettings.NormalizeColor(CustomAccent, UserSettings.DefaultCustomAccent);
        }

        internal void Apply(UserSettings settings)
        {
            settings.Size = Size;
            settings.DockSpacing = DockSpacing;
            settings.DockOpacity = DockOpacity;
            settings.MagnifyScale = MagnifyScale;
            settings.Magnify = Magnify;
            settings.LiquidGlass = LiquidGlass;
            settings.Theme = Theme;
            settings.CustomSurface = CustomSurface;
            settings.CustomText = CustomText;
            settings.CustomAccent = CustomAccent;
        }

        internal bool Matches(UserSettings settings)
        {
            return Size == settings.Size && DockSpacing == settings.DockSpacing && Math.Abs(DockOpacity - settings.DockOpacity) < .0001 &&
                Math.Abs(MagnifyScale - settings.MagnifyScale) < .0001 && Magnify == settings.Magnify && LiquidGlass == settings.LiquidGlass &&
                Theme == settings.Theme && CustomSurface == settings.CustomSurface && CustomText == settings.CustomText && CustomAccent == settings.CustomAccent;
        }

        internal static DockStyle Preset(string name, UserSettings settings)
        {
            var style = Capture(settings);
            // Keep the chosen palette while changing the dock's size, material and response.
            if (name == "Compact") {
                style.Size = 36; style.DockSpacing = 0; style.DockOpacity = .96; style.MagnifyScale = 1.12;
            } else if (name == "Matte") {
                style.Size = 48; style.DockSpacing = 8; style.DockOpacity = 1; style.MagnifyScale = 1.20;
            } else if (name == "Lunar") {
                style.Size = 54; style.DockSpacing = 8; style.DockOpacity = .73; style.MagnifyScale = 1.36;
            } else throw new ArgumentException("Unknown dock style.", "name");
            style.Magnify = true;
            style.LiquidGlass = name == "Lunar";
            return style;
        }
    }
}
