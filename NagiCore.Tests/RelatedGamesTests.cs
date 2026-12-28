using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK.Models;
using Xunit;

namespace Nagi.Core.Tests
{
    public class RelatedGamesTests
    {
        private static readonly Guid Saga = Guid.NewGuid();
        private static readonly Guid Studio = Guid.NewGuid();
        private static readonly Guid Rpg = Guid.NewGuid();
        private static readonly Guid Action = Guid.NewGuid();
        private static readonly Guid Open = Guid.NewGuid();

        private static Game Game(string name, Guid? series = null, Guid? developer = null, Guid[] genres = null, Guid[] tags = null, bool hidden = false) =>
            new Game(name)
            {
                SeriesIds = series.HasValue ? new List<Guid> { series.Value } : null,
                DeveloperIds = developer.HasValue ? new List<Guid> { developer.Value } : null,
                GenreIds = genres?.ToList(),
                TagIds = tags?.ToList(),
                Hidden = hidden
            };

        private static string[] Names(IList<KeyValuePair<RelatedKind, IList<Game>>> groups, RelatedKind kind) =>
            groups.Where(g => g.Key == kind).SelectMany(g => g.Value).Select(g => g.Name).ToArray();

        [Fact]
        public void SeriesAndDeveloperGoByTitleAndMayRepeatAGame()
        {
            var shown = Game("Shown", Saga, Studio);
            var groups = RelatedGames.Of(shown, new[] { shown, Game("B", Saga, Studio), Game("A", Saga), Game("C", developer: Studio), Game("Hidden", Saga, hidden: true) });

            Assert.Equal(new[] { "A", "B" }, Names(groups, RelatedKind.Series));
            Assert.Equal(new[] { "B", "C" }, Names(groups, RelatedKind.Developer));
        }

        [Fact]
        public void SimilarTakesTwoSharedMostFirstAndLeavesOutTheOtherGroups()
        {
            var shown = Game("Shown", Saga, Studio, new[] { Rpg, Action }, new[] { Open });
            var groups = RelatedGames.Of(shown, new[]
            {
                Game("One", genres: new[] { Rpg }),
                Game("Two", genres: new[] { Rpg }, tags: new[] { Open }),
                Game("Three", genres: new[] { Rpg, Action }, tags: new[] { Open }),
                Game("Kin", Saga, genres: new[] { Rpg, Action })
            });

            Assert.Equal(new[] { "Three", "Two" }, Names(groups, RelatedKind.Similar));
        }

        [Fact]
        public void EmptyGroupsAreLeftOutAndEachHoldsSixteen()
        {
            var shown = Game("Shown", Saga);
            var groups = RelatedGames.Of(shown, Enumerable.Range(0, 20).Select(i => Game("G" + i.ToString("00"), Saga)));

            Assert.Single(groups);
            Assert.Equal(RelatedGames.Most, groups[0].Value.Count);
        }
    }
}
