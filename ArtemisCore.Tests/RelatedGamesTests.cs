using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK.Models;
using Xunit;

namespace Artemis.Core.Tests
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

        [Fact]
        public void TheDeveloperGoesFirstThenTheSeriesThenTheGenreEachGameOnce()
        {
            var shown = Game("Shown", Saga, Studio, new[] { Rpg });
            var related = RelatedGames.Of(shown, new[]
            {
                shown, Game("A genre", genres: new[] { Rpg }), Game("B series", Saga), Game("C studio", Saga, Studio),
                Game("D studio", developer: Studio), Game("Hidden", developer: Studio, hidden: true), Game("Nothing")
            });

            Assert.Equal(new[] { "C studio", "D studio", "B series", "A genre" }, related.Select(g => g.Name));
        }

        [Fact]
        public void MoreInCommonComesFirstAndOneTagIsNotEnough()
        {
            var shown = Game("Shown", genres: new[] { Rpg, Action }, tags: new[] { Open });
            var related = RelatedGames.Of(shown, new[]
            {
                Game("One", genres: new[] { Rpg }), Game("Tag", tags: new[] { Open }),
                Game("Three", genres: new[] { Rpg, Action }, tags: new[] { Open })
            });

            Assert.Equal(new[] { "Three", "One" }, related.Select(g => g.Name));
        }

        [Fact]
        public void SixteenAtMost()
        {
            var shown = Game("Shown", Saga);

            Assert.Equal(RelatedGames.Most, RelatedGames.Of(shown, Enumerable.Range(0, 20).Select(i => Game("G" + i, Saga))).Count);
        }
    }
}
