using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Artemis.Core
{
    // The color that stands out in a cover, made light enough to read on the dark backdrop.
    internal static class CoverAccent
    {
        private const int Bins = 18;
        private const int Sample = 32;

        public static Color? Of(ImageSource cover)
        {
            if (!(cover is BitmapSource picture) || picture.PixelWidth < 1 || picture.PixelHeight < 1) return null;
            try
            {
                var small = new TransformedBitmap(picture,
                    new ScaleTransform((double)Sample / picture.PixelWidth, (double)Sample / picture.PixelHeight));
                var pixels = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                var stride = pixels.PixelWidth * 4;
                var bytes = new byte[stride * pixels.PixelHeight];
                pixels.CopyPixels(bytes, stride, 0);
                return Of(bytes);
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Cover color unavailable", error);
                return null;
            }
        }

        // Pixels as B, G, R, A. Null for a cover without color.
        internal static Color? Of(byte[] bgra)
        {
            var weight = new double[Bins];
            var red = new double[Bins];
            var green = new double[Bins];
            var blue = new double[Bins];
            var total = 0;
            for (var i = 0; i + 3 < bgra.Length; i += 4)
            {
                if (bgra[i + 3] < 128) continue;
                total++;
                double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
                var max = Math.Max(r, Math.Max(g, b));
                var spread = max - Math.Min(r, Math.Min(g, b));
                if (max < 0.2 || spread / max < 0.3) continue;
                var hue = max == r ? (g - b) / spread : max == g ? 2 + (b - r) / spread : 4 + (r - g) / spread;
                var bin = (int)(((hue + 6) % 6) / 6 * Bins) % Bins;
                var w = spread / max * spread;
                weight[bin] += w;
                red[bin] += r * w;
                green[bin] += g * w;
                blue[bin] += b * w;
            }

            var best = 0;
            for (var i = 1; i < Bins; i++)
                if (weight[i] > weight[best]) best = i;
            if (total == 0 || weight[best] < total * 0.004) return null;
            return Readable(red[best] / weight[best], green[best] / weight[best], blue[best] / weight[best]);
        }

        // Full brightness, then enough white for blues and purples to read.
        private static Color Readable(double r, double g, double b)
        {
            var max = Math.Max(r, Math.Max(g, b));
            r /= max;
            g /= max;
            b /= max;
            var light = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            var white = light >= 0.36 ? 0 : (0.36 - light) / (1 - light);
            byte Channel(double v) => (byte)Math.Round(255 * (v + (1 - v) * white));
            return Color.FromRgb(Channel(r), Channel(g), Channel(b));
        }
    }
}
