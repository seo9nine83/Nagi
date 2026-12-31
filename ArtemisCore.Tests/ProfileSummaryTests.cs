using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Playnite.SDK.Models;
using Xunit;

namespace Artemis.Core.Tests
{
    [Collection("Words")]
    public class ProfileSummaryTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Local);

        [Theory]
        [InlineData(0UL, "0 h")]
        [InlineData(19800UL, "5.5 h")]
        [InlineData(352080UL, "97.8 h")]
        [InlineData(565200UL, "157 h")]
        [InlineData(3654000UL, "1,015 h")]
        public void HoursShowOneDecimalUnderAHundredAndWholeHoursAbove(ulong seconds, string expected) =>
            Assert.Equal(expected, ProfileSummary.HoursText(seconds));

        private static Trophy Cup(string name, bool unlocked, double rarity, DateTime? at = null) =>
            new Trophy { Name = name, Unlocked = unlocked, Rarity = rarity, UnlockedAt = at };

        [Fact]
        public void FiguresMilestonesAndTopGamesComeFromTheLibraryAndTheTrophies()
        {
            var first = new Game("First") { Id = Guid.NewGuid(), Playtime = 7200 };
            var second = new Game("Second") { Id = Guid.NewGuid(), Playtime = 3600, LastActivity = Now.AddDays(-1) };
            var history = ActivityHistory.Read(null, ActivityGame.Capture(new[] { first, second }), Now);
            var sets = new[]
            {
                new TrophySet(first.Id, "First", new[]
                {
                    Cup("Rarest", true, 1, Now.AddDays(-3).ToUniversalTime()),
                    Cup("Rare", true, 10, Now.AddDays(-2).ToUniversalTime()),
                    Cup("Common", false, 80)
                }),
                new TrophySet(second.Id, "Second", new[] { Cup("Only", true, 50, Now.AddDays(-5).ToUniversalTime()) })
            };

            var summary = ProfileSummary.Build(history, sets, 10, Now);

            Assert.Equal("3 h", summary.Hours);
            Assert.Equal("2", summary.Games);
            Assert.Equal(new[] { "3", "1", "83%" }, new[] { summary.Unlocked, summary.Platinums, summary.Average });
            Assert.Equal(7, summary.Week.Count);
            Assert.Equal("75%", summary.Percent);
            Assert.Equal(new[] { 1, 1, 0, 1 }, summary.Tiers);
            Assert.Equal(new[] { "First", "Second" }, summary.Top.Select(line => line.Name));
            Assert.Equal(new[] { "platinum", "ultra", "rare", "common" }, summary.Trophies.Select(line => line.Key));
            Assert.Equal("Second", Assert.Single(summary.Completed).Name);
            Assert.Equal("Second", summary.Recent[0].Name);
            Assert.Equal("Second", summary.LastGame);
        }

        [Fact]
        public void EmptyDataStillBuilds()
        {
            var empty = ProfileSummary.Build(null, null, 0, Now);
            Assert.Empty(empty.Trophies);
            Assert.Empty(empty.Recent);
            Assert.False(empty.HasTrophies);
            Assert.Equal("0%", empty.Average);
        }
    }
}
