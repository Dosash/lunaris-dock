using System.Windows;
using System.Windows.Media.Animation;

namespace Lunaris
{
    internal static class DesignTokens
    {
        internal const int RadiusSmall = 4, RadiusControl = 8, RadiusCard = 12, RadiusWindow = 16, RadiusLaunch = 24;
        internal const int Caption = 12, Body = 14, Section = 17, Title = 22;
        internal const int SpaceSmall = 4, SpaceControl = 8, SpaceCard = 12, SpaceGroup = 16, SpaceWindow = 24;
        internal const int MotionQuick = 90, MotionShort = 140, MotionNormal = 200, MotionLong = 260;

        internal static IEasingFunction EaseOut() { return new QuadraticEase { EasingMode = EasingMode.EaseOut }; }
        internal static IEasingFunction EaseInOut() { return new SineEase { EasingMode = EasingMode.EaseInOut }; }

        internal static void Install(ResourceDictionary resources)
        {
            resources["Radius.Small"] = new CornerRadius(RadiusSmall);
            resources["Radius.Control"] = new CornerRadius(RadiusControl);
            resources["Radius.Card"] = new CornerRadius(RadiusCard);
            resources["Radius.Window"] = new CornerRadius(RadiusWindow);
            resources["Type.Section"] = Section * Appearance.TextScale;
            resources["Type.Body"] = Body * Appearance.TextScale;
            resources["Type.Title"] = Title * Appearance.TextScale;
            resources["Space.Card"] = new Thickness(SpaceCard);
            resources["Space.Content"] = new Thickness(SpaceWindow, 0, SpaceWindow, SpaceCard);
            resources["Space.Section"] = new Thickness(0, SpaceGroup, 0, SpaceControl);
        }
    }
}
