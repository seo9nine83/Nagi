using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Nagi.Core
{
    // Who the Activity page is about: Steam's name and level when it is connected, else the Nagi profile.
    public sealed class ProfileIdentity
    {
        public string Name { get; set; }
        public AvatarView Avatar { get; set; }
        public int Level { get; set; }
        public bool Online { get; set; }
        // The Steam picture's address, so a picture that arrives later redraws the page.
        public string AvatarKey { get; set; }
    }

    // One row of the page: a recent game, a most-played game or a milestone.
    public sealed class ActivityLine
    {
        public string Key { get; internal set; }
        public Guid? GameId { get; internal set; }
        public string Name { get; internal set; }
        public string Rank { get; internal set; }
        // Second line under the name, and the two figures at the right.
        public string Label { get; internal set; }
        public string Stat { get; internal set; }
        public string When { get; internal set; }
        // Milestones: the tag at the right and its tier ("Ultra", "Rare" or "Complete").
        public string Tag { get; internal set; }
        public string Grade { get; internal set; }
        internal ActivityGame Game { get; set; }

        public BitmapSource Cover => Game == null ? null : ActivityTile.ReadCover(Game, 128);
        public Visibility LabelVisibility => string.IsNullOrEmpty(Label) ? Visibility.Collapsed : Visibility.Visible;

        internal bool SameLine(ActivityLine other) => other != null && Key == other.Key;
    }

    // Everything the Activity page shows, worked out from the play history and the trophy sets.
    public sealed class ProfileSummary
    {
        public const int RecentCount = 6;
        public const int TopCount = 3;

        public string Hours { get; private set; } = "0 h";
        public string Games { get; private set; } = "0";
        public string Percent { get; private set; } = "0%";
        public string Ultra { get; private set; } = "0";
        public string Rare { get; private set; } = "0";
        public string Uncommon { get; private set; } = "0";
        public string Common { get; private set; } = "0";
        public double Fraction { get; private set; }
        // Unlocked trophies per tier: ultra rare, rare, uncommon, common.
        public IReadOnlyList<int> Tiers { get; private set; } = new int[4];
        public bool HasTrophies { get; private set; }
        public string LastGame { get; private set; }
        public IReadOnlyList<ActivityLine> Recent { get; private set; } = Array.Empty<ActivityLine>();
        public IReadOnlyList<ActivityLine> Top { get; private set; } = Array.Empty<ActivityLine>();
        public IReadOnlyList<ActivityLine> Milestones { get; private set; } = Array.Empty<ActivityLine>();

        internal string Key { get; private set; } = "";

        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public static string HoursText(ulong seconds)
        {
            var hours = seconds / 3600.0;
            var text = hours < 100
                ? Math.Round(hours, 1).ToString("0.#", CultureInfo.InvariantCulture)
                : Math.Round(hours).ToString("N0", CultureInfo.InvariantCulture);
            return text + " h";
        }

        public static string DateText(DateTime date)
        {
            var culture = CultureInfo.CurrentUICulture;
            return date.ToString("d MMM yyyy", culture).Replace(".", "").Trim().ToLower(culture);
        }

        public static ProfileSummary Build(ActivityHistory history, IReadOnlyList<TrophySet> trophySets, int level, DateTime now)
        {
            var summary = new ProfileSummary();
            var sets = trophySets ?? Array.Empty<TrophySet>();
            var byGame = new Dictionary<Guid, TrophySet>();
            foreach (var set in sets) byGame[set.GameId] = set;
            var library = history?.Library ?? Array.Empty<ActivityGame>();

            ulong seconds = 0;
            foreach (var game in library) seconds = ActivityHistory.AddSeconds(seconds, game.Playtime);
            summary.Hours = HoursText(seconds);
            summary.Games = library.Count.ToString("N0", CultureInfo.InvariantCulture);

            var tiers = new int[4];
            int unlocked = 0, total = 0;
            foreach (var set in sets)
            {
                unlocked += set.Unlocked;
                total += set.Total;
                foreach (var trophy in set.Trophies.Where(t => t.Unlocked))
                    tiers[Tier(trophy.Grade)]++;
            }

            summary.Tiers = tiers;
            summary.HasTrophies = total > 0;
            var percent = TrophyCount.CompletionPercent(unlocked, total);
            summary.Percent = percent + "%";
            summary.Fraction = percent / 100.0;
            summary.Ultra = tiers[0].ToString("N0", CultureInfo.InvariantCulture);
            summary.Rare = tiers[1].ToString("N0", CultureInfo.InvariantCulture);
            summary.Uncommon = tiers[2].ToString("N0", CultureInfo.InvariantCulture);
            summary.Common = tiers[3].ToString("N0", CultureInfo.InvariantCulture);

            summary.Recent = RecentLines(history, byGame, now);
            summary.LastGame = summary.Recent.FirstOrDefault()?.Name;
            summary.Top = TopLines(history);
            summary.Milestones = MilestoneLines(sets);
            summary.Key = string.Join("|", summary.Hours, summary.Games, summary.Percent, summary.Ultra, summary.Rare, summary.Uncommon,
                summary.Common, level, string.Join(",", summary.Recent.Select(t => t.Key + t.Label + t.Stat + t.When)),
                string.Join(",", summary.Top.Select(l => l.Key + l.Stat)),
                string.Join(",", summary.Milestones.Select(l => l.Key + l.Name + l.Label + l.Tag)));
            return summary;
        }

        private static int Tier(TrophyGrade grade)
        {
            switch (grade)
            {
                case TrophyGrade.Silver: return 1;
                case TrophyGrade.Bronze: return 2;
                case TrophyGrade.Common: return 3;
                default: return 0;
            }
        }

        private static string Ago(DateTime date, DateTime now)
        {
            var days = (now.Date - date.Date).Days;
            return days <= 0 ? Words.Say("NagiCoreTextToday") : days == 1 ? Words.Say("NagiCoreTextYesterday") : DateText(date);
        }

        private static IReadOnlyList<ActivityLine> RecentLines(ActivityHistory history, Dictionary<Guid, TrophySet> byGame, DateTime now)
        {
            if (history == null) return Array.Empty<ActivityLine>();
            var order = new List<ActivityGame>();
            var last = new Dictionary<Guid, DateTime>();
            foreach (var session in history.Sessions)
            {
                if (last.ContainsKey(session.GameId)) continue;
                order.Add(session.Game);
                last[session.GameId] = session.Start;
            }

            foreach (var game in history.Library.Where(g => g.LastActivity.HasValue && !last.ContainsKey(g.Id))
                         .OrderByDescending(g => g.LastActivity.Value).Take(RecentCount))
            {
                order.Add(game);
                last[game.Id] = game.LastActivity.Value.ToLocalTime();
            }

            var lines = new List<ActivityLine>();
            foreach (var game in order.Take(RecentCount))
            {
                var label = game.Genres;
                if (byGame.TryGetValue(game.Id, out var set) && set.Total > 0)
                {
                    var trophy = set.Trophies.Where(t => t.Unlocked).OrderByDescending(t => t.UnlockedAt ?? DateTime.MinValue).FirstOrDefault();
                    if (trophy != null && !string.IsNullOrWhiteSpace(trophy.Name))
                        label = (Spanish ? "\u00daltimo logro: " : "Latest trophy: ") + trophy.Name;
                }

                lines.Add(new ActivityLine
                {
                    Key = "recent" + game.Id,
                    GameId = game.Id,
                    Game = game,
                    Name = game.Name,
                    Label = label,
                    Stat = HoursText(game.Playtime),
                    When = Ago(last[game.Id], now)
                });
            }

            return lines;
        }

        private static IReadOnlyList<ActivityLine> TopLines(ActivityHistory history)
        {
            if (history == null) return Array.Empty<ActivityLine>();
            return history.AllTime.Take(TopCount).Select((tile, index) => new ActivityLine
            {
                Key = "top" + tile.GameId,
                GameId = tile.GameId,
                Game = tile.Game,
                Name = tile.Name,
                Rank = (index + 1).ToString("00", CultureInfo.InvariantCulture),
                Stat = HoursText(tile.Seconds)
            }).ToList();
        }

        private static IReadOnlyList<ActivityLine> MilestoneLines(IReadOnlyList<TrophySet> sets)
        {
            var lines = new List<ActivityLine>();
            var done = sets.Where(s => s.Total > 0 && s.Unlocked >= s.Total && s.LastUnlock.HasValue)
                .OrderByDescending(s => s.LastUnlock.Value).FirstOrDefault();
            if (done != null)
                lines.Add(new ActivityLine
                {
                    Key = "complete",
                    GameId = done.GameId,
                    Name = done.Name,
                    Label = (Spanish ? "Completado al 100%" : "Completed at 100%") + " \u00b7 " + DateText(done.LastUnlock.Value.ToLocalTime()),
                    Tag = Spanish ? "PLATINO" : "PLATINUM",
                    Grade = "Complete"
                });

            AddLatest(lines, sets, TrophyGrade.Gold, "ultra", "Ultra",
                Spanish ? "\u00daltimo logro ultra raro" : "Latest ultra rare trophy", Spanish ? "ULTRA RARO" : "ULTRA RARE");
            AddLatest(lines, sets, TrophyGrade.Silver, "rare", "Rare",
                Spanish ? "\u00daltimo logro raro" : "Latest rare trophy", Spanish ? "RARO" : "RARE");
            return lines;
        }

        private static void AddLatest(List<ActivityLine> lines, IReadOnlyList<TrophySet> sets, TrophyGrade grade, string key, string tier, string label,
            string tag)
        {
            TrophySet found = null;
            Trophy latest = null;
            foreach (var set in sets)
                foreach (var trophy in set.Trophies)
                {
                    if (!trophy.Unlocked || !trophy.UnlockedAt.HasValue || trophy.Grade != grade) continue;
                    if (latest == null || trophy.UnlockedAt.Value > latest.UnlockedAt.Value)
                    {
                        latest = trophy;
                        found = set;
                    }
                }

            if (latest == null) return;
            lines.Add(new ActivityLine
            {
                Key = key,
                GameId = found.GameId,
                Name = latest.Name,
                Label = label + " \u00b7 " + found.Name + " \u00b7 " + DateText(latest.UnlockedAt.Value.ToLocalTime()),
                Tag = latest.Rarity.HasValue ? tag + " \u00b7 " + latest.Rarity.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%" : tag,
                Grade = tier
            });
        }
    }
}
