using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;

namespace Artemis.Core
{
    public sealed class StoreTile : Observable
    {
        private bool isFocused;
        private bool inLibrary;
        private bool isHistoricalLow;
        private ImageSource picture;
        private Func<ImageSource> readPicture;

        public StoreTile(StoreGame game, bool owned)
        {
            Game = game;
            inLibrary = owned;
            PriceText = StoreText.Price(game);
            DiscountText = game.Discount > 0 && !game.IsFree ? "-" + game.Discount + "%" : game.FreeToKeep ? "-100%" : null;
        }

        public StoreGame Game { get; }
        public double Width => StoreGrid.TileWidth;
        public Thickness Margin => new Thickness(0, 0, StoreGrid.TileGap, 0);
        public string Name => Game.Name;
        public string PriceText { get; private set; }
        public string UpperName => (Name ?? "").ToUpper();
        public bool IsUpcoming { get; private set; }

        // A card of the releases calendar shows the day in place of a price.
        internal void ShowAsUpcoming()
        {
            if (!Game.ReleaseDate.HasValue) return;
            IsUpcoming = true;
            PriceText = Dates.Day(Game.ReleaseDate.Value, DateTime.Now);
        }
        public string OldPrice => Game.OldPrice;
        public bool HasOldPrice => !string.IsNullOrEmpty(Game.OldPrice);
        public string DiscountText { get; }
        public bool HasDiscount => DiscountText != null;
        public bool InLibrary
        {
            get => inLibrary;
            set
            {
                Set(ref inLibrary, value);
                Notify(nameof(BuyLabel));
            }
        }

        // The offers page: the focused card, its wide art and what its main button does.
        private bool isCurrent;
        private ImageSource heroArt;
        internal bool HeroAsked { get; set; }
        public bool IsCurrent { get => isCurrent; set => Set(ref isCurrent, value); }
        public ImageSource HeroArt { get => heroArt; set => Set(ref heroArt, value); }
        public string SavingText => HasDiscount ? StoreBentoText.Saving(DiscountText) : null;
        public string Edition => StoreBentoText.Edition;

        public string BuyLabel
        {
            get
            {
                switch (StorePageText.Main(Game, InLibrary))
                {
                    case StoreMainButton.Play: return StoreBentoText.Owned;
                    case StoreMainButton.GetItFree: return StoreBentoText.GetFree;
                    case StoreMainButton.ViewInSteam: return StoreBentoText.ViewOnSteam;
                    default: return StoreBentoText.BuyNow + (Game.Price != null ? " \u00b7 " + Game.Price : "");
                }
            }
        }
        public string InLibraryText => Words.Say("ArtemisCoreTextInLibrary");
        public bool IsHistoricalLow { get => isHistoricalLow; set => Set(ref isHistoricalLow, value); }
        public string HistoricalLowText => Words.Say("ArtemisCoreTextHistoricalLow");
        public ImageSource Picture
        {
            get
            {
                var read = readPicture;
                if (read == null) return picture;
                readPicture = null;
                return picture = read();
            }
            set
            {
                readPicture = null;
                Set(ref picture, value);
            }
        }

        internal void ReadPictureWhenBound(Func<ImageSource> read) => readPicture = read;
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }

        // The offers page's card: its art, the shade's colour, the critics' score and, on the large one, its text.
        private ImageSource art;
        private Brush shade;
        private Brush tint;
        private string score;
        private string description;
        private string genres;
        private bool isRinged;

