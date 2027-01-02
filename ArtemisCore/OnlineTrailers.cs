using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    // A video for a game with no local one: the YouTube link among the game's own Links; else, for a retro or emulated
    // game, gameplay from YouTube; else Steam's trailer when its search knows the name, otherwise YouTube's.
    public sealed class OnlineTrailer
    {
        // An https Steam stream, or "youtube:id,id,id" (tried in order).
        public string Url { get; set; }
        public string Thumbnail { get; set; }
    }

    // The Steam app a library game is, by its own id or by its exact name.
    public sealed class SteamApps
    {
        internal static readonly Guid SteamLibrary = Guid.Parse("cb91dfc9-b977-43bf-8e70-55f46e410fab");
        private readonly StoreClient client;
        private readonly Dictionary<string, int> known = new Dictionary<string, int>();

        public SteamApps(StoreClient client) => this.client = client;

        public static string Normalize(string name)
        {
            var text = (name ?? "").Replace("&", " and ").Replace("\u2122", "").Replace("\u00ae", "").Replace("\u00a9", "").Normalize(NormalizationForm.FormD);
            var plain = new StringBuilder();
            foreach (var c in text.ToLowerInvariant())
            {
                var kind = CharUnicodeInfo.GetUnicodeCategory(c);
                if (kind == UnicodeCategory.NonSpacingMark || c == '\'' || c == '\u2019') continue;
                plain.Append(char.IsLetterOrDigit(c) ? c : ' ');
            }

            var result = Regex.Replace(plain.ToString(), @"\s+", " ").Trim();
            return Regex.Replace(result, @" (game of the year|goty|definitive|standard|complete) edition$", "").Trim();
        }

        // 0 when Steam has no game with that name; throws when Steam can't be asked.
        public async Task<int> Find(Guid pluginId, string gameId, string name)
        {
            if (pluginId == SteamLibrary && int.TryParse(gameId, out var own) && own > 0) return own;
            var wanted = Normalize(name);
            if (wanted.Length == 0) return 0;
            lock (known)
            {
                if (known.TryGetValue(wanted, out var cached)) return cached;
            }

            var found = await client.Search("term=" + Uri.EscapeDataString(name), 0, "US", "name " + name).ConfigureAwait(false);
            if (found == null) throw new IOException("Steam's search gave no answer");
            var app = found.Games.FirstOrDefault(g => Normalize(g.Name) == wanted)?.AppId ?? 0;
            lock (known) known[wanted] = app;
            return app;
        }
    }

    public sealed class OnlineTrailers
    {
        private static readonly Regex Video = new Regex("^\"videoId\":\"([A-Za-z0-9_-]{11})\".{0,3000}?\"title\":\\{\"runs\":\\[\\{\"text\":\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline);
        private static readonly Regex Length = new Regex("\"lengthText\":\\{.{0,300}?\"simpleText\":\"([0-9:]+)\"", RegexOptions.Singleline);
        private static readonly Regex Linked = new Regex(@"^https?://(?:(?:www\.|m\.)?youtube\.com/(?:watch\?(?:[^#]*&)?v=|shorts/|embed/)|youtu\.be/)([A-Za-z0-9_-]{11})(?![A-Za-z0-9_-])", RegexOptions.IgnoreCase);
        // Not the game being played, unless its own name says one of these.
        private static readonly string[] Unwanted = { "review", "resena", "reaction", "hack", "mod", "remake", "remaster", "remastered", "soundtrack", "ost", "music", "top", "unboxing" };
        private static readonly HashSet<string> Roman = new HashSet<string> { "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x", "xi", "xii", "xiii", "xiv", "xv" };

        private readonly SteamApps apps;
        private readonly StoreClient client;
        private readonly string file;
        private readonly Dictionary<Guid, OnlineTrailer> found = new Dictionary<Guid, OnlineTrailer>();
        private readonly Dictionary<Guid, Task<OnlineTrailer>> running = new Dictionary<Guid, Task<OnlineTrailer>>();
        private readonly HttpClient web;

        public OnlineTrailers(SteamApps apps, StoreClient client, string file)
        {
            this.apps = apps;
            this.client = client;
            this.file = file;
            web = new HttpClient(new HttpClientHandler { UseCookies = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            web.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/128.0 Safari/537.36");
            web.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en");
            // Answers YouTube's cookie question, which would otherwise replace the results in some countries.
            web.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", "SOCS=CAI");
            Read();
        }

        public OnlineTrailer Cached(Game game)
        {
            var linked = FromLinks(game);
            if (linked != null) return linked;
            lock (found) return found.TryGetValue(game.Id, out var trailer) ? trailer : null;
        }

        private static OnlineTrailer FromLinks(Game game)
        {
            var ids = game.Links?.Select(link => Linked.Match(link?.Url ?? "")).Where(m => m.Success)
                .Select(m => m.Groups[1].Value).Distinct().Take(3).ToList();
            return ids == null || ids.Count == 0 ? null : FromIds(ids);
        }

        private static OnlineTrailer FromIds(List<string> ids) => new OnlineTrailer
        {
            Url = "youtube:" + string.Join(",", ids),
            Thumbnail = "https://i.ytimg.com/vi/" + ids[0] + "/hqdefault.jpg"
        };

        // Emulated games and consoles, whose namesake on Steam is usually another version.
        public static bool IsRetro(Game game)
        {
            if (game.PluginId == SteamApps.SteamLibrary) return false;
            if (game.Roms?.Count > 0) return true;
            var platform = game.Platforms?.FirstOrDefault()?.Name;
            if (platform == null) return false;
            return platform.IndexOf("DOS", StringComparison.OrdinalIgnoreCase) >= 0
                || !new[] { "PC", "Windows", "Mac", "Linux" }.Any(pc => platform.IndexOf(pc, StringComparison.OrdinalIgnoreCase) >= 0
                    && platform.IndexOf("PC Engine", StringComparison.OrdinalIgnoreCase) < 0 && platform.IndexOf("PC-", StringComparison.OrdinalIgnoreCase) < 0);
        }

        // Null when there is none. Misses are remembered until Playnite closes.
        public Task<OnlineTrailer> Find(Game game)
        {
            var id = game.Id;
            var name = game.Name;
            var plugin = game.PluginId;
            var gameId = game.GameId;
            var platform = game.Platforms?.FirstOrDefault()?.Name;
            var linked = FromLinks(game);
            if (linked != null) return Task.FromResult(linked);
            var retro = IsRetro(game);
            lock (found)
            {
                if (found.TryGetValue(id, out var done)) return Task.FromResult(done);
                if (running.TryGetValue(id, out var busy)) return busy;
                var task = Task.Run(() => Look(id, name, plugin, gameId, platform, retro));
                running[id] = task;
                return task;
            }
        }

        private async Task<OnlineTrailer> Look(Guid id, string name, Guid plugin, string gameId, string platform, bool retro)
        {
            OnlineTrailer trailer = null;
            var sure = true;
            try
            {
                try
                {
                    var app = retro ? 0 : await apps.Find(plugin, gameId, name).ConfigureAwait(false);
                    if (app > 0)
                    {
                        var details = await client.Details(app, "US").ConfigureAwait(false);
                        if (details == null) sure = false;
                        else if (details.Trailer != null) trailer = new OnlineTrailer { Url = details.Trailer.AbsoluteUri, Thumbnail = details.TrailerThumbnail?.AbsoluteUri };
                    }
                }
                catch (Exception error)
                {
                    sure = false;
                    ArtemisLog.Info($"Trailer: Steam search failed for {name} ({error.GetType().Name})");
                }

                if (trailer == null) trailer = await YouTube(name, platform, retro).ConfigureAwait(false);
                ArtemisLog.Info($"Trailer: {name}: {trailer?.Url ?? "none online"}");
            }
            catch (Exception error)
            {
                sure = false;
                ArtemisLog.Info($"Trailer: no online trailer for {name} ({error.GetType().Name}: {error.Message})");
            }

            lock (found)
            {
                running.Remove(id);
                if (trailer != null || sure) found[id] = trailer;
                if (trailer != null && sure) Write();
            }

            return trailer;
        }

        private async Task<OnlineTrailer> YouTube(string name, string platform, bool gameplay)
        {
            var console = platform != null && platform.IndexOf("PC", StringComparison.OrdinalIgnoreCase) < 0 ? " " + platform : "";
            var query = Clean(name) + console + (gameplay ? " gameplay" : " trailer");
            var html = await web.GetStringAsync("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query)).ConfigureAwait(false);
            var ids = Pick(html, name, gameplay);
            return ids.Count == 0 ? null : FromIds(ids);
        }

        // Without the region and version tags rom names carry.
        private static string Clean(string name) => Regex.Replace(name ?? "", @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();

        // Up to three videos whose title carries the whole game name and isn't its sequel, a review or the like. For
        // gameplay, three minutes or more, the ones that call themselves gameplay first.
        public static List<string> Pick(string html, string name, bool gameplay = false)
        {
            var words = SteamApps.Normalize(Clean(name)).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return new List<string>();
            var unwanted = Unwanted.Concat(gameplay ? new[] { "trailer" } : new string[0]).Except(words).ToList();
            var found = new List<Tuple<string, bool>>();
            foreach (var renderer in (html ?? "").Split(new[] { "\"videoRenderer\":{" }, StringSplitOptions.None).Skip(1))
            {
                var match = Video.Match(renderer);
                if (!match.Success) continue;
                var title = SteamApps.Normalize(Regex.Unescape(match.Groups[2].Value)).Split(' ');
                if (!words.All(title.Contains) || unwanted.Any(title.Contains) || IsSequel(title, words)) continue;
                var length = Length.Match(renderer);
                if (gameplay && length.Success && Seconds(length.Groups[1].Value) < 180) continue;
                var id = match.Groups[1].Value;
                if (found.All(f => f.Item1 != id))
                    found.Add(Tuple.Create(id, title.Contains("gameplay") || title.Contains("longplay") || title.Contains("playthrough")));
            }

            return (gameplay ? found.OrderByDescending(f => f.Item2) : found.AsEnumerable()).Take(3).Select(f => f.Item1).ToList();
        }

        // "Art of Fighting 2" is not "Art of Fighting": a number right after the name that the name doesn't have.
        private static bool IsSequel(string[] title, string[] words)
        {
            var next = Array.LastIndexOf(title, words[words.Length - 1]) + 1;
            if (next <= 0 || next >= title.Length || words.Contains(title[next])) return false;
            return Roman.Contains(title[next]) || int.TryParse(title[next], out var number) && number >= 2 && number <= 30;
        }

        private static int Seconds(string length) =>
            length.Split(':').Aggregate(0, (sum, part) => sum * 60 + (int.TryParse(part, out var value) ? value : 0));

        private void Read()
        {
            try
            {
                if (!File.Exists(file)) return;
                foreach (var parts in File.ReadAllLines(file).Select(line => line.Split('\t')))
                {
                    if (parts.Length == 3 && Guid.TryParse(parts[0], out var id))
                        found[id] = new OnlineTrailer { Url = parts[1], Thumbnail = parts[2].Length == 0 ? null : parts[2] };
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
            }
        }

        private void Write()
        {
            try
            {
                File.WriteAllLines(file, found.Where(f => f.Value != null).Select(f => f.Key + "\t" + f.Value.Url + "\t" + f.Value.Thumbnail));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
            }
        }
    }
}
