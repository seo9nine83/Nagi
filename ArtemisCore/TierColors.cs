using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Artemis.Core
{
    // Activity's trophy gradient (ultra rare, rare, uncommon, common), as a bar and bent round a ring.
    internal static class TierColors
    {
        // The pop-up's chart: a 112 circle with a 10 stroke.
        private const double Size = 112;
        private const double Thickness = 10;
        private const int Steps = 180;

        public static int[] Of(TrophySet set)
        {
            var tiers = new[] { TrophyGrade.Gold, TrophyGrade.Silver, TrophyGrade.Bronze, TrophyGrade.Common }
                .Select(grade => set?.Earned(grade) ?? 0).ToArray();
            // Only a platinum earned: the bar still needs a colour.
            if (tiers.Sum() == 0 && set != null && set.Unlocked > 0) tiers[0] = 1;
            return tiers;
        }

        public static LinearGradientBrush Bar(int[] tiers)
        {
            var colors = new[] { SoftBar.Theme("ArtemisGradeGoldBrush", 0xE7, 0xB9, 0x4B), SoftBar.Theme("ArtemisGradeSilverBrush", 0xB5, 0x8C, 0xF0),
                SoftBar.Theme("ArtemisGradeBronzeBrush", 0x5A, 0xA9, 0xF2), SoftBar.Theme("ArtemisGradeCommonBrush", 0xC9, 0xCE, 0xD6) };
            return SoftBar.Brush(tiers.Select((n, i) => new KeyValuePair<double, Color>(n, colors[i])));
        }

        // WPF has no angular gradient, so the arc is drawn in short pieces, each in the bar's colour at that point.
        public static ImageSource Ring(int[] tiers, double fraction)
        {
            var drawing = new DrawingGroup();
            drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, Size, Size))));
            var stops = Bar(tiers).GradientStops;
            var pieces = (int)Math.Ceiling(Math.Max(0, Math.Min(1, fraction)) * Steps);
            if (stops.Count > 0 && pieces > 0)
            {
                var sweep = Math.Min(1, fraction) * 2 * Math.PI;
                var radius = (Size - Thickness) / 2;
                Func<double, Point> at = angle => new Point(Size / 2 + radius * Math.Sin(angle), Size / 2 - radius * Math.Cos(angle));
                for (var i = 0; i < pieces; i++)
                {
                    var from = sweep * i / pieces;
                    // A hair of overlap hides the seams between pieces.
                    var to = Math.Min(sweep, sweep * (i + 1) / pieces + 0.01);
                    var figure = new PathFigure { StartPoint = at(from) };
                    figure.Segments.Add(new ArcSegment(at(to), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
                    var pen = new Pen(new SolidColorBrush(Sample(stops, (i + 0.5) / pieces)), Thickness);
                    drawing.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { figure })));
                }
            }

            var image = new DrawingImage(drawing);
            image.Freeze();
            return image;
        }

        private static Color Sample(GradientStopCollection stops, double offset)
        {
            var before = stops[0];
            foreach (var stop in stops)
            {
                if (stop.Offset >= offset)
                {
                    var span = stop.Offset - before.Offset;
                    return span <= 0 ? stop.Color : SoftBar.Mix(before.Color, stop.Color, (offset - before.Offset) / span);
                }

                before = stop;
            }

            return before.Color;
        }
    }
}