        internal bool ArtAsked { get; set; }
        public ImageSource Art { get => art; set => Set(ref art, value); }
        public Brush Shade { get => shade; set => Set(ref shade, value); }
        public Brush TintBrush { get => tint; set => Set(ref tint, value); }
        public string Score { get => score; set => Set(ref score, value); }
        public string Description { get => description; set => Set(ref description, value); }
        // Over the price: the old one, or the genres of a game not out yet.
        public string TopLine => HasOldPrice ? OldPrice : genres;
        public bool HasOldTopLine => HasOldPrice;
        public string Genres
        {
            set
            {
                genres = value;
                Notify(nameof(TopLine));
            }
        }
        public string BuyText => StoreBentoText.Buy;
        public bool IsRinged { get => isRinged; set => Set(ref isRinged, value); }
    }

    public sealed class StoreRowView
    {
        public StoreRowView(StoreRow row)
        {
            Row = row;
            Title = row.TitleFromGames?.Invoke(row.Games) ?? row.Title;
        }

        public StoreRow Row { get; }
        public string Title { get; }
        public ObservableCollection<StoreTile> Tiles { get; } = new ObservableCollection<StoreTile>();
    }

    public sealed class StoreTabItem : Observable
    {
        private bool isCurrent;
        private bool isRinged;

        public bool IsRinged { get => isRinged; set => Set(ref isRinged, value); }

        public StoreTabItem(string name, Action pick)
        {
            Name = name;
            Text = StoreTabs.Label(name);
            Pick = new ActionCommand(pick);
        }

        public string Name { get; }
        public string Text { get; }
        public ICommand Pick { get; }
        public bool IsCurrent { get => isCurrent; set => Set(ref isCurrent, value); }
    }

    public sealed class StoreModel : Observable
    {
        private IReadOnlyList<StoreTabItem> tabs = new StoreTabItem[0];
        private string note;
        private string offline;
        private string wishlistSummary;
        private Visibility wishlistSlot = Visibility.Collapsed;
        private bool active;
        private StorePageModel page;
        private StoreSearchModel search;
        private StoreAllPricesModel allPrices;

        private StoreBentoModel bento;
        private bool isBento = true;

        public StoreBentoModel Bento { get => bento; set => Set(ref bento, value); }

        private StoreTile feature;
        private IReadOnlyList<StoreTile> shown = new StoreTile[0];
        private ImageSource backdrop;
        private bool buyFocused;
        private bool heartFocused;
        private bool onWishlist;
        private Visibility heartVisibility = Visibility.Collapsed;
        private string region;

        // The offers page: the focused game large, six cards of the tab under it.
        public StoreTile Feature { get => feature; set => Set(ref feature, value); }
        public IReadOnlyList<StoreTile> Shown { get => shown; set => Set(ref shown, value); }
        // Replaced only once the next game's art has loaded.
        public ImageSource Backdrop { get => backdrop; set => Set(ref backdrop, value); }
        public bool BuyFocused { get => buyFocused; set => Set(ref buyFocused, value); }
        public bool HeartFocused { get => heartFocused; set => Set(ref heartFocused, value); }
        public bool OnWishlist { get => onWishlist; set => Set(ref onWishlist, value); }
        public Visibility HeartVisibility { get => heartVisibility; set => Set(ref heartVisibility, value); }
        public string Region { get => region; set => Set(ref region, value); }

        public bool IsBento
        {
            get => isBento;
            set
            {
                Set(ref isBento, value);
                Notify(nameof(RowsVisibility));
                Notify(nameof(BentoVisibility));
            }
        }

        public Visibility RowsVisibility => isBento ? Visibility.Collapsed : Visibility.Visible;
        public Visibility BentoVisibility => isBento ? Visibility.Visible : Visibility.Collapsed;

        public string Title => Words.Say("ArtemisCoreTextStore");
        public ICommand Back { get; internal set; }
        public IReadOnlyList<StoreTabItem> Tabs { get => tabs; set => Set(ref tabs, value); }
        public ObservableCollection<StoreRowView> Rows { get; } = new ObservableCollection<StoreRowView>();
        public string Note { get => note; set => Set(ref note, value); }
        public string WishlistSummary { get => wishlistSummary; set => Set(ref wishlistSummary, value); }
        public Visibility WishlistSlot { get => wishlistSlot; set => Set(ref wishlistSlot, value); }
        public string Offline { get => offline; set => Set(ref offline, value); }
        public bool Active { get => active; set => Set(ref active, value); }
        public StorePageModel Page { get => page; set => Set(ref page, value); }
        public StoreSearchModel Search { get => search; set => Set(ref search, value); }
        public StoreAllPricesModel AllPrices { get => allPrices; set => Set(ref allPrices, value); }
    }

    public static class StoreText
    {
        public static string Price(StoreGame game)
        {
            if (game.IsFree) return Words.Say("ArtemisCoreTextFree");
            if (game.Price != null) return game.Price;
            return string.IsNullOrWhiteSpace(game.Release) ? Words.Say("ArtemisCoreTextComingSoon") : game.Release;
        }

        public static string WishlistSummary(int count) => count == 0 ? null
            : count == 1 ? Words.Say("ArtemisCoreText1WishlistGameOnSale") : Words.Say("ArtemisCoreText0WishlistGamesOnSale", count);

        public static string Offline(DateTime savedAt) => Words.Say("ArtemisCoreTextOfflinePricesFrom0", Dates.Day(savedAt, DateTime.Now));
    }

    public static class StoreGrid
    {
        internal const double TileWidth = 260;
        internal const double TileGap = 32;
        internal const double TileStride = TileWidth + TileGap;

        public static int Nearest(int fromIndex, double fromOffset, int toCount, double toOffset)
        {
            if (toCount <= 0) return 0;
            var target = fromIndex + (toOffset - fromOffset) / TileStride;
            return (int)Math.Max(0, Math.Min(toCount - 1, Math.Round(target)));
        }

        public static bool WantsMore(int index, int count, int within = 5) => count > 0 && index >= count - within;

        public static List<StoreGame> TakeUnseen(IEnumerable<StoreGame> games, HashSet<int> shown) =>
            games.Where(game => shown.Add(game.AppId)).ToList();

        public static async Task<List<StoreGame>> MoreUnseen(StoreRow row, HashSet<int> shown, Func<Task<int>> read,
            Func<bool> isCurrent)
        {
            while (row.More && isCurrent())
            {
                var before = row.Games.Count;
                if (await read() < 0 || !isCurrent()) break;
                var games = TakeUnseen(row.Games.Skip(before), shown);
                if (games.Count > 0) return games;
            }

            return new List<StoreGame>();
        }

        // The rows that may join the shown ones: in the tab's order, each after every row above it has answered, empty
        // ones left out.
        public static List<StoreRow> Joinable(IEnumerable<StoreRow> rows, ICollection<StoreRow> settled, ICollection<StoreRow> shown)
        {
            var join = new List<StoreRow>();
            foreach (var row in rows)
            {
                if (!settled.Contains(row)) break;
                if (!shown.Contains(row) && row.Games.Count > 0) join.Add(row);
            }

            return join;
        }
    }

    // The Store section (ArtemisStoreHost, shown through ArtemisLive.StoreVisibility): Steam's store in tabs of rows. LB/RB change
    // tab; A opens a game's store page. Rows load one after another in the tab's order and join the end of the list as
    // they come; genre rows go one at a time, so a tab of 22 searches doesn't make Steam turn Artemis away.
    public sealed class StoreScreen
    {
        public const string HostName = "ArtemisStoreHost";
        public const string FocusName = "ArtemisStoreFocus";
        public const string RowsName = "ArtemisStoreRows";
        public const string RowsScrollName = "ArtemisStoreRowsScroll";
        public const string ShotsName = "ArtemisStoreShots";
        public const string PricesListName = "ArtemisStorePricesList";
        public const string ResultsName = "ArtemisStoreResults";
        private const int TileDecodeWidth = 420;
        private const int CardDecodeWidth = 640;
        private const int HeroDecodeWidth = 1920;
        private const int CardsShown = 6;
        // The focused button over the cards: -1 none, 0 buy, 1 wishlist.
        private int button = -1;
        private bool wishing;
        // Focus is on the tab strip, not on a card.
        private bool inTabs;
        private int bentoIndex;
        private int bentoFirst;
        private const double Room = 10;

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly StoreClient client;
        private readonly StoreLists lists;
        private readonly StorePictures pictures;
        private readonly Func<string> chosenCountry;
        private readonly Func<bool> signedIn;
        private readonly Func<bool> keyshops;
        private readonly StoreModel model = new StoreModel();
        private readonly SemaphoreSlim steam = new SemaphoreSlim(4);
        private readonly HashSet<StoreRow> loading = new HashSet<StoreRow>();
        private Task genreChain = Task.FromResult(0);

        // A tab of genre searches sent back to back gets Artemis turned away (429).
        private static readonly TimeSpan GenreGap = TimeSpan.FromSeconds(1);

        private sealed class TabRows
        {
            public TabRows(List<StoreRow> rows) { Rows = rows; }

            public List<StoreRow> Rows { get; }
            public List<StoreRowView> Views { get; } = new List<StoreRowView>();
            public HashSet<StoreRow> Placed { get; } = new HashSet<StoreRow>();
            public HashSet<int> AppIds { get; } = new HashSet<int>();
        }

        private readonly Dictionary<string, TabRows> tabRows = new Dictionary<string, TabRows>();
        private readonly Dictionary<string, DateTime> tabLoadedAt = new Dictionary<string, DateTime>();
        private readonly HashSet<StoreRow> paging = new HashSet<StoreRow>();
        private readonly HashSet<StoreRow> settled = new HashSet<StoreRow>();
        private readonly Dictionary<string, ImageSource> decoded = new Dictionary<string, ImageSource>();
        private readonly Dictionary<string, List<StoreTile>> loadingPictures = new Dictionary<string, List<StoreTile>>();
        private bool placementQueued;
        private ContentControl host;
        private MotionPublisher motion;
        private FrameworkElement focusElement;
        private ItemsControl rowsControl;
        private ScrollViewer rowsScroll;
        private StoreTile focusedTile;
        private bool bringQueued;
        private StoreCatalog catalog;
        private StoreOwned owned = new StoreOwned();
        private int libraryVersion = 1;
        private int ownedVersion;
        private List<StoreGenre> forYou;
        private string country;
        private int tabIndex;
        private int rowIndex;
        private int tileIndex;
        private int generation;
        private bool awaitingRefresh;

        public StoreScreen(IPlayniteAPI api, LiveState live, StoreClient client, StoreLists lists, StorePictures pictures,
            Func<string> chosenCountry, Func<bool> signedIn, StoreWishlist wishlist, PlayerCounts counts, InputRouter input,
            StorePrices prices = null, StoreShops shops = null, Func<bool> keyshops = null)
        {
            this.api = api;
            Prices = prices;
            Shops = shops;
            this.keyshops = keyshops ?? (() => true);
            this.live = live;
            this.client = client;
            this.lists = lists;
            this.pictures = pictures;
            this.chosenCountry = chosenCountry;
            this.signedIn = signedIn;
            Wishlist = wishlist;
            Page = new StorePage(live, client, pictures, counts, game => owned.Find(game), Dispatcher.CurrentDispatcher, wishlist, signedIn,
                prices, this.keyshops);
            Page.WishlistChanged += ForgetWishlist;
            Search = new StoreSearch(live, client, () => Country, game => owned.Has(game), PreparePictures, input,
                () => IsShown && !Page.IsOpen && Application.Current?.MainWindow?.IsActive == true, Dispatcher.CurrentDispatcher);
            Search.Changed += () =>
            {
                if (Search.IsOpen && model.Search == null) RevealLayer("ArtemisStoreSearch");
                model.Search = Search.IsOpen ? Search.Model : null;
                BringResultIntoView(Search.ResultIndex);
                FocusMoved?.Invoke();
            };
            Search.ResultRequested += tile => Page.Open(tile, Country);
            Page.Changed += () =>
            {
                if (model.Page != Page.Model) live.BackLabel = PageBackLabel;
                if (Page.Model != null && model.Page != Page.Model)
                {
                    RevealLayer("ArtemisStorePage");
                    shotFirst = 0;
                    BringShotIntoView(0, true);
                }
                model.Page = Page.Model;
                BringShotIntoView(Page.ShotIndex, Page.Model?.TrailerFocused == true);
                FocusMoved?.Invoke();
            };
            AllPrices = new StoreAllPrices(live, shops, Dispatcher.CurrentDispatcher);
            model.Back = new ActionCommand(() =>
            {
                if (Page.IsOpen) Handle(new ArtemisInput(PadButton.B, ArtemisAction.Back, InputKind.Press, InputSource.Keyboard));
            });
            Page.AllPricesRequested += page =>
            {
                AllPrices.Open(page, Country);
                ShowPricesCover(AllPrices.Model);
            };
            AllPrices.Changed += () =>
            {
                live.BackLabel = AllPrices.Model.Page.Name;
                if (model.AllPrices != AllPrices.Model) RevealLayer("ArtemisStorePrices");
                model.AllPrices = AllPrices.Model;
                BringOfferIntoView(AllPrices.Focus);
                FocusMoved?.Invoke();
            };
            AllPrices.Closed += () =>
            {
                live.BackLabel = PageBackLabel;
                model.AllPrices = null;
                FocusMoved?.Invoke();
            };
            Page.Closed += _ =>
            {
                live.BackLabel = null;
                model.Page = null;
                if (IsFromFriends)
                {
                    IsFromFriends = false;
                    live.StoreVisibility = Visibility.Collapsed;
                    FriendPageClosed?.Invoke();
                    return;
                }

                Search.Resume();
                if (!tabRows.ContainsKey(CurrentTab)) OpenTab(tabIndex, false);
                else
                {
                    ShowFocus();
                    PreloadWishlist();
                }
            };
            live.StoreVisibility = Visibility.Collapsed;
        }

        public StoreWishlist Wishlist { get; }

        public StorePrices Prices { get; }

        public StoreShops Shops { get; }

        public StorePage Page { get; }

        public StoreAllPrices AllPrices { get; }

        public StoreSearch Search { get; }

        public event Action SteamStoreRequested;

        // The offers page's main button: the game's page on Steam.
        public event Action<StoreGame> BuyRequested;

        public event Action FocusMoved;

        public bool IsShown { get; private set; }

        internal bool IsFromFriends { get; private set; }

        internal event Action FriendPageClosed;

        private string PageBackLabel => IsFromFriends ? Words.Say("ArtemisCoreTextFriends") : Words.Say("ArtemisCoreTextStore");

        public StoreModel Model => model;

        public StoreOwned Owned => owned;

        public string Country => country ?? Currency.Country;

        public StoreCurrency Currency => StoreCurrencies.For(chosenCountry(), StoreCurrencies.WindowsRegion());

        public bool AtTop => !AllPrices.IsOpen && !Page.IsOpen && !Search.IsOpen && OnTabs;

        private bool OnTabs => inTabs || model.Rows.Count == 0 || model.IsBento && model.Bento == null;

        public HintPlace HintPlace => AllPrices.IsOpen ? AllPrices.HintPlace : Page.IsOpen ? Page.HintPlace : Search.IsOpen ? Search.HintPlace : HintPlace.Store;

        public string HintAction => !AllPrices.IsOpen && Page.IsOpen ? Page.HintActionKey : null;

        private string CurrentTab => tabIndex < model.Tabs.Count ? model.Tabs[tabIndex].Name : StoreTabs.All[0];

        public void Attach(Window window, MotionPublisher publisher)
        {
            motion = publisher;
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null)
            {
                ArtemisLog.Info($"Store: the theme has no {HostName}");
                return;
            }

            host.Content = model;
            var initialCountry = Country;
            _ = Task.Run(() => lists.Read(initialCountry));
            api.Database.Games.ItemCollectionChanged += (s, e) => Interlocked.Increment(ref libraryVersion);
            api.Database.Games.ItemUpdated += (s, e) => Interlocked.Increment(ref libraryVersion);
        }

        private void RevealLayer(string name)
        {
            if (host == null) return;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                var layer = VisualTree.Named<FrameworkElement>(host, name);
                if (layer?.IsVisible == true) motion.Reveal(layer, y: 14, opacity: 0.45, duration: motion.Profile.Move);
            }), DispatcherPriority.Loaded);
        }

        private void FindFocusElement()
        {
            var found = host == null ? null : VisualTree.Named<FrameworkElement>(host, FocusName);
            if (found == null || found == focusElement) return;
            focusElement = found;
            focusElement.IsKeyboardFocusWithinChanged += (s, e) => 
            {
                model.Active = focusElement.IsKeyboardFocusWithin;
                Search.Model.Active = model.Active;
                Ring();
            };
        }

        internal void OpenFromFriend(RecentGameRow row)
        {
            AllPrices.Close();
            Page.Close();
            Search.Close();
            BuildOwned();
            IsFromFriends = true;
            live.StoreVisibility = Visibility.Visible;
            var tile = new StoreTile(new StoreGame { AppId = row.AppId, Name = row.Name }, false) { Picture = row.Picture };
            Page.Open(tile, Country, loadOffer: true);
            Focus();
        }

        // The Hub's offer: its page over the Store.
        internal void OpenDeal(StoreGame game, ImageSource picture)
        {
            AllPrices.Close();
            Page.Close();
            Search.Close();
            BuildOwned();
            Page.Open(new StoreTile(game, owned.Has(game)) { Picture = picture }, Country, loadOffer: true);
            Focus();
        }

        internal void CloseFriendPage()
        {
            if (!IsFromFriends) return;
            AllPrices.Close();
            Page.Close();
        }

        public void Show(bool shown)
        {
            if (IsShown == shown) return;
            IsShown = shown;
            awaitingRefresh = shown;
            if (shown)
            {
                inTabs = false;
                button = -1;
            }
            live.StoreVisibility = shown ? Visibility.Visible : Visibility.Hidden;
        }

        internal bool ResumeDisplayedTab()
        {
            var tab = CurrentTab;
            if (model.Rows.Count == 0 || catalog == null || ownedVersion != Volatile.Read(ref libraryVersion)
                || country != Currency.Country || signedIn() != (model.WishlistSlot == Visibility.Visible)
                || !tabLoadedAt.TryGetValue(tab, out var loaded) || DateTime.UtcNow - loaded > StoreClient.Fresh
                || !tabRows.TryGetValue(tab, out var state) || state.Views.Count != model.Rows.Count
                || state.Rows.Any(row => !settled.Contains(row) || row.Games.Count > 0 && !state.Placed.Contains(row)))
                return false;

            awaitingRefresh = false;
            return true;
        }

        internal void RefreshAfterSwitch()
        {
            awaitingRefresh = false;
            BuildOwned();
            var currency = Currency;
            if (catalog == null || country != currency.Country) Restart(currency.Country);
            PrepareTabs();
            OpenTab(tabIndex, false);
        }

        // The first tab's lists and first pictures, fetched before the Store is visited (and again once stale).
        public void Preload()
        {
            if (host == null || IsShown || Page.IsOpen) return;
            BuildOwned();
            var currency = Currency;
            if (catalog == null || country != currency.Country) Restart(currency.Country);
            PrepareTabs();
            var tab = CurrentTab;
            if (tabLoadedAt.TryGetValue(tab, out var at) && DateTime.UtcNow - at <= StoreClient.Fresh) return;
            model.Rows.Clear();
            BuildBento();
            OpenTab(tab, changed: false, display: false);
        }

        private void PrepareTabs()
        {
            var connected = signedIn();
            model.WishlistSlot = connected ? Visibility.Visible : Visibility.Collapsed;
            var offered = StoreTabs.Offered(connected);
            if (model.Tabs.Count != offered.Count)
            {
                var current = CurrentTab;
                model.Tabs = offered.Select((tab, index) => new StoreTabItem(tab, () => OpenTab(index, true))).ToList();
                tabIndex = Math.Max(0, model.Tabs.ToList().FindIndex(t => t.Name == current));
            }
        }

        // Artemis settings changed: a new currency loads every row again in its prices.
        public void Apply()
        {
            Page.ShowPrices();
            if (catalog == null || Currency.Country == country) return;
            Restart(Currency.Country);
            if (IsShown) OpenTab(tabIndex, false);
        }

        // Currency or Steam sign-in changed: everything is fetched again.
        public void Restart(string newCountry)
        {
            country = newCountry;
            generation++;
            // First entry can open Search before the deferred catalog initialization.
            if (catalog != null)
            {
                AllPrices.Close();
                Page.Close();
                Search.Close();
            }
            catalog = new StoreCatalog(client, () => Country, game => owned.Has(game), () => Wishlist != null ? Wishlist.Read() : Task.FromResult<List<int>>(null), () => seeds);
            client.Forget();
            model.WishlistSummary = null;
            tabRows.Clear();
            tabLoadedAt.Clear();
            settled.Clear();
            loading.Clear();
            paging.Clear();
            model.Rows.Clear();
            BuildBento();
            model.Offline = null;
            ArtemisLog.Info("Store: prices for " + newCountry);
        }

        public void Focus()
        {
            FindFocusElement();
            if (focusElement == null)
            {
                host?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsShown && !IsFromFriends) return;
                    FindFocusElement();
                    if (focusElement != null) Focus();
                }), DispatcherPriority.Loaded);
                return;
            }

            focusElement.Focus();
            Keyboard.Focus(focusElement);
            ShowFocus();
        }

        public bool Handle(ArtemisInput input)
        {
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            if (AllPrices.IsOpen)
            {
                AllPrices.Handle(input);
                return true;
            }

            if (Page.IsOpen)
            {
                Page.Handle(input);
                return true;
            }

            if (Search.IsOpen)
            {
                Search.Handle(input);
                return true;
            }

            switch (input.Action)
            {
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    if (OnTabs) MoveOnTabs(input.Action);
                    else if (model.IsBento) MoveOnCards(input.Action);
                    else Move(input.Action);
                    break;
                case ArtemisAction.PreviousTab:
                case ArtemisAction.NextTab:
                    if (press) OpenTab(tabIndex + (input.Action == ArtemisAction.NextTab ? 1 : -1), true);
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (model.IsBento && !inTabs && button == 0) Buy();
                    else if (model.IsBento && !inTabs && button == 1) ToggleWish();
                    else if (Focused() is StoreTile tile) Page.Open(tile, Country);
                    break;
                case ArtemisAction.GameMenu:
                    if (press) Search.Open();
                    break;
                case ArtemisAction.Search:
                    if (press) SteamStoreRequested?.Invoke();
                    break;
            }

            return true;
        }

        public StoreTile Focused()
        {
            if (inTabs) return null;
            if (model.IsBento)
                return model.Bento != null && bentoIndex < model.Bento.Cards.Count ? model.Bento.Cards[bentoIndex] : null;
            return rowIndex < model.Rows.Count && tileIndex < model.Rows[rowIndex].Tiles.Count ? model.Rows[rowIndex].Tiles[tileIndex] : null;
        }

        private void MoveOnTabs(ArtemisAction action)
        {
            if (action == ArtemisAction.MoveLeft || action == ArtemisAction.MoveRight)
            {
                inTabs = true;
                OpenTab(tabIndex + (action == ArtemisAction.MoveRight ? 1 : -1), true);
                ShowFocus();
            }
            else if (action == ArtemisAction.MoveDown && model.Rows.Count > 0)
            {
                inTabs = false;
                if (model.IsBento) button = 0;
                ShowFocus();
            }
        }

        // The cards at the foot, the two buttons above them, the tabs above those.
        private void MoveOnCards(ArtemisAction action)
        {
            var count = model.Bento.Cards.Count;
            if (button >= 0)
            {
                if (action == ArtemisAction.MoveLeft) button = 0;
                else if (action == ArtemisAction.MoveRight && model.HeartVisibility == Visibility.Visible) button = 1;
                else if (action == ArtemisAction.MoveUp)
                {
                    button = -1;
                    inTabs = true;
                }
                else if (action == ArtemisAction.MoveDown) button = -1;
            }
            else if (action == ArtemisAction.MoveLeft) bentoIndex = Math.Max(0, bentoIndex - 1);
            else if (action == ArtemisAction.MoveRight) bentoIndex = Math.Min(count - 1, bentoIndex + 1);
            else if (action == ArtemisAction.MoveUp) button = 0;

            ShowFocus();
            if (!inTabs && StoreGrid.WantsMore(bentoIndex, count) && model.Rows.Count > 0)
                _ = More(model.Rows[model.Rows.Count - 1]);
        }

        private void Buy()
        {
            var tile = model.Feature;
            if (tile == null) return;
            if (tile.InLibrary) Page.Open(tile, Country);
            else BuyRequested?.Invoke(tile.Game);
        }

        private async void ToggleWish()
        {
            var tile = model.Feature;
            if (tile == null || wishing || Wishlist == null || model.HeartVisibility != Visibility.Visible) return;
            wishing = true;
            try
            {
                var now = await Wishlist.Toggle(tile.Game.AppId);
                if (now == null) Page.RefuseWishlist();
                else if (model.Feature == tile) model.OnWishlist = now.Value;
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Store: the wishlist didn't change", error);
            }
            finally
            {
                wishing = false;
            }
        }

        private async void ShowHeart(StoreTile tile)
        {
            var offered = Wishlist != null && signedIn() && !tile.InLibrary;
            model.HeartVisibility = offered ? Visibility.Visible : Visibility.Collapsed;
            model.OnWishlist = false;
            if (!offered)
            {
                if (button == 1) button = 0;
                return;
            }

            try
            {
                var ids = await Wishlist.Read();
                if (model.Feature == tile) model.OnWishlist = ids != null && ids.Contains(tile.Game.AppId);
            }
            catch (Exception error)
            {
                ArtemisLog.Info("Store: wishlist not read (" + error.GetType().Name + ")");
            }
        }

        // The offers page's cards are the tab's rows one after another, or mixed once every row has answered.
        private void BuildBento()
        {
            var tab = CurrentTab;
            model.IsBento = StoreTabs.IsBento(tab);
            var cards = new List<StoreTile>();
            if (model.IsBento && model.Rows.Count > 0)
            {
                cards = model.Rows.SelectMany(r => r.Tiles).ToList();
            }

            if (cards.Count == 0) model.Bento = null;
            else if (model.Bento == null || !model.Bento.Cards.SequenceEqual(cards)) model.Bento = new StoreBentoModel(cards);
        }

        // A game's page came back with the wishlist or library changed: its marks follow.
        public void RefreshOwned()
        {
            BuildOwned();
            foreach (var tile in model.Rows.SelectMany(r => r.Tiles)) tile.InLibrary = owned.Has(tile.Game);
        }

        public void ForgetWishlist()
        {
            model.WishlistSummary = null;
            model.WishlistSlot = signedIn() ? Visibility.Visible : Visibility.Collapsed;
            foreach (var tab in new[] { StoreTabs.Featured, StoreTabs.ComingUp })
            {
                if (tabRows.TryGetValue(tab, out var rows))
                    foreach (var row in rows.Rows) settled.Remove(row);
                tabRows.Remove(tab);
                tabLoadedAt.Remove(tab);
            }

            if (CurrentTab == StoreTabs.Featured || CurrentTab == StoreTabs.ComingUp)
            {
                model.Rows.Clear();
                BuildBento();
            }
        }

        private void OpenTab(int index, bool moved)
        {
            if (model.Tabs.Count == 0) return;
            index = Math.Max(0, Math.Min(model.Tabs.Count - 1, index));
            if (moved && index == tabIndex) return;
            var changed = index != tabIndex;
            tabIndex = index;
            for (var i = 0; i < model.Tabs.Count; i++) model.Tabs[i].IsCurrent = i == tabIndex;
            OpenTab(CurrentTab, changed, display: true);
            if (changed && moved && motion != null) motion.Reveal(RowsScroll(), opacity: 0.55);
            PreloadWishlist();
        }

        private void OpenTab(string tab, bool changed, bool display)
        {
            var stale = tabLoadedAt.TryGetValue(tab, out var at) && DateTime.UtcNow - at > StoreClient.Fresh;
            var rebuilt = !tabRows.ContainsKey(tab) || stale;
            if (!display && !rebuilt) return;
            if (rebuilt)
            {
                if (tab == StoreTabs.Wishlist) model.WishlistSummary = null;
                if (tabRows.TryGetValue(tab, out var previousRows))
                    foreach (var row in previousRows.Rows) settled.Remove(row);
                tabRows[tab] = new TabRows(StoreTabs.Rows(tab, ForYou(), Currency));
                tabLoadedAt[tab] = DateTime.UtcNow;
            }

            if (display && (changed || rebuilt || model.Rows.Count == 0))
            {
                rowIndex = 0;
                tileIndex = 0;
                bentoIndex = 0;
                bentoFirst = 0;
                button = -1;
                model.Rows.Clear();
                BuildBento();
                var scroll = RowsScroll();
                if (scroll != null && scroll.VerticalOffset != 0) scroll.ScrollToVerticalOffset(0);
            }

            Fill(tab, display);
        }

        private void PreloadWishlist()
        {
            if (!IsShown || awaitingRefresh || CurrentTab == StoreTabs.Featured || !signedIn()) return;
            if (tabRows.TryGetValue(StoreTabs.All[0], out var featured) && featured.Rows.Any(r => settled.Contains(r) && r.Games.Count > 0))
                OpenTab(StoreTabs.Featured, changed: false, display: false);
        }

        private List<StoreGenre> ForYou()
        {
            if (forYou != null) return forYou;
            try
            {
                forYou = StoreForYou.Pick(api.Database.Games.Where(g => !g.Hidden && g.Genres != null)
                    .Select(g => new KeyValuePair<IEnumerable<string>, ulong>(g.Genres.Select(x => x.Name).ToList(), g.Playtime)).ToList());
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Store: For you genres failed", error);
                forYou = new List<StoreGenre>();
            }

            ArtemisLog.Info("Store: For you " + (forYou.Count == 0 ? "none" : string.Join(", ", forYou.Select(g => g.Name))));
            return forYou;
        }

        private IReadOnlyList<StoreSeed> seeds = new StoreSeed[0];

        private void BuildOwned()
        {
            var version = Volatile.Read(ref libraryVersion);
            if (version == ownedVersion) return;
            var index = new StoreOwned();
            var steamGames = new List<StoreSeed>();
            foreach (var game in api.Database.Games)
            {
                var steamId = game.PluginId == SteamAppIds.SteamLibrary && int.TryParse(game.GameId, out var id) ? id : 0;
                index.Add(game.Id, steamId, game.Name);
                if (steamId > 0) steamGames.Add(new StoreSeed { AppId = steamId, Seconds = game.Playtime, LastPlayed = game.LastActivity });
            }

            owned = index;
            seeds = steamGames;
            ownedVersion = version;
        }

        private void Fill(string tab, bool display)
        {
            var state = tabRows[tab];
            var rows = state.Rows;
            var shownGeneration = generation;
            if (display)
            {
                if (rows.All(r => !settled.Contains(r))) model.Note = Words.Say("ArtemisCoreTextLoadingTheStore");
                Place(tab);
            }
            foreach (var row in rows.Where(r => !settled.Contains(r) && !r.Loaded && !loading.Contains(r)))
            {
                loading.Add(row);
                Task work;
                if (row.IsGenre)
                {
                    work = genreChain.ContinueWith(_ => LoadRow(row, shownGeneration)).Unwrap();
                    genreChain = work.ContinueWith(_ => Task.Delay(GenreGap)).Unwrap();
                }
                else work = Task.Run(async () =>
                {
                    await steam.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        await LoadRow(row, shownGeneration).ConfigureAwait(false);
                    }
                    finally
                    {
                        steam.Release();
                    }
                });
                work.ContinueWith(done => host?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    loading.Remove(row);
                    if (done.IsFaulted) ArtemisLog.Error("Store: " + row.Key + " failed", done.Exception);
                    if (shownGeneration != generation || !tabRows.TryGetValue(tab, out var currentRows) || currentRows != state) return;
                    Settle(row);
                    if (!IsShown)
                    {
                        // A list that failed ahead of the visit is asked for again on entry.
                        if (!row.Loaded) tabLoadedAt[tab] = DateTime.MinValue;
                        else if (rows.IndexOf(row) < 2) Warm(row.Games);
                    }

                    if (row.Kind == StoreRowKind.WishlistSale && signedIn() && row.Loaded)
                        model.WishlistSummary = StoreText.WishlistSummary(row.Games.Count);
                    if (IsShown && !awaitingRefresh && CurrentTab == tab) QueuePlacement();
                    if (tab == StoreTabs.All[0]) PreloadWishlist();
                }), DispatcherPriority.Background));
            }
        }

        private Task LoadRow(StoreRow row, int shownGeneration)
        {
            if (shownGeneration != generation || row.Loaded) return Task.FromResult(false);
            return catalog.Load(row);
        }

        // A row that answered keeps its games for next time; one that didn't shows what was kept.
        private void Settle(StoreRow row)
        {
            settled.Add(row);
            if (row.Loaded)
            {
                ArtemisLog.Info($"Store: {row.Key} {row.Games.Count} games");
                if (row.Games.Count > 0) _ = lists.KeepAsync(Country, row.Key, row.Games, DateTime.Now);
                return;
            }

            var kept = lists.Read(Country);
            if (kept != null && kept.Rows.TryGetValue(row.Key, out var games) && games.Count > 0)
            {
                row.Games.Clear();
                row.Games.AddRange(games);
                row.OfflineSince = kept.SavedAt;
                ArtemisLog.Info($"Store: {row.Key} offline, {games.Count} kept games");
            }
            else ArtemisLog.Info($"Store: {row.Key} unavailable");
        }

        // Rows join in the tab's order: one waits for those above it, and an empty one is left out.
        private void QueuePlacement()
        {
            if (placementQueued) return;
            placementQueued = true;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                placementQueued = false;
                if (IsShown && !awaitingRefresh && tabRows.ContainsKey(CurrentTab)) Place(CurrentTab);
            }), DispatcherPriority.Background);
        }

        private void Place(string tab)
        {
            var state = tabRows[tab];
            var rows = state.Rows;
            foreach (var row in StoreGrid.Joinable(rows, settled, state.Placed))
            {
                state.Placed.Add(row);
                var games = StoreGrid.TakeUnseen(row.Games, state.AppIds);
                if (games.Count == 0) continue;
                var view = new StoreRowView(row);
                var tiles = games.Select(game => new StoreTile(game, owned.Has(game))).ToList();
                if (row.Kind == StoreRowKind.Calendar)
                    foreach (var tile in tiles) tile.ShowAsUpcoming();
                PreparePictures(tiles);
                foreach (var tile in tiles) view.Tiles.Add(tile);
                state.Views.Add(view);
                if (row.Kind == StoreRowKind.Wishlist || row.Kind == StoreRowKind.WishlistSale || row.Kind == StoreRowKind.WishDeals) MarkLows(tiles);
            }

            var hadRows = model.Rows.Count > 0;
            foreach (var view in state.Views.Skip(model.Rows.Count))
            {
                foreach (var tile in view.Tiles) tile.InLibrary = owned.Has(tile.Game);
                model.Rows.Add(view);
            }

            var allSettled = rows.All(settled.Contains);
            if (model.Rows.Count > 0) model.Note = null;
            else if (allSettled && tab == StoreTabs.Featured && !signedIn() && Wishlist?.Known != true) model.Note = StoreBentoText.SignInForWishlist;
            else if (allSettled) model.Note = rows.Any(r => r.Loaded) ? Words.Say("ArtemisCoreTextNothingHereRightNow") : Words.Say("ArtemisCoreTextSteamsStoreCantBeReachedRightNow");
            var offlineSince = rows.Min(row => row.OfflineSince);
            model.Offline = offlineSince.HasValue ? StoreText.Offline(offlineSince.Value) : null;
            var before = model.Bento;
            BuildBento();
            if (!hadRows && model.Rows.Count > 0 || model.Bento != before) ShowFocus();
        }

        // Wishlist tiles at their historical low, from GG.deals in one request; the tiles never wait for it.
        private void MarkLows(List<StoreTile> tiles)
        {
            var priced = tiles.Where(t => !t.InLibrary && !t.Game.IsFree && t.Game.PriceCents > 0).ToList();
            if (Prices == null || priced.Count == 0) return;
            var currency = StoreCurrencies.For(Country, null);
            var shownGeneration = generation;
            Prices.Badges(priced.Select(t => t.Game.AppId).ToList(), currency).ContinueWith(task =>
            {
                if (task.Status != TaskStatus.RanToCompletion) return;
                host?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (shownGeneration != generation) return;
                    foreach (var tile in priced)
                    {
                        task.Result.TryGetValue(tile.Game.AppId, out var check);
                        tile.IsHistoricalLow = PriceVerdicts.IsHistoricalLow(tile.Game.PriceCents, check, currency);
                    }
                }));
            });
        }

        private void Move(ArtemisAction action)
        {
            if (model.Rows.Count == 0) return;
            var row = model.Rows[rowIndex];
            if (action == ArtemisAction.MoveLeft) tileIndex = Math.Max(0, tileIndex - 1);
            else if (action == ArtemisAction.MoveRight) tileIndex = Math.Min(row.Tiles.Count - 1, tileIndex + 1);
            else
            {
                var to = rowIndex + (action == ArtemisAction.MoveDown ? 1 : -1);
                if (to < 0)
                {
                    inTabs = true;
                    ShowFocus();
                    return;
                }

                if (to >= model.Rows.Count) return;
                tileIndex = StoreGrid.Nearest(tileIndex, TileOffset(rowIndex), model.Rows[to].Tiles.Count, TileOffset(to));
                rowIndex = to;
            }

            ShowFocus();
            _ = MaybeMore();
        }

        private async Task MaybeMore()
        {
            if (rowIndex >= model.Rows.Count) return;
            var view = model.Rows[rowIndex];
            if (StoreGrid.WantsMore(tileIndex, view.Tiles.Count)) await More(view);
        }

        private async Task More(StoreRowView view)
        {
            var row = view.Row;
            if (!row.Pages || !row.More || !row.Loaded || paging.Contains(row)) return;
            var tab = CurrentTab;
            var state = tabRows[tab];
            var source = catalog;
            paging.Add(row);
            try
            {
                var games = await StoreGrid.MoreUnseen(row, state.AppIds, () => Task.Run(() => source.More(row)),
                    () => tabRows.TryGetValue(tab, out var current) && current == state);
                if (games.Count == 0) return;
                var fresh = games.Select(game => new StoreTile(game, owned.Has(game))).ToList();
                PreparePictures(fresh);
                foreach (var tile in fresh) view.Tiles.Add(tile);
                if (model.IsBento && CurrentTab == tab)
                {
                    BuildBento();
                    ShowFocus();
                }
                ArtemisLog.Info($"Store: {row.Key} now {view.Tiles.Count} games");
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Store: " + row.Key + " could not load more games", error);
            }
            finally
            {
                paging.Remove(row);
            }
        }

        private double TileOffset(int row) => TileScroller(row)?.HorizontalOffset ?? 0;

        private ScrollViewer TileScroller(int row)
        {
            var container = RowsControl()?.ItemContainerGenerator.ContainerFromIndex(row) as DependencyObject;
            return container == null ? null : VisualTree.Descendants(container).OfType<ScrollViewer>().FirstOrDefault();
        }

        private void Warm(IEnumerable<StoreGame> games)
        {
            var dispatcher = host.Dispatcher;
            foreach (var url in games.Take(8).Select(g => g.Picture).Where(u => u != null && !decoded.ContainsKey(u)).ToList())
            {
                _ = pictures.Decode(url, TileDecodeWidth).ContinueWith(result =>
                {
                    var picture = result.Status == TaskStatus.RanToCompletion ? result.Result : null;
                    if (picture != null) dispatcher.BeginInvoke(new Action(() => decoded[url] = picture), DispatcherPriority.Background);
                });
            }
        }

        private void PreparePictures(List<StoreTile> tiles)
        {
            foreach (var tile in tiles)
            {
                var url = tile.Game.Picture;
                if (url != null) tile.ReadPictureWhenBound(() => RequestPicture(tile, url));
            }
        }

        // WPF binds the poster when the tile's container is realized by its row.
        private ImageSource RequestPicture(StoreTile tile, string url)
        {
            if (decoded.TryGetValue(url, out var known)) return known;
            if (loadingPictures.TryGetValue(url, out var waiting))
            {
                waiting.Add(tile);
                return null;
            }

            var dispatcher = host?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            loadingPictures.Add(url, new List<StoreTile> { tile });
            pictures.Decode(url, TileDecodeWidth).ContinueWith(result =>
            {
                var picture = result.Status == TaskStatus.RanToCompletion ? result.Result : null;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    var requested = loadingPictures[url];
                    loadingPictures.Remove(url);
                    if (picture == null) return;
                    decoded[url] = picture;
                    foreach (var current in requested) current.Picture = picture;
                }), DispatcherPriority.Background);
            }, TaskScheduler.Default);
            return null;
        }

        private void ShowFocus()
        {
            if (rowIndex >= model.Rows.Count) rowIndex = Math.Max(0, model.Rows.Count - 1);
            if (rowIndex < model.Rows.Count) tileIndex = Math.Max(0, Math.Min(model.Rows[rowIndex].Tiles.Count - 1, tileIndex));
            if (model.Bento != null)
            {
                var count = model.Bento.Cards.Count;
                bentoIndex = Math.Max(0, Math.Min(count - 1, bentoIndex));
            }

            var tile = Focused();
            if (tile != focusedTile)
            {
                if (focusedTile != null)
                {
                    focusedTile.IsFocused = false;
                    focusedTile.IsRinged = false;
                }
                focusedTile = tile;
                if (tile != null) tile.IsFocused = true;
            }

            Ring();
            if (model.IsBento) ShowCards();
            BringIntoView();
            FocusMoved?.Invoke();
        }

        // The ring shows only while the Store holds the focus.
        private void Ring()
        {
            model.BuyFocused = model.Active && !inTabs && button == 0;
            model.HeartFocused = model.Active && !inTabs && button == 1;
            if (focusedTile != null) focusedTile.IsRinged = model.Active;
            for (var i = 0; i < model.Tabs.Count; i++) model.Tabs[i].IsRinged = model.Active && inTabs && i == tabIndex;
        }

        // The focused game shows large; the six cards around it read their art.
        private void ShowCards()
        {
            model.Region = "PLAYNITE STORE \u00b7 " + Currency.Code;
            var bento = model.Bento;
            if (bento == null)
            {
                model.Feature = null;
                model.Backdrop = null;
                model.Shown = new StoreTile[0];
                return;
            }

            var cards = bento.Cards;
            var tile = cards[bentoIndex];
            if (bentoIndex < bentoFirst) bentoFirst = bentoIndex;
            else if (bentoIndex >= bentoFirst + CardsShown) bentoFirst = bentoIndex - CardsShown + 1;
            bentoFirst = Math.Max(0, Math.Min(bentoFirst, Math.Max(0, cards.Count - CardsShown)));
            foreach (var card in cards) card.IsCurrent = card == tile;
            var window = cards.Skip(bentoFirst).Take(CardsShown).ToList();
            if (!window.SequenceEqual(model.Shown)) model.Shown = window;
            foreach (var card in window) ReadCard(card);
            if (model.Feature == tile) return;
            model.Feature = tile;
            ShowHeart(tile);
            ReadFeature(tile);
        }

        private async void ReadCard(StoreTile tile)
        {
            if (tile.ArtAsked) return;
            tile.ArtAsked = true;
            try
            {
                var id = tile.Game.AppId;
                var region = Country;
                var listed = (await Task.Run(() => client.Items(new[] { id }, region)))?.FirstOrDefault();
                await ShowArt(tile, CardDecodeWidth, listed?.Header ?? "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/header.jpg",
                    listed?.Picture, tile.Game.Picture);
            }
            catch (Exception error)
            {
                tile.ArtAsked = false;
                ArtemisLog.Error("Store: could not read the card of " + tile.Name, error);
            }
        }

        private async void ReadFeature(StoreTile tile)
        {
            if (tile.HeroArt != null) model.Backdrop = tile.HeroArt;
            if (tile.HeroAsked) return;
            tile.HeroAsked = true;
            try
            {
                var id = tile.Game.AppId;
                var region = Country;
                var details = await Task.Run(() => client.DetailsIn(id, region, StoreBentoText.SteamLanguage(region)));
                if (details != null)
                {
                    tile.Score = details.Metacritic?.ToString();
                    tile.Description = details.Description;
                }

                var listed = (await Task.Run(() => client.Items(new[] { id }, region)))?.FirstOrDefault();
                foreach (var url in new[] { listed?.Hero, "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/library_hero.jpg",
                    details?.Background, listed?.Picture, tile.Game.Picture })
                {
                    if (string.IsNullOrEmpty(url)) continue;
                    BitmapSource picture;
                    try
                    {
                        picture = await pictures.Decode(url, HeroDecodeWidth);
                    }
                    catch (Exception error)
                    {
                        ArtemisLog.Info("Store: no picture at " + url + " (" + error.Message + ")");
                        continue;
                    }

                    if (picture == null) continue;
                    tile.HeroArt = picture;
                    if (model.Feature == tile) model.Backdrop = picture;
                    return;
                }
            }
            catch (Exception error)
            {
                tile.HeroAsked = false;
                ArtemisLog.Error("Store: could not read " + tile.Name, error);
            }
        }

        private async Task ShowArt(StoreTile tile, int width, params string[] urls)
        {
            foreach (var url in urls.Where(u => !string.IsNullOrEmpty(u)))
            {
                BitmapSource picture;
                try
                {
                    picture = await pictures.Decode(url, width);
                }
                catch (Exception error)
                {
                    ArtemisLog.Info("Store: no picture at " + url + " (" + error.Message + ")");
                    continue;
                }

                if (picture == null) continue;
                tile.Art = picture;
                var colour = StoreTint.From(picture);
                tile.Shade = StoreTint.Shade(colour);
                var solid = new SolidColorBrush(colour);
                solid.Freeze();
                tile.TintBrush = solid;
                return;
            }
        }

        private void BringIntoView()
        {
            if (model.IsBento || host == null || rowIndex >= model.Rows.Count || bringQueued) return;
            bringQueued = true;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                bringQueued = false;
                if (!IsShown || Focused() == null) return;
                var rowsControl = RowsControl();
                var rowsScroll = RowsScroll();
                if (rowsScroll == null || rowsControl == null || !(rowsControl.ItemContainerGenerator.ContainerFromIndex(rowIndex) is FrameworkElement row)) return;

                var bounds = row.TransformToAncestor(rowsScroll).TransformBounds(new Rect(row.RenderSize));
                var visibleBottom = rowsScroll.ViewportHeight;
                var vertical = rowsScroll.VerticalOffset;
                if (bounds.Top < 0) vertical += bounds.Top - Room;
                else if (bounds.Bottom > visibleBottom)
                    vertical = RowStartAtOrAfter(rowsControl, rowsScroll, vertical + bounds.Bottom - visibleBottom);
                vertical = Math.Max(0, Math.Min(rowsScroll.ScrollableHeight, vertical));
                if (vertical != rowsScroll.VerticalOffset) rowsScroll.ScrollToVerticalOffset(vertical);

                var scroll = TileScroller(rowIndex);
                if (scroll == null) return;
                var left = tileIndex * StoreGrid.TileStride;
                var right = left + StoreGrid.TileWidth;
                var horizontal = scroll.HorizontalOffset;
                if (left < horizontal + Room) horizontal = left - Room;
                else if (right + Room > horizontal + scroll.ViewportWidth)
                    horizontal = right + Room - scroll.ViewportWidth;
                horizontal = Math.Max(0, Math.Min(scroll.ScrollableWidth, horizontal));
                if (horizontal != scroll.HorizontalOffset) scroll.ScrollToHorizontalOffset(horizontal);
            }), DispatcherPriority.Loaded);
        }

        private ItemsControl RowsControl() => host == null ? null : rowsControl ?? (rowsControl = VisualTree.Named<ItemsControl>(host, RowsName));

        private ScrollViewer RowsScroll() => host == null ? null : rowsScroll ?? (rowsScroll = VisualTree.Named<ScrollViewer>(host, RowsScrollName));

        // Scrolling down stops at a row's start, so the top row never shows cut in half under the tabs.
        private double RowStartAtOrAfter(ItemsControl rowsControl, ScrollViewer rowsScroll, double offset)
        {
            for (var r = 0; r <= rowIndex; r++)
            {
                if (!(rowsControl.ItemContainerGenerator.ContainerFromIndex(r) is FrameworkElement row)) continue;
                var start = rowsScroll.VerticalOffset + row.TransformToAncestor(rowsScroll).Transform(new Point()).Y - Room;
                if (start >= offset) return start;
            }

            return offset;
        }

        private void BringResultIntoView(int index)
        {
            if (host == null || index < 0) return;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsShown) return;
                var rows = VisualTree.Named<ItemsControl>(host, ResultsName);
                var row = rows?.ItemContainerGenerator.ContainerFromIndex(0) as DependencyObject;
                var tiles = row == null ? null : VisualTree.Descendants(row).OfType<ItemsControl>().FirstOrDefault();
                if (tiles?.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement tile)
                    tile.BringIntoView(new Rect(-Room * 4, -Room, tile.ActualWidth + Room * 8, tile.ActualHeight + 2 * Room));
            }), DispatcherPriority.Loaded);
        }

        // The game's 2:3 cover on All prices: Steam's capsule for the game, or the library cover at its usual address.
        private async void ShowPricesCover(StoreAllPricesModel prices)
        {
            if (prices == null) return;
            try
            {
                var id = prices.Page.Game.AppId;
                var region = Country;
                var listed = (await Task.Run(() => client.Items(new[] { id }, region)))?.FirstOrDefault();
                foreach (var url in new[] { listed?.Cover, "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/library_600x900.jpg" })
                {
                    if (string.IsNullOrEmpty(url)) continue;
                    var picture = await pictures.Decode(url, 400);
                    if (picture == null) continue;
                    prices.Cover = picture;
                    return;
                }
            }
            catch (Exception error)
            {
                ArtemisLog.Info("Store: all prices: no cover (" + error.GetType().Name + ")");
            }
        }

        private void BringOfferIntoView(int index)
        {
            if (host == null || index < 0) return;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsShown && !IsFromFriends) return;
                var list = VisualTree.Named<ScrollViewer>(host, PricesListName);
                var offers = list == null ? null : VisualTree.Descendants(list).OfType<ItemsControl>().FirstOrDefault();
                if (offers?.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement offer)
                    offer.BringIntoView(new Rect(0, -Room, offer.ActualWidth, offer.ActualHeight + Room * 2));
            }), DispatcherPriority.Loaded);
        }

        // Five media tiles at a time, as on the game page: the row moves by whole tiles.
        private const int ShotsShown = 5;
        private const double ShotStride = 347.2;
        private int shotFirst;

        private void BringShotIntoView(int index, bool trailerFocused)
        {
            if (host == null || (!trailerFocused && index < 0)) return;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsShown && !IsFromFriends) return;
                var shots = VisualTree.Named<ScrollViewer>(host, ShotsName);
                if (shots == null) return;
                var at = trailerFocused ? 0 : index + (Page.Model?.Trailer != null ? 1 : 0);
                if (at < shotFirst) shotFirst = at;
                else if (at >= shotFirst + ShotsShown) shotFirst = at - ShotsShown + 1;
                shots.ScrollToHorizontalOffset(shotFirst * ShotStride);
            }), DispatcherPriority.Loaded);
        }
    }
}
