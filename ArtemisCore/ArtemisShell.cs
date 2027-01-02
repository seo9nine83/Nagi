using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Artemis.Core
{
    public enum ArtemisScreen { Home, Library, Friends, Trophies, Store, Activity, News, Collections, Hub }

    // Which screen shows, and the top bar above it. Library uses Playnite's own game list with Artemis's shortcuts.
    public sealed class ArtemisShell
    {
        public const string LibraryListName = "PART_ListGameItems";

        private static readonly string[] HomeParts = { HomeScreen.HostName };
        private static readonly string[] LibraryParts = { "ArtemisLibraryView", LibraryScreen.HostName, "ArtemisLibraryFooter" };
        private static readonly string[] FriendsParts = { FriendsScreen.HostName };
        private static readonly string[] TrophiesParts = { TrophiesScreen.HostName };
        private static readonly string[] StoreParts = { StoreScreen.HostName };
        private static readonly string[] ActivityParts = { ActivityScreen.HostName };
        private static readonly string[] NewsParts = { NewsScreen.HostName };
        private static readonly string[] CollectionsParts = { CollectionsScreen.HostName };
        private static readonly string[] HubParts = { HubScreen.HostName };
        private static readonly TimeSpan QuietRefresh = TimeSpan.FromMilliseconds(80);

        private readonly LiveState live;
        private readonly HomeScreen home;
        private readonly LibraryScreen library;
        private readonly TopBar topBar;
        private readonly HintBar hints;
        private readonly SettingsScreen settings;
        private readonly ThemesScreen themes;
        private readonly WizardPreferences wizardPreferences;
        private readonly QuickMenu quickMenu;
        private readonly MotionPublisher motion;
        private readonly SectionMotion sectionMotion;
        private readonly GamePage page;
        private readonly RunningView runningView;
        private readonly SessionCard sessionCard;
        private readonly ProfilesScreen profiles;
        private readonly InputRouter input;
        private Window window;
        private FrameworkElement homeArt;
        private FrameworkElement libraryArt;
        private FrameworkElement mainBackdrop;
        private FrameworkElement[] coveredSection = Array.Empty<FrameworkElement>();
        private FrameworkElement topBarElement;
        private FrameworkElement gameImagePicker;
        private FrameworkElement idleOverlay;
        private LibraryFocus libraryFocus;
        private readonly Dictionary<ArtemisScreen, Action> refresh = new Dictionary<ArtemisScreen, Action>();
        private readonly DispatcherTimer refreshTimer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly Dictionary<ArtemisScreen, FrameworkElement[]> sectionParts = new Dictionary<ArtemisScreen, FrameworkElement[]>();
        private SectionPrewarm prewarm;
        private readonly DispatcherTimer preloadTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
        private bool homeReady;
        private bool restoreOnActivate;
        private PlayniteMain playnite;
        private FriendsScreen friends;
        private SteamSignInScreen signIn;
        private ChatScreen chat;
        private TrophiesScreen trophies;
        private Action returnFromAchievements;
        private bool restoreFocusAfterMenus;
        private StoreScreen store;
        private ActivityScreen activity;
        private NewsScreen news;
        private CollectionsScreen collections;
        private HubScreen hub;

        public ArtemisShell(LiveState live, InputRouter input, HomeScreen home, LibraryScreen library, TopBar topBar, HintBar hints,
            SettingsScreen settings, QuickMenu quickMenu, MotionPublisher motion, GamePage page, RunningView runningView, SessionCard sessionCard, ProfilesScreen profiles,
            ThemesScreen themes, WizardPreferences wizardPreferences, Action<TimeSpan> followMotion = null)
        {
            refreshTimer.Tick += (s, e) => RefreshCurrent();
            this.live = live;
            this.home = home;
            this.library = library;
            this.topBar = topBar;
            this.hints = hints;
            this.settings = settings;
            this.quickMenu = quickMenu;
            this.motion = motion;
            sectionMotion = new SectionMotion(motion, followMotion);
            this.page = page;
            home.ArtworkSelected = page.PrewarmArtwork;
            library.ArtworkSelected = game =>
            {
                page.PrewarmArtwork(game);
                if (Current == ArtemisScreen.Library) home.ShowArtOf(game);
            };
            this.runningView = runningView;
            this.sessionCard = sessionCard;
            this.profiles = profiles;
            this.themes = themes;
            this.wizardPreferences = wizardPreferences;
            this.input = input;
            topBar.Picked += Switch;
            settings.FocusMoved += ShowHints;
            wizardPreferences.FocusMoved += ShowHints;
            themes.FocusMoved += ShowHints;
            themes.Closed += () =>
            {
                quickMenu.ResumeFrom(QuickAction.Themes);
                ShowHints();
            };
            quickMenu.FocusMoved += ShowHints;
            quickMenu.Closed += () =>
            {
                if (restoreFocusAfterMenus)
                {
                    restoreFocusAfterMenus = false;
                    window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (window.IsActive && ChatInFront && chat?.IsOpen != true) FocusContent();
                    }), DispatcherPriority.Input);
                }
                ShowHints();
            };
            settings.Closed += () =>
            {
                if (!quickMenu.ReturnFromSettings(settings.RestartPending))
                {
                    restoreFocusAfterMenus = false;
                    FocusContent();
                }
                ShowHints();
            };
            home.HandedToPlaynite += () => restoreOnActivate = true;
            page.FocusMoved += ShowHints;
            runningView.FocusMoved += ShowHints;
            runningView.Left += AfterRunningView;
            sessionCard.FocusMoved += ShowHints;
            profiles.FocusMoved += ShowHints;
            profiles.Closed += () =>
            {
                if (!quickMenu.ResumeFrom(QuickAction.EditProfile) && !quickMenu.ResumeFrom(QuickAction.SwitchProfile)) FocusContent();
                ShowHints();
            };
            sessionCard.Closed += () =>
            {
                FocusContent();
                ShowHints();
            };
            sessionCard.CapturesRequested += (gameId, newest) =>
            {
                OpenSheet(gameId);
            };
            input.CanHoldView = () => LibraryInFront() && library.CanHoldView
                || SectionInFront(ArtemisScreen.Trophies) && !InTopBar() && trophies?.CanHoldView == true;
            input.CanHoldLibraryFilters = () => LibraryInFront() && library.CanOpenFilters;
            library.NativeFiltersChanged += () =>
            {
                if (!library.FiltersOpen) input.Forget();
                ShowHints();
            };
            input.Listen(Handle, button => ScreenInFront() && (Current != ArtemisScreen.Library || button == PadButton.View));
            topBar.SetCurrent(Current);
        }

        public ControllerBattery Battery { get; set; }

        public TrailerPlayer Trailer { get; set; }

        public GamePauser Pauser { get; set; }

        public RunningGames Running { get; set; }

        // Guide in a game brings Playnite up, and the same press reaches Artemis a moment later: it must not send the player
        // straight back. Playnite also comes up for every Guide press it sees while in the back, so Artemis acts on the
        // release, once Playnite has seen the press while in front.
        private static readonly TimeSpan GuideEcho = TimeSpan.FromMilliseconds(600);
        private static readonly TimeSpan ComingUp = TimeSpan.FromSeconds(1);
        private bool guideEcho;

        // Playnite handles the Guide button after Artemis and comes up again when it sees it while in the back: the game is
        // given the front once Playnite is done with the press.
        private static readonly TimeSpan GuideHandedOver = TimeSpan.FromMilliseconds(150);
        private DispatcherTimer backToGame;
        private static readonly TimeSpan GameSettled = TimeSpan.FromSeconds(5);
        private DateTime broughtUp;

        private GameSheet sheet;
        private bool sheetReady;

        // The game sheet stands in for Playnite's details view.
        public void UseSheet(GameSheet gameSheet)
        {
            sheet = gameSheet;
            sheet.Changed += ShowHints;
            sheet.PlayRequested = id =>
            {
                // The ficha can stand over a collection's pop-up, which would stay over the launch screen.
                CloseGamePopups();
                home.Play(id);
            };
            home.SheetRequested += gameId => OpenSheet(gameId);
        }

        internal void CloseGamePopups()
        {
            collections?.ClosePopup();
            home.CloseCollection();
        }

        private bool SheetOpen => sheet?.IsOpen == true;

        private bool OpenSheet(Guid gameId)
        {
            if (sheetReady) return sheet.Open(gameId, FocusContent);
            if (playnite?.OpenDetails(gameId) != true) return false;
            restoreOnActivate = true;
            return true;
        }

        // Details opened by Playnite itself (its search, its game menu, a double click) become the sheet.
        private void ReplaceDetails()
        {
            if (!sheetReady) return;
            var requested = playnite.RequestedDetailsGame ?? playnite.SelectedGameId;
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!playnite.DetailsOpen) return;
                var id = requested ?? playnite.SelectedGameId;
                if (!id.HasValue) return;
                playnite.CloseDetails();
                if (!playnite.DetailsOpen) sheet.Open(id.Value, FocusContent);
            }), DispatcherPriority.DataBind);
        }

        public void UseFriends(FriendsScreen friendsScreen, SteamSignInScreen signInScreen, ChatScreen chatScreen)
        {
            friends = friendsScreen;
            refresh[ArtemisScreen.Friends] = friends.RefreshAfterSwitch;
            signIn = signInScreen;
            chat = chatScreen;
            chat.FocusMoved += ShowHints;
            chat.Closed += ShowHints;
            friends.FocusMoved += ShowHints;
            friends.SignInRequested += signIn.Open;
            friends.CloseRequested += CloseFriends;
            topBar.FriendsRequested += OpenFriends;
            friends.GameRequested += gameId =>
            {
                CloseFriends();
                OpenSheet(gameId);
            };
            friends.StoreGameRequested += game =>
            {
                friends.Show(false);
                store?.OpenFromFriend(game);
            };
            signIn.FocusMoved += ShowHints;
            signIn.Closed += approved =>
            {
                if (!settings.IsOpen) FocusContent();
                ShowHints();
            };
        }

        private bool FriendsOpen => friends?.IsShown == true;

        private void OpenFriends()
        {
            if (FriendsOpen || page.IsOpen || SheetOpen || RunningViewOpen) return;
            friends.Show(true);
            friends.RefreshAfterSwitch();
            friends.Focus();
            ShowHints();
        }

        private void CloseFriends()
        {
            if (!FriendsOpen) return;
            friends.Show(false);
            FocusContent();
            ShowHints();
        }

        public void UseTrophies(TrophiesScreen trophiesScreen)
        {
            trophies = trophiesScreen;
            refresh[ArtemisScreen.Trophies] = trophies.RefreshAfterSwitch;
            trophies.FocusMoved += ShowHints;
            trophies.PageClosed += () =>
            {
                var restore = returnFromAchievements;
                returnFromAchievements = null;
                if (restore != null) restore();
                else ReconcileSectionVisibility();
            };
            trophies.GameRequested += (gameId, _) => OpenSheet(gameId);
        }

        private void OpenAchievements(Guid gameId, Action afterClose)
        {
            if (trophies?.CanOpenGame != true)
            {
                afterClose?.Invoke();
                return;
            }

            var previous = Current;
            var reopenPage = page.IsOpen ? page.RememberForReopen(gameId) : null;
            if (reopenPage != null) page.CloseImmediately();
            if (Current != ArtemisScreen.Trophies) Show(ArtemisScreen.Trophies, 0);

            if (!trophies.OpenGame(gameId))
            {
                if (Current != previous) Show(previous, 0);
                reopenPage?.Invoke();
                afterClose?.Invoke();
                return;
            }

            returnFromAchievements = () =>
            {
                if (!topBar.IsVisible(previous))
                {
                    ShowSectionFallback();
                    return;
                }

                if (Current != previous) Show(previous, 0);
                reopenPage?.Invoke();
                afterClose?.Invoke();
            };
        }

        public void UseStore(StoreScreen storeScreen)
        {
            store = storeScreen;
            refresh[ArtemisScreen.Store] = store.RefreshAfterSwitch;
            store.FocusMoved += ShowHints;
            store.FriendPageClosed += () =>
            {
                if (ReconcileSectionVisibility()) return;
                if (window?.IsActive == true)
                {
                    FocusContent();
                    OpenFriends();
                }
                else restoreOnActivate = true;
                ShowHints();
            };
            store.Page.Closed += _ =>
            {
                if (Current == ArtemisScreen.Store) ReconcileSectionVisibility();
            };
            // Playing from the Store waits for its own design.
            store.Page.PlayRequested += gameId => ArtemisLog.Info("Store: play is off for now");
        }

        public void UseActivity(ActivityScreen activityScreen)
        {
            activity = activityScreen;
            refresh[ArtemisScreen.Activity] = activity.RefreshAfterEntry;
            activity.FocusMoved += ShowHints;
            activity.FocusEmpty += FocusTopBar;
            activity.CanFocus = () => Current == ArtemisScreen.Activity && ChatInFront && !page.IsOpen && !RunningViewOpen
                && !sessionCard.IsOpen && !SheetOpen && (chat == null || !chat.IsOpen);
            activity.OpenGame = OpenSheet;
        }

        public void UseCollections(CollectionsScreen screen)
        {
            collections = screen;
            collections.SheetRequested = id => OpenSheet(id);
            collections.PlayRequested = home.Play;
            collections.FocusEmpty += FocusTopBar;
            collections.CanFocus = () => Current == ArtemisScreen.Collections && ChatInFront && !page.IsOpen && !RunningViewOpen
                && !sessionCard.IsOpen && !SheetOpen && (chat == null || !chat.IsOpen);
        }

        public void UseHub(HubScreen screen)
        {
            hub = screen;
            hub.OpenGame = OpenSheet;
            hub.Go = Switch;
            hub.OpenFriends = OpenFriends;
            // The game's trophies page; its sheet while the trophies can't be read.
            hub.OpenTrophies = id =>
            {
                if (trophies?.CanOpenGame == true) OpenAchievements(id, null);
                else OpenSheet(id);
            };
            hub.OpenDeal = (game, picture) =>
            {
                Switch(ArtemisScreen.Store);
                if (Current == ArtemisScreen.Store) store?.OpenDeal(game, picture);
            };
            hub.FocusEmpty += FocusTopBar;
            hub.CanFocus = () => Current == ArtemisScreen.Hub && ChatInFront && !page.IsOpen && !RunningViewOpen
                && !sessionCard.IsOpen && !SheetOpen && !FriendsOpen && (chat == null || !chat.IsOpen);
        }

        public void UseNews(NewsScreen newsScreen)
        {
            news = newsScreen;
            refresh[ArtemisScreen.News] = news.Refresh;
            news.FocusMoved += ShowHints;
            news.FocusEmpty += FocusTopBar;
            news.CanFocus = () => Current == ArtemisScreen.News && ChatInFront && !page.IsOpen && !RunningViewOpen
                && !sessionCard.IsOpen && !SheetOpen && (chat == null || !chat.IsOpen);
        }

        public void ShowHintsNow() => ShowHints();

        // Playnite's details view opened, from any screen or from Playnite's own list.
        internal event Action DetailsOpened;

        internal Action<Guid> EditImages { get; set; }
        internal Action<Guid, Window> OpenScreenshotSource { get; set; }
        internal bool GameMenuPending => playnite?.GameMenuPending == true;
        internal bool FilterPresetsPending => playnite?.FilterPresetsPending == true;

        public ArtemisScreen Current { get; private set; } = ArtemisScreen.Library;

        public StreamDevices Streams { get; set; }

        public SessionOrigin Origin => page.IsOpen ? SessionOrigin.GamePage : Current == ArtemisScreen.Home ? SessionOrigin.Home : SessionOrigin.Library;

        // The card after a game waits for Playnite in front with the running view gone and no Playnite window over it.
        public bool CanShowSessionCard => window != null && window.IsActive && !SheetOpen && !RunningViewOpen && !PlayniteInFront() && !profiles.IsOpen;

        public void Start(Window mainWindow, AddonData addons)
        {
            window = mainWindow;
            homeArt = VisualTree.Named<FrameworkElement>(window, HomeScreen.ArtHostName);
            libraryArt = VisualTree.Named<FrameworkElement>(window, "ArtemisLibraryArt");
            mainBackdrop = VisualTree.Named<FrameworkElement>(window, "ArtemisBackdrop");
            backToGame = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher) { Interval = GuideHandedOver };
            backToGame.Tick += (s, e) => BackToGame();
            topBarElement = VisualTree.Named<FrameworkElement>(window, TopBar.ElementName);
            gameImagePicker = VisualTree.Named<FrameworkElement>(window, "ArtemisGameImagePickerHost");
            idleOverlay = VisualTree.Named<FrameworkElement>(window, "ArtemisIdle");
            var list = VisualTree.Named<ListBox>(window, LibraryListName);
            if (list != null) libraryFocus = new LibraryFocus(list, () => Current == ArtemisScreen.Library && window.IsActive
                && playnite?.DetailsOpen != true && !page.IsOpen && !RunningViewOpen && !library.FiltersOpen && !FilterPresetsPending);
            window.Activated += (s, e) =>
            {
                if (!(GameBehind() is Guid game)) return;
                if (DateTime.Now - broughtUp < ComingUp)
                {
                    FocusContent();
                    return;
                }

                broughtUp = DateTime.Now;
                restoreOnActivate = false;
                CloseEverything();
                ArtemisLog.Info("Guide: Home over the running game");
                if (Current != ArtemisScreen.Home) Show(ArtemisScreen.Home, 0);
                home.Select(game);
                FocusContent();
                ShowHints();
            };
            window.Activated += (s, e) =>
            {
                if (!restoreOnActivate || RunningViewOpen) return;
                restoreOnActivate = false;
                FocusContent();
            };
            window.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) =>
            {
                if (!InTopBar()) Battery?.Close();
                ShowHints();
            }), true);
            playnite = PlayniteMain.For(window);
            if (playnite != null)
            {
                playnite.EditImages = EditImages;
                playnite.OpenScreenshotSource = OpenScreenshotSource;
                playnite.CanOpenAchievements = () => trophies?.CanOpenGame == true;
                playnite.OpenAchievements = OpenAchievements;
                playnite.GameMenuInput = input;
                playnite.SearchClosed += input.Forget;
                playnite.GameMenuClosed += () =>
                {
                    input.Forget();
                    ShowHints();
                };
                playnite.DetailsOpened += () =>
                {
                    DetailsOpened?.Invoke();
                    ReplaceDetails();
                };
                playnite.DetailsClosed += () =>
                {
                    restoreOnActivate = false;
                    if (topBar.IsVisible(Current) || HasSectionDetail)
                        FocusScreen();
                    else ShowSectionFallback();
                    ShowHints();
                };
            }

            homeReady = home.Attach(window, playnite, addons);
            library.Attach(window, playnite, addons);
            home.ShelfHintsChanged += ShowHints;
            settings.Attach(window);
            themes.Attach(window);
            wizardPreferences.Attach(window);
            quickMenu.Attach(window, playnite);
            if (sheet != null)
            {
                sheet.Addons = addons;
                sheetReady = sheet.Attach(window);
            }
            // Playnite's own details page stays only for a theme without the sheet.
            if (!sheetReady) page.Attach(window, playnite, addons, () => TopBar.Name(Current), CoverSection,
                () => page.DisplayedGameId.HasValue && GameMediaInFront());
            library.SheetRequested = id => OpenSheet(id);
            runningView.Attach(window, playnite);
            sessionCard.Attach(window, addons);
            Trailer?.Attach(window);
            Pauser?.Attach(window);
            profiles.Attach(window);
            friends?.Attach(window, motion);
            signIn?.Attach(window, motion);
            chat?.Attach(window, motion);
            trophies?.Attach(window);
            store?.Attach(window, motion);
            activity?.Attach(window);
            news?.Attach(window);
            collections?.Attach(window);
            hub?.Attach(window);
            if (collections != null) collections.IsPlatinum = id => addons?.Achievements?.For(id)?.Platinum == true;
            foreach (ArtemisScreen screen in Enum.GetValues(typeof(ArtemisScreen)))
                sectionParts[screen] = FindSectionParts(screen).ToArray();
            if (Battery != null)
            {
                Battery.Changed += BatteryChanged;
                Battery.Start(window, () => ArtemisInFront && !RunningViewOpen);
            }

            Show(homeReady ? ArtemisScreen.Home : ArtemisScreen.Library, 0, animate: false);
            if (Current == ArtemisScreen.Home)
            {
                prewarm = new SectionPrewarm(topBar.VisibleSections);
                QueuePrewarm();
            }
            StartPreload();
            window.Closed += (s, e) =>
            {
                preloadTimer.Stop();
                prewarm?.Stop();
                CancelRefresh();
                sectionMotion.Stop();
            };
            Streams?.Start();
        }

        // Store and News are read a few seconds after start, and again as they go stale, never during a game.
        private void StartPreload()
        {
            var first = true;
            preloadTimer.Interval = TimeSpan.FromSeconds(4);
            preloadTimer.Tick += (s, e) =>
            {
                if (!first && !ArtemisInFront) return;
                first = false;
                preloadTimer.Interval = TimeSpan.FromMinutes(31);
                try
                {
                    if (topBar.IsVisible(ArtemisScreen.News)) news?.Preload();
                    if (topBar.IsVisible(ArtemisScreen.Store)) store?.Preload();
                }
                catch (Exception error)
                {
                    ArtemisLog.Error("Shell: preload failed", error);
                }
            };
            preloadTimer.Start();
        }

        // After a game Home's shelf is reordered and focus goes back to what was focused, once Playnite is in front.
        public void AfterGame()
        {
            if (window == null) return;
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (homeReady) home.Reload();
                if (Current == ArtemisScreen.Activity && !refreshTimer.IsEnabled) activity?.Refresh();
                if (window.IsActive) FocusContent();
                else restoreOnActivate = true;
            }), DispatcherPriority.ApplicationIdle);
        }

        // Another profile signed in: its favorites change Home's shelves.
        public void ReloadHome()
        {
            if (homeReady) home.Reload();
        }

        public void Switch(ArtemisScreen screen)
        {
            if (screen == Current || !topBar.IsVisible(screen)) return;
            Show(screen, topBar.Direction(Current, screen));
        }

        internal bool ReconcileSectionVisibility()
        {
            if (window == null || topBar.IsVisible(Current) || page.IsOpen || HasSectionDetail)
                return false;

            ShowSectionFallback();
            return true;
        }

        private void ShowSectionFallback()
        {
            if (Current == ArtemisScreen.Store) store?.Search.Close();
            var destination = homeReady ? ArtemisScreen.Home : ArtemisScreen.Library;
            var menusOpen = settings.IsOpen || quickMenu.IsOpen;
            restoreFocusAfterMenus = menusOpen;
            var focus = !menusOpen && ChatInFront && chat?.IsOpen != true && window.IsActive;
            Show(destination, topBar.Direction(Current, destination), focus: focus);
            if (!window.IsActive) restoreOnActivate = true;
        }

        private void Show(ArtemisScreen screen, int direction, bool animate = true, bool focus = true)
        {
            if (screen == ArtemisScreen.Home && !homeReady) return;
            if (Current == ArtemisScreen.Library && screen != Current) library.CloseNativeFilters();
            returnFromAchievements = null;
            prewarm?.Stop();
            CancelRefresh();
            store?.CloseFriendPage();
            var previousArt = SectionArtwork(Current);
            var nextArt = SectionArtwork(screen);
            var delay = sectionMotion.Switch(SectionParts(screen), direction, () =>
            {
                Current = screen;
                Publish();
            }, animate, previousArt, nextArt, cacheEntrance: nextArt != null);
            var resumedStore = screen == ArtemisScreen.Store && store?.ResumeDisplayedTab() == true;
            if (!resumedStore && refresh.ContainsKey(screen))
            {
                // Opening an individual game's achievements needs the section ready in the same call.
                if (direction == 0 && screen == ArtemisScreen.Trophies) RefreshCurrent();
                else
                {
                    refreshTimer.Interval = delay > QuietRefresh ? delay : QuietRefresh;
                    refreshTimer.Start();
                }
            }
            if (focus) FocusContent();
            ShowHints();
        }

        private void CancelRefresh()
        {
            if (!refreshTimer.IsEnabled) return;
            refreshTimer.Stop();
            ArtemisLog.Info($"Shell: cancelled refresh {Current}");
        }

        private void RefreshCurrent()
        {
            if (live.QuickMenuVisibility == Visibility.Visible)
            {
                refreshTimer.Interval = QuietRefresh;
                refreshTimer.Start();
                return;
            }
            var afterSlide = refreshTimer.IsEnabled;
            refreshTimer.Stop();
            ArtemisLog.Info($"Shell: refresh {Current}" + (afterSlide ? " after transition" : " without transition"));
            refresh[Current]();
        }

        private void QueuePrewarm()
        {
            if (!prewarm.HasNext) return;
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var next = prewarm.TakeNext();
                if (!next.HasValue) return;
                var screen = next.Value;
                if (!topBar.IsVisible(screen))
                {
                    QueuePrewarm();
                    return;
                }

                if (!(screen == ArtemisScreen.Friends && FriendsOpen)) SetPrewarmVisibility(screen, Visibility.Hidden);
                if (screen == ArtemisScreen.Activity) activity?.Preload();
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Current != screen && !(screen == ArtemisScreen.Friends && FriendsOpen)) SetPrewarmVisibility(screen, Visibility.Collapsed);
                    ArtemisLog.Info($"Shell: prewarmed {screen}");
                    QueuePrewarm();
                }), DispatcherPriority.Loaded);
            }), DispatcherPriority.ApplicationIdle);
        }

        private void SetPrewarmVisibility(ArtemisScreen screen, Visibility visibility)
        {
            switch (screen)
            {
                case ArtemisScreen.Friends: live.FriendsVisibility = visibility; break;
                case ArtemisScreen.Trophies: live.TrophiesVisibility = visibility; break;
                case ArtemisScreen.Store: live.StoreVisibility = visibility; break;
                case ArtemisScreen.Activity: live.ActivityVisibility = visibility; break;
                case ArtemisScreen.News: live.NewsVisibility = visibility; break;
                case ArtemisScreen.Collections: live.CollectionsVisibility = visibility; break;
                case ArtemisScreen.Hub: live.HubVisibility = visibility; break;
            }
        }

        private void ShowHints()
        {
            if (wizardPreferences.IsOpen) hints.Show(HintPlace.WizardPreferences, nextAction: wizardPreferences.HintAction);
            else if (signIn != null && signIn.IsOpen) hints.Show(signIn.HintPlace);
            else if (profiles.IsOpen) hints.Show(profiles.HintPlace);
            else if (themes.IsOpen) hints.ShowThemes(themes.HintPlace, themes.HintAction);
            else if (settings.IsOpen) hints.ShowSettings(settings.HintPlace, settings.CanReset, settings.HintAction);
            else if (quickMenu.IsOpen) hints.ShowQuickMenu(quickMenu.HintPlace, quickMenu.HintAction);
            else if (chat != null && chat.IsOpen) hints.Show(chat.HintPlace);
            else if (sessionCard.IsOpen) hints.Show(HintPlace.SessionCard, false, sessionCard.ActionLabel);
            else if (runningView.IsOpen) hints.Show(HintPlace.RunningGame, false, runningView.ActionLabel);
            else if (SheetOpen) hints.Show(sheet.HintPlace);
            else if (page.IsOpen) hints.Show(page.HintPlace, nextAction: page.ActionLabel, trailerAudio: page.TrailerAudioHint);
            else if (store?.IsFromFriends == true) hints.Show(store.HintPlace, false, store.HintAction);
            else if (FriendsOpen) hints.Show(friends.HintPlace);
            else if (!OnAchievementsPage && InTopBar()) hints.Show(Battery != null && Battery.IsOpen ? HintPlace.TopBarCard : HintPlace.TopBar);
            else if (Current == ArtemisScreen.Home) hints.Show(home.OnActions ? HintPlace.HomeActions : HintPlace.HomeShelf,
                nextAction: home.OnActions ? null : home.ShelfActionLabel);
            else if (Current == ArtemisScreen.Trophies && trophies != null) hints.Show(trophies.HintPlace);
            else if (Current == ArtemisScreen.Store && store != null) hints.Show(store.HintPlace, false, store.HintAction);
            else if (Current == ArtemisScreen.News) hints.Show(news?.HasNews == true ? news.HintPlace : HintPlace.ActivityEmpty);
            else if (Current == ArtemisScreen.Collections || Current == ArtemisScreen.Hub) hints.Show(HintPlace.Collections);
            else if (Current == ArtemisScreen.Activity && activity?.PopupOpen == true) hints.Show(HintPlace.TrophyDetail);
            else if (Current == ArtemisScreen.Activity) hints.Show(playnite?.CanOpenDetails == true && activity?.CanOpenFocusedGame == true
                ? HintPlace.Activity : HintPlace.ActivityEmpty);
            else
            {
                var place = library.HintPlace;
                hints.Show(place, nextAction: place == HintPlace.Library ? library.KeyboardHintAction : null);
            }
        }

        // Playnite's game menu is a window of its own and while it is up every button goes to Playnite; so do they while
        // its details view is up without Artemis's game page.
        public bool ArtemisInFront => window != null && !PlayniteInFront();

        internal bool CanShowIdle => ArtemisInFront && window.WindowState != WindowState.Minimized && window.IsEnabled
            && !RunningViewOpen && live.IntroVisibility == Visibility.Collapsed && !profiles.IsOpen && !themes.IsOpen
            && !sessionCard.IsOpen && !quickMenu.IsConfirming && (signIn?.IsOpen != true) && (chat?.IsOpen != true)
            && (Trailer?.IsOpen != true) && !page.MediaOpen && sheet?.ViewerOpen != true && (store?.Search.IsOpen != true)
            && (store?.Page.MediaOpen != true) && gameImagePicker?.IsVisible != true && playnite?.GameMenuPending != true;

        // The chat covers the screens but sits under Artemis's menus: it takes buttons only while none of them is open.
        public bool ChatInFront => ArtemisInFront && MenusClosed;

        private bool MenusClosed => signIn?.IsOpen != true && !profiles.IsOpen && !themes.IsOpen && !settings.IsOpen && !quickMenu.IsOpen;

        private bool PlayniteInFront() => window != null && (!window.IsActive || playnite != null && playnite.DetailsOpen && !page.IsOpen);

        // Playnite's running view covers every screen; Home, Library and the game page wait behind it, while the Quick menu
        // still opens over it.
        private bool RunningViewOpen => runningView.IsOpen || playnite != null && playnite.GameStatusOpen;

        private bool ScreenInFront() => !PlayniteInFront() && !page.IsOpen && !RunningViewOpen;

        private bool LibraryInFront() => SectionInFront(ArtemisScreen.Library);

        private bool SectionInFront(ArtemisScreen screen) => Current == screen && ScreenInFront() && ChatInFront
            && !wizardPreferences.IsOpen && !sessionCard.IsOpen && !SheetOpen && chat?.IsOpen != true && Trailer?.IsOpen != true;

        private bool GameMediaInFront() =>
            window.IsEnabled && window.WindowState != WindowState.Minimized && !RunningViewOpen && MenusClosed
            && window.IsActive && live.IntroVisibility == Visibility.Collapsed && !wizardPreferences.IsOpen
            && !sessionCard.IsOpen && chat?.IsOpen != true && gameImagePicker?.IsVisible != true && idleOverlay?.IsVisible != true
            && playnite?.GameMenuPending != true && !FilterPresetsPending && Trailer?.IsOpen != true && !page.MediaOpen;

        // Playnite focuses its game list as the view closes, even on Home: the screen takes focus back after it.
        private void AfterRunningView()
        {
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (RunningViewOpen) return;
                if (window.IsActive) FocusContent();
                else restoreOnActivate = true;
                ShowHints();
            }), DispatcherPriority.ContextIdle);
        }

        internal void FocusContent()
        {
            if (wizardPreferences.IsOpen) wizardPreferences.Focus();
            else if (profiles.IsFirstSetupOpen) profiles.Focus();
            else if (themes.IsFirstSetupOpen) themes.Focus();
            else if (runningView.IsOpen) runningView.Focus();
            else if (page.IsOpen) page.Focus();
            else if (FriendsOpen) friends.Focus();
            else FocusScreen();
        }

        private void FocusScreen()
        {
            if (Current == ArtemisScreen.Home) home.Focus();
            else if (store?.IsFromFriends == true) store.Focus();
            else if (Current == ArtemisScreen.Trophies) trophies?.Focus();
            else if (Current == ArtemisScreen.Store) store?.Focus();
            else if (Current == ArtemisScreen.Activity) activity?.Focus();
            else if (Current == ArtemisScreen.News) news?.Focus();
            else if (Current == ArtemisScreen.Collections) collections?.Focus();
            else if (Current == ArtemisScreen.Hub) hub?.Focus();
            else FocusLibrary();
        }

        public bool OwnsGuide(PadButton button) => button == PadButton.Guide && !profiles.IsFirstSetupOpen && !themes.IsFirstSetupOpen && !wizardPreferences.IsOpen;

        private void BackToGame()
        {
            backToGame.Stop();
            if (window == null || !window.IsActive || !(Running?.Current is Guid game)) return;
            CloseEverything();
            ArtemisLog.Info("Guide: back to the game");
            if (Running.Resume(game)) return;
            ArtemisLog.Info("Guide: Home");
            if (Current != ArtemisScreen.Home) Show(ArtemisScreen.Home, 0);
            else FocusContent();
            ShowHints();
        }

        // Guide swaps between the running game and Artemis; with no game it goes Home from anywhere.
        public bool HandleGuide(ArtemisInput input)
        {
            if (input.Action != ArtemisAction.Guide) return false;
            if (input.Kind == InputKind.Press)
            {
                guideEcho = window == null || !window.IsActive || DateTime.Now - broughtUp < GuideEcho;
                return true;
            }

            if (input.Kind != InputKind.Release || window == null || !window.IsActive) return true;
            if (guideEcho)
            {
                guideEcho = false;
                return true;
            }

            if (runningView.IsStarting) return true;
            if (Running?.Current is Guid game && Running.CanResume(game))
            {
                backToGame.Stop();
                backToGame.Start();
                return true;
            }

            CloseEverything();
            ArtemisLog.Info("Guide: Home");
            if (Current != ArtemisScreen.Home) Show(ArtemisScreen.Home, 0);
            else FocusContent();
            ShowHints();
            return true;
        }

        // A game that runs with its own window, past its first seconds, behind Playnite.
        private Guid? GameBehind()
        {
            var game = Running?.Current;
            if (game == null || runningView.IsStarting || (Running.Elapsed(game.Value) ?? TimeSpan.Zero) < GameSettled || !Running.CanResume(game.Value)) return null;
            return game;
        }

        private void CloseEverything()
        {
            library.CloseNativeFilters();
            Trailer?.Close("Guide");
            signIn?.Close(false);
            sheet?.Close();
            collections?.ClosePopup();
            themes.Close(false);
            settings.Close();
            profiles.Close();
            quickMenu.Close();
            chat?.Close();
            sessionCard.Close();
            store?.CloseFriendPage();
            friends?.Show(false);
            page.CloseImmediately();
            if (RunningViewOpen) playnite?.CloseRunningView();
        }

        private bool Handle(ArtemisInput input)
        {
            if (!ScreenInFront()) return false;
            if (SheetOpen) return sheet.Handle(input);
            if (Current == ArtemisScreen.Home && home.CollectionOpen) return home.Handle(input);
            if (Current == ArtemisScreen.Collections && collections?.PopupOpen == true) return collections.Handle(input);
            if (Current == ArtemisScreen.Library && library.FiltersOpen)
            {
                switch (input.Action)
                {
                    case ArtemisAction.Back:
                        if (input.Kind == InputKind.Press) library.BackFromNativeFilters();
                        return true;
                    case ArtemisAction.JumpToFirst:
                        if (input.Kind == InputKind.Press) library.CloseNativeFilters();
                        return true;
                    case ArtemisAction.SwitchScreen:
                    case ArtemisAction.PreviousSection:
                    case ArtemisAction.NextSection:
                    case ArtemisAction.PreviousTab:
                    case ArtemisAction.NextTab:
                    case ArtemisAction.LibraryFilterPresets:
                        return true;
                    default:
                        return false;
                }
            }
            if (store?.IsFromFriends == true) return store.Handle(input);
            if (FriendsOpen) return friends.Handle(input);
            if (input.Action == ArtemisAction.SwitchScreen && !InTopBar()
                && (Current == ArtemisScreen.Trophies && (OnAchievementsPage || trophies?.SortOpen == true)
                    || Current == ArtemisScreen.Library && library.InSortOrRail))
                input = new ArtemisInput(input.Button, ArtemisAction.SortFilter, input.Kind, input.Source);
            if (OnAchievementsPage) return trophies.Handle(input);
            if (Current == ArtemisScreen.Activity && activity?.PopupOpen == true) return activity.Handle(input);
            if (Current == ArtemisScreen.Trophies && trophies?.PopupOpen == true) return trophies.Handle(input);
            var acts = input.Kind == InputKind.Press || input.Kind == InputKind.Repeat;
            switch (input.Action)
            {
                case ArtemisAction.SwitchScreen:
                    if (input.Kind == InputKind.Press) Switch(Current == ArtemisScreen.Home ? ArtemisScreen.Library : ArtemisScreen.Home);
                    return true;
                case ArtemisAction.PreviousSection:
                case ArtemisAction.NextSection:
                    if (input.Kind == InputKind.Press) Switch(topBar.Step(Current, input.Action == ArtemisAction.NextSection ? 1 : -1));
                    return true;
            }

            if (InTopBar()) return HandleTopBar(input, acts);
            if (input.Action == ArtemisAction.MoveUp && acts && AtTopOfContent())
            {
                FocusTopBar();
                return true;
            }

            if (Current == ArtemisScreen.Trophies) return trophies == null || trophies.Handle(input);
            if (Current == ArtemisScreen.Store) return store == null || store.Handle(input);
            if (Current == ArtemisScreen.Activity) return activity == null || activity.Handle(input);
            if (Current == ArtemisScreen.News) return news == null || news.Handle(input);
            if (Current == ArtemisScreen.Collections) return collections == null || collections.Handle(input);
            if (Current == ArtemisScreen.Hub) return hub == null || hub.Handle(input);
            return Current == ArtemisScreen.Home ? home.Handle(input) : library.Handle(input);
        }

        // In the top bar the shell takes every button, so nothing reaches the screen under it.
        private bool HandleTopBar(ArtemisInput input, bool acts)
        {
            if (!acts) return true;
            if (Battery != null && Battery.IsOpen) return HandleBatteryCard(input);
            switch (input.Action)
            {
                case ArtemisAction.MoveLeft:
                    MoveInTopBar(-1);
                    break;
                case ArtemisAction.MoveRight:
                    MoveInTopBar(1);
                    break;
                case ArtemisAction.MoveDown:
                    ReturnToContent();
                    break;
                case ArtemisAction.Back:
                    ReturnToContent();
                    break;
                case ArtemisAction.Confirm:
                    if (input.Kind == InputKind.Press && Keyboard.FocusedElement is ButtonBase button) Invoke(button);
                    break;
            }

            return true;
        }

        // While the battery card is open A and B close it and leave the status pill focused.
        private bool HandleBatteryCard(ArtemisInput input)
        {
            switch (input.Action)
            {
                case ArtemisAction.Confirm:
                case ArtemisAction.Back:
                    if (input.Kind == InputKind.Press) Battery.Close();
                    break;
                case ArtemisAction.MoveDown:
                    Battery.Close();
                    ReturnToContent();
                    break;
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                    Battery.Close();
                    MoveInTopBar(input.Action == ArtemisAction.MoveLeft ? -1 : 1);
                    break;
            }

            return true;
        }

        // A pill that loses its battery takes no focus any more, so the focus moves on to the next button.
        private void BatteryChanged()
        {
            if (!Battery.Shown.Visible && Keyboard.FocusedElement is FrameworkElement focused && focused.Name == ControllerBattery.PillName) FocusTopBar();
            ShowHints();
        }

        private bool OnAchievementsPage => Current == ArtemisScreen.Trophies && trophies?.Page != null;

        private bool HasSectionDetail => OnAchievementsPage || store?.IsFromFriends == true
            || Current == ArtemisScreen.Store && store?.Page.IsOpen == true;

        private bool InTopBar() =>
            topBarElement != null && Keyboard.FocusedElement is DependencyObject focused && VisualTree.IsInside(topBarElement, focused);

        private bool AtTopOfContent() => Current == ArtemisScreen.Home ? home.AtTop : Current == ArtemisScreen.Friends ? friends == null || friends.AtTop
            : Current == ArtemisScreen.Trophies ? trophies == null || trophies.AtTop : Current == ArtemisScreen.Store ? store == null || store.AtTop
            : Current == ArtemisScreen.Activity ? activity == null || activity.AtTop
            : Current == ArtemisScreen.News ? news == null || news.AtTop
            : Current == ArtemisScreen.Collections ? collections == null || collections.AtTop
            : Current == ArtemisScreen.Hub ? hub == null || hub.AtTop : library.AtTop;

        private Control[] TopBarButtons() =>
            VisualTree.Descendants(topBarElement).OfType<ButtonBase>()
                .Where(b => b.Focusable && b.IsVisible && b.IsEnabled)
                .OrderBy(b => b.TranslatePoint(new Point(), topBarElement).X)
                .Cast<Control>().ToArray();

        // The section tabs take no focus, so the first button is the leftmost one: the profile picture.
        private void FocusTopBar() => TopBarButtons().FirstOrDefault()?.Focus();

        private void MoveInTopBar(int by)
        {
            var buttons = TopBarButtons();
            var at = Array.IndexOf(buttons, Keyboard.FocusedElement as Control);
            if (at < 0) return;
            buttons[Math.Max(0, Math.Min(buttons.Length - 1, at + by))].Focus();
        }

        private void ReturnToContent() => FocusContent();

        private static void Invoke(ButtonBase button)
        {
            if (UIElementAutomationPeer.CreatePeerForElement(button)?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
        }

        private FrameworkElement[] SectionParts(ArtemisScreen screen) =>
            sectionParts.TryGetValue(screen, out var parts) ? parts : Array.Empty<FrameworkElement>();

        private void CoverSection(bool cover)
        {
            foreach (var part in coveredSection) part.BeginAnimation(UIElement.VisibilityProperty, null);
            coveredSection = Array.Empty<FrameworkElement>();
            if (!cover) return;

            // Details has its own opaque backdrop. Keep the previous section measured for an immediate return.
            coveredSection = SectionParts(Current).Concat(new[] { mainBackdrop, topBarElement })
                .Where(part => part?.IsVisible == true).ToArray();
            foreach (var part in coveredSection)
                MotionPublisher.Hold(part, UIElement.VisibilityProperty, Visibility.Hidden);
        }

        private FrameworkElement SectionArtwork(ArtemisScreen screen) =>
            screen == ArtemisScreen.Home ? homeArt : screen == ArtemisScreen.Library ? libraryArt : null;

        private IEnumerable<FrameworkElement> FindSectionParts(ArtemisScreen screen)
        {
            if (window == null) yield break;
            if (screen == ArtemisScreen.Library && VisualTree.Named<FrameworkElement>(window, "ArtemisLibrarySection") is FrameworkElement librarySection)
            {
                yield return librarySection;
                yield break;
            }
            foreach (var name in screen == ArtemisScreen.Home ? HomeParts : screen == ArtemisScreen.Friends ? FriendsParts : screen == ArtemisScreen.Trophies ? TrophiesParts
                : screen == ArtemisScreen.Store ? StoreParts : screen == ArtemisScreen.Activity ? ActivityParts
                : screen == ArtemisScreen.News ? NewsParts : screen == ArtemisScreen.Collections ? CollectionsParts
                : screen == ArtemisScreen.Hub ? HubParts : LibraryParts)
            {
                var part = VisualTree.Named<FrameworkElement>(window, name);
                if (part != null) yield return part;
            }
        }

        private void Publish()
        {
            // Keep the two cover layouts measured so their first visible frame doesn't have to rebuild the grid.
            live.HomeVisibility = Current == ArtemisScreen.Home ? Visibility.Visible : homeReady ? Visibility.Hidden : Visibility.Collapsed;
            live.LibraryVisibility = Current == ArtemisScreen.Library ? Visibility.Visible : Visibility.Hidden;
            live.ArtVisibility = Current == ArtemisScreen.Library || Current == ArtemisScreen.News || Current == ArtemisScreen.Store
                ? Visibility.Visible : live.HomeVisibility;
            // Behind the Library it is the art of the game in focus there; elsewhere, Home's.
            if (homeReady) home.ShowArtOf(Current == ArtemisScreen.Library ? library.ShownGame?.Game : home.SelectedGame);
            if (Current != ArtemisScreen.Home) home.CloseCollection();
            trophies?.Show(Current == ArtemisScreen.Trophies);
            store?.Show(Current == ArtemisScreen.Store);
            activity?.Show(Current == ArtemisScreen.Activity);
            news?.Show(Current == ArtemisScreen.News);
            collections?.Show(Current == ArtemisScreen.Collections);
            hub?.Show(Current == ArtemisScreen.Hub);
            topBar.SetCurrent(Current);
        }

        private void FocusLibrary()
        {
            if (window == null || library.FiltersOpen) return;
            if (libraryFocus != null)
            {
                libraryFocus.Restore();
                return;
            }

            window.Dispatcher.BeginInvoke(new Action(() => VisualTree.Named<FrameworkElement>(window, LibraryListName)?.Focus()), DispatcherPriority.Loaded);
        }
    }
}
