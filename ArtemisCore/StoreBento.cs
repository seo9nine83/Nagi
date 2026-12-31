using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Artemis.Core
{
    // The Store's offers page: one large card, two beside it and a track of cards below (three on screen).
    public sealed class StoreBentoModel
    {
        public StoreBentoModel(IReadOnlyList<StoreTile> cards)
        {
            Cards = cards;
            Hero = cards.Count > 0 ? cards[0] : null;
            SideTop = cards.Count > 1 ? cards[1] : null;
            SideBottom = cards.Count > 2 ? cards[2] : null;
            Track = cards.Skip(StoreBentoGrid.Fixed).ToList();
        }

        public IReadOnlyList<StoreTile> Cards { get; }
        public StoreTile Hero { get; }
        public StoreTile SideTop { get; }
        public StoreTile SideBottom { get; }
        public IReadOnlyList<StoreTile> Track { get; }
    }

    // Focus on the offers page. A card is its place in the list: 0 the large one, 1 and 2 beside it, 3 on the track.
    public static class StoreBentoGrid
    {
        public const int Fixed = 3;
        public const int Visible = 3;
        public const double Stride = 538;
        public const int Tabs = -1;

        public static int Move(int index, int first, int count, ArtemisAction action)
        {
            if (count <= 0) return Tabs;
            var track = count - Fixed;
            switch (index)
            {
                case 0:
                    if (action == ArtemisAction.MoveUp) return Tabs;
                    if (action == ArtemisAction.MoveRight) return count > 1 ? 1 : 0;
                    if (action == ArtemisAction.MoveDown) return track > 0 ? Fixed + Math.Min(first, track - 1) : count > 1 ? 1 : 0;
                    return 0;
                case 1:
                case 2:
                    if (action == ArtemisAction.MoveLeft) return 0;
                    if (action == ArtemisAction.MoveUp) return index == 2 ? 1 : Tabs;
                    if (action != ArtemisAction.MoveDown) return index;
                    if (index == 1 && count > 2) return 2;
                    return track > 0 ? Fixed + Math.Min(first + Visible - 1, track - 1) : index;
                default:
                    var at = index - Fixed;
                    if (action == ArtemisAction.MoveLeft) return Fixed + Math.Max(0, at - 1);
                    if (action == ArtemisAction.MoveRight) return Fixed + Math.Min(track - 1, at + 1);
                    if (action == ArtemisAction.MoveUp) return at - first >= Visible - 1 ? 2 : 0;
                    return index;
            }
        }

        // The first card shown on the track, moved only as far as the focused one needs.
        public static int First(int first, int index, int count)
        {
            var track = Math.Max(0, count - Fixed);
            var at = index - Fixed;
            if (at >= 0 && at < first) first = at;
            else if (at > first + Visible - 1) first = at - Visible + 1;
            return Math.Max(0, Math.Min(first, Math.Max(0, track - Visible)));
        }

        // One from each list in turn.
        public static List<T> Interleave<T>(IReadOnlyList<IReadOnlyList<T>> lists)
        {
            var all = new List<T>();
            var longest = lists.Count == 0 ? 0 : lists.Max(l => l.Count);
            for (var n = 0; n < longest; n++)
            {
                foreach (var list in lists)
                {
                    if (n < list.Count) all.Add(list[n]);
                }
            }

            return all;
        }
    }

    public static class StoreBentoText
    {
        private static bool IsSpanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public static string Buy => IsSpanish ? "Comprar" : "Buy";
        public static string BuyNow => IsSpanish ? "Comprar ahora" : "Buy now";
        public static string GetFree => IsSpanish ? "Obtener gratis" : "Get it free";
        public static string ViewOnSteam => IsSpanish ? "Ver en Steam" : "View on Steam";
        public static string Owned => IsSpanish ? "En tu biblioteca" : "In your library";
        public static string Edition => IsSpanish ? "Edici\u00f3n digital PC / Steam" : "Digital edition PC / Steam";
        public static string Saving(string discount) => (IsSpanish ? "Ahorro inmediato (" : "You save (") + discount + ")";
        public static string SignInForWishlist => IsSpanish ? "No se pudo leer tu lista de deseados. Hazla pública en Steam o conecta la cuenta en Ajustes de Artemis \u2192 Cuenta de Steam"
            : "Your wishlist couldn't be read. Make it public on Steam or sign in at Artemis Settings \u2192 Steam account";

        public static string Tab(string tab)
        {
            switch (tab)
            {
                case StoreTabs.Specials: return IsSpanish ? "Ofertas especiales" : "Special offers";
                case StoreTabs.BestSellers: return IsSpanish ? "M\u00e1s vendidos" : "Top sellers";
                case StoreTabs.NewForYou: return IsSpanish ? "Novedades seg\u00fan lo que juegas" : "New for you";
                case StoreTabs.Featured: return IsSpanish ? "Destacados y recomendados" : "Featured & recommended";
                case StoreTabs.ComingUp: return IsSpanish ? "Pr\u00f3ximos lanzamientos para ti" : "Coming soon for you";
                default: return null;
            }
        }

        // The language of the store's texts, by Steam's names.
        public static string SteamLanguage(string country) => !IsSpanish ? "english" : country == "ES" ? "spanish" : "latam";
    }

    // The colour a card's bottom shade takes from its picture.
    public static class StoreTint
    {
        private const double Brightest = 105;

        // Pixels as BGRA. Saturated pixels count more, so a picture on black still gives its colour.
        public static Color From(byte[] pixels)
        {
            double r = 0, g = 0, b = 0, total = 0;
            for (var i = 0; i + 3 < pixels.Length; i += 4)
            {
                var max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                var min = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
                var weight = 1 + (max - min) / 16.0;
                b += pixels[i] * weight;
                g += pixels[i + 1] * weight;
                r += pixels[i + 2] * weight;
                total += weight;
            }

            if (total <= 0) return Color.FromRgb(36, 44, 66);
            r /= total;
            g /= total;
            b /= total;
            var scale = Math.Min(1.0, Brightest / Math.Max(1, Math.Max(r, Math.Max(g, b))));
            return Color.FromRgb((byte)(r * scale), (byte)(g * scale), (byte)(b * scale));
        }

        public static Color From(BitmapSource picture)
        {
            var small = new TransformedBitmap(picture, new ScaleTransform(24.0 / picture.PixelWidth, 24.0 / picture.PixelHeight));
            var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            var stride = bgra.PixelWidth * 4;
            var pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            // The shade sits at the bottom, so it takes the lower half's colour.
            return From(pixels.Skip(stride * (bgra.PixelHeight / 2)).ToArray());
        }

        public static Brush Shade(Color color)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
            foreach (var stop in new[] { new Point(0, 0.97), new Point(0.39, 0.96), new Point(0.51, 0.8), new Point(0.67, 0.45), new Point(0.85, 0.12), new Point(1, 0) })
                brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(stop.Y * 255), color.R, color.G, color.B), stop.X));
            brush.Freeze();
            return brush;
        }
    }
}
