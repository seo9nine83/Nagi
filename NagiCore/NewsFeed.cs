using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nagi.Core
{
    public sealed class NewsGame
    {
        public Guid Id { get; set; }
        public Guid PluginId { get; set; }
        public string GameId { get; set; }
        public string Name { get; set; }
    }

    public sealed class NewsPost
    {
        public int AppId { get; set; }
        public Guid GameId { get; set; }
        public string Game { get; set; }
        public string Title { get; set; }
        public string Url { get; set; }
        public DateTime Date { get; set; }
        public string Text { get; set; }
        public string Image { get; set; }
        public string Body { get; set; }
        public string Header => "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + AppId + "/header.jpg";
    }

    // Steam's news of the account's games, each game's own announcements.
    public sealed class NewsFeed
    {
        private const int Games = 60;
        private const int PerGame = 4;
        private const int Posts = 40;
        private const string ClanImages = "https://clan.fastly.steamstatic.com/images";
        private readonly SteamApps apps;
        private readonly HttpClient web;

        public NewsFeed(SteamApps apps)
        {
            this.apps = apps;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            web = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("Nagi");
        }

        // The signed-in Steam account: its own games decide the news.
        public SteamConnection Account { get; set; }

        // The account couldn't be read, so the last answer should be asked for again.
        public bool Provisional { get; private set; }

        // The library games come most recently played first; without an account they stand in for it.
        public async Task<List<NewsPost>> Read(IList<NewsGame> library)
        {
            Provisional = false;
            var owned = await Owned().ConfigureAwait(false);
            var mine = new Dictionary<int, NewsGame>();
            foreach (var game in library.Where(g => g.PluginId == SteamApps.SteamLibrary))
            {
                if (int.TryParse(game.GameId, out var id) && !mine.ContainsKey(id)) mine[id] = game;
            }

            var chosen = owned != null
                ? owned.Take(Games).Select(o => new KeyValuePair<int, NewsGame>(o.Key,
                    new NewsGame { Id = mine.TryGetValue(o.Key, out var local) ? local.Id : Guid.Empty, Name = o.Value })).ToList()
                : await FromLibrary(library).ConfigureAwait(false);

            using (var gate = new SemaphoreSlim(4))
            {
                var all = await Task.WhenAll(chosen.Select(async pair =>
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        return await ForGame(pair.Key, pair.Value).ConfigureAwait(false);
                    }
                    finally
                    {
                        gate.Release();
                    }
                })).ConfigureAwait(false);
                var posts = all.SelectMany(p => p).OrderByDescending(p => p.Date).ToList();
                var recent = posts.Where(p => p.Date > DateTime.Now.AddDays(-60)).ToList();
                NagiLog.Info($"News: {posts.Count} posts from {chosen.Count} games" + (owned != null ? " of the Steam account" : " of the library (no account)"));
                return (recent.Count >= 5 ? recent : posts).Take(Posts).ToList();
            }
        }

        // The account's games, the ones played last first; null when not signed in or Steam doesn't answer.
        private async Task<List<KeyValuePair<int, string>>> Owned()
        {
            var account = Account;
            if (account == null || !account.SignedIn) return null;
            Provisional = true;
            var id = account.SteamId;
            if (id == 0) return null;
            var answer = await account.WebGetAsync(token => SteamWeb.Api + "IPlayerService/GetOwnedGames/v1/?access_token=" + Uri.EscapeDataString(token)
                + "&steamid=" + id.ToString(CultureInfo.InvariantCulture) + "&include_appinfo=true&include_played_free_games=true", "news games").ConfigureAwait(false);
            if (!answer.Answered) return null;
            var games = ParseOwned(answer.Text);
            if (games.Count == 0) return null;
            Provisional = false;
            return games;
        }

        public static List<KeyValuePair<int, string>> ParseOwned(string json)
        {
            var list = SteamWeb.At(SteamWeb.Parse(json), "response", "games") as IEnumerable;
            return (list?.Cast<object>() ?? Enumerable.Empty<object>())
                .OrderByDescending(g => SteamWeb.Number(SteamWeb.At(g, "rtime_last_played")))
                .ThenByDescending(g => SteamWeb.Number(SteamWeb.At(g, "playtime_forever")))
                .Select(g => new KeyValuePair<int, string>((int)SteamWeb.Number(SteamWeb.At(g, "appid")), SteamWeb.At(g, "name") as string))
                .Where(g => g.Key > 0 && !string.IsNullOrWhiteSpace(g.Value))
                .ToList();
        }

        private async Task<List<KeyValuePair<int, NewsGame>>> FromLibrary(IList<NewsGame> library)
        {
            var chosen = new List<KeyValuePair<int, NewsGame>>();
            foreach (var game in library.Take(Games * 2))
            {
                if (chosen.Count >= Games) break;
                int app;
                try
                {
                    app = await apps.Find(game.PluginId, game.GameId, game.Name).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    NagiLog.Info($"News: Steam search failed for {game.Name} ({error.GetType().Name})");
                    continue;
                }

                if (app > 0 && chosen.All(c => c.Key != app)) chosen.Add(new KeyValuePair<int, NewsGame>(app, game));
            }

            return chosen;
        }

        // Only the game's own announcements.
        private async Task<List<NewsPost>> ForGame(int app, NewsGame game)
        {
            var posts = new List<NewsPost>();
            try
            {
                var json = await web.GetStringAsync(SteamWeb.Api + "ISteamNews/GetNewsForApp/v2/?appid=" + app + "&count=" + PerGame + "&maxlength=0&feeds=steam_community_announcements").ConfigureAwait(false);
                posts = ParseService(json);
            }
            catch (Exception error)
            {
                NagiLog.Info($"News: nothing for {game.Name} ({error.GetType().Name})");
            }

            foreach (var post in posts)
            {
                post.AppId = app;
                post.GameId = game.Id;
                post.Game = game.Name;
            }

            return posts;
        }

        public static List<NewsPost> ParseService(string json)
        {
            var items = SteamWeb.At(SteamWeb.Parse(json), "appnews", "newsitems") as IEnumerable;
            var posts = new List<NewsPost>();
            foreach (var item in items?.Cast<object>() ?? Enumerable.Empty<object>())
            {
                var title = SteamWeb.At(item, "title") as string;
                var url = SteamWeb.At(item, "url") as string;
                if (string.IsNullOrWhiteSpace(title) || !IsWeb(url)) continue;
                var body = SteamWeb.At(item, "contents") as string ?? "";
                posts.Add(new NewsPost
                {
                    Title = title.Trim(),
                    Url = url.Replace(" ", "%20"),
                    Date = DateTimeOffset.FromUnixTimeSeconds((long)SteamWeb.Number(SteamWeb.At(item, "date"))).LocalDateTime,
                    Text = Plain(body),
                    Body = Article(body),
                    Image = FirstImage(body)
                });
            }

            return posts;
        }

        private static bool IsWeb(string url) => url != null && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase));

        private static string FirstImage(string body)
        {
            var match = Regex.Match(body.Replace("{STEAM_CLAN_IMAGE}", ClanImages),
                "(?:<img[^>]+src=\"|\\[img\\]\\s*|\\[img src=\")(https?://[^\"\\[\\s]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }

        // The whole announcement as plain paragraphs, for reading it here.
        public static string Article(string body)
        {
            var text = Regex.Replace(body ?? "", @"\[img[^\]]*\].*?\[/img\]|\{STEAM_CLAN_IMAGE\}\S*|\[previewyoutube[^\]]*\]", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, @"\[\*\]|<li[^>]*>", "\n\u2022 ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\[/(p|h[1-6]|list|olist)\]|</(p|h[1-6]|div|ul|ol)>|<br\s*/?>", "\n\n", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<[^>]+>|\[/?[a-z0-9]+(?:[= ][^\]]*)?\]|\[/\*\]", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(WebUtility.HtmlDecode(text), @"https?://\S+", " ");
            text = Regex.Replace(text.Replace("\r", ""), @"[^\S\n]+", " ");
            text = Regex.Replace(text, @" ?\n ?", "\n");
            text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
            return text.Length > 12000 ? text.Substring(0, 12000) + "\u2026" : text;
        }

        public static string Plain(string body)
        {
            var text = Regex.Replace(body ?? "", @"\[img[^\]]*\].*?\[/img\]|\{STEAM_CLAN_IMAGE\}\S*|\[previewyoutube[^\]]*\]", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, @"<[^>]+>|\[/?[a-z0-9*]+(?:[= ][^\]]*)?\]", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(WebUtility.HtmlDecode(text), @"https?://\S+", " ");
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 600 ? text.Substring(0, 600) + "\u2026" : text;
        }
    }
}
