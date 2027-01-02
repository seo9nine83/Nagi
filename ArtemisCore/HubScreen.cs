using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    public sealed class HubRow
    {
        public string Label { get; internal set; }
        public string Value { get; internal set; }
    }

    // The review the Hub shows.
    public sealed class HubReview
    {
        public string Author { get; internal set; }
        public string Initial { get; internal set; }
        public ImageSource Avatar { get; internal set; }
        public string Played { get; internal set; }
        public string When { get; internal set; }
        public string Text { get; internal set; }
        public string Verdict { get; internal set; }
        public bool Positive { get; internal set; }
        internal string Url { get; set; }
    }

    // One of the biggest games installed, for the Storage card.
    public sealed class HubGame : Observable
    {
        private ImageSource cover;
        public string Name { get; internal set; }
        public string Size { get; internal set; }
        public string Played { get; internal set; }
        public ImageSource Cover { get => cover; internal set => Set(ref cover, value); }
    }

    // One card of the Hub: a title bar and whatever of these its layout shows.
    public sealed class HubTile : Observable
    {
        private bool isFocused;
        private string badge;
        private string headline;
        private string detail;
        private string note;
        private ImageSource picture;
        private AvatarView avatar;
        private NewsCard story;
        private TrophyRow trophy;
        private double done;
        private IReadOnlyList<HubRow> rows = new HubRow[0];

        private string title;
        public string Title { get => title; internal set => Set(ref title, value); }
        // The profile card shows Activity's own header figures.
        public ActivityHeader Header { get; } = new ActivityHeader();
        private IReadOnlyList<FriendTile> friends = new FriendTile[0];
        public IReadOnlyList<FriendTile> Friends { get => friends; internal set => Set(ref friends, value); }
        private StoreTile deal;
        public StoreTile Deal { get => deal; internal set => Set(ref deal, value); }
        public string Badge { get => badge; internal set { Set(ref badge, value); Notify(nameof(BadgeVisibility)); } }
        public Visibility BadgeVisibility => string.IsNullOrEmpty(badge) ? Visibility.Collapsed : Visibility.Visible;
        public string Headline { get => headline; internal set => Set(ref headline, value); }
        public string Detail { get => detail; internal set => Set(ref detail, value); }
        public string Note { get => note; internal set => Set(ref note, value); }
        public ImageSource Picture { get => picture; internal set => Set(ref picture, value); }
        public AvatarView Avatar { get => avatar; internal set => Set(ref avatar, value); }
        public NewsCard Story { get => story; internal set => Set(ref story, value); }
        public TrophyRow Trophy { get => trophy; internal set => Set(ref trophy, value); }
        // The bar, 0 to 1; hidden below 0.
        public double Done
        {
            get => done;
            internal set
            {
                done = value;
                Notify(nameof(DoneLength));
                Notify(nameof(RestLength));
                Notify(nameof(BarVisibility));
            }
        }
        private string genres;
        public string Genres { get => genres; internal set => Set(ref genres, value); }
        private string summary;
        public string Summary { get => summary; internal set => Set(ref summary, value); }
        private HubReview review;
        public HubReview Review { get => review; internal set => Set(ref review, value); }
        private IReadOnlyList<HubGame> games = new HubGame[0];
        public IReadOnlyList<HubGame> Games { get => games; internal set => Set(ref games, value); }
        private string developer;
        public string Developer { get => developer; internal set => Set(ref developer, value); }
        private string released;
        public string Released { get => released; internal set => Set(ref released, value); }
        // What the picture shows, so it is only replaced by another one.
        internal string Shows { get; set; }
        public GridLength DoneLength => new GridLength(Math.Max(0.0001, Math.Min(1, done)), GridUnitType.Star);
        public GridLength RestLength => new GridLength(Math.Max(0.0001, 1 - Math.Max(0, done)), GridUnitType.Star);
        public Visibility BarVisibility => done >= 0 ? Visibility.Visible : Visibility.Hidden;
        public IReadOnlyList<HubRow> Rows { get => rows; internal set => Set(ref rows, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }

        internal Guid? Game { get; set; }
    }

    public sealed class HubModel
    {
        public HubTile Profile { get; } = new HubTile();
        public HubTile Friends { get; } = new HubTile();
        public HubTile News { get; } = new HubTile();
        public HubTile Play { get; } = new HubTile();
        public HubTile Latest { get; } = new HubTile();
        public HubTile Deals { get; } = new HubTile();
        public HubTile Reviews { get; } = new HubTile();
        public HubTile Storage { get; } = new HubTile();
        public HubTile Media { get; } = new HubTile();

        // In the order the focus moves between them.
        internal HubTile[] All => new[] { Profile, Friends, News, Play, Latest, Deals, Reviews, Storage, Media };
    }

    // The Hub section, on trial: a board of cards, the big one turning through the news.
    public sealed class HubScreen
    {
        public const string HostName = "ArtemisHubHost";
        private const string FocusName = "ArtemisHubFocus";
        private static readonly TimeSpan Turn = TimeSpan.FromSeconds(5);

        // Left, up, right, down of each tile, in HubModel.All's order; -1 for none.
        private static readonly int[][] Beside =
        {
            new[] { 2, -1, -1, 1 }, new[] { 2, 0, -1, 5 }, new[] { 3, -1, 0, 6 }, new[] { -1, -1, 2, 4 }, new[] { -1, 3, 2, 8 },
            new[] { 7, 1, -1, -1 }, new[] { 8, 2, 7, -1 }, new[] { 6, 2, 5, -1 }, new[] { -1, 4, 6, -1 }
        };

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly HubModel model = new HubModel();
        private ContentControl host;
        private DispatcherTimer timer;
        private bool shown;
        private int at = 2;
        private int story;
        private int visit;
        private readonly TrophyPictures icons = new TrophyPictures();
        private IReadOnlyList<Tuple<Capture, CaptureGame>> captures = new Tuple<Capture, CaptureGame>[0];
        private int capture;
        private IReadOnlyList<StoreGame> deals = new StoreGame[0];
        private DateTime dealsAt;
        private bool dealsAsked;
        private int deal;
        private int visits;
        private int ticks;
        private readonly Dictionary<Guid, ReviewNote> notes = new Dictionary<Guid, ReviewNote>();
        private int reviewAt;
        private bool reviewAsked;
        private IReadOnlyList<Game> reviewable = new Game[0];
        private NewsCard watched;
        private string friendsShown;

        public HubScreen(IPlayniteAPI api, LiveState live)
        {
            this.api = api;
            this.live = live;
            var tiles = model.All;
            for (var i = 0; i < tiles.Length; i++)
            {
                var index = i;
                tiles[i].Done = -1;
                tiles[i].Pick = new ActionCommand(() =>
                {
                    Select(index);
                    Open();
                });
            }

            Select(at);
        }

        public Func<IReadOnlyList<TrophySet>> Trophies { get; set; }
        public Action TrophiesDue { get; set; }
        public Func<ProfileIdentity> Identity { get; set; }
        // Null while Steam is signed out.
        public Func<List<SteamFriend>> Friends { get; set; }
        public Func<SteamFriend, FriendTile> FriendRow { get; set; }
        public Action OpenFriends { get; set; }
        // Steam's special offers, and the wide picture of one.
        public Func<Task<List<StoreGame>>> Deals { get; set; }
        public Func<string, Task<ImageSource>> DealArt { get; set; }
        public Action<StoreGame, ImageSource> OpenDeal { get; set; }
        // Steam's share of positive reviews of a game.
        public Func<Game, Task<int>> Reviews { get; set; }
        public Func<Game, Task<ReviewNote>> Review { get; set; }
        public Func<string, Task<ImageSource>> Avatar { get; set; }
        public Action<string> OpenReview { get; set; }
        public Action<Guid> OpenTrophies { get; set; }
        public NewsScreen News { get; set; }
        public Func<Guid, bool> OpenGame { get; set; }
        public Action<ArtemisScreen> Go { get; set; }
        public Func<bool> CanFocus { get; set; }
        public event Action FocusEmpty;

        // The top row: Up from there goes to the top bar.
        public bool AtTop => at == 0 || at == 2 || at == 3;

        private static bool Spanish => Words.Language == "es";
        private static string T(string english, string spanish) => Spanish ? spanish : english;

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null)
            {
                ArtemisLog.Info($"Hub: the theme has no {HostName}");
                return;
            }

            host.Content = model;
        }

        public void Show(bool visible)
        {
            live.HubVisibility = visible ? Visibility.Visible : Visibility.Hidden;
            if (visible == shown) return;
            shown = visible;
            if (!visible)
            {
                timer?.Stop();
                return;
            }

            // Each visit shows the next of everything; while the page is looked at only the news and the review turn.
            ticks = 0;
            if (visits++ > 0)
            {
                story++;
                capture++;
                deal++;
                reviewAt++;
            }

            Build();
            TrophiesDue?.Invoke();
            News?.Preload();
            if (host == null) return;
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = Turn };
                // The news every 15 seconds and the review every 30, on different ticks so they never change together.
                timer.Tick += (s, e) =>
                {
                    ticks++;
                    if (ticks % 3 == 0) ShowStory(story + 1);
                    else if (ticks % 6 == 4) NextReview();
                    FillFriends();
                };
            }

            timer.Start();
        }

        public void Refresh()
        {
            if (shown) Build();
        }

        public void NewsArrived()
        {
            if (shown) ShowStory(story);
        }

        private void Build()
        {
            try
            {
                visit++;
                var games = api.Database.Games.Where(g => !g.Hidden).ToList();
                var sets = Trophies?.Invoke() ?? new TrophySet[0];
                var recent = games.Where(g => g.LastActivity != null).OrderByDescending(g => g.LastActivity).ToList();
                var last = recent.FirstOrDefault();

                FillProfile(sets);
                FillFriends();
                FillPlay(last, sets);
                FillLatest(sets);
                FillDeals();
                FillReview(recent);
                FillStorage(games);
                FillMedia();
                ShowStory(story);
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Hub: could not draw the page", error);
            }
        }

        private void FillProfile(IReadOnlyList<TrophySet> sets)
        {
            var tile = model.Profile;
            var who = Identity?.Invoke() ?? new ProfileIdentity();
            tile.Title = T("PROFILE", "PERFIL");
            tile.Header.Update(who, ProfileSummary.Build(null, sets, who.Level, DateTime.Now));
        }

        // Three friends, those online first, as the Friends panel lists them.
        private void FillFriends()
        {
            var tile = model.Friends;
            tile.Title = T("FRIENDS", "AMIGOS");
            var friends = Friends?.Invoke();
            if (friends == null)
            {
                friendsShown = null;
                tile.Friends = new FriendTile[0];
                tile.Note = T("Connect Steam to see them", "Conecta Steam para verlos");
                return;
            }

            var rows = friends.Take(3).Select(f => FriendRow?.Invoke(f)).Where(f => f != null).ToList();
            var now = string.Join("|", rows.Select(f => f.Name + f.Line + f.OfflineLine + f.IsOffline));
            if (now != friendsShown)
            {
                friendsShown = now;
                tile.Friends = rows;
            }

            tile.Note = friends.Count == 0 ? T("No friends yet", "Sin amigos a\u00fan") : null;
        }

        // Read again after half an hour; the card keeps what it has meanwhile.
        private void FillDeals()
        {
            var tile = model.Deals;
            tile.Title = "DEALS";
            if (deals.Count > 0) ShowDeal(deal);
            else tile.Headline = T("Loading offers\u2026", "Cargando ofertas\u2026");
            if (dealsAsked || Deals == null || host == null || (deals.Count > 0 && DateTime.UtcNow - dealsAt < TimeSpan.FromMinutes(30))) return;
            dealsAsked = true;
            var dispatcher = host.Dispatcher;
            Task.Run(Deals).ContinueWith(task => dispatcher.BeginInvoke(new Action(() =>
            {
                dealsAsked = false;
                if (task.IsFaulted) ArtemisLog.Error("Hub: could not read the offers", task.Exception);
                var found = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                if (found == null || found.Count == 0)
                {
                    if (deals.Count == 0) tile.Headline = T("No offers right now", "No hay ofertas por ahora");
                    return;
                }

                deals = found;
                dealsAt = DateTime.UtcNow;
                ShowDeal(0);
            })));
        }

        private async void ShowDeal(int index)
        {
            var tile = model.Deals;
            if (deals.Count == 0) return;
            deal = ((index % deals.Count) + deals.Count) % deals.Count;
            var game = deals[deal];
            var at = deal;
            var key = game.AppId.ToString(CultureInfo.InvariantCulture);
            if (tile.Shows == key && tile.Picture != null) return;
            try
            {
                var picture = DealArt == null ? null
                    : await DealArt(game.Header ?? "https://cdn.cloudflare.steamstatic.com/steam/apps/" + game.AppId + "/header.jpg");
                if (at != deal) return;
                tile.Headline = null;
                tile.Picture = picture;
                tile.Deal = new StoreTile(game, false);
                tile.Shows = key;
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"Hub: no picture for {game.Name} ({error.GetType().Name})");
            }
        }

        private void FillPlay(Game game, IReadOnlyList<TrophySet> sets)
        {
            var tile = model.Play;
            tile.Title = T("KEEP PLAYING", "SIGUE JUGANDO");
            tile.Game = game?.Id;
            if (game == null)
            {
                tile.Headline = T("Nothing played yet", "A\u00fan no has jugado nada");
                tile.Detail = null;
                tile.Note = tile.Genres = tile.Summary = tile.Developer = tile.Released = null;
                tile.Picture = null;
                tile.Rows = new HubRow[0];
                tile.Done = 0;
                return;
            }

            var set = sets.FirstOrDefault(s => s.GameId == game.Id);
            tile.Headline = game.Name;
            var platforms = string.Join(", ", (game.Platforms ?? new List<Platform>()).Select(p => p.Name).Take(2));
            tile.Detail = platforms.Length > 0 ? platforms.ToUpper(Words.Culture) : null;
            var genres = string.Join(", ", (game.Genres ?? new List<Genre>()).Select(g => g.Name).Take(2));
            tile.Genres = genres.Length > 0 ? T("Genres: ", "G\u00e9neros: ") + genres : null;
            var maker = game.Developers?.FirstOrDefault()?.Name;
            tile.Developer = maker == null ? null : T("Developer: ", "Desarrollador: ") + maker;
            var date = GameFacts.Date(game.ReleaseDate);
            tile.Released = string.IsNullOrEmpty(date) ? null : T("Released: ", "Lanzamiento: ") + date;
            var summary = PlainDescription.From(game.Description)?.Trim();
            tile.Summary = string.IsNullOrEmpty(summary) ? null : GameSheet.Brief(summary);
            var share = set != null && set.Total > 0 ? (double)set.Unlocked / set.Total : -1;
            // With no trophies the empty track still parts the card.
            tile.Done = Math.Max(0, share);
            var hours = game.Playtime / 3600;
            var played = hours >= 1 ? hours + " h" : (game.Playtime / 60) + " min";
            var trophies = share < 0 ? "\u2014" : (int)Math.Round(share * 100) + "%";
            var critic = game.CriticScore > 0 ? game.CriticScore.ToString() : "\u2014";
            tile.Rows = new[]
            {
                new HubRow { Label = T("Play time", "Tiempo de juego"), Value = played },
                new HubRow { Label = T("Trophies", "Trofeos"), Value = trophies },
                new HubRow { Label = "Metacritic", Value = critic }
            };
            Action<int> rows = reviews => tile.Note = reviews > 0 ? reviews + T("% reviews", "% rese\u00f1as") : null;
            var community = game.CommunityScore ?? 0;
            rows(community);
            var asked = Reviews?.Invoke(game);
            if (asked != null && host != null)
            {
                var mine = visit;
                var dispatcher = host.Dispatcher;
                asked.ContinueWith(task =>
                {
                    if (task.Status != TaskStatus.RanToCompletion || task.Result <= 0) return;
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (mine == visit) rows(task.Result);
                    }));
                });
            }

            Picture(tile, game.CoverImage, 200);
        }

        // The last trophy unlocked in any game.
        private void FillLatest(IReadOnlyList<TrophySet> sets)
        {
            var tile = model.Latest;
            tile.Title = T("LATEST ACHIEVEMENT", "\u00daLTIMO LOGRO");
            var latest = sets.SelectMany(s => s.Trophies.Where(t => t.Unlocked && t.UnlockedAt != null).Select(t => new { s.GameId, Trophy = t }))
                .OrderByDescending(t => t.Trophy.UnlockedAt).FirstOrDefault();
            tile.Game = latest?.GameId;
            if (latest == null)
            {
                tile.Trophy = null;
                tile.Headline = T("No achievements yet", "A\u00fan no hay logros");
                tile.Detail = tile.Note = null;
                return;
            }

            tile.Headline = latest.Trophy.Name;
            tile.Detail = latest.Trophy.Description;
            tile.Note = TrophyText.Date(latest.Trophy.UnlockedAt.Value);
            var row = new TrophyRow(latest.Trophy, true);
            tile.Trophy = row;
            if (host != null) icons.Load(new List<TrophyRow> { row }, host.Dispatcher);
        }

        private void FillStorage(List<Game> games)
        {
            var tile = model.Storage;
            tile.Title = T("STORAGE", "ALMACENAMIENTO");
            var installed = games.Where(g => g.IsInstalled).ToList();
            var used = installed.Aggregate(0UL, (sum, g) => sum + (g.InstallSize ?? 0UL));
            tile.Headline = used > 0 ? Size(used) : installed.Count + " " + T("installed", "instalados");
            var sources = string.Join("  \u00b7  ", installed.GroupBy(g => g.Source?.Name ?? T("Other", "Otros"))
                .Select(g => new { g.Key, Bytes = g.Aggregate(0UL, (sum, game) => sum + (game.InstallSize ?? 0UL)) })
                .Where(g => g.Bytes > 0).OrderByDescending(g => g.Bytes).Take(3).Select(g => g.Key + " " + Size(g.Bytes)));
            var count = installed.Count + " " + T("games", "juegos");
            tile.Note = sources.Length > 0 ? count + "  \u00b7  " + sources : count;

            var biggest = installed.Where(g => (g.InstallSize ?? 0UL) > 0).OrderByDescending(g => g.InstallSize).Take(3).ToList();
            var rows = biggest.Select(g => new HubGame
            {
                Name = g.Name,
                Size = Size(g.InstallSize ?? 0UL),
                Played = g.Playtime == 0 ? T("Never played", "Sin jugar") : g.Playtime >= 3600 ? g.Playtime / 3600 + " h" : g.Playtime / 60 + " min"
            }).ToList();
            var held = tile.Games;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var old = held.FirstOrDefault(h => h.Name == row.Name);
                row.Cover = old?.Cover;
                var path = row.Cover == null ? ArtPath(biggest[i].CoverImage) : null;
                if (path != null) Later(() => ArtLoader.Decode(path, 60), cover => row.Cover = cover);
            }

            tile.Games = rows;

            // The drives the games are on; asking them may wait on a sleeping disk, so off the UI thread.
            var folders = installed.Where(g => (g.InstallSize ?? 0UL) > 0).Select(g => g.InstallDirectory).Where(d => !string.IsNullOrEmpty(d)).ToList();
            tile.Done = -1;
            tile.Detail = null;
            Later(() =>
            {
                long capacity = 0, free = 0;
                foreach (var root in folders.Select(Root).Where(r => r != null).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var drive = new DriveInfo(root);
                        capacity += drive.TotalSize;
                        free += drive.AvailableFreeSpace;
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException) { }
                }

                return Tuple.Create(capacity, free);
            }, space =>
            {
                if (space.Item1 <= 0 || used == 0) return;
                tile.Done = used / (double)space.Item1;
                tile.Detail = Size((ulong)space.Item2) + T(" free of ", " libres de ") + Size((ulong)space.Item1);
            });
        }

        // Only plain drive letters: emulated games may name a folder with variables or on the network.
        private static string Root(string folder) =>
            folder.Length >= 3 && char.IsLetter(folder[0]) && folder[1] == ':' ? folder.Substring(0, 2) + "\\" : null;

        private static string Size(ulong bytes)
        {
            var gigabytes = bytes / (1024.0 * 1024 * 1024);
            return gigabytes >= 1024 ? (gigabytes / 1024).ToString("0.0", Words.Culture) + " TB" : gigabytes.ToString("0", Words.Culture) + " GB";
        }

        // The library's newest screenshots, one after another over the whole card.
        private void FillMedia()
        {
            var tile = model.Media;
            tile.Title = "MEDIA";
            var read = CaptureIndex.LatestReader(api);
            Later(read, found =>
            {
                var newest = captures.Count > 0 && found.Count > 0 && captures[0].Item1.Path == found[0].Item1.Path;
                captures = found;
                tile.Badge = found.Count > 0 ? found.Count.ToString(Words.Culture) : null;
                ShowCapture(newest ? capture : 0);
            });
        }

        // Only the newest dozen turn; each is decoded off the UI thread as its turn comes.
        private void ShowCapture(int index)
        {
            var tile = model.Media;
            if (captures.Count == 0)
            {
                tile.Picture = null;
                tile.Shows = null;
                tile.Game = null;
                tile.Detail = null;
                tile.Headline = T("No screenshots yet", "A\u00fan no hay capturas");
                return;
            }

            var count = Math.Min(12, captures.Count);
            capture = ((index % count) + count) % count;
            var pair = captures[capture];
            var path = pair.Item1.Path;
            var at = capture;
            if (tile.Shows == path && tile.Picture != null) return;
            Later(() => ArtLoader.Decode(path, 640), picture =>
            {
                if (at != capture) return;
                tile.Game = pair.Item2.Id;
                tile.Headline = pair.Item2.Name;
                tile.Detail = pair.Item1.Taken.ToString("d MMM yyyy", Words.Culture);
                tile.Picture = picture;
                tile.Shows = path;
            });
        }

        private string ArtPath(string file) => string.IsNullOrEmpty(file) ? null : api.Database.GetFullFilePath(file);

        private void Picture(HubTile tile, string file, int width)
        {
            var path = ArtPath(file);
            Later(() => ArtLoader.Decode(path, width), picture => tile.Picture = picture);
        }

        // Read off the UI thread; an answer that arrives after a newer visit is dropped.
        private void Later<TResult>(Func<TResult> read, Action<TResult> show)
        {
            if (host == null) return;
            var mine = visit;
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                var result = read();
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (mine == visit) show(result);
                }));
            }).ContinueWith(t => ArtemisLog.Error("Hub: a card failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private void ShowStory(int index)
        {
            var tile = model.News;
            tile.Title = "LATEST";
            var cards = News?.Cards;
            if (cards == null || cards.Count == 0)
            {
                Watch(null);
                tile.Story = null;
                tile.Picture = null;
                tile.Headline = T("Loading news\u2026", "Cargando noticias\u2026");
                return;
            }

            // Only the first few turn: the rest are older news.
            var count = Math.Min(8, cards.Count);
            story = ((index % count) + count) % count;
            tile.Headline = null;
            tile.Story = cards[story];
            Watch(tile.Story);
            News.PictureFor(tile.Story);
            if (count > 1) News.PictureFor(cards[(story + 1) % count]);
        }

        // The card keeps its own hold of the picture: the News page lets go of those far from its front.
        private void Watch(NewsCard card)
        {
            if (card == watched) return;
            if (watched != null) watched.PropertyChanged -= StoryChanged;
            watched = card;
            if (card == null || card.Picture != null) model.News.Picture = card?.Picture;
            if (card != null) card.PropertyChanged += StoryChanged;
        }

        private void StoryChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (watched?.Picture != null) model.News.Picture = watched.Picture;
        }

        // The recently played games take turns, one review a visit.
        private void FillReview(List<Game> recent)
        {
            var tile = model.Reviews;
            tile.Title = T("REVIEW", "RESE\u00d1A");
            reviewable = recent.Take(8).ToList();
            if (reviewable.Count == 0)
            {
                tile.Review = null;
                tile.Headline = T("Nothing played yet", "A\u00fan no has jugado nada");
                return;
            }

            reviewAt %= reviewable.Count;
            var key = reviewable[reviewAt].Id.ToString();
            if (reviewAsked || (tile.Shows == key && tile.Review != null) || Review == null || host == null) return;
            if (tile.Review == null) tile.Headline = T("Loading a review\u2026", "Cargando una rese\u00f1a\u2026");
            ReadReview(tile);
        }

        private void NextReview()
        {
            if (reviewAsked || Review == null || reviewable.Count < 2) return;
            reviewAt = (reviewAt + 1) % reviewable.Count;
            ReadReview(model.Reviews);
        }

        // A game without reviews passes the turn to the next one.
        private async void ReadReview(HubTile tile)
        {
            reviewAsked = true;
            try
            {
                for (var tries = 0; tries < reviewable.Count; tries++)
                {
                    var game = reviewable[(reviewAt + tries) % reviewable.Count];
                    if (!notes.TryGetValue(game.Id, out var note)) note = await Task.Run(() => Review(game));
                    if (note == null) continue;
                    notes[game.Id] = note;
                    var author = note.Author ?? T("Steam player", "Jugador de Steam");
                    ImageSource avatar = null;
                    if (note.Avatar != null && Avatar != null)
                    {
                        try { avatar = await Avatar(note.Avatar); }
                        catch (Exception error) { ArtemisLog.Info($"Hub: no avatar ({error.GetType().Name})"); }
                    }

                    reviewAt = (reviewAt + tries) % reviewable.Count;
                    tile.Shows = game.Id.ToString();
                    tile.Headline = null;
                    tile.Detail = game.Name;
                    tile.Review = new HubReview
                    {
                        Author = author,
                        Initial = TopBar.InitialOf(author),
                        Avatar = avatar,
                        Positive = note.Positive,
                        Verdict = note.Positive ? T("RECOMMENDED", "RECOMENDADO") : T("NOT RECOMMENDED", "NO RECOMENDADO"),
                        Played = note.Hours > 0 ? note.Hours + T(" H PLAYED", " H JUGADAS") : null,
                        When = NewsCard.AgoText(note.Written, DateTime.Now, Spanish).ToUpper(Words.Culture),
                        Text = note.Text,
                        Url = note.Url
                    };
                    return;
                }

                if (tile.Review == null) tile.Headline = T("No reviews to show", "No hay rese\u00f1as por ahora");
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Hub: could not read a review", error);
            }
            finally
            {
                reviewAsked = false;
            }
        }

        private void Select(int index)
        {
            at = index;
            var tiles = model.All;
            for (var i = 0; i < tiles.Length; i++) tiles[i].IsFocused = i == at;
        }

        private void Open()
        {
            var tile = model.All[at];
            if (tile == model.Profile) Go?.Invoke(ArtemisScreen.Activity);
            else if (tile == model.Friends) OpenFriends?.Invoke();
            else if (tile == model.Deals)
            {
                if (tile.Deal != null) OpenDeal?.Invoke(tile.Deal.Game, tile.Picture);
            }
            else if (tile == model.Storage) Go?.Invoke(ArtemisScreen.Library);
            else if (tile == model.Reviews)
            {
                if (tile.Review != null) OpenReview?.Invoke(tile.Review.Url);
            }
            else if (tile == model.Latest)
            {
                if (tile.Game is Guid earned) OpenTrophies?.Invoke(earned);
            }
            else if (tile == model.News)
            {
                var card = tile.Story;
                Go?.Invoke(ArtemisScreen.News);
                if (card != null) News?.Bring(card);
            }
            else if (tile.Game is Guid game) OpenGame?.Invoke(game);
        }

        public void Focus()
        {
            if (host == null || !shown || CanFocus?.Invoke() == false) return;
            host.UpdateLayout();
            var target = VisualTree.Named<FrameworkElement>(host, FocusName);
            if (target == null || !target.Focus()) FocusEmpty?.Invoke();
        }

        public bool Handle(ArtemisInput input)
        {
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            var side = input.Action == ArtemisAction.MoveLeft ? 0 : input.Action == ArtemisAction.MoveUp ? 1
                : input.Action == ArtemisAction.MoveRight ? 2 : input.Action == ArtemisAction.MoveDown ? 3 : -1;
            if (side >= 0)
            {
                if (Beside[at][side] >= 0) Select(Beside[at][side]);
            }
            else if (input.Action == ArtemisAction.Confirm && press) Open();

            return true;
        }
    }
}
