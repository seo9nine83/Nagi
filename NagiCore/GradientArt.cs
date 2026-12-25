using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nagi.Core
{
    // WPF paints a gradient in 8 bits a channel with no dithering, so a long, dark ramp shows bands one step wide. Here the
    // ramps are worked out in floating point and written once as a picture, with the rounding error spread as triangular noise
    // of one step (the dither a browser applies to SteamOs Selene's gradients), so no band has an edge. The theme paints the pictures.
    public static class GradientArt
    {
        private const int Steps = 4096;

        // SteamOs Selene's page gradient: radial, 120% x 100% at 18% 12%, from the Surface at 0% to the Background at 84%.
        public static BitmapSource Page(Color surface, Color background, int width, int height)
        {
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                var v = (y + 0.5) / height;
                for (var x = 0; x < width; x++)
                {
                    var u = (x + 0.5) / width;
                    var dx = (u - 0.18) / 1.2;
                    var dy = (v - 0.12) / 1.0;
                    var t = Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy) / 0.84);
                    var at = (y * width + x) * 4;
                    pixels[at] = Quantize(surface.B + (background.B - surface.B) * t, x, y, 0);
                    pixels[at + 1] = Quantize(surface.G + (background.G - surface.G) * t, x, y, 1);
                    pixels[at + 2] = Quantize(surface.R + (background.R - surface.R) * t, x, y, 2);
                    pixels[at + 3] = 255;
                }
            }

            return Freeze(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4));
        }

        // The scrim over Home's and the details' art: a black film, the palette's colour rising from the bottom and
        // coming in from the left, and two black shades (SteamOs Selene's shade3) over them. Each mask is a smooth curve
        // through the same stops the layers had, so a ramp starts without a visible edge.
        public static BitmapSource Scrim(Color background, Color surface, int width, int height)
        {
            var colorBottom = Curve(new[] { 0, 0.34, 0.62 }, new[] { 0xFA, 0x9E, 0x00 });
            var colorLeft = Curve(new[] { 0, 0.34, 0.62, 0.85 }, new[] { 0xF8, 0xDC, 0x58, 0x00 });
            var shadeBottom = Curve(new[] { 0, 0.12, 0.26, 0.4, 0.52, 0.62 }, new[] { 0x9C, 0x6C, 0x3C, 0x1A, 0x08, 0x00 });
            var shadeLeft = Curve(new[] { 0, 0.14, 0.28, 0.42, 0.56, 0.68, 0.78, 0.88 }, new[] { 0x96, 0x82, 0x63, 0x40, 0x23, 0x0F, 0x04, 0x00 });
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                var up = 1 - (y + 0.5) / height;
                var bottomMix = Math.Min(1.0, up / 0.34);
                var bottomAlpha = Sample(colorBottom, up);
                var shadeUp = Sample(shadeBottom, up);
                for (var x = 0; x < width; x++)
                {
                    var across = (x + 0.5) / width;
                    var leftMix = Math.Min(1.0, across / 0.34);
                    double r = 0, g = 0, b = 0, a = 0;

                    Over(ref r, ref g, ref b, ref a, 0, 0, 0, 0x70 / 255.0);
                    Over(ref r, ref g, ref b, ref a, Lerp(background.R, surface.R, bottomMix) / 255.0, Lerp(background.G, surface.G, bottomMix) / 255.0,
                        Lerp(background.B, surface.B, bottomMix) / 255.0, bottomAlpha);
                    Over(ref r, ref g, ref b, ref a, Lerp(background.R, surface.R, leftMix) / 255.0, Lerp(background.G, surface.G, leftMix) / 255.0,
                        Lerp(background.B, surface.B, leftMix) / 255.0, Sample(colorLeft, across));
                    Over(ref r, ref g, ref b, ref a, 0, 0, 0, shadeUp);
                    Over(ref r, ref g, ref b, ref a, 0, 0, 0, Sample(shadeLeft, across));

                    var at = (y * width + x) * 4;
                    var alpha = Quantize(a * 255, x, y, 3);
                    // Premultiplied, so a colour can never exceed its alpha.
                    pixels[at + 3] = alpha;
                    pixels[at] = Math.Min(alpha, Quantize(b * 255, x, y, 0));
                    pixels[at + 1] = Math.Min(alpha, Quantize(g * 255, x, y, 1));
                    pixels[at + 2] = Math.Min(alpha, Quantize(r * 255, x, y, 2));
                }
            }

            return Freeze(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4));
        }

        // What wraps the blurred art on Home: blue closing in from the edges, black rising from the bottom, coming in
        // from the left and falling from the top. The middle right is left to the picture.
        public static BitmapSource Envelope(int width, int height)
        {
            var blue = Curve(new[] { 0, 0.22, 0.45, 0.66, 0.9 }, new[] { 0x10, 0x30, 0x90, 0xD8, 0xF0 });
            var bottom = Curve(new[] { 0, 0.14, 0.28, 0.45, 0.66 }, new[] { 0xFC, 0xE6, 0xB0, 0x48, 0x00 });
            var left = Curve(new[] { 0, 0.18, 0.36, 0.52, 0.7 }, new[] { 0xEC, 0xC0, 0x74, 0x30, 0x00 });
            var top = Curve(new[] { 0, 0.12, 0.34 }, new[] { 0x9C, 0x54, 0x00 });
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                var v = (y + 0.5) / height;
                for (var x = 0; x < width; x++)
                {
                    var u = (x + 0.5) / width;
                    var dx = (u - 0.6) / 0.9;
                    var dy = v - 0.42;
                    double r = 0, g = 0, b = 0, a = 0;
                    Over(ref r, ref g, ref b, ref a, 0x0C / 255.0, 0x22 / 255.0, 0x52 / 255.0, Sample(blue, Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy))));
                    const double black = 0x04 / 255.0, night = 0x0A / 255.0;
                    Over(ref r, ref g, ref b, ref a, black, black, night, Sample(top, v));
                    Over(ref r, ref g, ref b, ref a, black, black, night, Sample(left, u));
                    Over(ref r, ref g, ref b, ref a, black, black, night, Sample(bottom, 1 - v));

                    var at = (y * width + x) * 4;
                    var alpha = Quantize(a * 255, x, y, 3);
                    pixels[at + 3] = alpha;
                    pixels[at] = Math.Min(alpha, Quantize(b * 255, x, y, 0));
                    pixels[at + 1] = Math.Min(alpha, Quantize(g * 255, x, y, 1));
                    pixels[at + 2] = Math.Min(alpha, Quantize(r * 255, x, y, 2));
                }
            }

            return Freeze(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4));
        }

        // A picture reduced to its colours: three box blurs, close to a Gaussian, with the edge pixels carried outwards so
        // the borders stay solid. The radius is a part of the width, so any size of picture comes out equally soft.
        public static BitmapSource Soften(BitmapSource picture)
        {
            var source = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
            int width = source.PixelWidth, height = source.PixelHeight;
            var pixels = new byte[width * height * 4];
            source.CopyPixels(pixels, width * 4, 0);
            var channels = new double[3][];
            var radius = Math.Max(1, width / 11);
            for (var channel = 0; channel < 3; channel++)
            {
                var values = new double[width * height];
                for (var i = 0; i < values.Length; i++) values[i] = pixels[i * 4 + channel];
                var other = new double[values.Length];
                for (var pass = 0; pass < 3; pass++)
                {
                    for (var y = 0; y < height; y++) Box(values, other, y * width, 1, width, radius);
                    for (var x = 0; x < width; x++) Box(other, values, x, width, height, radius);
                }

                channels[channel] = values;
            }

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var i = y * width + x;
                    for (var channel = 0; channel < 3; channel++) pixels[i * 4 + channel] = Quantize(channels[channel][i], x, y, channel);
                }

            return Freeze(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4));
        }

        private static void Box(double[] from, double[] to, int start, int step, int count, int radius)
        {
            double sum = 0;
            for (var i = -radius; i <= radius; i++) sum += from[start + Math.Max(0, Math.Min(count - 1, i)) * step];
            for (var i = 0; i < count; i++)
            {
                to[start + i * step] = sum / (2 * radius + 1);
                sum += from[start + Math.Min(count - 1, i + radius + 1) * step] - from[start + Math.Max(0, i - radius) * step];
            }
        }

        public static ImageBrush Brush(BitmapSource picture)
        {
            var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        // "source over" on premultiplied colour: the layer's colour is straight, the running result premultiplied.
        private static void Over(ref double r, ref double g, ref double b, ref double a, double lr, double lg, double lb, double la)
        {
            var keep = 1 - la;
            r = lr * la + r * keep;
            g = lg * la + g * keep;
            b = lb * la + b * keep;
            a = la + a * keep;
        }

        private static double Lerp(double from, double to, double t) => from + (to - from) * t;

        private static BitmapSource Freeze(BitmapSource picture)
        {
            if (picture.CanFreeze) picture.Freeze();
            return picture;
        }

        // Rounds to a whole step after adding noise that is the sum of two uniform draws: one step wide, triangular, mean zero.
        internal static byte Quantize(double value, int x, int y, int channel)
        {
            var noise = Uniform(x, y, channel * 2) + Uniform(x, y, channel * 2 + 1) - 1.0;
            var rounded = Math.Floor(value + 0.5 + noise);
            return (byte)Math.Max(0, Math.Min(255, rounded));
        }

        private static double Uniform(int x, int y, int salt)
        {
            unchecked
            {
                var h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)(salt + 1) * 83492791u;
                h ^= h >> 16;
                h *= 0x7feb352du;
                h ^= h >> 15;
                h *= 0x846ca68bu;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (double)0x1000000;
            }
        }

        // The alpha (0..1) a mask has at each of Steps points along 0..1: a monotone cubic through the stops, flat past the ends.
        internal static double[] Curve(double[] at, int[] alphas)
        {
            var n = at.Length;
            var y = new double[n];
            for (var i = 0; i < n; i++) y[i] = alphas[i] / 255.0;
            var h = new double[n - 1];
            var d = new double[n - 1];
            for (var i = 0; i < n - 1; i++)
            {
                h[i] = at[i + 1] - at[i];
                d[i] = (y[i + 1] - y[i]) / h[i];
            }

            var m = new double[n];
            for (var i = 1; i < n - 1; i++)
            {
                if (d[i - 1] * d[i] <= 0) m[i] = 0;
                else
                {
                    var w1 = 2 * h[i] + h[i - 1];
                    var w2 = h[i] + 2 * h[i - 1];
                    m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i]);
                }
            }

            m[0] = End(h[0], h[1], d[0], d[1]);
            m[n - 1] = End(h[n - 2], h[n - 3], d[n - 2], d[n - 3]);

            var table = new double[Steps + 1];
            var segment = 0;
            for (var s = 0; s <= Steps; s++)
            {
                var x = (double)s / Steps;
                if (x <= at[0]) { table[s] = y[0]; continue; }
                if (x >= at[n - 1]) { table[s] = y[n - 1]; continue; }
                while (segment < n - 2 && x > at[segment + 1]) segment++;
                var t = (x - at[segment]) / h[segment];
                var t2 = t * t;
                var t3 = t2 * t;
                table[s] = (2 * t3 - 3 * t2 + 1) * y[segment] + (t3 - 2 * t2 + t) * h[segment] * m[segment]
                    + (-2 * t3 + 3 * t2) * y[segment + 1] + (t3 - t2) * h[segment] * m[segment + 1];
                table[s] = Math.Max(0, Math.Min(1, table[s]));
            }

            return table;
        }

        private static double End(double h0, double h1, double d0, double d1)
        {
            var slope = ((2 * h0 + h1) * d0 - h0 * d1) / (h0 + h1);
            if (Math.Sign(slope) != Math.Sign(d0)) return 0;
            if (Math.Sign(d0) != Math.Sign(d1) && Math.Abs(slope) > 3 * Math.Abs(d0)) return 3 * d0;
            return slope;
        }

        private static double Sample(double[] table, double x)
        {
            var at = Math.Max(0, Math.Min(1, x)) * Steps;
            var i = (int)at;
            if (i >= Steps) return table[Steps];
            return table[i] + (table[i + 1] - table[i]) * (at - i);
        }
    }
}
