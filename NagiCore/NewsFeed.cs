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
using System.Xml.Linq;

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
        public string Header => "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + AppId + "/header.jpg";
    }

    // Steam's news of the games played last: each game's news feed, or Steam's news service when the feed gives nothing.
    public sealed class NewsFeed
    {
        private const int Games = 20;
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

        // The games come most recently played first.
        public async Task<List<NewsPost>> Read(IList<NewsGame> games, bool spanish)
        {
            var chosen = new List<KeyValuePair<int, NewsGame>>();
            foreach (var game in games.Take(Games * 3))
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

            using (var gate = new SemaphoreSlim(4))
            {
                var all = await Task.WhenAll(chosen.Select(async pair =>
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        return await ForGame(pair.Key, pair.Value, spanish).ConfigureAwait(false);
                    }
                    finally
                    {
                        gate.Release();
                    }
                })).ConfigureAwait(false);
                var posts = all.SelectMany(p => p).OrderByDescending(p => p.Date).ToList();
                var recent = posts.Where(p => p.Date > DateTime.Now.AddDays(-60)).ToList();
                NagiLog.Info($"News: {posts.Count} posts from {chosen.Count} games");
                return (recent.Count >= 5 ? recent : posts).Take(Posts).ToList();
            }
        }

        private async Task<List<NewsPost>> ForGame(int app, NewsGame game, bool spanish)
        {
            var posts = new List<NewsPost>();
            try
            {
                var xml = await web.GetStringAsync("https://store.steampowered.com/feeds/news/app/" + app + "/?l=" + (spanish ? "spanish" : "english")).ConfigureAwait(false);
                posts = ParseFeed(xml);
            }
            catch (Exception error)
            {
                NagiLog.Info($"News: no feed for {game.Name} ({error.GetType().Name})");
            }

            if (posts.Count == 0)
            {
                try
                {
                    var json = await web.GetStringAsync(SteamWeb.Api + "ISteamNews/GetNewsForApp/v2/?appid=" + app + "&count=" + PerGame + "&maxlength=0&feeds=steam_community_announcements").ConfigureAwait(false);
                    posts = ParseService(json);
                }
                catch (Exception error)
                {
                    NagiLog.Info($"News: nothing for {game.Name} ({error.GetType().Name})");
                }
            }

            foreach (var post in posts)
            {
                post.AppId = app;
                post.GameId = game.Id;
                post.Game = game.Name;
            }

            return posts.Take(PerGame).ToList();
        }

        public static List<NewsPost> ParseFeed(string xml)
        {
            var posts = new List<NewsPost>();
            foreach (var item in XDocument.Parse(xml).Descendants("item"))
            {
                var title = WebUtility.HtmlDecode((string)item.Element("title") ?? "").Trim();
                var url = ((string)item.Element("link") ?? "").Trim();
                if (title.Length == 0 || !IsWeb(url)) continue;
                var body = (string)item.Element("description") ?? "";
                DateTimeOffset.TryParse((string)item.Element("pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
                posts.Add(new NewsPost
                {
                    Title = title,
                    Url = url,
                    Date = date.LocalDateTime,
                    Text = Plain(body),
                    Image = (string)item.Element("enclosure")?.Attribute("url") ?? FirstImage(body)
                });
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
