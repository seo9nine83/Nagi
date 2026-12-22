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
    }

    // One row of the two panels: a most-played game or a milestone.
    public sealed class ActivityLine
    {
        public string Key { get; internal set; }
        public Guid? GameId { get; internal set; }
        public string Name { get; internal set; }
        public string Label { get; internal set; }
        public string Rank { get; internal set; }
        public string Stat { get; internal set; }
        public string Percent { get; internal set; }
        public string LevelText { get; internal set; }
        // "Gold" (ultra rare) or "Complete" for the milestone's cup; null for none.
        public string Grade { get; internal set; }
        public bool Platinum { get; internal set; }
        internal ActivityGame Game { get; set; }

        public BitmapSource Cover => Game == null ? null : ActivityTile.ReadCover(Game, 64);
        public Visibility RankVisibility => Rank == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility CoverVisibility => Game != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility LevelVisibility => LevelText == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility CupVisibility => Grade == null || Rank != null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility LabelVisibility => Label == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility StatVisibility => Stat == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility PercentVisibility => Percent == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility PlatinumVisibility => Platinum ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IconVisibility => Game != null || Rank != null ? Visibility.Collapsed : Visibility.Visible;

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
        public IReadOnlyList<ActivityTile> Recent { get; private set; } = Array.Empty<ActivityTile>();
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

            summary.Recent = RecentCards(history, byGame, now);
            summary.LastGame = summary.Recent.FirstOrDefault()?.Name;
            summary.Top = TopLines(history, byGame);
            summary.Milestones = MilestoneLines(sets);
            summary.Key = string.Join("|", summary.Hours, summary.Games, summary.Percent, summary.Ultra, summary.Rare, summary.Uncommon,
                summary.Common, level, string.Join(",", summary.Recent.Select(t => t.GameId + t.Sub + t.Trophy)),
                string.Join(",", summary.Top.Select(l => l.Key + l.Stat + l.Percent)),
                string.Join(",", summary.Milestones.Select(l => l.Key + l.Name)));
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

        private static IReadOnlyList<ActivityTile> RecentCards(ActivityHistory history, Dictionary<Guid, TrophySet> byGame, DateTime now)
        {
            if (history == null) return Array.Empty<ActivityTile>();
            var cutoff = now.Date.AddDays(-13);
            var order = new List<ActivityGame>();
            var seconds = new Dictionary<Guid, ulong>();
            foreach (var session in history.Sessions)
            {
                if (!seconds.ContainsKey(session.GameId))
                {
                    order.Add(session.Game);
                    seconds[session.GameId] = 0;
                }

                if (session.Start >= cutoff) seconds[session.GameId] = ActivityHistory.AddSeconds(seconds[session.GameId], session.Seconds);
            }

            foreach (var game in history.Library.Where(g => g.LastActivity.HasValue && !seconds.ContainsKey(g.Id))
                         .OrderByDescending(g => g.LastActivity.Value).Take(RecentCount))
            {
                order.Add(game);
                seconds[game.Id] = 0;
            }

            var cards = new List<ActivityTile>();
            foreach (var game in order.Take(RecentCount))
            {
                var parts = new List<string>();
                if (seconds[game.Id] > 0) parts.Add(HoursText(seconds[game.Id]) + (Spanish ? " en 2 semanas" : " in 2 weeks"));
                else if (game.LastActivity.HasValue)
                    parts.Add((Spanish ? "\u00daltima partida: " : "Last played: ") + DateText(game.LastActivity.Value.ToLocalTime()));
                string trophy = null;
                if (byGame.TryGetValue(game.Id, out var set) && set.Total > 0)
                {
                    parts.Add((Spanish ? "Progreso: " : "Progress: ") + set.Share + "%");
                    var last = set.Trophies.Where(t => t.Unlocked).OrderByDescending(t => t.UnlockedAt ?? DateTime.MinValue).FirstOrDefault();
                    if (last != null && !string.IsNullOrWhiteSpace(last.Name))
                        trophy = (Spanish ? "\u00daltimo trofeo conseguido: \u201c" : "Latest trophy earned: \u201c") + last.Name + "\u201d";
                }

                cards.Add(new ActivityTile(game, seconds[game.Id], string.Join(" \u2022 ", parts), trophy));
            }

            return cards;
        }

        private static IReadOnlyList<ActivityLine> TopLines(ActivityHistory history, Dictionary<Guid, TrophySet> byGame)
        {
            if (history == null) return Array.Empty<ActivityLine>();
            var lines = new List<ActivityLine>();
            foreach (var tile in history.AllTime.Take(TopCount))
            {
                var line = new ActivityLine
                {
                    Key = "top" + tile.GameId,
                    GameId = tile.GameId,
                    Game = tile.Game,
                    Name = tile.Name,
                    Rank = (lines.Count + 1).ToString(CultureInfo.InvariantCulture),
                    Stat = HoursText(tile.Seconds) + (Spanish ? " jugadas" : " played")
                };
                if (byGame.TryGetValue(tile.GameId, out var set) && set.Total > 0)
                {
                    line.Percent = set.Share + (Spanish ? "% completado" : "% complete");
                    line.Grade = "Gold";
                }

                lines.Add(line);
            }

            return lines;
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
                    Label = Spanish ? "\u00daltimo juego completado al 100%" : "Latest game completed at 100%",
                    Name = done.Name + " \u2022 " + DateText(done.LastUnlock.Value.ToLocalTime()),
                    Grade = "Complete",
                    Platinum = true
                });

            AddLatest(lines, sets, TrophyGrade.Gold, "ultra", "Gold",
                Spanish ? "\u00daltimo trofeo ultra raro" : "Latest ultra rare trophy");
            AddLatest(lines, sets, TrophyGrade.Silver, "rare", "Silver",
                Spanish ? "\u00daltimo trofeo raro" : "Latest rare trophy");
            return lines;
        }

        private static void AddLatest(List<ActivityLine> lines, IReadOnlyList<TrophySet> sets, TrophyGrade grade, string key, string cup, string label)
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
                Label = label,
                Name = latest.Name + " \u2022 " + found.Name + " \u2022 " + DateText(latest.UnlockedAt.Value.ToLocalTime()),
                Grade = cup
            });
        }
    }
}
