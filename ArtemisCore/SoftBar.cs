using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Artemis.Core
{
    // A bar in sections that melt into each other: each keeps its colour in the middle and blends at its edges.
    internal static class SoftBar
    {
        private const double Blend = 0.07;

        // Weights are relative; width is how far the brush reaches, as a share of the element (1 = exactly its width).
        public static LinearGradientBrush Brush(IEnumerable<KeyValuePair<double, Color>> sections, double width = 1)
        {
            var shown = sections.Where(s => s.Key > 0).ToList();
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(width, 0) };
            var total = shown.Sum(s => s.Key);
            double at = 0;
            for (var i = 0; i < shown.Count; i++)
            {
                var size = shown[i].Key / total;
                var before = i == 0 ? 0 : Math.Min(Blend, Math.Min(size, shown[i - 1].Key / total) / 2);
                var after = i == shown.Count - 1 ? 0 : Math.Min(Blend, Math.Min(size, shown[i + 1].Key / total) / 2);
                brush.GradientStops.Add(new GradientStop(shown[i].Value, at + before));
                brush.GradientStops.Add(new GradientStop(shown[i].Value, at + size - after));
                at += size;
            }

            brush.Freeze();
            return brush;
        }

        public static Color Mix(Color from, Color to, double t) => Color.FromArgb(from.A,
            (byte)(from.R + (to.R - from.R) * t), (byte)(from.G + (to.G - from.G) * t), (byte)(from.B + (to.B - from.B) * t));

        public static Color Theme(string key, byte r, byte g, byte b) =>
            (Application.Current?.TryFindResource(key) as SolidColorBrush)?.Color ?? Color.FromRgb(r, g, b);
    }
}
