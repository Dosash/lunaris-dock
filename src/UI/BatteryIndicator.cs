using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed class BatteryIndicator : Grid
    {
        private const double BodyWidth = 38, BodyHeight = 18;
        private static readonly SolidColorBrush LowLight = Visuals.Brush("#921E32"), LowDark = Visuals.Brush("#FFACB3");
        private readonly Border rim = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) };
        private readonly Border terminal = new Border { Width = 3, Height = 7, CornerRadius = new CornerRadius(1),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        private readonly Grid fill = new Grid();
        private readonly RectangleGeometry fillClip = new RectangleGeometry();
        private readonly TextBlock emptyText = Label(), filledText = Label();

        internal BatteryIndicator()
        {
            Width = BodyWidth + 4; Height = BodyHeight;
            HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            var body = new Grid { Width = BodyWidth, HorizontalAlignment = HorizontalAlignment.Left,
                Clip = new RectangleGeometry(new Rect(0,0,BodyWidth,BodyHeight),4,4) };
            body.Children.Add(emptyText);
            // The two layers keep each portion of the number legible across the fill edge.
            fill.Clip = fillClip;
            fill.Children.Add(filledText);
            body.Children.Add(fill);
            body.Children.Add(rim);
            Children.Add(body);
            Children.Add(terminal);
        }

        private static TextBlock Label()
        {
            return new TextBlock { FontFamily = UiFonts.Text, FontSize = 11, FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        internal void SetCharge(int percent)
        {
            bool low = percent >= 0 && percent < 20 && !SystemParameters.HighContrast;
            fill.Background = rim.BorderBrush = terminal.Background = Appearance.Muted;
            emptyText.Foreground = Ink(Appearance.Surface.Color,Appearance.Text,low);
            filledText.Foreground = Ink(Appearance.Muted.Color,Appearance.Surface,low);
            fillClip.Rect = new Rect(0,0,BodyWidth * Math.Max(0,Math.Min(100,percent)) / 100,BodyHeight);
            filledText.Text = emptyText.Text = percent < 0 ? "—" : percent.ToString(CultureInfo.CurrentCulture) + "%";
        }

        private static Brush Ink(Color background, SolidColorBrush normal, bool low)
        {
            if (low) {
                var warning = Appearance.Contrast(LowDark.Color,background) >= Appearance.Contrast(LowLight.Color,background) ? LowDark : LowLight;
                if (Appearance.Contrast(warning.Color,background) >= 4.5) return warning;
            }
            if (Appearance.Contrast(normal.Color,background) >= 4.5) return normal;
            return Appearance.Contrast(Colors.Black,background) >= Appearance.Contrast(Colors.White,background) ? Brushes.Black : Brushes.White;
        }
    }
}
