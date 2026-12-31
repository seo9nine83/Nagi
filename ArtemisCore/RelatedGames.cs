using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    // The games of the library that go with one game, as one list; never the store's.
    internal static class RelatedGames
    {
        internal const int Most = 16;

        // The same developer's first, then the same series', then those of a shared genre or two shared tags.
        internal static IList<Game> Of(Game game, IEnumerable<Game> library)
        {
            var series = Set(game.SeriesIds);
            var developers = Set(game.DeveloperIds);
            var genres = Set(game.GenreIds);
            var tags = Set(game.TagIds);
            var others = library.Where(g => g.Id != game.Id && !g.Hidden).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var alike = others.Select(g => new
                {
                    Game = g,
                    Genres = Set(g.GenreIds).Count(genres.Contains),
                    Tags = Set(g.TagIds).Count(tags.Contains)
                })
                .Where(g => g.Genres > 0 || g.Tags > 1)
                // The sort is stable, so ties stay by title.
                .OrderByDescending(g => g.Genres + g.Tags)
                .Select(g => g.Game);
            return others.Where(g => g.DeveloperIds?.Any(developers.Contains) == true)
                .Concat(others.Where(g => g.SeriesIds?.Any(series.Contains) == true))
                .Concat(alike)
                .Distinct()
                .Take(Most)
                .ToList();
        }

        private static HashSet<Guid> Set(IEnumerable<Guid> ids) => new HashSet<Guid>(ids ?? Enumerable.Empty<Guid>());
    }
}
