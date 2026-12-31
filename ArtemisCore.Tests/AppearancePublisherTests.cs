using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class AppearancePublisherTests
    {
        private static readonly string PaletteFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Palettes");

        private static (ResourceDictionary, AppearancePublisher) NewPublisher()
        {
            var resources = new ResourceDictionary();
            return (resources, new AppearancePublisher(resources, Palette.LoadFolder(PaletteFolder)
                .Concat(Palette.LoadFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LightPalette"))).ToList()));
        }

        private static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        [Fact]
        public void PublishesEveryRoleOfTheChosenPalette()
        {
            var (resources, publisher) = NewPublisher();

            var palette = publisher.Apply(new ArtemisSettings { Palette = "ristretto" });

            Assert.Equal("ristretto", palette.Id);
            foreach (var role in Palette.Roles)
            {
                Assert.Equal(palette.Colors[role], (Color)resources[Palette.ResourceKey(role)]);
                Assert.Equal(palette.Colors[role], ((SolidColorBrush)resources["Artemis" + role + "Brush"]).Color);
            }
        }

        [Fact]
        public void SwitchingFromDarkToLightUpdatesGlassTintsAndLogoShadow()
        {
            var (resources, publisher) = NewPublisher();
            publisher.Apply(new ArtemisSettings { Palette = "artemis" });
            Assert.Equal(ColorOf("#730C1016"), resources["ArtemisCardGlassColor"]);
            Assert.Equal(ColorOf("#6402040A"), resources["ArtemisLightGlassColor"]);
            Assert.Equal(resources["ArtemisBackgroundColor"], resources["ArtemisGameLogoShadowColor"]);
            Assert.Equal(32d, resources["ArtemisGameLogoShadowRadius"]);
            Assert.Equal(0.7d, resources["ArtemisGameLogoShadowOpacity"]);
            publisher.Apply(new ArtemisSettings { Palette = "catppuccin-latte" });
            Assert.Equal(ColorOf("#B3E6E9EF"), resources["ArtemisCardGlassColor"]);
            Assert.Equal(ColorOf("#57E6E9EF"), resources["ArtemisLightGlassColor"]);
            Assert.Equal(Colors.Black, resources["ArtemisGameLogoShadowColor"]);
            Assert.Equal(12d, resources["ArtemisGameLogoShadowRadius"]);
            Assert.Equal(1d, resources["ArtemisGameLogoShadowOpacity"]);
        }

        [Fact]
        public void ReleaseNotesTextAndLinksFollowTheActiveInk()
        {
            var (resources, publisher) = NewPublisher();

            publisher.Apply(new ArtemisSettings { Palette = "artemis" });
            var dark = (string)resources["ArtemisReleaseNotesCss"];
            Assert.Contains("h6 { color: #F4F6FA;", dark);
            Assert.Contains("a { color: #F4F6FA; text-decoration: underline; }", dark);

            publisher.Apply(new ArtemisSettings { Palette = "catppuccin-latte" });
            var light = (string)resources["ArtemisReleaseNotesCss"];
            Assert.Contains("h6 { color: #4C4F69;", light);
            Assert.Contains("a { color: #4C4F69; text-decoration: underline; }", light);
        }

        [Fact]
        public void UnknownPaletteFallsBackToArtemis()
        {
            var (resources, publisher) = NewPublisher();

            var palette = publisher.Apply(new ArtemisSettings { Palette = "gone" });

            Assert.Equal("artemis", palette.Id);
            Assert.Equal(ColorOf("#FF02040A"), (Color)resources["ArtemisBackgroundColor"]);
        }

        [Fact]
        public void ChosenAccentReplacesThePalettesAccent()
        {
            var (resources, publisher) = NewPublisher();

            publisher.Apply(new ArtemisSettings { Palette = "matte-black", Accent = "#FFF38BA8" });

            Assert.Equal(ColorOf("#FFF38BA8"), (Color)resources["ArtemisAccentColor"]);
            Assert.Equal(ColorOf("#FF121212"), (Color)resources["ArtemisBackgroundColor"]);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(8, 0)]
        [InlineData(18, 10)]
        public void PublishesTheInnerCornerRadius(int corners, int expected)
        {
            var (resources, publisher) = NewPublisher();

            publisher.Apply(new ArtemisSettings { Corners = corners });

            Assert.Equal(new CornerRadius(expected), resources["ArtemisCornerRadiusInner"]);
        }

        [Fact]
        public void PublishesFullScreenGameArtWhenTheSettingChanges()
        {
            var (resources, publisher) = NewPublisher();
            var settings = new ArtemisSettings();
            publisher.Apply(settings);
            Assert.False((bool)resources["ArtemisFullScreenGameArt"]);

            settings.FullScreenGameArt = true;
            publisher.Apply(settings);
            Assert.True((bool)resources["ArtemisFullScreenGameArt"]);

            settings.FullScreenGameArt = false;
            publisher.Apply(settings);
            Assert.False((bool)resources["ArtemisFullScreenGameArt"]);
        }

        [Fact]
        public void UpdatesLibraryHeaderAndGridSpacingTogether()
        {
            var (resources, publisher) = NewPublisher();
            var settings = new ArtemisSettings();

            foreach (var hideHeader in new[] { false, true, false })
            {
                settings.HideLibraryGameHeader = hideHeader;
                publisher.Apply(settings);

                Assert.Equal(hideHeader, (bool)resources["ArtemisHideLibraryGameHeader"]);
                Assert.Equal(hideHeader ? 16d : 232d, (double)resources["ArtemisLibraryListTopSpace"]);
            }
        }

        [Fact]
        public void PublishesTheCornerRadius()
        {
            var (resources, publisher) = NewPublisher();

            publisher.Apply(new ArtemisSettings { Corners = 4 });

            Assert.Equal(new CornerRadius(4), resources["ArtemisCornerRadius"]);
        }
    }
}
