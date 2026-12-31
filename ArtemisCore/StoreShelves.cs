using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Artemis.Core
{
    // A Steam game of the library, for what the offers page suggests.
    public sealed class StoreSeed
    {
        public int AppId { get; set; }
        public ulong Seconds { get; set; }
        public DateTime? LastPlayed { get; set; }
    }

    // The lists behind the offers page's tabs, built the way SteamOs Selene builds them.
    public static class StoreShelves
    {
        public const int Most = 40;
        private const ulong Tried = 30 * 60;

        public static List<StoreSeed> Seeds(IEnumerable<StoreSeed> library, int count) =>
            library.Where(s => s.Seconds > Tried).OrderByDescending(s => s.Seconds).Take(count).ToList();

        // The four store tags of what is played most: more hours and recent play weigh more, and a game's first tags most.
        public static List<int> Profile(IEnumerable<StoreSeed> seeds, IDictionary<int, IReadOnlyList<int>> tags, DateTime now)
        {
            var score = new Dictionary<int, double>();
            foreach (var seed in seeds)
            {
                if (!tags.TryGetValue(seed.AppId, out var own)) continue;
                var recent = seed.LastPlayed.HasValue && now - seed.LastPlayed.Value < TimeSpan.FromDays(45) ? 1.6 : 1;
                var weight = Math.Log(1 + seed.Seconds / 3600.0) * recent;
                var at = 0;
                foreach (var tag in own.Take(12))
                {
                    score.TryGetValue(tag, out var total);
                    score[tag] = total + weight * (12 - at++);
                }
            }

            return score.OrderByDescending(p => p.Value).Take(4).Select(p => p.Key).ToList();
        }

        public static IEnumerable<string> TagPairs(IReadOnlyList<int> profile)
        {
            foreach (var pair in new[] { new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 2 }, new[] { 0, 3 } })
            {
                if (pair[1] < profile.Count) yield return profile[pair[0]] + "," + profile[pair[1]];
            }

            if (profile.Count == 1) yield return profile[0].ToString();
        }

        // One id from each list in turn, each once, without what is owned.
        public static List<int> Mix(IReadOnlyList<IReadOnlyList<int>> lists, Func<int, bool> owned) =>
            StoreBentoGrid.Interleave(lists).Where(id => id > 0 && !owned(id)).Distinct().Take(Most).ToList();

        public static List<int> AppLinks(string html) => Regex.Matches(html ?? "", @"apps/(\d+)/").Cast<Match>()
            .Select(m => int.TryParse(m.Groups[1].Value, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();

        // A weekend release sits on the Monday.
        public static DateTime ShopDay(DateTime release) =>
            release.DayOfWeek == DayOfWeek.Saturday ? release.Date.AddDays(2)
            : release.DayOfWeek == DayOfWeek.Sunday ? release.Date.AddDays(1) : release.Date;

        // The releases of the next eight weeks, by day.
        public static List<StoreGame> Calendar(IEnumerable<StoreGame> games, DateTime now) => games
            .Where(g => g.ReleaseDate.HasValue && g.ReleaseDate.Value >= now.AddDays(-1) && g.ReleaseDate.Value <= now.AddDays(56))
            .OrderBy(g => ShopDay(g.ReleaseDate.Value)).ThenBy(g => g.ReleaseDate.Value).Take(Most).ToList();
    }
}
