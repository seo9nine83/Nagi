using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace Artemis.Core
{
    public class AppearancePublisher
    {
        private readonly ResourceDictionary resources;
        private readonly IReadOnlyList<Palette> palettes;
        private readonly Dictionary<Palette, GlassTone> tones = new Dictionary<Palette, GlassTone>();
        private ResourceDictionary layer;

        public AppearancePublisher(ResourceDictionary resources, IReadOnlyList<Palette> palettes)
        {
            this.resources = resources;
            this.palettes = palettes;
        }

        internal WallpaperBackdrop Wallpaper { get; set; }

        internal GlassTone ToneFor(Palette palette)
        {
            if (palette == null) return GlassTone.None;
            if (!tones.TryGetValue(palette, out var tone))
            {
                tone = GlassTone.For(palette, LightGlass(palette), CardGlass(palette));
                tones.Add(palette, tone);
            }
            return tone;
        }

        public Palette Apply(ArtemisSettings settings)
        {
            var palette = palettes.FirstOrDefault(p => p.Id == settings.Palette)
                ?? palettes.FirstOrDefault(p => p.Id == Palette.DefaultId);
            var next = new ResourceDictionary();
            if (layer != null)
                foreach (var key in layer.Keys) next[key] = layer[key];
            if (palette != null)
            {
                foreach (var color in palette.Colors) SetColor(next, color.Key, color.Value);
                next["ArtemisLightGlassColor"] = LightGlass(palette);
                next["ArtemisCardGlassColor"] = CardGlass(palette);
                // A gradient's stops don't follow a colour swapped later, so the whole brush is published.
                next["ArtemisPopupGlassBrush"] = PopupGlass(palette);
                next["ArtemisGameLogoShadowColor"] = palette.IsLight ? Colors.Black : palette.Colors["Background"];
                next["ArtemisGameLogoShadowRadius"] = palette.IsLight ? 12d : 32d;
                next["ArtemisGameLogoShadowOpacity"] = palette.IsLight ? 1d : 0.7d;
                var artVeil = GameArtVeil(palette);
                SetColor(next, "GameArtVeil", artVeil);
                SetColor(next, "GameArtInk", GameArtForeground(palette, artVeil, settings.FullScreenGameArt, muted: false));
                SetColor(next, "GameArtMutedInk", GameArtForeground(palette, artVeil, settings.FullScreenGameArt, muted: true));
            }

            if (Palette.TryParseColor(settings.Accent, out var accent))
            {
                SetColor(next, "Accent", accent);
                SetColor(next, "Ring", Color.FromArgb(0xF2, accent.R, accent.G, accent.B));
            }
            if (Palette.TryParseColor(settings.Accent, out var custom)) next["ArtemisGameRingBrush"] = GameRing(custom);
            else if (palette != null) next["ArtemisGameRingBrush"] = GameRing(palette.Colors["Accent"]);
            if (palette != null)
            {
                // Home's and the details' colour layer: the Surface with a little of the accent, so it shows over the art.
                var tint = Palette.TryParseColor(settings.Accent, out var chosen) ? chosen : palette.Colors["Accent"];
                SetColor(next, "ScrimTint", Mix(palette.Colors["Surface"], tint, 0.18));
            }

            if (palette != null)
            {
                var ink = palette.Colors["Ink"];
                var text = $"#{ink.R:X2}{ink.G:X2}{ink.B:X2}";
                next["ArtemisReleaseNotesCss"] =
                    $"body, p, div, li, blockquote, pre, table, h1, h2, h3, h4, h5, h6 {{ color: {text}; font-family: Manrope, 'Segoe UI'; }} "
                    + $"p {{ font-size: 16px; }} li {{ font-size: 16px; }} a {{ color: {text}; text-decoration: underline; }}";
            }
            next["ArtemisCornerRadius"] = new CornerRadius(settings.Corners);
            next["ArtemisThemeFocusRingRadius"] = new CornerRadius(settings.Corners + 6);
            next["ArtemisCornerRadiusInner"] = new CornerRadius(Math.Max(0, settings.Corners - 8));
            next["ArtemisCornerSize"] = (double)settings.Corners;
            next["ArtemisFullScreenGameArt"] = settings.FullScreenGameArt;
            next["ArtemisHideLibraryGameHeader"] = settings.HideLibraryGameHeader;
            next["ArtemisLibraryFullScreenGameArt"] = settings.FullScreenGameArt || settings.HideLibraryGameHeader;
            next["ArtemisLibraryListTopSpace"] = settings.HideLibraryGameHeader ? 16d : 232d;
            Publish(next);
            if (palette != null) PaintGradients(palette.Colors["Background"], palette.Colors["Surface"]);
            _ = Wallpaper?.Apply(settings, palette?.IsLight == true);
            return palette;
        }

        private const int PictureWidth = 1920;
        private const int PictureHeight = 1080;
        private string paintedGradients;

        // The page gradient and the scrim are worked out as dithered pictures (GradientArt) once per palette, off the UI thread,
        // and published as brushes; until they arrive, and without Artemis Core, the theme's own plain gradients show.
        private void PaintGradients(Color background, Color surface)
        {
            var dispatcher = Application.Current?.Dispatcher;
            var key = background + "/" + surface;
            if (dispatcher == null || key == paintedGradients) return;
            paintedGradients = key;
            Task.Run(() =>
            {
                var page = GradientArt.Brush(GradientArt.Page(surface, background, PictureWidth, PictureHeight));
                var scrim = GradientArt.Brush(GradientArt.Scrim(background, surface, PictureWidth, PictureHeight));
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (paintedGradients != key) return;
                    resources["ArtemisPageGradientBrush"] = page;
                    resources["ArtemisSeleneScrimBrush"] = scrim;
                }));
            });
        }

        // Every value written into the application's resources makes WPF walk every window's tree again, and a palette is
        // some thirty values: they go in as one merged dictionary, one walk. It stays after the theme's own dictionaries,
        // whose defaults it overrides.
        private void Publish(ResourceDictionary next)
        {
            if (layer != null && Same(layer, next)) return;
            var merged = resources.MergedDictionaries;
            var at = layer == null ? -1 : merged.IndexOf(layer);
            if (at >= 0 && at == merged.Count - 1) merged[at] = next;
            else
            {
                if (at >= 0) merged.RemoveAt(at);
                merged.Add(next);
            }
            layer = next;
        }

        private static bool Same(ResourceDictionary a, ResourceDictionary b) =>
            a.Count == b.Count && b.Keys.Cast<object>().All(key => a.Contains(key) && Equals(ValueOf(a[key]), ValueOf(b[key])));

        private static object ValueOf(object value) => value is SolidColorBrush brush ? (object)brush.Color : value;

        // The tone keeps text readable wherever the art is too bright, so the tints only carry the palette's color: cards
        // take the palette's glass, and chrome floating over the scene a clearer version of it.
        internal static Color LightGlass(Palette palette)
        {
            var glass = palette.Colors["Glass"];
            var opacityLimit = palette.IsLight ? 0.34 : 0.42;
            var alpha = Math.Round(Math.Min(glass.A * 0.75, 255 * opacityLimit));
            return Color.FromArgb((byte)alpha, glass.R, glass.G, glass.B);
        }

        // Cards use SteamOs Selene's glass: rgba(12,16,22,.38) with a 12% white edge, a little firmer over the blurred art.
        internal static Color CardGlass(Palette palette) =>
            palette.IsLight ? palette.Colors["Glass"] : Color.FromArgb(0x73, 12, 16, 22);

        internal static Color GameArtVeil(Palette palette)
        {
            var tint = palette.Colors["Scrim"];
            if (palette.IsLight)
            {
                tint.A = 146;
                return tint;
            }

            var ink = palette.Colors["Ink"];
            var mutedInk = palette.Colors["MutedInk"];

            for (var alpha = 196; alpha < byte.MaxValue; alpha++)
            {
                tint.A = (byte)alpha;
                var overWhite = Contrast.Over(tint, Colors.White);
                var overBlack = Contrast.Over(tint, Colors.Black);
                if (Contrast.Ratio(ink, overWhite) >= Contrast.Text && Contrast.Ratio(mutedInk, overWhite) >= Contrast.Text
                    && Contrast.Ratio(ink, overBlack) >= Contrast.Text && Contrast.Ratio(mutedInk, overBlack) >= Contrast.Text)
                {
                    return tint;
                }
            }

            tint.A = byte.MaxValue;
            return tint;
        }

        internal static Color GameArtForeground(Palette palette, Color veil, bool fullScreen, bool muted)
        {
            var ink = palette.Colors[muted ? "MutedInk" : "Ink"];
            if (!fullScreen || !palette.IsLight) return ink;

            var darkestGround = Contrast.Over(veil, Colors.Black);
            ink = Contrast.Over(ink, palette.Colors["Background"]);
            var minimumRatio = muted ? Contrast.Text : 5.5;

            // Find the darkest-art-safe shade while keeping the palette's hue.
            for (var strength = 255; strength > 0; strength--)
            {
                ink.A = (byte)strength;
                var shade = Contrast.Over(ink, Colors.Black);
                if (Contrast.Luminance(shade) < Contrast.Luminance(darkestGround)
                    && Contrast.Ratio(shade, darkestGround) >= minimumRatio)
                {
                    return shade;
                }
            }

            return Colors.Black;
        }

        internal static Color Mix(Color from, Color to, double share) => Color.FromArgb(0xFF,
            (byte)Math.Round(from.R + (to.R - from.R) * share),
            (byte)Math.Round(from.G + (to.G - from.G) * share),
            (byte)Math.Round(from.B + (to.B - from.B) * share));

        private static Brush PopupGlass(Palette palette)
        {
            var body = palette.Colors["Popup"];
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(palette.Colors["PopupTop"], 0));
            brush.GradientStops.Add(new GradientStop(body, 0.4));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE0, body.R, body.G, body.B), 1));
            brush.Freeze();
            return brush;
        }

        // The frame around a game's cover: the accent blended with its neighbouring hues, or with lighter and darker
        // shades when the accent is a grey.
        internal static Brush GameRing(Color accent)
        {
            double r = accent.R / 255d, g = accent.G / 255d, b = accent.B / 255d;
            double max = Math.Max(r, Math.Max(g, b)), spread = max - Math.Min(r, Math.Min(g, b));
            var saturation = max <= 0 ? 0 : spread / max;
            Color first, middle, last;
            if (saturation < 0.15)
            {
                first = Mix(accent, Colors.White, 0.7);
                middle = accent;
                last = Mix(accent, Colors.Black, 0.45);
            }
            else
            {
                var hue = max == r ? (g - b) / spread : max == g ? (b - r) / spread + 2 : (r - g) / spread + 4;
                hue = (hue * 60 + 360) % 360;
                var cool = hue >= 170 && hue <= 290;
                var strong = Math.Max(saturation, 0.7);
                first = FromHue(hue - (cool ? 30 : 24), strong);
                middle = FromHue(hue, Math.Max(saturation, 0.55));
                last = FromHue(hue + (cool ? 65 : 22), strong);
            }

            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            brush.GradientStops.Add(new GradientStop(first, 0));
            brush.GradientStops.Add(new GradientStop(middle, 0.5));
            brush.GradientStops.Add(new GradientStop(last, 1));
            brush.Freeze();
            return brush;
        }

        private static Color FromHue(double hue, double saturation)
        {
            double Channel(double offset)
            {
                var k = (offset + (hue + 360) % 360 / 60) % 6;
                return 1 - saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
            }

            return Color.FromRgb((byte)Math.Round(Channel(5) * 255), (byte)Math.Round(Channel(3) * 255), (byte)Math.Round(Channel(1) * 255));
        }

        private static void SetColor(ResourceDictionary into, string role, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            into[Palette.ResourceKey(role)] = color;
            into["Artemis" + role + "Brush"] = brush;
        }
    }
}
