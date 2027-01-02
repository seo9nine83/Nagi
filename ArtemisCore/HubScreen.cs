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
        private double done;
        private IReadOnlyList<HubRow> rows = new HubRow[0];
        private IReadOnlyList<string> chips = new string[0];
        private IReadOnlyList<AvatarView> faces = new AvatarView[0];

        public string Title { get; internal set; }
        public string Badge { get => badge; internal set { Set(ref badge, value); Notify(nameof(BadgeVisibility)); } }
        public Visibility BadgeVisibility => string.IsNullOrEmpty(badge) ? Visibility.Collapsed : Visibility.Visible;
        public string Headline { get => headline; internal set => Set(ref headline, value); }
        public string Detail { get => detail; internal set => Set(ref detail, value); }
        public string Note { get => note; internal set => Set(ref note, value); }
        public ImageSource Picture { get => picture; internal set => Set(ref picture, value); }
        public AvatarView Avatar { get => avatar; internal set => Set(ref avatar, value); }
        public NewsCard Story { get => story; internal set => Set(ref story, value); }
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
        public GridLength DoneLength => new GridLength(Math.Max(0.0001, Math.Min(1, done)), GridUnitType.Star);
        public GridLength RestLength => new GridLength(Math.Max(0.0001, 1 - Math.Max(0, done)), GridUnitType.Star);
        public Visibility BarVisibility => done >= 0 ? Visibility.Visible : Visibility.Hidden;
        public IReadOnlyList<HubRow> Rows { get => rows; internal set => Set(ref rows, value); }
        public IReadOnlyList<string> Chips { get => chips; internal set => Set(ref chips, value); }
        public IReadOnlyList<AvatarView> Faces { get => faces; internal set => Set(ref faces, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }

        internal Guid? Game { get; set; }
    }

    public sealed class HubModel
    {
        public HubTile Profile { get; } = new HubTile();
        public HubTile Added { get; } = new HubTile();
        public HubTile News { get; } = new HubTile();
        public HubTile Play { get; } = new HubTile();
        public HubTile Friends { get; } = new HubTile();
        public HubTile Next { get; } = new HubTile();
        public HubTile Following { get; } = new HubTile();
        public HubTile Storage { get; } = new HubTile();
        public HubTile Media { get; } = new HubTile();

        // In the order the focus moves between them.
        internal HubTile[] All => new[] { Profile, Added, News, Play, Friends, Next, Following, Storage, Media };
    }

    // The Hub section, on trial: a board of cards, the big one turning through the news.
    public sealed class HubScreen
    {
        public const string HostName = "ArtemisHubHost";
        private const string FocusName = "ArtemisHubFocus";
        private static readonly TimeSpan Turn = TimeSpan.FromSeconds(8);

        // Left, up, right, down of each tile, in HubModel.All's order; -1 for none.
        private static readonly int[][] Beside =
        {
            new[] { -1, -1, 2, 1 }, new[] { -1, 0, 2, 5 }, new[] { 0, -1, 3, 6 }, new[] { 2, -1, -1, 4 }, new[] { 2, 3, -1, 8 },
            new[] { -1, 1, 6, -1 }, new[] { 5, 2, 7, -1 }, new[] { 6, 2, 8, -1 }, new[] { 7, 4, -1, -1 }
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
        public Func<SteamFriend, AvatarView> Face { get; set; }
        public NewsScreen News { get; set; }
        public Func<Guid, bool> OpenGame { get; set; }
        public Action<ArtemisScreen> Go { get; set; }
        public Action OpenFriends { get; set; }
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

            Build();
            TrophiesDue?.Invoke();
            News?.Preload();
            if (host == null) return;
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = Turn };
                timer.Tick += (s, e) => ShowStory(story + 1);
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
                FillAdded(games);
                FillPlay(last, sets);
                FillFriends();
                FillNext(recent, sets);
                FillStorage(games);
                FillMedia(last);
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
            var total = sets.Sum(s => s.Total);
            var unlocked = sets.Sum(s => s.Unlocked);
            var platinums = sets.Count(s => s.Platinum);
            tile.Title = T("PROFILE", "PERFIL");
            tile.Avatar = who.Avatar;
            tile.Headline = who.Name;
            tile.Detail = who.Level > 0 ? T("Level ", "Nivel ") + who.Level : T("Trophies", "Trofeos");
            tile.Done = total > 0 ? (double)unlocked / total : -1;
            tile.Note = total == 0 ? null
                : unlocked.ToString("N0", Words.Culture) + " " + T("trophies", "trofeos") + " \u2022 " + platinums + " " + (platinums == 1 ? T("platinum", "platino") : T("platinums", "platinos"));
        }

        private void FillAdded(List<Game> games)
        {
            var tile = model.Added;
            var added = games.Where(g => g.Added != null).OrderByDescending(g => g.Added).ToList();
            var week = DateTime.Now.AddDays(-7);
            var fresh = added.Count(g => g.Added >= week);
            tile.Title = T("RECENTLY ADDED", "A\u00d1ADIDOS");
            tile.Badge = fresh > 0 ? fresh.ToString(Words.Culture) : null;
            tile.Rows = added.Take(5).Select(g => new HubRow { Label = g.Name, Value = g.Added.Value.ToString("d MMM", Words.Culture) }).ToList();
            tile.Game = added.FirstOrDefault()?.Id;
        }

        private void FillPlay(Game game, IReadOnlyList<TrophySet> sets)
        {
            var tile = model.Play;
            tile.Title = T("KEEP PLAYING", "SIGUE JUGANDO");
            tile.Game = game?.Id;
            if (game == null)
            {
                tile.Headline = T("Nothing played yet", "A\u00fan no has jugado nada");
                tile.Detail = tile.Note = null;
                tile.Picture = null;
                tile.Chips = new string[0];
                tile.Done = -1;
                return;
            }

            var set = sets.FirstOrDefault(s => s.GameId == game.Id);
            var hours = game.Playtime / 3600.0;
            tile.Headline = game.Name;
            tile.Detail = string.Join(", ", (game.Platforms ?? new List<Platform>()).Select(p => p.Name).Take(2));
            tile.Chips = (game.Genres ?? new List<Genre>()).Select(g => g.Name).Take(2).ToList();
            tile.Done = set != null && set.Total > 0 ? (double)set.Unlocked / set.Total : -1;
            var played = hours >= 1 ? ((int)hours) + " " + T("h played", "h jugadas") : (game.Playtime / 60) + " " + T("min played", "min jugados");
            tile.Note = played + (tile.Done >= 0 ? " \u2022 " + (int)Math.Round(tile.Done * 100) + "% " + T("trophies", "trofeos") : "");
            Picture(tile, game.CoverImage, 260);
        }

        private void FillFriends()
        {
            var tile = model.Friends;
            tile.Title = T("FRIENDS", "AMIGOS");
            var friends = Friends?.Invoke();
            if (friends == null)
            {
                tile.Badge = null;
                tile.Faces = new AvatarView[0];
                tile.Note = T("Connect Steam to see them", "Conecta Steam para verlos");
                return;
            }

            var online = friends.Where(f => f.IsOnline).ToList();
            tile.Badge = online.Count.ToString(Words.Culture);
            tile.Faces = online.Take(7).Select(f => Face?.Invoke(f)).Where(f => f != null).ToList();
            tile.Note = online.Count == 0 ? T("Nobody online", "Nadie conectado") : null;
        }

        // The locked trophy most players have, of the latest game that still has one.
        private void FillNext(List<Game> recent, IReadOnlyList<TrophySet> sets)
        {
            var tile = model.Next;
            tile.Title = T("NEXT TROPHY", "SIGUIENTE TROFEO");
            var byGame = sets.GroupBy(s => s.GameId).ToDictionary(g => g.Key, g => g.First());
            var game = recent.Take(30).FirstOrDefault(g => byGame.TryGetValue(g.Id, out var s) && s.Unlocked < s.Total);
            tile.Game = game?.Id;
            if (game == null)
            {
                tile.Headline = T("No pending trophies", "Sin trofeos pendientes");
                tile.Detail = null;
                tile.Picture = null;
                return;
            }

            var trophy = byGame[game.Id].Trophies.Where(t => !t.Unlocked).OrderBy(t => t.Hidden).ThenByDescending(t => t.Rarity ?? 0)
                .ThenBy(t => t.Order).First();
            tile.Headline = trophy.Hidden ? T("Hidden trophy", "Trofeo oculto") : trophy.Name;
            tile.Detail = game.Name;
            Picture(tile, game.BackgroundImage ?? game.CoverImage, 480);
        }

        private void FillStorage(List<Game> games)
        {
            var tile = model.Storage;
            tile.Title = T("STORAGE", "ALMACENAMIENTO");
            var installed = games.Where(g => g.IsInstalled).ToList();
            tile.Badge = installed.Count.ToString(Words.Culture);
            var used = installed.Aggregate(0UL, (sum, g) => sum + (g.InstallSize ?? 0UL));
            tile.Headline = used > 0 ? Size(used) : installed.Count + " " + T("installed", "instalados");
            tile.Rows = installed.GroupBy(g => g.Source?.Name ?? T("Other", "Otros"))
                .Select(g => new { g.Key, Bytes = g.Aggregate(0UL, (sum, game) => sum + (game.InstallSize ?? 0UL)), Count = g.Count() })
                .OrderByDescending(g => g.Bytes).ThenByDescending(g => g.Count).Take(4)
                .Select(g => new HubRow { Label = g.Key, Value = g.Bytes > 0 ? Size(g.Bytes) : g.Count.ToString(Words.Culture) }).ToList();

            // The drives the games are on; asking them may wait on a sleeping disk, so off the UI thread.
            var folders = installed.Where(g => (g.InstallSize ?? 0UL) > 0).Select(g => g.InstallDirectory).Where(d => !string.IsNullOrEmpty(d)).ToList();
            tile.Done = -1;
            tile.Detail = null;
            Later(() =>
            {
                long capacity = 0;
                foreach (var root in folders.Select(Root).Where(r => r != null).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try { capacity += new DriveInfo(root).TotalSize; }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException) { }
                }

                return capacity;
            }, capacity =>
            {
                if (capacity <= 0 || used == 0) return;
                tile.Done = used / (double)capacity;
                tile.Detail = T("of ", "de ") + Size((ulong)capacity);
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

        // The last played game's latest screenshot; with none, its background.
        private void FillMedia(Game game)
        {
            var tile = model.Media;
            tile.Title = T("MEDIA", "CAPTURAS");
            tile.Game = game?.Id;
            tile.Headline = game?.Name;
            if (game == null)
            {
                tile.Badge = null;
                tile.Picture = null;
                return;
            }

            var read = CaptureIndex.Reader(api, game);
            var art = ArtPath(game.BackgroundImage ?? game.CoverImage);
            Later(() =>
            {
                var captures = read();
                var shot = captures.Where(c => !c.IsClip).OrderByDescending(c => c.Taken).FirstOrDefault();
                var picture = ArtLoader.Decode(shot?.Path, 480) ?? ArtLoader.Decode(art, 480);
                return Tuple.Create(captures.Count, picture);
            }, found =>
            {
                tile.Badge = found.Item1 > 0 ? found.Item1.ToString(Words.Culture) : null;
                tile.Picture = found.Item2;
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
            var next = model.Following;
            tile.Title = T("LATEST", "\u00daLTIMAS NOTICIAS");
            next.Title = T("UP NEXT", "A CONTINUACI\u00d3N");
            var cards = News?.Cards;
            if (cards == null || cards.Count == 0)
            {
                tile.Story = next.Story = null;
                tile.Headline = T("Loading news\u2026", "Cargando noticias\u2026");
                return;
            }

            // Only the first few turn: the rest are older news.
            var count = Math.Min(8, cards.Count);
            story = ((index % count) + count) % count;
            tile.Headline = null;
            tile.Story = cards[story];
            tile.Badge = (story + 1) + " / " + count;
            next.Story = count > 1 ? cards[(story + 1) % count] : null;
            next.Badge = cards.Count.ToString(Words.Culture);
            News.PictureFor(tile.Story);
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
            else if (tile == model.Storage) Go?.Invoke(ArtemisScreen.Library);
            else if (tile == model.News || tile == model.Following)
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
