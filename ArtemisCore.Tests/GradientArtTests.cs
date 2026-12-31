using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Artemis.Core.Tests
{
    public class GradientArtTests
    {
        private static readonly Color Background = Color.FromRgb(0x02, 0x04, 0x0A);
        private static readonly Color Surface = Color.FromRgb(0x16, 0x27, 0x4F);

        private static byte[] Pixels(BitmapSource picture)
        {
            var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            return pixels;
        }

        [Fact]
        public void ThePageStartsAtTheSurfaceAndEndsAtTheBackground()
        {
            var picture = GradientArt.Page(Surface, Background, 200, 120);
            var pixels = Pixels(picture);
            int At(int x, int y, int channel) => pixels[(y * 200 + x) * 4 + channel];

            // The gradient's centre is at 18% across and 12% down; its last stop is past the far corner.
            Assert.InRange(At(36, 14, 2), Surface.R - 2, Surface.R + 2);
            Assert.InRange(At(36, 14, 0), Surface.B - 2, Surface.B + 2);
            Assert.InRange(At(199, 119, 2), Background.R - 2, Background.R + 2);
            Assert.InRange(At(199, 119, 0), Background.B - 2, Background.B + 2);
            Assert.True(picture.IsFrozen);
        }

        [Fact]
        public void ARampUsesEveryStepBetweenItsEndsWithNoGaps()
        {
            var pixels = Pixels(GradientArt.Page(Surface, Background, 400, 40));
            var seen = new bool[256];
            for (var x = 0; x < 400; x++) seen[pixels[(20 * 400 + x) * 4]] = true;

            // A row of the radial page gradient covers part of the ramp: dithering mixes neighbouring steps, and none is skipped.
            var lowest = System.Array.IndexOf(seen, true);
            var highest = System.Array.LastIndexOf(seen, true);
            Assert.True(highest - lowest > 30, "flat row");
            for (var level = lowest; level <= highest; level++) Assert.True(seen[level], "missing step " + level);
        }

        [Fact]
        public void TheScrimIsHeaviestAtTheBottomLeftAndLightestAtTheTopRight()
        {
            var pixels = Pixels(GradientArt.Scrim(Background, Surface, 192, 108));
            int Alpha(int x, int y) => pixels[(y * 192 + x) * 4 + 3];

            Assert.True(Alpha(0, 107) > 240);
            Assert.InRange(Alpha(191, 0), 0x70 - 3, 0x70 + 3);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                Assert.True(pixels[i] <= pixels[i + 3] && pixels[i + 1] <= pixels[i + 3] && pixels[i + 2] <= pixels[i + 3]);
            }
        }

        [Fact]
        public void AMaskCurveKeepsItsStopsAndStaysBetweenThem()
        {
            var table = GradientArt.Curve(new[] { 0, 0.5, 1 }, new[] { 0xFF, 0x80, 0x00 });

            Assert.Equal(1.0, table[0], 3);
            Assert.Equal(0x80 / 255.0, table[table.Length / 2], 2);
            Assert.Equal(0.0, table[table.Length - 1], 3);
            for (var i = 1; i < table.Length; i++) Assert.True(table[i] <= table[i - 1] + 1e-9);
        }
    }
}
