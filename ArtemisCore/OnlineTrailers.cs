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
    // A trailer for a game with no local video: Steam's when its search knows the name, otherwise YouTube's.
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
        private static readonly Regex Video = new Regex("\"videoRenderer\":\\{\"videoId\":\"([A-Za-z0-9_-]{11})\".{0,3000}?\"title\":\\{\"runs\":\\[\\{\"text\":\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline);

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

        public OnlineTrailer Cached(Guid id)
        {
            lock (found) return found.TryGetValue(id, out var trailer) ? trailer : null;
        }

        // Null when there is none. Misses are remembered until Playnite closes.
        public Task<OnlineTrailer> Find(Game game)
        {
            var id = game.Id;
            var name = game.Name;
            var plugin = game.PluginId;
            var gameId = game.GameId;
            var platform = game.Platforms?.FirstOrDefault()?.Name;
            lock (found)
            {
                if (found.TryGetValue(id, out var done)) return Task.FromResult(done);
                if (running.TryGetValue(id, out var busy)) return busy;
                var task = Task.Run(() => Look(id, name, plugin, gameId, platform));
                running[id] = task;
                return task;
            }
        }

        private async Task<OnlineTrailer> Look(Guid id, string name, Guid plugin, string gameId, string platform)
        {
            OnlineTrailer trailer = null;
            var sure = true;
            try
            {
                try
                {
                    var app = await apps.Find(plugin, gameId, name).ConfigureAwait(false);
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

                if (trailer == null) trailer = await YouTube(name, platform).ConfigureAwait(false);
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

        private async Task<OnlineTrailer> YouTube(string name, string platform)
        {
            var console = platform != null && platform.IndexOf("PC", StringComparison.OrdinalIgnoreCase) < 0 ? " " + platform : "";
            var html = await web.GetStringAsync("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(name + console + " trailer")).ConfigureAwait(false);
            var ids = Pick(html, name);
            return ids.Count == 0 ? null : new OnlineTrailer
            {
                Url = "youtube:" + string.Join(",", ids),
                Thumbnail = "https://i.ytimg.com/vi/" + ids[0] + "/hqdefault.jpg"
            };
        }

        // The first videos whose title carries the whole game name, so an unrelated result is never shown.
        public static List<string> Pick(string html, string name)
        {
            var words = SteamApps.Normalize(name).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var ids = new List<string>();
            if (words.Length == 0) return ids;
            foreach (Match match in Video.Matches(html ?? ""))
            {
                var title = " " + SteamApps.Normalize(Regex.Unescape(match.Groups[2].Value)) + " ";
                if (!words.All(word => title.Contains(" " + word + " ")) || ids.Contains(match.Groups[1].Value)) continue;
                ids.Add(match.Groups[1].Value);
                if (ids.Count == 3) break;
            }

            return ids;
        }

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
