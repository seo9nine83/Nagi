using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Nagi.Core
{
    internal static class Backdrop
    {
        private const double Radius = 26;

        // Blurs the layers under the overlay; the action returned puts them back as they were.
        public static Action Blur(FrameworkElement overlay)
        {
            var parent = overlay == null ? null : VisualTreeHelper.GetParent(overlay) as Panel;
            if (parent == null) return () => { };
            var changed = parent.Children.OfType<UIElement>()
                .Where(child => child != overlay && Panel.GetZIndex(child) < Panel.GetZIndex(overlay) && child.IsVisible)
                .Select(child => new KeyValuePair<UIElement, Effect>(child, child.Effect))
                .ToList();
            foreach (var layer in changed)
                layer.Key.Effect = new BlurEffect { Radius = Radius, RenderingBias = RenderingBias.Performance };
            return () =>
            {
                foreach (var layer in changed) layer.Key.Effect = layer.Value;
            };
        }
    }
}
