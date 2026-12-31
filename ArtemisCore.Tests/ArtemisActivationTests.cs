using Playnite.SDK;
using Xunit;

namespace Artemis.Core.Tests
{
    public class ArtemisActivationTests
    {
        [Fact]
        public void ActiveInFullscreenWithArtemis()
        {
            Assert.True(ArtemisActivation.IsActive(ApplicationMode.Fullscreen, ArtemisActivation.ThemeId));
        }

        [Fact]
        public void InactiveInDesktopMode()
        {
            Assert.False(ArtemisActivation.IsActive(ApplicationMode.Desktop, ArtemisActivation.ThemeId));
        }

        [Theory]
        [InlineData("Selene_a98e0027-fa6a-4f5e-a087-bad8d69f2443")]
        [InlineData("Default")]
        [InlineData("")]
        [InlineData(null)]
        public void InactiveWithAnotherTheme(string theme)
        {
            Assert.False(ArtemisActivation.IsActive(ApplicationMode.Fullscreen, theme));
        }
    }
}
