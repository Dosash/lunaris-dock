using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lunaris
{
    internal sealed class BatteryIndicator : Grid
    {
        private const double BodyWidth = 38, BodyHeight = 18;
        // Critical, low, normal. A deeper outline keeps the empty shape visible on a light pane.
        private static readonly Brush[] ChargeColors = { Visuals.Brush("#FF777C"), Visuals.Brush("#FFD052"), Visuals.Brush("#59D68C") };
        private static readonly Brush[] LightOutlines = { Visuals.Brush("#BC404A"), Visuals.Brush("#956B09"), Visuals.Brush("#227A4B") };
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
            // Clip the fill and its dark lettering together so each digit stays legible across the fill edge.
            fill.Clip = fillClip;
            filledText.Foreground = Visuals.Brush("#20262B");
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
            int level = percent < 10 ? 0 : percent < 20 ? 1 : 2;
            fill.Background = ChargeColors[level];
            rim.BorderBrush = terminal.Background = Appearance.Dark ? ChargeColors[level] : LightOutlines[level];
            fillClip.Rect = new Rect(0,0,BodyWidth * percent / 100,BodyHeight);
            filledText.Text = emptyText.Text = percent.ToString(CultureInfo.CurrentCulture) + "%";
        }
    }
}
