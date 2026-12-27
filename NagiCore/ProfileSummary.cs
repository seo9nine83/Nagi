using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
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

    // One row of the page: a game in one of the columns, a trophy, or a completed game.
    public sealed class ActivityLine
    {
        private Brush accent;

        public string Key { get; internal set; }
        public Guid? GameId { get; internal set; }
        public string Name { get; internal set; }
        public string Rank { get; internal set; }
        // The right hand figure and the line under the name.
        public string Stat { get; internal set; }
        public string Meta { get; internal set; }
        // A trophy row's cup: "Platinum", "Gold", "Silver", "Bronze" or "Common".
        public string Grade { get; internal set; }
        // How full the row's bar is; null hides it.
        public double? Fraction { get; internal set; }
        internal ActivityGame Game { get; set; }

        // The name in Home's style: capitals, the second word and the subtitle in the cover's color.
        private TitleParts title;
        public TitleParts Title => title ?? (title = TitleParts.Of(Name));
        public string Tail => SheetModel.Tail(Name?.ToUpper(CultureInfo.CurrentCulture), Title);

        public BitmapSource Cover => Game == null ? null : ActivityTile.ReadCover(Game, 128);

        public Brush Accent
        {
            get
            {
                if (accent != null) return accent;
                var color = CoverAccent.Of(Cover);
                if (color == null) return accent = Brushes.White;
                var brush = new SolidColorBrush(color.Value);
                brush.Freeze();
                return accent = brush;
            }
        }

        public Visibility BarVisibility => Fraction.HasValue ? Visibility.Visible : Visibility.Hidden;
        public GridLength BarDone => new GridLength(Math.Max(0.0001, Fraction ?? 0), GridUnitType.Star);
        public GridLength BarRest => new GridLength(Math.Max(0.0001, 1 - (Fraction ?? 0)), GridUnitType.Star);

        internal bool SameLine(ActivityLine other) => other != null && Key == other.Key;
    }

    // One of the last seven days.
    public sealed class ActivityDay
    {
        public string Text { get; internal set; }
        public bool Today { get; internal set; }
        // Two hours or more.
        public bool Busy { get; internal set; }
    }

    // Where the play time comes from: a store, or emulation.
    public sealed class ActivityShare
    {
        public string Name { get; internal set; }
        public string Percent { get; internal set; }
    }

    // Everything the Activity page shows, worked out from the play history and the trophy sets.
    public sealed class ProfileSummary
    {
        public const int RecentCount = 4;
        public const int TopCount = 4;
        public const int CompletedCount = 3;

        public string Hours { get; private set; } = "0 h";
        public string Games { get; private set; } = "0";
        public string Unlocked { get; private set; } = "0";
        public string Platinums { get; private set; } = "0";
        // The mean progress of the games with at least one trophy.
        public string Average { get; private set; } = "0%";
        public bool HasTrophies { get; private set; }
        public string LastGame { get; private set; }
        // "Steam, GOG y Epic": the stores the library comes from.
        public string Sources { get; private set; }
        public IReadOnlyList<ActivityDay> Week { get; private set; } = Array.Empty<ActivityDay>();
        public IReadOnlyList<ActivityShare> Shares { get; private set; } = Array.Empty<ActivityShare>();
        public IReadOnlyList<ActivityLine> Recent { get; private set; } = Array.Empty<ActivityLine>();
        public IReadOnlyList<ActivityLine> Top { get; private set; } = Array.Empty<ActivityLine>();
        public IReadOnlyList<ActivityLine> Trophies { get; private set; } = Array.Empty<ActivityLine>();
        public IReadOnlyList<ActivityLine> Completed { get; private set; } = Array.Empty<ActivityLine>();

        internal string Key { get; private set; } = "";

        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        private const string Emulation = "emulation";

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
            var games = new Dictionary<Guid, ActivityGame>();
            foreach (var game in library) games[game.Id] = game;

            ulong seconds = 0;
            foreach (var game in library) seconds = ActivityHistory.AddSeconds(seconds, game.Playtime);
            summary.Hours = HoursText(seconds);
            summary.Games = library.Count.ToString("N0", CultureInfo.InvariantCulture);

            summary.HasTrophies = sets.Any(s => s.Total > 0);
            summary.Unlocked = sets.Sum(s => s.Unlocked).ToString("N0", CultureInfo.InvariantCulture);
            summary.Platinums = sets.Count(s => s.Platinum).ToString("N0", CultureInfo.InvariantCulture);
            var started = sets.Where(s => s.Total > 0 && s.Unlocked > 0).ToList();
            summary.Average = (started.Count == 0 ? 0 : (int)Math.Round(started.Average(s => s.Share))) + "%";

            ReadSources(summary, library);
            summary.Week = WeekDays(history, now);
            summary.Recent = RecentLines(history, byGame, now);
            summary.LastGame = summary.Recent.FirstOrDefault()?.Name;
            summary.Top = TopLines(history, byGame);
            summary.Trophies = TrophyLines(sets, games, now);
            summary.Completed = CompletedLines(sets, games);
            summary.Key = string.Join("|", summary.Hours, summary.Games, summary.Unlocked, summary.Platinums, summary.Average,
                level, summary.Sources,
                string.Join(",", summary.Week.Select(d => d.Text)),
                string.Join(",", summary.Shares.Select(x => x.Name + x.Percent)),
                string.Join(",", new[] { summary.Recent, summary.Top, summary.Trophies, summary.Completed }
                    .SelectMany(lines => lines).Select(l => l.Key + l.Name + l.Stat + l.Meta)));
            return summary;
        }

        private static string SourceOf(ActivityGame game) =>
            game.Emulated ? Emulation : string.IsNullOrWhiteSpace(game.Source) ? "PC" : game.Source.Trim();

        private static string SourceName(string source) => source != Emulation ? source : Spanish ? "Emulaci\u00f3n" : "Emulation";

        private static void ReadSources(ProfileSummary summary, IReadOnlyList<ActivityGame> library)
        {
            var groups = library.GroupBy(SourceOf, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { Source = g.Key, Seconds = g.Aggregate(0UL, (sum, game) => ActivityHistory.AddSeconds(sum, game.Playtime)) })
                .OrderByDescending(g => g.Seconds).ThenBy(g => g.Source).ToList();
            var total = groups.Sum(g => (double)g.Seconds);
            if (total > 0)
                summary.Shares = groups.Where(g => g.Seconds > 0).Take(4)
                    .Select(g => new ActivityShare { Name = SourceName(g.Source), Percent = Math.Round(g.Seconds * 100 / total) + "%" }).ToList();

            var stores = groups.Where(g => g.Source != Emulation && g.Source != "PC").Select(g => g.Source).Take(3).ToList();
            if (stores.Count == 1) summary.Sources = stores[0];
            else if (stores.Count > 1)
                summary.Sources = string.Join(", ", stores.Take(stores.Count - 1)) + (Spanish ? " y " : " and ") + stores[stores.Count - 1];
        }

        private static IReadOnlyList<ActivityDay> WeekDays(ActivityHistory history, DateTime now)
        {
            var culture = CultureInfo.CurrentUICulture;
            var days = new List<ActivityDay>();
            for (var back = 6; back >= 0; back--)
            {
                var date = now.Date.AddDays(-back);
                var seconds = (history?.Sessions ?? Array.Empty<ActivitySession>()).Where(s => s.Start.Date == date)
                    .Aggregate(0UL, (sum, s) => ActivityHistory.AddSeconds(sum, s.Seconds));
                var name = back == 0 ? Spanish ? "Hoy" : "Today" : culture.TextInfo.ToTitleCase(date.ToString("ddd", culture).TrimEnd('.'));
                days.Add(new ActivityDay
                {
                    Text = name + " " + (seconds / 3600.0).ToString("0.#", CultureInfo.InvariantCulture) + "h",
                    Today = back == 0,
                    Busy = seconds >= 7200
                });
            }

            return days;
        }

        private static string Ago(DateTime date, DateTime now)
        {
            var days = (now.Date - date.Date).Days;
            if (days <= 0) return Spanish ? "Hoy" : "Today";
            if (days == 1) return Spanish ? "Ayer" : "Yesterday";
            if (days < 7) return Spanish ? "Hace " + days + " d\u00edas" : days + " days ago";
            if (days < 35) return Spanish ? "Hace " + days / 7 + " sem" : days / 7 + " wk ago";
            return DateText(date);
        }

        // Trophies keep the hour for the first day.
        private static string Since(DateTime then, DateTime now)
        {
            var span = now - then;
            if (span.TotalHours < 1) return Spanish ? "Hace " + Math.Max(1, (int)span.TotalMinutes) + " min" : Math.Max(1, (int)span.TotalMinutes) + " min ago";
            if (span.TotalHours < 24) return Spanish ? "Hace " + (int)span.TotalHours + " h" : (int)span.TotalHours + " h ago";
            return Ago(then, now);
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

            return order.Take(RecentCount).Select(game =>
            {
                var line = new ActivityLine
                {
                    Key = "recent" + game.Id,
                    GameId = game.Id,
                    Game = game,
                    Name = game.Name,
                    Meta = (Spanish ? "\u00daltima sesi\u00f3n: " : "Last session: ") + Ago(last[game.Id], now)
                        + " \u2022 " + MetaText.Duration(game.Playtime)
                };
                if (byGame.TryGetValue(game.Id, out var set) && set.Total > 0)
                {
                    line.Stat = set.Share + "%";
                    line.Fraction = set.Share / 100.0;
                }

                return line;
            }).ToList();
        }

        private static IReadOnlyList<ActivityLine> TopLines(ActivityHistory history, Dictionary<Guid, TrophySet> byGame)
        {
            if (history == null) return Array.Empty<ActivityLine>();
            var top = history.AllTime.Take(TopCount).ToList();
            var most = top.Count == 0 ? 0.0 : top.Max(t => (double)t.Seconds);
            return top.Select((tile, index) =>
            {
                var meta = SourceName(SourceOf(tile.Game)).ToUpper(CultureInfo.CurrentUICulture);
                if (byGame.TryGetValue(tile.GameId, out var set) && set.Total > 0)
                    meta += " \u2022 " + set.Unlocked + " / " + set.Total + " ("
                        + (set.Platinum ? "100% " + (Spanish ? "Platino" : "Platinum") : set.Share + "%") + ")";
                return new ActivityLine
                {
                    Key = "top" + tile.GameId,
                    GameId = tile.GameId,
                    Game = tile.Game,
                    Name = tile.Name,
                    Rank = "#" + (index + 1) + " ",
                    Stat = HoursText(tile.Seconds),
                    Fraction = most > 0 ? tile.Seconds / most : 0,
                    Meta = meta
                };
            }).ToList();
        }

        // The latest platinum first, then the latest trophy of each rarity: ultra rare, rare, uncommon and common.
        private static IReadOnlyList<ActivityLine> TrophyLines(IReadOnlyList<TrophySet> sets, Dictionary<Guid, ActivityGame> games, DateTime now)
        {
            var lines = new List<ActivityLine>();
            var platinum = sets.Where(s => s.Platinum)
                .Select(s => new { Set = s, Cup = s.Trophies.FirstOrDefault(t => t.Unlocked && t.Grade == TrophyGrade.Platinum) })
                .Select(x => new { x.Set, x.Cup, At = x.Cup?.UnlockedAt ?? x.Set.LastUnlock })
                .Where(x => x.At.HasValue).OrderByDescending(x => x.At.Value).FirstOrDefault();
            if (platinum != null)
                lines.Add(TrophyLine("platinum", platinum.Set, games, string.IsNullOrWhiteSpace(platinum.Cup?.Name)
                        ? Spanish ? "Platino" : "Platinum" : platinum.Cup.Name,
                    "Platinum", Spanish ? "Platino" : "Platinum", platinum.Cup?.Rarity, platinum.At.Value, now));

            AddLatest(lines, sets, games, TrophyGrade.Gold, "ultra", Spanish ? "Ultra raro" : "Ultra rare", now);
            AddLatest(lines, sets, games, TrophyGrade.Silver, "rare", Spanish ? "Raro" : "Rare", now);
            AddLatest(lines, sets, games, TrophyGrade.Bronze, "uncommon", Spanish ? "Poco com\u00fan" : "Uncommon", now);
            AddLatest(lines, sets, games, TrophyGrade.Common, "common", Spanish ? "Com\u00fan" : "Common", now);
            return lines;
        }

        private static void AddLatest(List<ActivityLine> lines, IReadOnlyList<TrophySet> sets, Dictionary<Guid, ActivityGame> games,
            TrophyGrade grade, string key, string tier, DateTime now)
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

            if (latest != null)
                lines.Add(TrophyLine(key, found, games, latest.Name, grade.ToString(), tier, latest.Rarity, latest.UnlockedAt.Value, now));
        }

        private static ActivityLine TrophyLine(string key, TrophySet set, Dictionary<Guid, ActivityGame> games, string name, string grade,
            string tier, double? rarity, DateTime at, DateTime now)
        {
            games.TryGetValue(set.GameId, out var game);
            return new ActivityLine
            {
                Key = key,
                GameId = set.GameId,
                Game = game,
                Name = name,
                Grade = grade,
                Meta = (game?.Name ?? set.Name) + " \u2022 " + tier
                    + (rarity.HasValue ? " \u2022 " + rarity.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%" : ""),
                Stat = Since(at.ToLocalTime(), now)
            };
        }

        private static IReadOnlyList<ActivityLine> CompletedLines(IReadOnlyList<TrophySet> sets, Dictionary<Guid, ActivityGame> games) =>
            sets.Where(s => s.Total > 0 && s.Unlocked >= s.Total && games.ContainsKey(s.GameId))
                .OrderByDescending(s => s.LastUnlock ?? DateTime.MinValue).Take(CompletedCount)
                .Select(s => new ActivityLine
                {
                    Key = "complete" + s.GameId,
                    GameId = s.GameId,
                    Game = games[s.GameId],
                    Name = games[s.GameId].Name,
                    Grade = "Platinum",
                    Meta = (s.LastUnlock.HasValue
                            ? (Spanish ? "Completado el " : "Completed ") + DateText(s.LastUnlock.Value.ToLocalTime()) + " \u2022 " : "")
                        + s.Unlocked + " / " + s.Total
                }).ToList();
    }
}
