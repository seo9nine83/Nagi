using System;
using System.Globalization;
using Nagi.Core;
using Xunit;

namespace Nagi.Core.Tests
{
    public class TopBarTests
    {
        [Fact]
        public void AllSectionsAreVisibleInTheirDefaultOrder()
        {
            Assert.Equal(new[] { NagiScreen.Home, NagiScreen.Library, NagiScreen.Collections, NagiScreen.Friends, NagiScreen.Trophies, NagiScreen.News, NagiScreen.Store, NagiScreen.Activity },
                TopBar.VisibleOrder(new NagiSettings()));
        }

        [Fact]
        public void SectionStepsSkipHiddenSectionsInBothDirections()
        {
            var order = TopBar.VisibleOrder(new NagiSettings { ShowFriendsSection = false, ShowStoreSection = false });

            Assert.Equal(new[] { NagiScreen.Home, NagiScreen.Library, NagiScreen.Collections, NagiScreen.Trophies, NagiScreen.News, NagiScreen.Activity }, order);
            Assert.Equal(NagiScreen.Trophies, TopBar.StepIn(order, NagiScreen.Collections, 1));
            Assert.Equal(NagiScreen.News, TopBar.StepIn(order, NagiScreen.Trophies, 1));
            Assert.Equal(NagiScreen.Trophies, TopBar.StepIn(order, NagiScreen.News, -1));
            Assert.Equal(NagiScreen.Collections, TopBar.StepIn(order, NagiScreen.Trophies, -1));
        }

        [Theory]
        [InlineData(NagiScreen.Home, 1, NagiScreen.Library)]
        [InlineData(NagiScreen.Library, -1, NagiScreen.Home)]
        [InlineData(NagiScreen.Home, -1, NagiScreen.Home)]
        [InlineData(NagiScreen.Library, 1, NagiScreen.Collections)]
        public void SectionsStepInOrderWithoutWrapping(NagiScreen from, int by, NagiScreen expected)
        {
            var order = TopBar.VisibleOrder(new NagiSettings
            {
                ShowFriendsSection = false,
                ShowAchievementsSection = false,
                ShowStoreSection = false,
                ShowActivitySection = false,
                ShowNewsSection = false
            });

            Assert.Equal(new[] { NagiScreen.Home, NagiScreen.Library, NagiScreen.Collections }, order);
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
