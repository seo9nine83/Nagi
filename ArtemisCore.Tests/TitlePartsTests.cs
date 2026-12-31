using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class TitlePartsTests
    {
        [Theory]
        [InlineData("Final Fantasy VII", "", "FINAL ", "FANTASY", " VII")]
        [InlineData("Capcom vs SNK: Mark of the Millennium", "MARK OF THE MILLENNIUM", "CAPCOM ", "VS", " SNK")]
        [InlineData("Laguna Rosa: A Long Story with Reckless Consequences", "A LONG STORY WITH RECKLESS CONSEQUENCES", "LAGUNA ", "ROSA", "")]
        [InlineData("Capcom vs. SNK 2 : Mark of the Millennium 2001", "MARK OF THE MILLENNIUM 2001", "CAPCOM ", "VS.", " SNK 2")]
        [InlineData("Spider-Man", "", "SPIDER-MAN", "", "")]
        [InlineData("Halo - Reach", "REACH", "HALO", "", "")]
        public void TheTitleSplitsForItsColors(string name, string subtitle, string first, string second, string rest)
        {
            var parts = TitleParts.Of(name);
            Assert.Equal(new[] { subtitle, first, second, rest }, new[] { parts.Subtitle, parts.First, parts.Second, parts.Rest });
        }

        [Fact]
        public void TheCoverColorIsTheStrongestOneAndReadable()
        {
            var red = new byte[] { 10, 10, 10, 255, 30, 30, 220, 255 };
            var color = CoverAccent.Of(red);
            Assert.True(color.HasValue && color.Value.R > 200 && color.Value.G < 130);
            Assert.Null(CoverAccent.Of(new byte[] { 90, 90, 90, 255 }));
        }
    }
}
