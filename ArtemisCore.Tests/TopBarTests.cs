using System;
using System.Globalization;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class TopBarTests
    {
        [Fact]
        public void AllSectionsAreVisibleInTheirDefaultOrder()
        {
            Assert.Equal(new[] { ArtemisScreen.Hub, ArtemisScreen.Home, ArtemisScreen.Library, ArtemisScreen.Collections, ArtemisScreen.Friends, ArtemisScreen.Trophies, ArtemisScreen.News, ArtemisScreen.Store, ArtemisScreen.Activity },
                TopBar.VisibleOrder(new ArtemisSettings()));
        }

        [Fact]
        public void SectionStepsSkipHiddenSectionsInBothDirections()
        {
            var order = TopBar.VisibleOrder(new ArtemisSettings { ShowFriendsSection = false, ShowStoreSection = false });

            Assert.Equal(new[] { ArtemisScreen.Hub, ArtemisScreen.Home, ArtemisScreen.Library, ArtemisScreen.Collections, ArtemisScreen.Trophies, ArtemisScreen.News, ArtemisScreen.Activity }, order);
            Assert.Equal(ArtemisScreen.Trophies, TopBar.StepIn(order, ArtemisScreen.Collections, 1));
            Assert.Equal(ArtemisScreen.News, TopBar.StepIn(order, ArtemisScreen.Trophies, 1));
            Assert.Equal(ArtemisScreen.Trophies, TopBar.StepIn(order, ArtemisScreen.News, -1));
            Assert.Equal(ArtemisScreen.Collections, TopBar.StepIn(order, ArtemisScreen.Trophies, -1));
        }

        [Theory]
        [InlineData(ArtemisScreen.Home, 1, ArtemisScreen.Library)]
        [InlineData(ArtemisScreen.Library, -1, ArtemisScreen.Home)]
        [InlineData(ArtemisScreen.Home, -1, ArtemisScreen.Home)]
        [InlineData(ArtemisScreen.Library, 1, ArtemisScreen.Collections)]
        public void SectionsStepInOrderWithoutWrapping(ArtemisScreen from, int by, ArtemisScreen expected)
        {
            var order = TopBar.VisibleOrder(new ArtemisSettings
            {
                ShowFriendsSection = false,
                ShowAchievementsSection = false,
                ShowStoreSection = false,
                ShowActivitySection = false,
                ShowNewsSection = false
            });

            Assert.Equal(new[] { ArtemisScreen.Hub, ArtemisScreen.Home, ArtemisScreen.Library, ArtemisScreen.Collections }, order);
            Assert.Equal(expected, TopBar.StepIn(order, from, by));
        }

        [Theory]
        [InlineData("keven", "K")]
        [InlineData("  émilie", "É")]
        [InlineData("", "?")]
        [InlineData(null, "?")]
        public void TheAvatarShowsTheFirstLetterOfTheUserName(string userName, string initial)
        {
            Assert.Equal(initial, TopBar.InitialOf(userName));
        }

        [Fact]
        public void TheClockFollowsTheCulturesTimeFormat()
        {
            var afternoon = new DateTime(2026, 12, 2, 13, 5, 0);

            Assert.Equal("13:05", TopBar.ClockText(afternoon, new CultureInfo("fr-FR", false)));
            Assert.Equal("1:05 PM", TopBar.ClockText(afternoon, new CultureInfo("en-US", false)));
        }
    }
}
