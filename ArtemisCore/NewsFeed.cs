using System;
using System.Web.Script.Serialization;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Artemis.Core
{
    public sealed class NewsGame
    {
        public Guid Id { get; set; }
        public Guid PluginId { get; set; }
        public string GameId { get; set; }
        public string Name { get; set; }
        public bool Installed { get; set; }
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
        public string Hero { get; set; }
        public string Art { get; set; }
        public string Body { get; set; }
        public string Raw { get; set; }
        public string Header => "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + AppId + "/header.jpg";
    }

    // One piece of an announcement: a paragraph, or one of its pictures.
    public sealed class NewsBlock : Observable
    {
        private System.Windows.Media.ImageSource picture;

        public string Text { get; set; }
        public string Image { get; set; }
        // A video of the note: its address for the player; Image is its poster.
        public string Video { get; set; }
        public System.Windows.Input.ICommand Play { get; set; }
        public System.Windows.Media.ImageSource Picture { get => picture; set => Set(ref picture, value); }
        // A table of the announcement, instead of a paragraph or a picture.
        public List<NewsTableRow> Rows { get; set; }
    }

    public sealed class NewsTableRow
    {
        public List<NewsCell> Cells { get; set; }
    }

    public sealed class NewsCell
    {
        public bool Head { get; set; }
        public List<NewsBlock> Blocks { get; set; }
    }

    // Steam's event behind one announcement: the banner over its pop-up, its cover, and its text.
    public sealed class NewsPage
    {
        public DateTime Date { get; set; }
        public string Title { get; set; }
        public string Headline { get; set; }
        public string Banner { get; set; }
        public string Capsule { get; set; }
        public string Body { get; set; }
        public int Type { get; set; }
    }

    // The last news read, kept so the section opens full on the next start while the new ones are fetched.
    public sealed class NewsCacheFile
    {
        public string Owner { get; set; }
        public List<NewsPost> Posts { get; set; } = new List<NewsPost>();
    }

    public sealed class NewsCache
    {
        private readonly string path;

        public NewsCache(string folder) => path = Path.Combine(folder, "news.json");

        // Another account's news is not shown: the file remembers whose it is.
        public List<NewsPost> Read(string owner)
        {
            try
            {
                if (!File.Exists(path)) return new List<NewsPost>();
                var file = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<NewsCacheFile>(File.ReadAllText(path));
                var posts = file?.Owner == owner && file.Posts != null ? file.Posts : new List<NewsPost>();
                foreach (var post in posts) post.Date = post.Date.ToLocalTime();
                return posts;
            }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is InvalidOperationException || error is UnauthorizedAccessException)
            {
                ArtemisLog.Info($"News: kept news unreadable ({error.GetType().Name})");
                return new List<NewsPost>();
            }
        }

        public void Keep(string owner, List<NewsPost> posts)
        {
            try
            {
                File.WriteAllText(path, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new NewsCacheFile { Owner = owner, Posts = posts }));
            }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is InvalidOperationException || error is UnauthorizedAccessException)
            {
                ArtemisLog.Info($"News: news not kept ({error.GetType().Name})");
            }
        }
    }

    // Steam's news of the account's games, each game's own announcements.
    public sealed class NewsFeed
    {
        private const int Games = 600;
        private const int FirstGames = 60;
        private const int OtherStores = 120;
        private const int PerGame = 5;
        private const int PerGameShown = 3;
        private const int Posts = 100;
        private const int Days = 60;
        private const int ActiveDays = 90;
        private const int ActiveMinutes = 60;
        private const int FewGames = 15;
        // Steam's event type of a small update: patch notes and hotfixes.
        private const int SmallUpdate = 12;
        private HashSet<int> active = new HashSet<int>();
        private const string ClanImages = "https://clan.fastly.steamstatic.com/images";
        private readonly SteamApps apps;
        private readonly HttpClient web;

        public NewsFeed(SteamApps apps)
        {
            this.apps = apps;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            web = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("Artemis");
        }

        // The signed-in Steam account: its own games decide the news.
        public SteamConnection Account { get; set; }

        // The account couldn't be read, so the last answer should be asked for again.
        public bool Provisional { get; private set; }

        internal string Owner => Account != null && Account.SignedIn ? Account.SteamId.ToString(CultureInfo.InvariantCulture) : "";

        // The games at hand, those played lately and the followed ones; the games installed are read first
        // and handed over early, the rest follows. The library comes most recently played first.
        public async Task<List<NewsPost>> Read(IList<NewsGame> library, Action<List<NewsPost>> early = null)
        {
            Provisional = false;
            var owned = await Owned().ConfigureAwait(false);
            var mine = new Dictionary<int, NewsGame>();
            foreach (var game in library.Where(g => g.PluginId == SteamApps.SteamLibrary))
            {
                if (int.TryParse(game.GameId, out var id) && !mine.ContainsKey(id)) mine[id] = game;
            }

            var chosen = new Dictionary<int, NewsGame>();
            var order = new List<int>();
            void Add(int app, NewsGame game)
            {
                if (app <= 0 || chosen.ContainsKey(app) || chosen.Count >= Games) return;
                chosen[app] = game;
                order.Add(app);
            }

            NewsGame Named(int app, string name) =>
                mine.TryGetValue(app, out var local) ? local : new NewsGame { Id = Guid.Empty, Name = name };

            foreach (var pair in mine.Where(m => m.Value.Installed)) Add(pair.Key, pair.Value);
            foreach (var game in owned?.Where(g => active.Contains(g.Key)) ?? Enumerable.Empty<KeyValuePair<int, string>>()) Add(game.Key, Named(game.Key, game.Value));
            foreach (var pair in await FromLibrary(library.Where(g => g.Installed && g.PluginId != SteamApps.SteamLibrary).Take(OtherStores)).ConfigureAwait(false))
                Add(pair.Key, pair.Value);
            // Someone who has played little lately still gets the games played last.
            foreach (var game in owned ?? Enumerable.Empty<KeyValuePair<int, string>>())
            {
                if (chosen.Count >= FewGames) break;
                Add(game.Key, Named(game.Key, game.Value));
            }

            foreach (var app in await Interests().ConfigureAwait(false)) Add(app, Named(app, null));
            if (owned == null)
            {
                foreach (var pair in mine) Add(pair.Key, pair.Value);
                foreach (var pair in await FromLibrary(library.Where(g => g.PluginId != SteamApps.SteamLibrary).Take(OtherStores)).ConfigureAwait(false))
                    Add(pair.Key, pair.Value);
            }

            var all = new List<NewsPost>();
            using (var gate = new SemaphoreSlim(8))
            {
                Func<IEnumerable<int>, Task> fetch = async apps_ =>
                {
                    var found = await Task.WhenAll(apps_.Select(async app =>
                    {
                        await gate.WaitAsync().ConfigureAwait(false);
                        try
                        {
                            return await ForGame(app, chosen[app]).ConfigureAwait(false);
                        }
                        finally
                        {
                            gate.Release();
                        }
                    })).ConfigureAwait(false);
                    all.AddRange(found.SelectMany(p => p));
                };

                await fetch(order.Take(FirstGames)).ConfigureAwait(false);
                if (early != null && order.Count > FirstGames && all.Count > 0) early(await Finish(all).ConfigureAwait(false));
                await fetch(order.Skip(FirstGames)).ConfigureAwait(false);
            }

            var posts = await Finish(all).ConfigureAwait(false);
            ArtemisLog.Info($"News: {posts.Count} posts from {chosen.Count} games" + (owned != null ? " with the Steam account" : " of the library (no account)"));
            return posts;
        }

        private async Task<List<NewsPost>> Finish(List<NewsPost> all)
        {
            var posts = all.OrderByDescending(p => p.Date).ToList();
            var recent = posts.Where(p => p.Date > DateTime.Now.AddDays(-Days)).ToList();
            var candidates = (recent.Count >= 20 ? recent : posts).Take(Posts * 2).ToList();

            // Small updates are left out, as Steam does; a post whose event isn't found stays.
            var small = new HashSet<NewsPost>();
            using (var gate = new SemaphoreSlim(6))
            {
                await Task.WhenAll(candidates.Select(async post =>
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if ((await Page(post).ConfigureAwait(false))?.Type == SmallUpdate)
                        {
                            lock (small) small.Add(post);
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                })).ConfigureAwait(false);
            }

            var kept = Balance(candidates.Where(p => !small.Contains(p)), PerGameShown, Posts);
            ArtemisLog.Info($"News: {small.Count} small updates left out, {kept.Count} posts kept");
            await AddArt(kept).ConfigureAwait(false);
            return kept;
        }

        // The newest first, no game taking more than its share.
        public static List<NewsPost> Balance(IEnumerable<NewsPost> posts, int perGame, int most) =>
            posts.GroupBy(p => p.AppId).SelectMany(g => g.OrderByDescending(p => p.Date).Take(perGame))
                .OrderByDescending(p => p.Date).Take(most).ToList();

        // The store's own addresses of each game's art (newer games don't keep it under the old names), and missing names.
        private async Task AddArt(List<NewsPost> posts)
        {
            var ids = posts.Select(p => p.AppId).Distinct().ToList();
            for (var at = 0; at < ids.Count; at += 50)
            {
                var input = "{\"ids\":[" + string.Join(",", ids.Skip(at).Take(50).Select(id => "{\"appid\":" + id + "}"))
                    + "],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
                try
                {
                    var json = await web.GetStringAsync(SteamWeb.Api + "IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input)).ConfigureAwait(false);
                    var items = StoreItems.Parse(json).GroupBy(g => g.AppId).ToDictionary(g => g.Key, g => g.First());
                    foreach (var post in posts)
                    {
                        if (!items.TryGetValue(post.AppId, out var item)) continue;
                        post.Hero = item.Hero;
                        post.Art = item.Header;
                        if (string.IsNullOrEmpty(post.Game)) post.Game = item.Name;
                    }
                }
                catch (Exception error)
                {
                    ArtemisLog.Info($"News: no store art ({error.GetType().Name})");
                }
            }
        }

        // The wishlist and the followed games: Steam's own news page shows them too.
        // The followed games; those on the wishlist are left out.
        private async Task<List<int>> Interests()
        {
            var ids = new List<int>();
            var account = Account;
            if (account == null || !account.SignedIn || account.SteamId == 0) return ids;
            var steamId = account.SteamId.ToString(CultureInfo.InvariantCulture);
            var wished = await account.WebGetAsync(token => SteamWeb.Api + "IWishlistService/GetWishlist/v1/?access_token=" + Uri.EscapeDataString(token)
                + "&steamid=" + steamId, "news wishlist").ConfigureAwait(false);
            var left = new HashSet<int>();
            if (wished.Answered && SteamWeb.At(SteamWeb.Parse(wished.Text), "response", "items") is IEnumerable items)
                left.UnionWith(items.Cast<object>().Select(i => (int)SteamWeb.Number(SteamWeb.At(i, "appid"))));
            var followed = await account.WebGetAsync(token => SteamWeb.Api + "IStoreService/GetGamesFollowed/v1/?access_token=" + Uri.EscapeDataString(token)
                + "&steamid=" + steamId, "news followed").ConfigureAwait(false);
            if (followed.Answered && SteamWeb.At(SteamWeb.Parse(followed.Text), "response", "appids") is IEnumerable appids)
                ids.AddRange(appids.Cast<object>().Select(i => (int)SteamWeb.Number(i)).Where(i => !left.Contains(i)));
            return ids;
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
            active = ActiveGames(answer.Text, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (games.Count == 0) return null;
            Provisional = false;
            return games;
        }

        // Played for at least an hour in all, and some of it in the last three months.
        public static HashSet<int> ActiveGames(string json, long now)
        {
            var list = SteamWeb.At(SteamWeb.Parse(json), "response", "games") as IEnumerable;
            return new HashSet<int>((list?.Cast<object>() ?? Enumerable.Empty<object>())
                .Where(g => SteamWeb.Number(SteamWeb.At(g, "playtime_forever")) >= ActiveMinutes
                    && SteamWeb.Number(SteamWeb.At(g, "rtime_last_played")) >= now - ActiveDays * 86400L)
                .Select(g => (int)SteamWeb.Number(SteamWeb.At(g, "appid"))));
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

        // Games of other stores, matched to Steam by name.
        private async Task<List<KeyValuePair<int, NewsGame>>> FromLibrary(IEnumerable<NewsGame> library)
        {
            var chosen = new List<KeyValuePair<int, NewsGame>>();
            foreach (var game in library)
            {
                int app;
                try
                {
                    app = await apps.Find(game.PluginId, game.GameId, game.Name).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    ArtemisLog.Info($"News: Steam search failed for {game.Name} ({error.GetType().Name})");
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
                ArtemisLog.Info($"News: nothing for {game.Name} ({error.GetType().Name})");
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
                    Raw = body,
                    Image = FirstImage(body)
                });
            }

            return posts;
        }

        private static bool IsWeb(string url) => url != null && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase));

        private static string FirstImage(string body)
        {
            var match = Regex.Match(body.Replace("{STEAM_CLAN_IMAGE}", ClanImages).Replace("{STEAM_CLAN_LOC_IMAGE}", ClanImages),
                "(?:<img[^>]+src=\"|\\[img\\]\\s*|\\[img src=\")(https?://[^\"\\[\\s]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }

        // The whole announcement as plain paragraphs, for reading it here.
        public static string Article(string body)
        {
            var text = Regex.Replace(body ?? "", @"\[img[^\]]*\].*?\[/img\]|\{STEAM_CLAN(?:_LOC)?_IMAGE\}\S*|\[previewyoutube[^\]]*\]", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, @"\[\*\]|<li[^>]*>", "\n\u2022 ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\[/(p|h[1-6]|list|olist)\]|</(p|h[1-6]|div|ul|ol)>|<br\s*/?>", "\n\n", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<[^>]+>|\[/?[a-z0-9]+(?:[= ][^\]]*)?\]|\[/\*\]", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(WebUtility.HtmlDecode(text), @"https?://\S+", " ");
            text = Regex.Replace(text.Replace("\r", ""), @"[^\S\n]+", " ");
            text = Regex.Replace(text, @" ?\n ?", "\n");
            text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
            return text.Length > 12000 ? text.Substring(0, 12000) + "\u2026" : text;
        }

        private const int Pictures = 30;
        private readonly Dictionary<int, Task<List<NewsPage>>> pages = new Dictionary<int, Task<List<NewsPage>>>();

        // The announcement's event, asked for once per game; null when Steam doesn't list it.
        public async Task<NewsPage> Page(NewsPost post)
        {
            Task<List<NewsPage>> asked;
            lock (pages)
            {
                if (!pages.TryGetValue(post.AppId, out asked) || asked.IsFaulted) pages[post.AppId] = asked = Pages(post.AppId);
            }

            List<NewsPage> list;
            try
            {
                list = await asked.ConfigureAwait(false);
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"News: no events for {post.AppId} ({error.GetType().Name})");
                return null;
            }

            var title = (post.Title ?? "").Trim();
            Func<string, bool> same = name => string.Equals(name, title, StringComparison.OrdinalIgnoreCase);
            var page = list.FirstOrDefault(p => same(p.Title) || same(p.Headline))
                ?? list.FirstOrDefault(p => Math.Abs((p.Date - post.Date).TotalMinutes) < 2);
            if (page == null) ArtemisLog.Info($"News: no event for \"{title}\" of {post.AppId} among {list.Count}");
            return page;
        }

        private async Task<List<NewsPage>> Pages(int app)
        {
            var json = await web.GetStringAsync("https://store.steampowered.com/events/ajaxgetpartnereventspageable/?clan_accountid=0&appid="
                + app + "&offset=0&count=20&l=english").ConfigureAwait(false);
            return ParseEvents(json, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es");
        }

        public static List<NewsPage> ParseEvents(string json, bool spanish)
        {
            var events = SteamWeb.At(SteamWeb.Parse(json), "events") as IEnumerable;
            var list = new List<NewsPage>();
            foreach (var item in events?.Cast<object>() ?? Enumerable.Empty<object>())
            {
                var note = SteamWeb.At(item, "announcement_body");
                var clan = SteamWeb.Number(SteamWeb.At(note, "clanid"));
                var data = SteamWeb.At(item, "jsondata") is string extra && extra.Length > 0 ? SteamWeb.Parse(extra) : null;
                // One entry per Steam language: Spanish (Spain, then Latin America), then English.
                Func<string, string> image = key =>
                {
                    var names = (SteamWeb.At(data, key) as IEnumerable)?.Cast<object>().Select(n => n as string).ToList();
                    if (clan == 0 || names == null) return null;
                    var order = spanish ? new[] { 5, 28, 0 } : new[] { 0 };
                    var file = order.Where(i => i < names.Count).Select(i => names[i]).FirstOrDefault(n => !string.IsNullOrEmpty(n))
                        ?? names.FirstOrDefault(n => !string.IsNullOrEmpty(n));
                    return file == null ? null : ClanImages + "/" + clan.ToString(CultureInfo.InvariantCulture) + "/" + file;
                };
                list.Add(new NewsPage
                {
                    Title = (SteamWeb.At(item, "event_name") as string ?? "").Trim(),
                    Headline = (SteamWeb.At(note, "headline") as string ?? "").Trim(),
                    Date = DateTimeOffset.FromUnixTimeSeconds(SteamWeb.Number(SteamWeb.At(note, "posttime"))).LocalDateTime,
                    Banner = image("localized_title_image"),
                    Capsule = image("localized_capsule_image"),
                    Body = SteamWeb.At(note, "body") as string,
                    Type = (int)SteamWeb.Number(SteamWeb.At(item, "event_type"))
                });
            }

            return list;
        }

        // The announcement in order: paragraphs, pictures and tables.
        public static List<NewsBlock> Blocks(string body)
        {
            var source = (body ?? "").Replace("{STEAM_CLAN_IMAGE}", ClanImages).Replace("{STEAM_CLAN_LOC_IMAGE}", ClanImages);
            var options = RegexOptions.IgnoreCase | RegexOptions.Singleline;
            var blocks = new List<NewsBlock>();
            var at = 0;
            var pictures = 0;
            foreach (Match table in Regex.Matches(source, @"\[table[^\]]*\](?<in>.*?)\[/table\]|<table[^>]*>(?<in>.*?)</table>", options))
            {
                Pieces(source.Substring(at, table.Index - at), blocks, ref pictures);
                var rows = new List<NewsTableRow>();
                foreach (Match row in Regex.Matches(table.Groups["in"].Value, @"\[tr[^\]]*\](?<in>.*?)\[/tr\]|<tr[^>]*>(?<in>.*?)</tr>", options))
                {
                    var cells = new List<NewsCell>();
                    foreach (Match cell in Regex.Matches(row.Groups["in"].Value, @"\[t(?<kind>[dh])[^\]]*\](?<in>.*?)\[/t[dh]\]|<t(?<kind>[dh])(?:\s[^>]*)?>(?<in>.*?)</t[dh]>", options))
                    {
                        var inside = new List<NewsBlock>();
                        Pieces(cell.Groups["in"].Value, inside, ref pictures);
                        cells.Add(new NewsCell { Head = string.Equals(cell.Groups["kind"].Value, "h", StringComparison.OrdinalIgnoreCase), Blocks = inside });
                    }

                    if (cells.Count > 0) rows.Add(new NewsTableRow { Cells = cells });
                }

                if (rows.Count > 0) blocks.Add(new NewsBlock { Rows = rows });
                at = table.Index + table.Length;
            }

            Pieces(source.Substring(at), blocks, ref pictures);
            return blocks;
        }

        // Every picture of the announcement, those inside tables too.
        public static IEnumerable<NewsBlock> PicturesOf(IEnumerable<NewsBlock> blocks)
        {
            foreach (var block in blocks)
            {
                if (block.Image != null) yield return block;
                if (block.Rows == null) continue;
                foreach (var inside in PicturesOf(block.Rows.SelectMany(r => r.Cells).SelectMany(c => c.Blocks))) yield return inside;
            }
        }

        private static void Pieces(string source, List<NewsBlock> blocks, ref int pictures)
        {
            var picture = new Regex("\\[img\\]\\s*(?<url>[^\\[\\]]+?)\\s*\\[/img\\]|\\[img\\s+src=\"(?<url>[^\"]+)\"[^\\]]*\\](?:\\s*\\[/img\\])?|<img[^>]+?src=\"(?<url>[^\"]+)\"[^>]*>", RegexOptions.IgnoreCase);
            var at = 0;
            var videos = new Regex(@"\[previewyoutube=""?(?<yt>[\w-]+)[^\]]*\](?:\s*\[/previewyoutube\])?|\[video(?<attr>\s[^\]]*)\](?:.*?\[/video\])?",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var video = videos.Match(source);
            if (video.Success)
            {
                Pieces(source.Substring(0, video.Index), blocks, ref pictures);
                var id = video.Groups["yt"].Value;
                string Attribute(string name)
                {
                    var value = Regex.Match(video.Groups["attr"].Value, name + "=\"?(?<v>[^\"\\s\\]]+)", RegexOptions.IgnoreCase).Groups["v"].Value;
                    return IsWeb(value) ? value : null;
                }

                var address = id.Length > 0 ? "youtube:" + id : Attribute("mp4") ?? Attribute("webm");
                if (address != null)
                    blocks.Add(new NewsBlock { Video = address, Image = id.Length > 0 ? "https://i.ytimg.com/vi/" + id + "/hqdefault.jpg" : Attribute("poster") });
                Pieces(source.Substring(video.Index + video.Length), blocks, ref pictures);
                return;
            }

            void Words(string part)
            {
                var text = Article(part);
                if (text.Length > 0) blocks.Add(new NewsBlock { Text = text });
            }

            foreach (Match match in picture.Matches(source))
            {
                var url = match.Groups["url"].Value.Trim().Replace(" ", "%20");
                if (!IsWeb(url) || url.IndexOf("youtube_16x9_placeholder", StringComparison.OrdinalIgnoreCase) >= 0 || pictures >= Pictures) continue;
                Words(source.Substring(at, match.Index - at));
                blocks.Add(new NewsBlock { Image = url });
                pictures++;
                at = match.Index + match.Length;
            }

            Words(source.Substring(at));
        }

        public static string Plain(string body)
        {
            var text = Regex.Replace(body ?? "", @"\[img[^\]]*\].*?\[/img\]|\{STEAM_CLAN(?:_LOC)?_IMAGE\}\S*|\[previewyoutube[^\]]*\]", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, @"<[^>]+>|\[/?[a-z0-9*]+(?:[= ][^\]]*)?\]", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(WebUtility.HtmlDecode(text), @"https?://\S+", " ");
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 600 ? text.Substring(0, 600) + "\u2026" : text;
        }
    }
}
