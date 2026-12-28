using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    internal enum RelatedKind { Series, Developer, Similar }

    // The games of the library that go with one game; never the store's.
    internal static class RelatedGames
    {
        internal const int Most = 16;
        private const int Shared = 2;

        // Only the groups that hold something, in the order they are shown.
        internal static IList<KeyValuePair<RelatedKind, IList<Game>>> Of(Game game, IEnumerable<Game> library)
        {
            var series = Set(game.SeriesIds);
            var developers = Set(game.DeveloperIds);
            var genres = Set(game.GenreIds);
            var tags = Set(game.TagIds);
            var others = library.Where(g => g.Id != game.Id && !g.Hidden).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            bool SameSeries(Game g) => g.SeriesIds?.Any(series.Contains) == true;
            bool SameDeveloper(Game g) => g.DeveloperIds?.Any(developers.Contains) == true;
            var similar = others.Where(g => !SameSeries(g) && !SameDeveloper(g))
                .Select(g => new { Game = g, Count = Set(g.GenreIds).Count(genres.Contains) + Set(g.TagIds).Count(tags.Contains) })
                .Where(g => g.Count >= Shared)
                // The sort is stable, so ties stay by title.
                .OrderByDescending(g => g.Count)
                .Select(g => g.Game);
            return new[]
            {
                Group(RelatedKind.Series, others.Where(SameSeries)),
                Group(RelatedKind.Developer, others.Where(SameDeveloper)),
                Group(RelatedKind.Similar, similar)
            }.Where(g => g.Value.Count > 0).ToList();
        }

        private static HashSet<Guid> Set(IEnumerable<Guid> ids) => new HashSet<Guid>(ids ?? Enumerable.Empty<Guid>());

        private static KeyValuePair<RelatedKind, IList<Game>> Group(RelatedKind kind, IEnumerable<Game> games) =>
            new KeyValuePair<RelatedKind, IList<Game>>(kind, games.Take(Most).ToList());
    }
}
