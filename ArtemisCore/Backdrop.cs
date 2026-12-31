using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Artemis.Core
{
    internal static class Backdrop
    {
        private const double Radius = 26;
        private const string Under = "ArtemisBackdropUnder";

        // Blurs the layers under the overlay; the action returned puts them back as they were.
        public static Action Blur(FrameworkElement overlay, bool darkUnder = true)
        {
            var parent = overlay == null ? null : VisualTreeHelper.GetParent(overlay) as Panel;
            if (parent == null) return () => { };
            var changed = parent.Children.OfType<UIElement>()
                .Where(child => child != overlay && Panel.GetZIndex(child) < Panel.GetZIndex(overlay) && child.IsVisible && !Equals((child as FrameworkElement)?.Tag, Under))
                // The local value alone, so a theme trigger on the same layer goes on working afterwards.
                .Select(child => new KeyValuePair<UIElement, object>(child, child.ReadLocalValue(UIElement.EffectProperty)))
                .ToList();
            // A blur thins out towards its edges; without something dark under them the window shows white all around.
            var under = new Border { Background = new SolidColorBrush(Color.FromRgb(0x06, 0x07, 0x0A)), Tag = Under, IsHitTestVisible = false };
            Panel.SetZIndex(under, int.MinValue);
            Grid.SetRowSpan(under, 16);
            Grid.SetColumnSpan(under, 16);
            if (darkUnder) parent.Children.Add(under);
            foreach (var layer in changed)
                layer.Key.Effect = new BlurEffect { Radius = Radius, RenderingBias = RenderingBias.Performance };
            return () =>
            {
                foreach (var layer in changed)
                {
                    if (layer.Value == DependencyProperty.UnsetValue) layer.Key.ClearValue(UIElement.EffectProperty);
                    else layer.Key.SetValue(UIElement.EffectProperty, layer.Value);
                }

                parent.Children.Remove(under);
            };
        }
    }
}
