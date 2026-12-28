using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    // Fills the theme's NagiHomeHost (info, shelf, hints) and NagiHomeArt (the selected game's art, inside the
    // NagiBackdrop that glass blurs) with one HomeModel, and moves the selection along the shelf.
    public sealed class HomeScreen
    {
        public const string HostName = "NagiHomeHost";

        public PlayerCounts Counts { get; set; }

        public FriendsOnGames Friends { get; set; }

        public IEnumerable<HomeGame> ShownGames => model.Games.Concat(new[] { model.Info });

        public const string ArtHostName = "NagiHomeArt";
        public const string ShelfName = "NagiHomeShelf";
        public const string ArtZoomName = "NagiArtZoom";
        public const string InfoName = "NagiHomeInfo";
        public const string EmptyName = "NagiHomeEmpty";

        public const string SquareLayerName = "NagiTileSquare";

        private const double CoverGap = 20.5;
        private const double CoverWidth = 226.5;
        private const double SquareSide = 340;
        private const double ShelfInset = 96;
        private const int CoverDecodeWidth = 400;
        private const int SquareDecodeWidth = 560;
        private const int ThemePreviewArtWidth = 1280;
        private const double ZoomedScale = 1.06;
        private static readonly Duration ZoomDuration = new Duration(TimeSpan.FromSeconds(9));
        private static readonly TimeSpan ArtLoadLimit = TimeSpan.FromSeconds(1);
        private static readonly DependencyPropertyDescriptor ImageSourceProperty =
            DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));

        // While a direction is held, each new background would be decoded and uploaded at full size many times a second
        // and drop frames, so the art waits until the selection rests this long or the button is let go.
        private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(150);

        private readonly IPlayniteAPI api;
        private readonly GlassSurfaces glass;
        private readonly MotionPublisher motion;
        private readonly TextEntrance entrance;
        private readonly HomeModel model = new HomeModel();
        private readonly PictureCache<ImageSource> coverCache = new PictureCache<ImageSource>(72);
        private readonly FrameMeter meter = new FrameMeter();
        private ContentControl host;
        private ContentControl artHost;
        private DispatcherTimer settle;
        private int index;
        private int textVersion;
        private int heldFrom = -1;
        private DispatcherTimer artTimeout;
        private readonly HashSet<Image> watchedArtImages = new HashSet<Image>();
        private string wantedArt;
        private bool wantedArtIsCover;
        private bool artLoading;
        private ImageSource previewArt;
        private string previewArtPath;
        private bool artLoadTimedOut;
        private TrophyStore achievements;
        private readonly RunningGames running;
        private PlayniteMain playnite;
        // The focus is on the row of random picks under the covers.
        private bool onActions;
        private Guid artOf;
        private int randomAt;
        // Seven of the filter cards show; the row slides by one as the focus passes its ends.
        private const int FiltersAcross = 7;
        private List<CollectionFilter> filters = new List<CollectionFilter>();
        private int filterTop;
        private HomeCollections collections;
        private RandomPick random;
        public string DataFolder { get; set; }
        // Either of Home's pop-ups.
        public bool CollectionOpen => collections?.IsOpen == true || random?.IsOpen == true;
        public void CloseCollection()
        {
            collections?.Close();
            random?.Close();
        }
        private int firstVisible;
        public const string RandomName = "NagiHomeRandom";
        private const string RandomTag = "NagiRandom";
        private readonly Func<NagiSettings> settings;
        private HltbReader hltb;
        private List<ShelfTab> tabs = new List<ShelfTab>();
        private ShelfTab currentTab;
        private ShelfTab requestedTab;
        private GameResultsMotion categoryResults;
        internal Action<Game> ArtworkSelected { get; set; }
        private TabSource tabSource;
        private DispatcherTimer recount;
        private readonly HashSet<Guid> updatedGames = new HashSet<Guid>();
        private bool snapShelf;
        private readonly ResourceDictionary resources;
        private readonly SquareArt squares;
        private bool squareTiles;
        private int coverVersion;

        public HomeScreen(IPlayniteAPI api, ResourceDictionary resources, GlassSurfaces glass, MotionPublisher motion, RunningGames running,
            Func<NagiSettings> settings, SquareArt squares)
        {
            this.api = api;
            this.resources = resources;
            this.glass = glass;
            this.motion = motion;
            entrance = new TextEntrance(motion, glass);
            this.running = running;
            this.settings = settings;
            this.squares = squares;
        }

        // A square tile is as tall as a cover, so the shelf's height and the info block's place stay.
        private double TileWidth => squareTiles ? SquareSide : CoverWidth;

        private const int PreviewCovers = 7;

        // Details opens Playnite's own view; the shell gives focus back when it closes.
        public event Action HandedToPlaynite;
        public event Action<Guid> SheetRequested;
        public SteamReviews Reviews { get; set; }

        public TrailerPlayer Trailer { get; set; }

        public event Action ShelfHintsChanged;

        public bool OnActions => onActions;

        public string ShelfActionLabel => model.Selected == null ? null : "NagiCoreTextDetails";

        // Up from here leaves Home's content for the top bar: from the covers, or from an empty tab.
        public bool AtTop => !onActions || model.Games.Count == 0;

        public bool Attach(Window window, PlayniteMain playniteMain, AddonData addons)
        {
            playnite = playniteMain;
            host = VisualTree.Named<ContentControl>(window, HostName);
            artHost = VisualTree.Named<ContentControl>(window, ArtHostName);
            if (host == null || artHost == null)
            {
                NagiLog.Info($"Home: the theme has no {(host == null ? HostName : ArtHostName)}; Home stays off");
                return false;
            }

            settle = new DispatcherTimer(DispatcherPriority.Normal, host.Dispatcher) { Interval = SettleDelay };
            settle.Tick += (s, e) => ShowSelected();
            artTimeout = new DispatcherTimer(DispatcherPriority.Normal, host.Dispatcher) { Interval = ArtLoadLimit };
            artTimeout.Tick += (s, e) =>
            {
                artLoadTimedOut = true;
                ArtShown();
            };
            host.Content = model;
            categoryResults = new GameResultsMotion(motion);
            artHost.Content = model;
            host.AddHandler(UIElement.GotFocusEvent, new RoutedEventHandler(OnFocused));
            host.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClicked));
            collections = new HomeCollections(api)
            {
                SheetRequested = id => SheetRequested?.Invoke(id),
                PlayRequested = Play,
                IsPlatinum = id => achievements?.For(id)?.Platinum == true
            };
            collections.Closed += () => Focus();
            collections.Attach(window);
            random = new RandomPick(api)
            {
                SheetRequested = id => SheetRequested?.Invoke(id),
                PlayRequested = Play,
                Times = () => hltb,
                Scopes = () => collections.Filters("platform", "category"),
                DataFolder = DataFolder
            };
            random.Closed += () => Focus();
            random.Attach(window);
            achievements = addons.Achievements;
            hltb = addons.Hltb;
            // The row is 2:3 covers only.
            squareTiles = false;
            model.Previous = new ActionCommand(() => Step(-1, false));
            model.Next = new ActionCommand(() => Step(1, false));
            ResourceWriter.Set(resources, "NagiHomeTileWidth", CoverWidth);
            if (squares != null) squares.Arrived += id => host.Dispatcher.BeginInvoke(new Action(() => SquareArrived(id)));
            BuildTabs(settings().TabSource);
            var initial = tabs[0];
            var games = initial.Games(api.Database.Games);
            if (games.Count == 0 && initial != tabs[0])
            {
                initial = tabs[0];
                games = initial.Games(api.Database.Games);
            }

            SelectTab(initial);
            Load(games: games);
            recount = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = LibraryFilters.RecountDelay };
            recount.Tick += (s, e) => OnLibraryChanged();
            api.Database.Games.ItemCollectionChanged += (s, e) => QueueRecount();
            api.Database.Games.ItemUpdated += (s, e) => QueueRecount(e.UpdatedItems?.Where(u => u.NewData != null).Select(u => u.NewData.Id).ToList());
            host.Dispatcher.BeginInvoke(new Action(CountTabs), DispatcherPriority.Background);
            host.Dispatcher.BeginInvoke(new Action(BuildFilters), DispatcherPriority.Background);
            return true;
        }

        public void Focus(DispatcherPriority priority = DispatcherPriority.Loaded) => host.Dispatcher.BeginInvoke(new Action(() =>
        {
            SlideShelf(false);
            if (model.Games.Count == 0) VisualTree.Named<FrameworkElement>(host, EmptyName)?.Focus();
            else if (onActions) FocusRandom(randomAt);
            else FocusCover(index);
        }), priority);

        // After a game the shelf's order changes (the game just played comes first); the selection follows the game.
        public void Reload() => Load(model.Selected?.Game.Id, index);

        // Home on this game's cover, when its shelf holds it.
        public void Select(Guid gameId) => Load(gameId, index);

        public void RefreshActions()
        {
            model.Info?.RefreshAction();
            ShelfHintsChanged?.Invoke();
        }

        // Home takes every button while it shows, so nothing reaches Playnite's hidden list behind it.
        public bool Handle(NagiInput input)
        {
            if (random?.IsOpen == true) return random.Handle(input);
            if (CollectionOpen) return collections.Handle(input);
            // Selene: the shelf is always the recent games; LB and RB no longer change it.
            if (input.Action == NagiAction.PreviousTab || input.Action == NagiAction.NextTab) return true;

            if (input.Action == NagiAction.JumpToFirst)
            {
                if (input.Kind == InputKind.Press) Select(0, true);
                return true;
            }

            if (onActions) return HandleActions(input);
            if (HomeActions.ForShelfInput(input) is HomeAction action)
            {
                Activate(action);
                return true;
            }

            if (input.Action == NagiAction.MoveDown)
            {
                if (input.Kind == InputKind.Press && model.Games.Count > 0)
                {
                    FocusRandom(randomAt);
                }

                return true;
            }

            if (input.Action == NagiAction.Back && input.Kind == InputKind.Press) FocusCover(index);
            var direction = input.Action == NagiAction.MoveLeft || input.Action == NagiAction.MoveRight;
            if (direction && input.Kind == InputKind.Release) EndHeldMove(input);
            if (input.Kind == InputKind.Release || !direction) return true;
            if (input.Kind == InputKind.Press)
            {
                heldFrom = index;
                meter.Start();
            }

            Step(input.Action == NagiAction.MoveLeft ? -1 : 1, input.Kind == InputKind.Repeat);
            return true;
        }

        private bool HandleActions(NagiInput input)
        {
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            switch (input.Action)
            {
                case NagiAction.MoveLeft:
                    FocusRandom(randomAt - 1);
                    break;
                case NagiAction.MoveRight:
                    FocusRandom(randomAt + 1);
                    break;
                case NagiAction.MoveUp:
                    FocusCover(index);
                    break;
                case NagiAction.Back:
                    if (press) FocusCover(index);
                    break;
                case NagiAction.Confirm:
                    if (!press) break;
                    if (randomAt == 0) random?.Open();
                    else if (randomAt <= filters.Count) collections?.Open(filters[randomAt - 1]);
                    break;
            }

            return true;
        }

        private void BuildFilters()
        {
            if (collections == null) return;
            var focused = onActions && randomAt > 0 && randomAt <= filters.Count ? filters[randomAt - 1].Key : null;
            var next = collections.Filters("platform", "source");
            if (next.Select(f => f.Key + f.Name + f.Line).SequenceEqual(filters.Select(f => f.Key + f.Name + f.Line)))
            {
                // Same cards; only which games they hold may have moved.
                for (var i = 0; i < next.Count; i++) filters[i].Games = next[i].Games;
                return;
            }

            filters = next;
            filterTop = Math.Max(0, Math.Min(filterTop, filters.Count - FiltersAcross));
            ShowFilters();
            if (focused == null || !host.IsKeyboardFocusWithin || CollectionOpen) return;
            var at = filters.FindIndex(f => f.Key == focused);
            host.UpdateLayout();
            FocusRandom(at < 0 ? 0 : at + 1);
        }

        private void ShowFilters() => model.Filters.ReplaceAll(filters.Skip(filterTop).Take(FiltersAcross).ToList());

        private List<Button> RandomCards()
        {
            var row = VisualTree.Named<FrameworkElement>(host, RandomName);
            return row == null ? new List<Button>() : VisualTree.Descendants(row).OfType<Button>().ToList();
        }

        // 0 is the fixed card; then every filter, of which seven are in view.
        private void FocusRandom(int at)
        {
            var wanted = Math.Max(0, Math.Min(filters.Count, at));
            if (wanted > 0)
            {
                var from = filterTop;
                if (wanted - 1 < filterTop) filterTop = wanted - 1;
                else if (wanted - 1 >= filterTop + FiltersAcross) filterTop = wanted - FiltersAcross;
                if (from != filterTop)
                {
                    ShowFilters();
                    host.UpdateLayout();
                }
            }

            var cards = RandomCards();
            var view = wanted == 0 ? 0 : wanted - filterTop;
            if (view >= cards.Count) return;
            randomAt = wanted;
            cards[view].Focus();
        }

        // Resumes, installs or starts, as the game's state asks. Home's button and Library's covers share it.
        internal void Play(Guid gameId)
        {
            var game = api.Database.Games.Get(gameId);
            if (game == null) return;
            if (game.IsRunning) running.Resume(game.Id);
            else if (!game.IsInstalled) api.InstallGame(game.Id);
            else api.StartGame(game.Id);
            NagiLog.Info("Play: " + game.Name);
        }

        private void Activate(HomeAction action)
        {
            var game = model.Selected?.Game;
            if (game == null) return;
            switch (action)
            {
                case HomeAction.Details:
                    SheetRequested?.Invoke(game.Id);
                    break;
                case HomeAction.GameMenu:
                    playnite?.OpenGameMenu(game.Id, () => Focus(DispatcherPriority.ContextIdle));
                    NagiLog.Info("Home: game menu of " + game.Name);
                    break;
            }
        }

        // A click on a cover opens its sheet.
        private void OnClicked(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is FrameworkElement element)) return;
            if (element.DataContext is CollectionFilter filter) collections?.Open(filter);
            else if (element.DataContext is HomeModel && element.Tag as string == "NagiRandom") random?.Open();
            else if (element.DataContext is HomeGame game && model.Games.Contains(game)) SheetRequested?.Invoke(game.Game.Id);
        }

        private void EndHeldMove(NagiInput input)
        {
            if (settle.IsEnabled) ShowSelected();
            var stats = meter.Stop(motion.FrameRate);
            var moved = heldFrom < 0 ? 0 : Math.Abs(index - heldFrom);
            heldFrom = -1;
            if (moved < 2) return;
            var managedMb = GC.GetTotalMemory(false) / (1024 * 1024);
            NagiLog.Info($"Frames: held {input.Button} for {stats.Seconds:0.0} s across {moved} games, {stats}; managed memory {managedMb} MB");
        }

        private void BuildTabs(TabSource source)
        {
            var previous = tabs.ToDictionary(t => t.Key);
            tabSource = source;
            tabs = LibraryFilters.BuildTabs(api, source, home: true).Select(CreateTab).ToList();
            foreach (var tab in tabs)
            {
                if (!previous.TryGetValue(tab.Key, out var old)) continue;
                tab.RememberedGame = old.RememberedGame;
                tab.RememberedIndex = old.RememberedIndex;
            }

            model.Tabs.Clear();
        }

        private ShelfTab CreateTab(GameTab tab)
        {
            switch (tab.Key)
            {
                case "JumpBackIn":
                    return BuiltInTab(tab.Key, tab.DisplayLabel, "NagiCoreTextHomeLibraryEmpty", HomeShelves.JumpBackIn, g => !g.Hidden);
                case "Installed":
                    return BuiltInTab(tab.Key, tab.DisplayLabel, "NagiCoreTextNoGamesAreInstalled", HomeShelves.Installed, HomeShelves.IsInstalled);
                case "Favorites":
                    return BuiltInTab(tab.Key, tab.DisplayLabel, "NagiCoreTextHomeFavoritesEmpty",
                        HomeShelves.Favorites, HomeShelves.IsFavorite);
                case "NeverPlayed":
                    return BuiltInTab(tab.Key, tab.DisplayLabel, "NagiCoreTextHomeAllGamesPlayed", HomeShelves.NeverPlayed, HomeShelves.IsUnplayed);
                default:
                    var preset = tab.Preset;
                    var filter = preset.Settings ?? new FilterPresetSettings();
                    return new ShelfTab(tab.Key, tab.Label, "NagiCoreTextNoGamesMatchThisFilter",
                        games => HomeShelves.Preset(api.Database.GetFilteredGames(filter), filter.Hidden, preset.SortingOrder, preset.SortingOrderDirection),
                        () => api.Database.GetFilteredGames(filter).Count(g => filter.Hidden || !g.Hidden), PickTab);
            }
        }

        private ShelfTab BuiltInTab(string key, string label, string emptyMessage, Func<IEnumerable<Game>, List<Game>> shelf,
            Func<Game, bool> matches) =>
            new ShelfTab(key, label, emptyMessage, shelf, () => api.Database.Games.Count(matches), PickTab);

        public void ApplyTabs(TabSource source)
        {
            if (currentTab == null || tabSource == source) return;
            RememberTab();
            var key = currentTab.Key;
            BuildTabs(source);
            SelectTab(tabs.FirstOrDefault(t => t.Key == key) ?? tabs[0]);
            if (currentTab.Key != key) Load(currentTab.RememberedGame, currentTab.RememberedIndex);
            CountTabs();
        }

        private void QueueRecount(List<Guid> updated = null) => host.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (updated != null) updatedGames.UnionWith(updated);
            recount.Stop();
            recount.Start();
        }));

        private void OnLibraryChanged()
        {
            recount.Stop();
            CountTabs();
            BuildFilters();
            var games = currentTab.Games(api.Database.Games);
            var changed = games.Any(g => updatedGames.Contains(g.Id)) ||
                !games.Select(g => g.Id).SequenceEqual(model.Games.Select(g => g.Game.Id));
            updatedGames.Clear();
            if (!changed) return;

            var restoreFocus = host.IsKeyboardFocusWithin;
            Load(model.Selected?.Game.Id, index, games);
            if (restoreFocus) Focus();
        }

        private void CountTabs()
        {
            var watch = Stopwatch.StartNew();
            foreach (var tab in tabs)
                tab.Count = LibraryFilters.CountGames(tab.Label, tab.CountGames);
            UpdateVisibleTabs();
            NagiLog.Info($"Home: counted {tabs.Count} shelves in {watch.ElapsedMilliseconds} ms");
        }

        private void UpdateVisibleTabs() => LibraryFilters.UpdateVisible(tabs, model.Tabs, currentTab, t => t.Count);

        private void SelectTab(ShelfTab tab)
        {
            if (currentTab != null) currentTab.IsCurrent = false;
            currentTab = tab;
            currentTab.IsCurrent = true;
            UpdateVisibleTabs();
        }

        private void StepTab(int by)
        {
            var at = model.Tabs.IndexOf(requestedTab ?? currentTab);
            PickTab(model.Tabs[LibraryFilters.Step(at, model.Tabs.Count, by)]);
        }

        private void RememberTab()
        {
            currentTab.RememberedGame = model.Selected?.Game.Id;
            currentTab.RememberedIndex = index;
        }

        // Each tab restores its own shelf position before the new results enter.
        private void PickTab(ShelfTab tab)
        {
            if (tab == (requestedTab ?? currentTab) || !model.Tabs.Contains(tab)) return;
            requestedTab = tab;
            categoryResults.Switch(() =>
            {
                requestedTab = null;
                if (tab == currentTab || !model.Tabs.Contains(tab)) return;
                RememberTab();
                SelectTab(tab);
                snapShelf = true;
                try { Load(tab.RememberedGame, tab.RememberedIndex); }
                finally { snapShelf = false; }
                if (host.IsVisible && playnite?.DetailsOpen != true && playnite?.GameStatusOpen != true) Focus();
            }, VisualTree.Named<FrameworkElement>(host, "NagiHomeResults"));
        }

        private void Load(Guid? keep = null, int fallback = 0, List<Game> games = null)
        {
            var tab = currentTab;
            games = games ?? tab.Games(api.Database.Games);
            var shelf = games.Select(game => new HomeGame(game, key => host.TryFindResource(key) as Geometry)
            {
                LogoPath = HomeGame.LogoPathFor(api, game)
            }).ToList();
            var target = HomeShelves.IndexToKeep(games.Select(game => game.Id).ToList(), keep, fallback);
            LoadCovers(shelf, target);
            model.Games.ReplaceAll(shelf);
            NagiLog.Info($"Home: {model.Games.Count} games in {tab.Label}");
            if (squareTiles) squares?.Prefer(games);
            LoadTrophies();
            LoadTimes();
            if (model.Games.Count == 0)
            {
                model.Selected = null;
                textVersion++;
                settle?.Stop();
                onActions = false;
                index = 0;
                model.Info = null;
                model.EmptyMessage = tab.EmptyMessage;
                ShowArt(null);
                ShelfHintsChanged?.Invoke();
                return;
            }

            model.EmptyMessage = null;
            Select(target, false);
        }

        private string FullPath(string databasePath) =>
            string.IsNullOrEmpty(databasePath) ? null : api.Database.GetFullFilePath(databasePath);

        // A square tile shows the top of the cover at the tile's width, so covers are decoded larger then.
        private void LoadCovers(IList<HomeGame> games, int selected)
        {
            var version = Interlocked.Increment(ref coverVersion);
            var square = squareTiles && squares != null;
            var width = square ? SquareDecodeWidth : CoverDecodeWidth;
            var pending = games.Select((game, at) =>
            {
                var cover = FullPath(game.Game.CoverImage);
                var tile = square ? squares.FileFor(game.Game.Id) : null;
                var coverKey = CoverKey(cover, width);
                var tileKey = CoverKey(tile, SquareDecodeWidth);
                var cachedCover = coverCache.Get(coverKey);
                game.Cover = cachedCover ?? game.Cover;
                if (tileKey != null) game.Square = coverCache.Get(tileKey);
                return new { Game = game, Cover = cover, Tile = tile, CoverKey = coverKey, TileKey = tileKey, At = at,
                    DecodeCover = coverKey != null && cachedCover == null,
                    DecodeTile = tileKey != null && game.Square == null };
            }).Where(item => item.DecodeCover || item.DecodeTile).OrderBy(item => Math.Abs(item.At - selected)).ToList();
            if (pending.Count == 0) return;
            Task.Run(() =>
            {
                foreach (var item in pending)
                {
                    if (version != Volatile.Read(ref coverVersion)) return;
                    var image = item.DecodeCover ? ArtLoader.Decode(item.Cover, width) : null;
                    var art = item.DecodeTile ? ArtLoader.Decode(item.Tile, SquareDecodeWidth) : null;
                    if (image == null && art == null) continue;
                    host.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        coverCache.Add(item.CoverKey, image);
                        coverCache.Add(item.TileKey, art);
                        if (version != coverVersion) return;
                        if (image != null) item.Game.Cover = image;
                        if (art != null) item.Game.Square = art;
                    }), DispatcherPriority.Background);
                }
            }).ContinueWith(t => NagiLog.Error("Home: covers failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private static string CoverKey(string path, int width)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? path + "|" + file.LastWriteTimeUtc.Ticks + "|" + width : null;
            }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public IList<Game> ShelfGames => model.Games.Select(g => g.Game).ToList();

        public ThemePreview ThemePreview()
        {
            var visibleCovers = PreviewCovers;
            var firstCover = Math.Max(0, Math.Min(index - 1, model.Games.Count - visibleCovers));
            var path = wantedArt ?? model.Art;
            var showArt = model.Selected != null && path != null && (!wantedArtIsCover || string.IsNullOrEmpty(settings()?.Wallpaper));
            var image = showArt && !artLoadTimedOut && path == previewArtPath ? previewArt : null;
            var preview = new ThemePreview(model.Selected, model.Games.Skip(firstCover), model.Tabs.ToArray(), model.EmptyMessage, image);
            if (showArt && image == null)
                _ = preview.LoadArt(path, ThemePreviewArtWidth);
            return preview;
        }

        // Home's row shows 2:3 covers whatever the tile setting says.
        public void ApplyTiles(NagiSettings current)
        {
        }

        private void SquareArrived(Guid id)
        {
            if (!squareTiles) return;
            var game = model.Games.FirstOrDefault(g => g.Game.Id == id);
            var path = game == null ? null : squares.FileFor(id);
            if (path == null) return;
            var key = CoverKey(path, SquareDecodeWidth);
            var version = coverVersion;
            Task.Run(() =>
            {
                var art = ArtLoader.Decode(path, SquareDecodeWidth);
                if (art == null) return;
                host.Dispatcher.BeginInvoke(new Action(() =>
                {
                    coverCache.Add(key, art);
                    if (version != coverVersion || !squareTiles) return;
                    game.Square = art;
                    FadeInSquare(game);
                }));
            });
        }

        private void FadeInSquare(HomeGame game)
        {
            var at = model.Games.IndexOf(game);
            if (at < 0 || !(Shelf?.ItemContainerGenerator.ContainerFromIndex(at) is DependencyObject container)) return;
            var layer = VisualTree.Descendants(container).OfType<FrameworkElement>().FirstOrDefault(e => e.Name == SquareLayerName);
            if (layer == null) return;
            var fade = motion.Paced(new DoubleAnimation(0, 1, motion.Profile.Focus) { EasingFunction = motion.MoveEase });
            fade.Freeze();
            layer.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void LoadTrophies()
        {
            var reader = achievements;
            if (reader == null) return;
            var games = model.Games.ToList();
            Task.Run(() =>
            {
                foreach (var game in games)
                {
                    var count = reader.For(game.Game.Id)?.Count;
                    if (count != null) host.Dispatcher.BeginInvoke(new Action(() => game.Trophies = count));
                }
            }).ContinueWith(t => NagiLog.Error("Home: trophies failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private void LoadTimes()
        {
            var reader = hltb;
            if (reader == null) return;
            var games = model.Games.ToList();
            Task.Run(() =>
            {
                foreach (var game in games)
                {
                    var times = reader.Read(game.Game.Id);
                    if (times == null) continue;
                    host.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        game.Beat = times;
                        game.ShowTimes(settings().HltbTimes);
                    }));
                }
            }).ContinueWith(t => NagiLog.Error("Home: HowLongToBeat times failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        public void ShowTimes(HltbTimes mode)
        {
            foreach (var game in model.Games) game.ShowTimes(mode);
        }

        internal void RefreshAgeRating() =>
            model.Info?.ApplyAgeRating(settings().ShowAgeRating, id => api.Database.AgeRatings.Get(id)?.Name);

        private void Step(int by, bool repeating)
        {
            var count = model.Games.Count;
            if (count == 0) return;
            var next = index + by;
            if (!repeating) next = (next % count + count) % count;
            Select(next, true, repeating);
        }

        private void Select(int wanted, bool focus, bool repeating = false)
        {
            if (model.Games.Count == 0) return;
            var next = Math.Max(0, Math.Min(model.Games.Count - 1, wanted));
            var selected = model.Games[next];
            var changed = selected != model.Selected;
            index = next;
            model.Selected = selected;
            model.Counter = (next + 1).ToString("00") + " / " + model.Games.Count.ToString("00");
            SlideShelf(repeating);
            if (focus) FocusCover(index);
            if (!changed) return;
            ShelfHintsChanged?.Invoke();
            if (!repeating)
            {
                ShowSelected();
                return;
            }

            HideText();
            settle.Stop();
            settle.Start();
        }

        private void ShowSelected()
        {
            settle?.Stop();
            artOf = model.Selected?.Game.Id ?? Guid.Empty;
            ShowArt(model.Selected);
            ShowText(model.Selected);
            ArtworkSelected?.Invoke(model.Selected?.Game);
        }

        internal Game SelectedGame => model.Selected?.Game;

        // The background of another page's game.
        internal void ShowArtOf(Game game)
        {
            if (game == null || host == null || game.Id == artOf) return;
            artOf = game.Id;
            ShowArt(new HomeGame(game, _ => null));
        }

        private void OnFocused(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is FrameworkElement element)) return;
            onActions = RandomTag.Equals(element.Tag);
            if (onActions)
            {
                var view = Math.Max(0, RandomCards().IndexOf(element as Button));
                randomAt = view == 0 ? 0 : filterTop + view;
            }
            if (!(element.DataContext is HomeGame game)) return;
            var focused = model.Games.IndexOf(game);
            if (focused >= 0 && focused != index) Select(focused, false);
        }

        private ItemsControl shelf;
        private ItemsControl Shelf => shelf ?? (shelf = VisualTree.Named<ItemsControl>(host, ShelfName));

        internal Guid? CoverAt(DependencyObject element)
        {
            if (!VisualTree.IsInside(host, element)) return null;
            var control = Shelf;
            var container = control == null ? null : ItemsControl.ContainerFromElement(control, element);
            return container is FrameworkElement cover && cover.IsVisible && cover.DataContext is HomeGame game
                ? game.Game.Id : (Guid?)null;
        }

        private void FocusCover(int at)
        {
            var shelf = Shelf;
            if (!(shelf?.ItemContainerGenerator.ContainerFromIndex(at) is DependencyObject container)) return;
            VisualTree.Descendants(container).OfType<Control>().FirstOrDefault(c => c.Focusable)?.Focus();
        }

        // Nine covers in view: the row moves only when the selection leaves them, and the rest stay hidden.
        private void SlideShelf(bool repeating)
        {
            var shelf = Shelf;
            if (shelf == null) return;
            var count = model.Games.Count;
            firstVisible = ShelfWindow.First(firstVisible, index, count);
            var move = motion.Profile.Slide && !snapShelf;
            var duration = repeating ? new Duration(TimeSpan.FromTicks(motion.Profile.Focus.TimeSpan.Ticks / 2)) : motion.Profile.Move;
            var missing = false;
            for (var i = 0; i < count; i++)
            {
                if (!(shelf.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container))
                {
                    missing = true;
                    continue;
                }

                var shown = i >= firstVisible && i < firstVisible + ShelfWindow.Across;
                model.Games[i].IsFront = i == index;
                Panel.SetZIndex(container, i == index ? 1 : 0);
                container.IsHitTestVisible = shown;
                Place(container, UIElement.OpacityProperty, shown ? 1 : 0, move, duration);
            }

            if (!(shelf.RenderTransform is TranslateTransform slide) || slide.IsFrozen)
            {
                slide = new TranslateTransform((shelf.RenderTransform as TranslateTransform)?.X ?? 0, 0);
                shelf.RenderTransform = slide;
            }

            Place(slide, TranslateTransform.XProperty, -firstVisible * ShelfWindow.Stride, move, duration);

            // Containers are made a moment after the games arrive.
            if (missing) shelf.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (model.Games.Count == count && shelf.ItemContainerGenerator.ContainerFromIndex(count - 1) != null) SlideShelf(false);
            }), DispatcherPriority.Loaded);
        }

        private void Place(DependencyObject target, DependencyProperty property, double value, bool animate, Duration duration)
        {
            var animatable = (IAnimatable)target;
            if (!animate)
            {
                animatable.BeginAnimation(property, null);
                target.SetValue(property, value);
                return;
            }

            var animation = motion.Paced(new DoubleAnimation(value, duration) { EasingFunction = motion.MoveEase });
            animation.Freeze();
            animatable.BeginAnimation(property, animation);
        }

        private void HideText()
        {
            textVersion++;
            var fadeOut = motion.Paced(new DoubleAnimation(0, new Duration(motion.Profile.TextDelay)) { EasingFunction = motion.MoveEase });
            VisualTree.Named<FrameworkElement>(host, InfoName)?.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        // The old text fades out while the new art starts; the new text follows once the art has a head start.
        private void ShowText(HomeGame game)
        {
            var version = ++textVersion;
            if (game != null) game.TrailerPath = GameTrailer.PathFor(api, game.Game);
            PrepareText(game);
            LoadReviews(game);
            Friends?.Apply(game);
            Counts?.Show(PlayerCounts.Home, game, model.Games.Select(g => g.Game).ToList(), game == null ? -1 : model.Games.IndexOf(game));
            var info = VisualTree.Named<FrameworkElement>(host, InfoName);
            if (info == null || model.Info == null)
            {
                if (info != null) entrance.Settle(info);
                model.Info = game;
                RefreshAgeRating();
                return;
            }

            var profile = motion.Profile;
            var fadeOut = motion.Paced(new DoubleAnimation(0, new Duration(profile.TextDelay)) { EasingFunction = motion.MoveEase });
            fadeOut.Completed += (s, e) =>
            {
                if (version != textVersion) return;
                model.Info = game;
                RefreshAgeRating();
                entrance.Play(info);
            };
            info.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private static void PrepareText(HomeGame game)
        {
            if (game == null) return;
            game.RefreshMeta(DateTime.Now);
            game.RefreshAction();
            game.LoadLogo();
        }

        private void LoadReviews(HomeGame game)
        {
            if (game == null || Reviews == null) return;
            Reviews.For(game.Game).ContinueWith(task =>
            {
                if (task.Status == TaskStatus.RanToCompletion && task.Result > 0)
                    host.Dispatcher.BeginInvoke(new Action(() => game.ShowReviews(task.Result)));
            });
        }

        private void ShowArt(HomeGame game)
        {
            var background = FullPath(game?.Game.BackgroundImage);
            var cover = FullPath(game?.Game.CoverImage);
            var kind = HomeShelves.ArtFor(ArtLoader.IsLocalFile(background), ArtLoader.IsLocalFile(cover));
            wantedArtIsCover = kind == ArtKind.Cover;
            wantedArt = kind == ArtKind.Background ? background : kind == ArtKind.Cover ? cover : null;
            if (!artLoading) PassArt();
            Soften(wantedArt);
            Drift();
        }

        private const int SoftDecodeWidth = 480;
        private readonly PictureCache<BitmapSource> softCache = new PictureCache<BitmapSource>(32);
        private string softWanted;

        // The blur setting changed.
        public void RefreshBlur() => Soften(softWanted);

        private void Soften(string path)
        {
            softWanted = path;
            var blur = Math.Max(0, Math.Min(100, settings()?.HomeBlur ?? 40));
            model.SharpArtOpacity = blur == 0 ? 1 : 0;
            if (path == null || blur == 0)
            {
                model.SoftArt = null;
                return;
            }

            var key = blur + "|" + path;
            var known = softCache.Get(key);
            if (known != null)
            {
                model.SoftArt = known;
                return;
            }

            Task.Run(() =>
            {
                var art = ArtLoader.Decode(path, SoftDecodeWidth);
                if (art == null) return;
                var soft = GradientArt.Soften(art, blur);
                host.Dispatcher.BeginInvoke(new Action(() =>
                {
                    softCache.Add(key, soft);
                    if (softWanted == path && (settings()?.HomeBlur ?? 40) == blur) model.SoftArt = soft;
                }));
            }).ContinueWith(t => NagiLog.Error("Home: blurring the art failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        // Playnite's FadeImage loads each new source on its own task, so a slow picture asked for first can land after a
        // quick one asked for later and stay on screen. It gets one picture at a time: the next waits until the last
        // shows (one of its two Images takes it) or a second has passed.
        private void PassArt()
        {
            if (wantedArt == model.Art && wantedArtIsCover == model.ArtIsCover) return;
            var newPicture = wantedArt != model.Art;
            WatchArtImages();
            model.ArtIsCover = wantedArtIsCover;
            model.Art = wantedArt;
            if (!newPicture) return;
            artLoading = true;
            artTimeout.Stop();
            artTimeout.Start();
        }

        private void ArtShown()
        {
            if (!artLoading) return;
            artLoading = false;
            artTimeout.Stop();
            PassArt();
        }

        private void WatchArtImages()
        {
            foreach (var image in VisualTree.Descendants(artHost).OfType<Image>())
            {
                if (!watchedArtImages.Add(image)) continue;
                ImageSourceProperty.AddValueChanged(image, (s, e) =>
                {
                    if (!artLoadTimedOut && artLoading && image.Source != null)
                    {
                        previewArtPath = model.Art;
                        previewArt = image.Source;
                    }
                    ArtShown();
                });
            }
        }

        // The slow zoom is the one linear motion; it turns around at each new picture instead of jumping back.
        private void Drift()
        {
            if (!(VisualTree.Named<FrameworkElement>(artHost, ArtZoomName) is FrameworkElement zoom) || !(zoom.RenderTransform is ScaleTransform scale)) return;
            if (scale.IsFrozen)
            {
                scale = scale.Clone();
                zoom.RenderTransform = scale;
            }

            if (!motion.Profile.Zoom)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = 1;
                return;
            }

            var target = scale.ScaleX < (1 + ZoomedScale) / 2 ? ZoomedScale : 1.0;
            var animation = motion.Paced(new DoubleAnimation(target, ZoomDuration));
            animation.Freeze();
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }
    }
}
