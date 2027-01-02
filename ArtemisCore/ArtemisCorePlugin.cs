using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;

namespace Artemis.Core
{
    public class ArtemisCorePlugin : GenericPlugin
    {
        public static readonly Guid PluginId = Guid.Parse("9b9f6bd5-3100-4149-837e-981c786bdd10");

        private Func<int, string, System.Threading.Tasks.Task<StoreDetails>> findStoreDetails;
        private readonly bool active;
        private SettingsWatcher settingsWatcher;
        private GlassSurfaces glass;
        private MotionPublisher motion;
        private ArtemisShell shell;
        private TopBar topBar;
        private HintBar hints;
        private HomeScreen home;
        private LibraryScreen library;
        private GameSheet sheet;
        private GamePage page;
        private RunningView runningView;
        private LaunchWatch launch;
        private SessionCard sessionCard;
        private TrailerPlayer trailer;
        private LaunchMusic launchMusic;
        private bool musicStartupComplete;
        private SoundBoard sounds;
        private ProfileKeeper profiles;
        private ProfilesScreen profilesScreen;
        private ThemesScreen themesScreen;
        private WizardPreferences wizardPreferences;
        private ProfileDraft additionalProfile;
        private Action<ArtemisSettings> publishDisplay;
        private SquareKeys keys;
        private SquareArt squares;
        private StartupIntro intro;
        private IdleScreen idle;
        private WallpaperSources wallpaperSources;
        private FileSystemWatcher wallpaperWatcher;
        private AppearancePublisher appearance;
        private readonly Random wallpaperRandom = new Random();
        private SteamAccount steam;
        private TrophyStore trophies;
        private TrophySetup trophySetup;
        private StoreScreen store;
        private StorePrices prices;
        private StoreShops shops;
        private PopUps popUps;
        private Updater updater;
        private MetadataProgress metadataProgress;
        private readonly RunningGames running = new RunningGames();
        private GamePauser pauser;
        private readonly HashSet<Guid> playing = new HashSet<Guid>();

        public override Guid Id => PluginId;

        public static string DataDir { get; private set; }

        public static SettingsStore Settings { get; private set; }

        public static InputRouter Input { get; private set; }

        public ArtemisCorePlugin(IPlayniteAPI api) : base(api)
        {
            Properties = new GenericPluginProperties { HasSettings = false };
            active = ArtemisActivation.IsActive(api.ApplicationInfo.Mode, ReadFullscreenTheme(api));
            if (!active) return;

            ArtemisLog.StartSession(GetType().Assembly.GetName().Version.ToString(3));
            Words.Use(Words.LanguageFor(api.ApplicationSettings.Language), api.Resources.GetString);
            ArtemisLog.Info($"Language: {Words.Language} (Playnite: {api.ApplicationSettings.Language})");
            var app = Application.Current;
            app?.Dispatcher.Invoke(() => ResourceWriter.Set(app.Resources, "ArtemisCheckingAddons", true));
        }


        private void Start(IPlayniteAPI api)
        {
            DataDir = GetPluginUserDataPath();
            Directory.CreateDirectory(DataDir);
            ArtemisLog.Info("Data folder: " + DataDir);

            var settingsFile = Path.Combine(DataDir, "settings.json");
            profiles = new ProfileKeeper(api, DataDir, settingsFile);
            Settings = new SettingsStore(profiles.Begin(), null, profiles.SharedSettings);
            Settings.Load();

            var app = Application.Current;
            if (app == null) return;

            var themeFolder = Path.Combine(api.Paths.ConfigurationPath, "Themes", "Fullscreen", ArtemisActivation.ThemeId);
            var paletteFolder = Path.Combine(themeFolder, "Palettes");
            var palettes = Palette.LoadFolder(paletteFolder);
            ArtemisLog.Info($"{palettes.Count} palettes in {paletteFolder}");

            var version = GetType().Assembly.GetName().Version.ToString(3);
            var storeClient = StoreClient.Web(version);
            var storePictures = StorePictures.Web(Path.Combine(DataDir, "Store", "Pictures"), version);
            wallpaperSources = new WallpaperSources(DataDir, () => api.Database.Games, api.Database.GetFullFilePath, storePictures.Get);
            wallpaperSources.Shuffle(Settings, wallpaperRandom);
            var wallhaven = new Wallhaven(DataDir, storePictures.Download);
            var playerCountClient = new PlayerCountClient(version);
            var steamSearch = new SteamSearchMemory(Path.Combine(DataDir, "steam-app-ids.json"));
            findStoreDetails = storeClient.Details;
            var screenshotSources = new GameScreenshotSources(DataDir, api.Paths.ExtensionsDataPath, storeClient.Details,
                name => steamSearch.Find(name, playerCountClient.Search, exact: true), GameScreenshotSources.Web(version));
            keys = new SquareKeys(api.Paths.ExtensionsDataPath);
            var steamGridDb = new SteamGridDb(version);
            squares = new SquareArt(Path.Combine(DataDir, "Square"), steamGridDb, () => api.Database.Games.Where(g => !g.Hidden));
            var priceWeb = PriceWeb.Http(version);
            prices = new StorePrices(priceWeb, () => Secret.Unprotect(Settings.Current.GgDealsKey, SecretPurpose.GgDeals));
            shops = new StoreShops(priceWeb, () => Secret.Unprotect(Settings.Current.IsThereAnyDealKey, SecretPurpose.IsThereAnyDeal));

            app.Dispatcher.Invoke(() =>
            {
                var live = new LiveState();
                ResourceWriter.Set(app.Resources, "ArtemisLive", live);
                appearance = new AppearancePublisher(app.Resources, palettes);
                var streams = new StreamDevices(new StreamDeviceStore(DataDir), app.Dispatcher);
                motion = new MotionPublisher(app.Resources);
                Func<string, Task<string>> resolveWallpaper = async key =>
                {
                    var parts = key.Split(':');
                    if (parts.Length != 3 || parts[0] != "online") return await wallpaperSources.LocalPath(wallpaperSources.Resolve(key)?.Path);
                    var saved = wallhaven.Saved(parts[1], parts[2], palettes.FirstOrDefault(p => p.Id == parts[1]));
                    return saved == null ? null : await wallhaven.FileFor(parts[1], saved, true);
                };
                appearance.Wallpaper = new WallpaperBackdrop(app.Resources, wallpaperSources.Pictures, motion, resolveWallpaper);
                wallpaperWatcher = wallpaperSources.WatchOwn(key =>
                    app.Dispatcher.BeginInvoke(new Action(() => appearance.Wallpaper.FileChanged(Settings.Current, key))));
                intro = new StartupIntro(live, motion, Settings.Current.StartupLogo &&
                    !profiles.NeedsFirstSetup && profiles.SignedIn?.NeedsAppearanceSetup != true &&
                    profiles.SignedIn?.NeedsPreferencesSetup != true);
                intro.Skipped += () => sounds?.StopStartup();
                glass = new GlassSurfaces(app.Dispatcher, motion, path => api.Database.GetFullFilePath(path));
                Input = new InputRouter(app.Dispatcher);
                NativeFullscreenDialogs.Attach(glass, motion, Input, () => shell?.GameMenuPending == true || shell?.FilterPresetsPending == true,
                    dialog => library?.ObserveFilterPresetDialog(dialog), (modal, open) => hints?.ShowModal(modal, open));
                topBar = new TopBar(app.Resources, live, app.Dispatcher);
                app.Resources["ArtemisAppLogo"] = AppLogo.Load();
                hints = new HintBar(app.Resources, live);
                Input.HoldProgressChanged += hints.SetHoldProgress;
                Input.PromptInput += hints.ObserveInput;
                steam = new SteamAccount(app.Dispatcher, DataDir);
                trophies = new TrophyStore(() => TrophySource.Find(api), action => app.Dispatcher.BeginInvoke(action));
                trophySetup = new TrophySetup(api, trophies, Path.Combine(DataDir, "trophy-setup.txt"),
                    () => shell != null && shell.ArtemisInFront && !api.Database.Games.Any(g => g.IsRunning || g.IsLaunching),
                    () => steam.SignedIn && steam.Connection.SteamId != 0 ? steam.Connection.SteamId.ToString() : null, app.Dispatcher);
                steam.UseProfileFolder(Path.GetDirectoryName(Settings.FilePath));
                updater = new Updater(api, app.Dispatcher, DataDir, GetType().Assembly.GetName().Version, () => Settings.Current.CheckForUpdates);
                var settingsScreen = new SettingsScreen(live, Settings, motion, palettes, version, keys.SourceFor,
                    () => steam.SignedIn ? Words.Say("ArtemisCoreTextSignedInAs0", steam.Connection.Login.AccountName) : null,
                    purpose => purpose == SecretPurpose.GgDeals ? prices.KeyRefused : purpose == SecretPurpose.IsThereAnyDeal && shops.KeyRefused,
                    streams, glass.Follow, () => updater.Status);
                UseUpdates(settingsScreen);
                var displaySettings = Settings.Current;
                var effectivePerformance = displaySettings.PerformanceMode;
                publishDisplay = current =>
                {
                    displaySettings = current;
                    var effective = streams.Effective(current);
                    effectivePerformance = effective.PerformanceMode;
                    Publish(appearance, glass, motion, topBar, hints, effective);
                    idle?.Apply(effective);
                    page?.ApplyTrailerPreviewSettings(effective);
                };
                themesScreen = new ThemesScreen(live, Settings, motion, palettes, publishDisplay,
                    () => profiles.DisplayName, () => home?.ThemePreview(), wallpaperSources, wallhaven, glass.Follow);
                wizardPreferences = new WizardPreferences(live, Settings, SaveWizardPreferences);
                wizardPreferences.BackRequested += ReturnToAppearanceSetup;
                wizardPreferences.Finished += FinishProfileWizard;
                settingsScreen.ThemesRequested += themesScreen.Open;
                themesScreen.LeftSettings += settingsScreen.Close;
                var keyEntry = new SquareKeyEntry(api, Settings, steamGridDb, settingsScreen);
                var keyRow = settingsScreen.Row("ArtemisCoreTextSteamGridDBKey");
                if (keyRow != null) keyRow.Open = () => keyEntry.Ask(keyRow);
                UseStoreKeys(api, app, settingsScreen);
                page = new GamePage(api, live, motion, running, () => Settings.Current, screenshotSources, storePictures,
                    Path.Combine(DataDir, "Cache", "DescriptionImages"), glass.Follow, () => launchMusic?.Silence());
                page.StoreInfo = findStoreDetails;
                var defaultPalette = palettes.FirstOrDefault(p => p.Id == Palette.DefaultId);
                profilesScreen = new ProfilesScreen(api, live, motion, profiles)
                {
                    LoadBackdrop = async id =>
                    {
                        if (id == Guid.Empty)
                            return defaultPalette == null ? null : new ProfileBackdropScene(defaultPalette, null, WallpaperVeil.Normal);

                        var settingsPath = profiles.Store.SettingsPath(id);
                        var profileLook = await Task.Run(() =>
                        {
                            var store = new SettingsStore(settingsPath);
                            store.Load();
                            return store.Current;
                        });
                        var palette = palettes.FirstOrDefault(p => p.Id == profileLook.Palette)
                            ?? defaultPalette;
                        if (palette == null) return null;

                        WallpaperPicture picture = null;
                        if (!string.IsNullOrEmpty(profileLook.Wallpaper))
                        {
                            try
                            {
                                var path = await resolveWallpaper(profileLook.Wallpaper);
                                picture = await wallpaperSources.Pictures.Load(path, DisplayRate.WidthOf(app.MainWindow));
                            }
                            catch (Exception error) { ArtemisLog.Error("Profiles: wallpaper preview unavailable", error); }
                        }

                        return new ProfileBackdropScene(palette, picture, profileLook.WallpaperVeil, profileLook.Accent, appearance.ToneFor(palette));
                    }
                };
                profilesScreen.BeginAdditionalSetup = BeginAdditionalSetup;
                profilesScreen.StartingProfile += id =>
                {
                    if (profiles.SignedIn?.Id == id) return;
                    var target = new SettingsStore(profiles.Store.SettingsPath(id), sharedPath: profiles.SharedSettings);
                    target.Load();
                    wallpaperSources.Shuffle(target, wallpaperRandom);
                };
                var quickMenu = new QuickMenu(api, live, motion, running, settingsScreen, () => shell != null && shell.ArtemisInFront,
                    () => profiles.DisplayName, streams: streams, profiles: profilesScreen, themes: themesScreen, follow: glass.Follow);
                launch = new LaunchWatch(api, app.Dispatcher, DataDir);
                launch.FadingOut += _ => launchMusic?.Silence();
                runningView = new RunningView(api, live, motion, running, launch, () => quickMenu.IsOpen || settingsScreen.IsOpen);
                sessionCard = new SessionCard(api, live, motion, () => shell != null && shell.CanShowSessionCard, () => quickMenu.IsOpen || settingsScreen.IsOpen);
                shell = new ArtemisShell(live, Input, home = new HomeScreen(api, app.Resources, glass, motion, running, () => Settings.Current, squares),
                    library = new LibraryScreen(api, app.Resources, motion, () => streams.Effective(Settings.Current), squares), topBar, hints, settingsScreen, quickMenu, motion, page, runningView, sessionCard, profilesScreen, themesScreen, wizardPreferences, glass.Follow);
                shell.Streams = streams;
                home.DataFolder = DataDir;
                sheet = new GameSheet(api, motion, () => Settings.Current, screenshotSources, storePictures);
                shell.UseSheet(sheet);
                idle = new IdleScreen(app.Dispatcher, motion, Input,
                    () => shell.CanShowIdle && !api.Database.Games.Any(game => game.IsLaunching || game.IsRunning),
                    () => api.Database.Games.Where(game => !game.Hidden && IdleArtwork.CanResolve(game.BackgroundImage))
                        .Select(game => new IdleArt(api.Database.GetFullFilePath(game.BackgroundImage), game.Name,
                            game.LastActivity, game.Added, game.Playtime)));
                shell.EditImages = id =>
                {
                    var game = api.Database.Games.Get(id);
                    var window = app.MainWindow;
                    var host = window == null ? null : VisualTree.Named<Grid>(window, "ArtemisGameImagePickerHost");
                    if (game != null && host != null)
                        new GameImagePicker(window, host, Input, game, new GameImageSave(api, squares), steamGridDb,
                            keys.KeyFor(Settings.Current), Settings.Current.UsesSquareArt, shell.FocusContent, motion, glass.Follow).ShowPicker();
                };
                shell.OpenScreenshotSource = (id, menu) => ScreenshotSourceMenu.Open(menu, Input, api,
                    api.Database.Games.Get(id), screenshotSources,
                    () => StoreCurrencies.For(Settings.Current.StoreCountry, StoreCurrencies.WindowsRegion()).Country, page.RefreshScreenshots, motion);
                trailer = new TrailerPlayer(live, () => launchMusic?.Silence(), () => hints.Style, Path.Combine(DataDir, "TrailerBrowser"));
                trailer.SignedInProfile = Path.Combine(DataDir, "store-browser");
                trailer.CoverOf = name =>
                {
                    var cover = api.Database.Games.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))?.CoverImage;
                    return string.IsNullOrEmpty(cover) ? null : api.Database.GetFullFilePath(cover);
                };
                trailer.SignInToYouTube = id => OpenPage("https://www.youtube.com/watch?v=" + id);
                hints.StyleChanged += trailer.RefreshHints;
                shell.Trailer = trailer;
                running.InstallFolder = id => api.Database.Games.Get(id)?.InstallDirectory;
                pauser = new GamePauser(running, () => Settings.Current.PauseOnGuide);
                shell.Pauser = pauser;
                quickMenu.Pauser = pauser;
                runningView.Pauser = pauser;
                pauser.Changed += () =>
                {
                    quickMenu.RefreshStatus();
                    runningView.Refresh();
                };
                home.Trailer = trailer;
                page.Trailer = trailer;
                sheet.Trailer = trailer;
                trailer.Closed += shell.ShowHintsNow;
                UseStreamSetup(api, streams, settingsScreen);
                if (settingsScreen.Streaming != null)
                    settingsScreen.Streaming.Profiles = () => profiles.Enabled ? (IReadOnlyList<ProfileRecord>)profiles.Store.Profiles : new ProfileRecord[0];
                var counts = new PlayerCounts(playerCountClient, steamSearch, app.Dispatcher, () => Settings.Current);
                var battery = new ControllerBattery(app.Resources, app.Dispatcher, Settings.Current);
                shell.Battery = battery;
                battery.Changed += () => topBar.ShowBattery(battery.Shown.Visible);
                home.Counts = counts;
                library.Counts = counts;
                page.Counts = counts;
                Input.Listen(page.Handle, page.Owns);
                Input.Listen(runningView.Handle, runningView.Owns);
                Input.PadBackPressed += runningView.PadBack;
                Input.Listen(sessionCard.Handle, sessionCard.Owns);
                Input.Listen(quickMenu.Handle, quickMenu.Owns);
                Input.Listen(settingsScreen.Handle, settingsScreen.Owns);
                Input.Listen(themesScreen.Handle, themesScreen.Owns);
                Input.Listen(profilesScreen.Handle, profilesScreen.Owns);
                Input.Listen(wizardPreferences.Handle, wizardPreferences.Owns);
                Input.Listen(trailer.Handle, trailer.Owns);
                intro.Listen(Input);
                StartFriends(api, app, live, settingsScreen);
                shell.UseTrophies(new TrophiesScreen(api, live, trophies));
                StartStore(api, app, live, storeClient, storePictures, counts);
                var activityScreen = new ActivityScreen(api, live, motion, glass.Follow);
                activityScreen.Trophies = () => trophies.All;
                activityScreen.TrophiesDue = trophies.RefreshIfOld;
                trophies.Changed += activityScreen.TrophiesChanged;
                activityScreen.Identity = () =>
                {
                    var linked = steam.SignedIn && steam.Connection.SteamId != 0;
                    var level = 0;
                    if (linked)
                    {
                        steam.Profiles.Load(steam.Connection.SteamId);
                        level = steam.Profiles.For(steam.Connection.SteamId)?.Level ?? 0;
                    }

                    // Steam's own picture when the account is connected.
                    var avatar = live.ProfileAvatar;
                    var url = linked ? steam.Friends.Self()?.AvatarUrl : null;
                    if (url != null)
                    {
                        var face = new AvatarView(avatar?.Letter, avatar?.Background, avatar?.Picture);
                        var cached = steam.Avatars.Get(url, image => face.Picture = image);
                        if (cached != null) face.Picture = cached;
                        avatar = face;
                    }

                    return new ProfileIdentity
                    {
                        Name = profiles.SignedIn?.Name ?? profiles.DisplayName,
                        Avatar = avatar,
                        AvatarKey = url,
                        Level = level,
                        Online = linked && steam.Connection.IsOnline
                    };
                };
                trophies.Changed += activityScreen.Refresh;
                shell.UseActivity(activityScreen);
                shell.UseCollections(new CollectionsScreen(api, live) { Blur = () => Settings.Current.HomeBlur });
                var hubScreen = new HubScreen(api, live)
                {
                    Trophies = () => trophies.All,
                    TrophiesDue = trophies.RefreshIfOld,
                    Identity = activityScreen.Identity,
                    Reviews = steamReviews == null ? (Func<Playnite.SDK.Models.Game, System.Threading.Tasks.Task<int>>)null : steamReviews.For,
                    News = newsScreen,
                    Review = steamReviews == null ? (Func<Playnite.SDK.Models.Game, System.Threading.Tasks.Task<ReviewNote>>)null
                        : game => steamReviews.Note(game, Words.Language == "es"),
                    Avatar = async url => await storePictures.Decode(url, 96),
                    OpenReview = OpenPage,
                    Friends = () => steam.SignedIn && steam.Friends.HasList ? steam.Friends.List() : null,
                    FriendRow = friend => new FriendTile(friend, new FriendFace(friend, steam.Avatars, friend.IsOnline ? FriendRing.Game : FriendRing.None), DateTime.Now),
                    Deals = async () =>
                    {
                        var country = StoreCurrencies.For(Settings.Current.StoreCountry, StoreCurrencies.WindowsRegion()).Country;
                        var ids = await storeClient.FrontIds("specials", country).ConfigureAwait(false);
                        var games = ids == null ? null : await storeClient.Items(ids, country).ConfigureAwait(false);
                        return games?.Where(g => g.Discount > 0 && !g.IsFree).Take(10).ToList();
                    },
                    DealArt = async url => await storePictures.Decode(url, 880)
                };
                trophies.Changed += hubScreen.Refresh;
                newsScreen.Delivered += hubScreen.NewsArrived;
                shell.UseHub(hubScreen);
                // The account's level and online state arrive after the page is drawn.
                var shownAccount = "";
                steam.Connection.Changed += () =>
                {
                    var account = steam.SignedIn && steam.Connection.SteamId != 0
                        ? steam.Profiles.For(steam.Connection.SteamId)?.Level + "|" + steam.Connection.IsOnline + "|" + steam.Friends.Self()?.AvatarUrl : "";
                    if (account == shownAccount) return;
                    shownAccount = account;
                    activityScreen.Refresh();
                };
                shell.Running = running;
                Input.Listen(shell.HandleGuide, shell.OwnsGuide);
                sounds = new SoundBoard(new SoundPacks(themeFolder, DataDir), api.Paths.ConfigurationPath);
                sounds.Apply(Settings.Current);
                settingsScreen.UseSoundPacks(sounds, () =>
                {
                    var window = app.MainWindow;
                    var host = window == null ? null : VisualTree.Named<ContentControl>(window, SoundPackBrowser.HostName);
                    if (host == null)
                    {
                        ArtemisLog.Info("Sound packs: the theme has no sound pack dialog host");
                        return;
                    }
                    new SoundPackBrowser(window, host, Input, sounds, Settings, hints, motion, glass.Follow,
                        settingsScreen.RefreshSoundPacks, settingsScreen.RestoreSoundBrowserFocus, (prompt, caption, prefill) =>
                        {
                            var typed = api.Dialogs.SelectString(prompt, caption, prefill);
                            return typed != null && typed.Result ? typed.SelectedString : null;
                        }, name => ConfirmSoundPackRemoval(api, name)).Show();
                });
                var overTrailer = false;
                var quickMenuWasOpen = false;
                var facts = PressFacts.None;
                shell.DetailsOpened += () => facts |= PressFacts.OpenedDetails;
                settingsScreen.SteppedWithin += () => facts |= PressFacts.SteppedWithin;
                Input.KeyTyped += () => facts |= PressFacts.Typed;
                Input.Delivering += input =>
                {
                    overTrailer = trailer.IsOpen;
                    quickMenuWasOpen = quickMenu.IsOpen;
                    facts = hints.BackGoesNowhere ? PressFacts.BackGoesNowhere : PressFacts.None;
                };
                Input.Delivering += sounds.Delivering;
                Input.Delivered += (input, taken) =>
                {
                    if (quickMenuWasOpen && !quickMenu.IsOpen) facts |= PressFacts.ClosedQuickMenu;
                    if (!overTrailer) sounds.Delivered(input, taken, quickMenu.IsOpen, facts);
                };
                Input.PassedToPlaynite += (button, fresh) => sounds.PassedToPlaynite(button, fresh, hints.BackGoesNowhere,
                    NativeFullscreenDialogs.TypesOnKeyboard(System.Windows.Input.Keyboard.FocusedElement));
                publishDisplay(Settings.Current);
                var effectiveCoverSize = streams.Effective(Settings.Current).CoverSize;
                streams.Changed += () =>
                {
                    var current = streams.Effective(Settings.Current);
                    if (effectivePerformance != streams.Effective(displaySettings).PerformanceMode) publishDisplay(displaySettings);
                    if (effectiveCoverSize != current.CoverSize)
                    {
                        effectiveCoverSize = current.CoverSize;
                        library.Apply(current);
                    }
                };
                Settings.Changed += (s, e) =>
                {
                    if (!Settings.Current.PauseOnGuide) pauser.Resume("Pause games on Guide was turned off");
                    publishDisplay(Settings.Current);
                    shell.ReconcileSectionVisibility();
                    var effective = streams.Effective(Settings.Current);
                    effectiveCoverSize = effective.CoverSize;
                    home.ApplyTabs(TabSource.Artemis);
                    home.ShowTimes(Settings.Current.HltbTimes);
                    home.RefreshAgeRating();
                    home.RefreshBlur();
                    page.RefreshAgeRating();
                    library.Apply(Settings.Current);
                    sounds.Apply(Settings.Current);
                    launchMusic?.Apply(Settings.Current);
                    counts.Apply(Settings.Current);
                    battery.Apply(Settings.Current);
                    store?.Apply();
                    ApplySquares();
                };
                settingsWatcher = new SettingsWatcher(Settings.FilePath, Settings, app.Dispatcher);
                profiles.SignedInChanged += () =>
                {
                    idle.Reset();
                    page.InterruptTrailerPreview();
                    settingsWatcher.Dispose();
                    settingsWatcher = new SettingsWatcher(Settings.FilePath, Settings, app.Dispatcher);
                    shell.ReloadHome();
                };
                ResourceWriter.Set(app.Resources, "ArtemisCoreNoticeVisibility", Visibility.Collapsed);
            });
        }

        // Steam friends for the signed-in profile: the Friends section, the sign-in screen, the top bar's pill, friends on
        // Home and the game page, and the activity pop-ups.
        private void StartFriends(IPlayniteAPI api, Application app, LiveState live, SettingsScreen settingsScreen)
        {
            var steamLibrary = new SteamLibraryIndex(() => api.Database.Games, api.Database.GetFullFilePath);
            var onGames = new FriendsOnGames(steam, steamLibrary);
            home.Friends = onGames;
            library.Friends = onGames;
            page.Friends = onGames;
            onGames.Watch(() => home.ShownGames);
            onGames.Watch(() => new[] { library.ShownGame });
            onGames.Watch(() => page.ShownGames);
            var friendsScreen = new FriendsScreen(live, steam, onGames, steamLibrary);
            var signInScreen = new SteamSignInScreen(live, steam);
            var chat = new ChatScreen(live, steam, onGames, Input, () => shell.ChatInFront);
            shell.UseFriends(friendsScreen, signInScreen, chat);
            Input.Listen(signInScreen.Handle, signInScreen.Owns);
            Input.Listen(chat.Handle, chat.Owns);
            chat.FriendsOpen = () => friendsScreen.IsShown;
            friendsScreen.ChatRequested += chat.Open;
            popUps = new PopUps(app.Dispatcher, motion, () => shell.ArtemisInFront && playing.Count == 0 && !signInScreen.IsOpen, glass.Follow);
            hints.StyleChanged += popUps.RefreshHint;
            new FriendActivity(steam, onGames, popUps, () => Settings.Current, app.Dispatcher) { OpenChat = chat.Open };
            Input.Listen(popUps.Handle, popUps.Owns);
            steam.Chat.Changed += () => topBar.ShowUnread(steam.SignedIn ? steam.Chat.UnreadFriends : 0);

            var accountRow = settingsScreen.Row("ArtemisCoreTextSteamAccount");
            if (accountRow != null)
            {
                accountRow.ActionLabel = () => steam.SignedIn ? "ArtemisCoreTextSignOut" : "ArtemisCoreTextSignIn";
                accountRow.Open = () =>
                {
                    if (!steam.SignedIn)
                    {
                        signInScreen.Open();
                        return;
                    }

                    var answer = api.Dialogs.ShowMessage(Words.Say("ArtemisCoreTextSteamSignOutConfirmation"),
                        Words.Say("ArtemisCoreTextSteamAccount"), MessageBoxButton.YesNo);
                    if (answer == MessageBoxResult.Yes) steam.Connection.SignOut();
                };
            }

            // The top bar's profile button wears the Steam account's picture.
            Action showPicture = () =>
            {
                var url = steam.SignedIn ? steam.Friends.Self()?.AvatarUrl : null;
                if (url == null) topBar.ShowSteamPicture(null);
                else
                {
                    var cached = steam.Avatars.Get(url, topBar.ShowSteamPicture);
                    if (cached != null) topBar.ShowSteamPicture(cached);
                }
            };
            steam.Connection.Changed += showPicture;
            steam.Connection.LoginChanged += showPicture;
            showPicture();
            Action showPill = () =>
            {
                var shown = steam.SignedIn && steam.Friends.HasList;
                topBar.ShowFriends(shown ? steam.Friends.List().Count(f => f.IsOnline) : (int?)null);
            };
            steam.Connection.Changed += showPill;
            steam.Connection.LoginChanged += () =>
            {
                showPill();
                popUps.Clear();
                if (accountRow != null) settingsScreen.Refresh(accountRow);
            };
            profiles.SignedInChanged += () => steam.UseProfileFolder(Path.GetDirectoryName(Settings.FilePath));
        }

        // The Store section: Steam's store, its pictures and the last lists kept in the data folder.
        private NewsScreen newsScreen;
        private SteamReviews steamReviews;

        private void StartStore(IPlayniteAPI api, Application app, LiveState live, StoreClient client, StorePictures pictures, PlayerCounts counts)
        {
            store = new StoreScreen(api, live, client, new StoreLists(DataDir),
                pictures, () => Settings.Current.StoreCountry, () => steam != null && steam.SignedIn,
                new StoreWishlist(steam.Connection) { Public = () => ReadPublicWishlist(client) }, counts, Input,
                prices, shops, () => Settings.Current.KeyshopPrices);
            store.Page.WishlistRefused += () => popUps?.Show(new PopUp("store:wishlist", null, Words.Say("ArtemisCoreTextWishlist"), Words.Say("ArtemisCoreTextSteamDidntChangeYourWishlist")));
            store.Page.TrailerRequested += trailer.OpenStream;
            trailer.AccentOf = name => store.Page.Model?.Name == name ? store.Page.Model.Accent : null;
            steam.Connection.LoginChanged += () => app.Dispatcher.BeginInvoke(new Action(() =>
            {
                store.Wishlist.Forget();
                store.ForgetWishlist();
            }));
            // Steam's pages open in Playnite's own browser, so the player stays in Playnite.
            store.Page.SteamRequested += (game, button) => OpenStorePage(game.AppId);
            store.SteamStoreRequested += () => OpenStorePage(null);
            store.BuyRequested += game => OpenStorePage(game.AppId);
            shell.UseStore(store);

            var steamApps = new SteamApps(client);
            var online = new OnlineTrailers(steamApps, client, Path.Combine(DataDir, "online-trailers-2.txt"));
            page.OnlineTrailers = online;
            var reviews = steamReviews = new SteamReviews(steamApps, client);
            home.Reviews = reviews;
            sheet.OnlineTrailers = online;
            sheet.Reviews = reviews;
            var news = newsScreen = new NewsScreen(api, live, new NewsFeed(steamApps) { Account = steam?.Connection }, pictures)
            {
                Trailers = online,
                Cache = new NewsCache(DataDir),
                OpenPage = OpenPage,
                PlayTrailer = trailer.OpenStream
            };
            steam.Connection.LoginChanged += () => app.Dispatcher.BeginInvoke(new Action(news.Forget));
            shell.UseNews(news);
        }

        private static async System.Threading.Tasks.Task<System.Collections.Generic.List<int>> ReadPublicWishlist(StoreClient client)
        {
            ulong id = 0;
            try
            {
                var steamPath = BigPicture.SteamPath();
                if (steamPath != null) id = StoreWishlist.LocalSteamId(File.ReadAllText(Path.Combine(steamPath, "config", "loginusers.vdf")));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                ArtemisLog.Info("Store: Steam's local account can't be read (" + error.GetType().Name + ")");
            }

            return id == 0 ? null : await client.PublicWishlist(id).ConfigureAwait(false);
        }

        // Without WebView2 the default browser opens the page.
        private void OpenStorePage(int? appId) => OpenPage(BigPicture.WebLink(appId));

        private void OpenPage(string url)
        {
            try
            {
                if (new StoreBrowser(Input, Path.Combine(DataDir, "store-browser")).Show(url)) return;
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Store: the browser didn't open the page", error);
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception other)
            {
                ArtemisLog.Info("Store: the default browser could not be opened (" + other.GetType().Name + ")");
            }
        }

        private void UseUpdates(SettingsScreen settingsScreen)
        {
            var row = settingsScreen.Row("ArtemisCoreTextCheckForUpdates");
            if (row == null) return;
            row.ActionLabel = () => "ArtemisCoreTextCheck";
            row.Open = updater.CheckNow;
            updater.Changed += () => settingsScreen.Refresh(row);
        }

        private static void UseStreamSetup(IPlayniteAPI api, StreamDevices streams, SettingsScreen settingsScreen)
        {
            var rows = settingsScreen.Streaming;
            if (rows == null) return;
            var setup = new StreamSetup(streams, (prompt, caption, prefill) =>
            {
                var typed = api.Dialogs.SelectString(prompt, caption, prefill);
                return typed != null && typed.Result ? typed.SelectedString : null;
            }, fingerprint => TrustCertificate(api, fingerprint), settingsScreen.Refresh);
            rows.Port.Open = () => _ = setup.EnterPort(rows.Port);
            rows.Token.Open = () => _ = setup.EnterToken(rows.Token);
            rows.ResetPort = () => _ = setup.ResetPort(rows.Port);
            rows.RemoveToken = () => _ = setup.RemoveToken(rows.Token);
        }

        // Cancel is the default and B's answer, so a stray A never trusts a certificate.
        private static bool TrustCertificate(IPlayniteAPI api, string fingerprint)
        {
            var cancel = new MessageBoxOption(Words.Say("ArtemisCoreTextCancel"), true, true);
            var trust = new MessageBoxOption(Words.Say("ArtemisCoreTextTrust"));
            var answer = api.Dialogs.ShowMessage(Words.Say("ArtemisCoreTextVibepolloCertificatePrompt") +
                Environment.NewLine + Environment.NewLine + fingerprint, Words.Say("ArtemisCoreTextVibepolloCertificate"), MessageBoxImage.Warning,
                new List<MessageBoxOption> { cancel, trust });
            return answer == trust;
        }

        private static bool ConfirmSoundPackRemoval(IPlayniteAPI api, string name)
        {
            var cancel = new MessageBoxOption(Words.Say("ArtemisCoreTextCancel"), true, true);
            var remove = new MessageBoxOption(Words.Say("ArtemisCoreTextRemove"));
            var answer = api.Dialogs.ShowMessage(Words.Say("ArtemisCoreTextSoundPackRemovePrompt", name),
                Words.Say("ArtemisCoreTextSoundPackRemove"), MessageBoxImage.None, new List<MessageBoxOption> { cancel, remove });
            return answer == remove;
        }

        private void UseStoreKeys(IPlayniteAPI api, Application app, SettingsScreen settingsScreen)
        {
            var entry = new StoreKeyEntry(api, Settings, settingsScreen);
            var ggRow = settingsScreen.Row("ArtemisCoreTextGGDealsKey");
            var itadRow = settingsScreen.Row("ArtemisCoreTextIsThereAnyDealKey");
            var gg = new StoreKeyService("GG.deals",
                Words.Say("ArtemisCoreTextYourFreeAPIKeyFromGgDealsSettingsAPIItStaysOn"), SecretPurpose.GgDeals,
                key => prices.CheckKey(key, StoreCurrencies.For(Settings.Current.StoreCountry, StoreCurrencies.WindowsRegion()).Country), (s, v) => s.GgDealsKey = v);
            var itad = new StoreKeyService("IsThereAnyDeal",
                Words.Say("ArtemisCoreTextYourFreeAPIKeyFromIsthereanydealComSettingsAPIItStaysOn"),
                SecretPurpose.IsThereAnyDeal, key => shops.CheckKey(key), (s, v) => s.IsThereAnyDealKey = v);
            if (ggRow != null) ggRow.Open = () => entry.Ask(ggRow, gg);
            if (itadRow != null) itadRow.Open = () => entry.Ask(itadRow, itad);
            prices.KeyRefusedChanged += () => app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ggRow != null) settingsScreen.Refresh(ggRow);
            }));
            shops.KeyRefusedChanged += () => app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (itadRow != null) settingsScreen.Refresh(itadRow);
            }));
        }

        // Applies settings everywhere; the Themes screen also passes unsaved ones to preview them.
        private static void Publish(AppearancePublisher appearance, GlassSurfaces glass, MotionPublisher motion, TopBar topBar, HintBar hints,
            ArtemisSettings settings)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            motion.Apply(settings);
            var palette = appearance.Apply(settings);
            var resourcesMs = watch.ElapsedMilliseconds;
            glass.Tone = appearance.ToneFor(palette);
            glass.Enabled = !settings.PerformanceMode;
            glass.Refresh();
            var glassMs = watch.ElapsedMilliseconds - resourcesMs;
            topBar.Apply(settings);
            hints.Apply(settings);
            ArtemisLog.Info($"Appearance: palette {palette?.Id ?? "none"} (asked {settings.Palette}), accent {(settings.Accent.Length > 0 ? settings.Accent : "from palette")}, corners {settings.Corners}, glass {(glass.Enabled ? "blurred" : "solid")} in {watch.ElapsedMilliseconds} ms (resources {resourcesMs}, glass {glassMs})");
        }

        public override void OnGameSelected(OnGameSelectedEventArgs args)
        {
            // Playnite can announce its initial selection before OnApplicationStarted.
            if (!active || musicStartupComplete || launchMusic != null) return;
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher?.CheckAccess() == true) launchMusic = ConnectMusic(dispatcher);
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            var app = Application.Current;
            if (!active || app == null) return;
            metadataProgress = new MetadataProgress();
            metadataProgress.Attach(PlayniteApi, app.Dispatcher);
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (launchMusic == null) launchMusic = ConnectMusic(app.Dispatcher);
                musicStartupComplete = true;
                var checkTime = System.Diagnostics.Stopwatch.StartNew();
                var checks = RequiredAddons.Check(PlayniteApi.Addons);
                ArtemisLog.Info($"Startup: checked required add-ons in {checkTime.ElapsedMilliseconds} ms");
                var blocked = checks.Where(addon => !addon.IsReady).ToList();
                if (blocked.Count != 0)
                {
                    ArtemisLog.Info("Startup paused for required add-ons: " + string.Join(", ", blocked.Select(addon => addon.Name)));
                    ResourceWriter.Set(app.Resources, "ArtemisRequiredAddonChecks", checks);
                    ResourceWriter.Set(app.Resources, "ArtemisCheckingAddons", false);
                    return;
                }

                Start(PlayniteApi);
                glass.AdoptExisting();
                motion.AdoptExisting();
                motion.UseDisplay(Application.Current.MainWindow);
                hints.ClaimPlaynitePrompts();
                profiles.Attach(Settings, app.Resources, app.Dispatcher, steam, (LiveState)app.Resources["ArtemisLive"]);
                appearance.Wallpaper.RefreshDisplay(Settings.Current);
                sounds.Preload();
                sounds.Apply(Settings.Current);
                shell.Start(Application.Current.MainWindow, AddonData.Find(PlayniteApi, trophies));
                launchMusic?.Apply(Settings.Current);
                if (profilesScreen.OpenFirstSetup())
                {
                    ResourceWriter.Set(app.Resources, "ArtemisCheckingAddons", false);
                    profilesScreen.Closed += FinishFirstProfileStartup;
                    return;
                }

                ContinueFirstSetup(fromCheck: true);
            }), DispatcherPriority.Loaded);
        }

        private void FinishFirstProfileStartup()
        {
            profilesScreen.Closed -= FinishFirstProfileStartup;
            ContinueFirstSetup();
        }

        private void ContinueFirstSetup(bool fromCheck = false)
        {
            if ((profiles.SignedIn?.NeedsAppearanceSetup == true && OpenAppearanceSetup()) ||
                (profiles.SignedIn?.NeedsPreferencesSetup == true && wizardPreferences.Open()))
            {
                if (fromCheck) ResourceWriter.Set(Application.Current.Resources, "ArtemisCheckingAddons", false);
                return;
            }
            FinishStartup(fromCheck);
        }

        private bool BeginAdditionalSetup(ProfileDraft draft)
        {
            if (!wizardPreferences.CanOpen) return false;
            additionalProfile = draft;
            if (OpenAppearanceSetup()) return true;

            additionalProfile = null;
            return false;
        }

        private bool OpenAppearanceSetup(bool showWallpaper = false) =>
            themesScreen.OpenSetup(additionalProfile?.Settings ?? Settings.Current, additionalProfile?.Profile.Name,
                SaveWizardAppearance, FinishWizardAppearance, additionalProfile == null ? (Action)null : ReturnToAdditionalAvatar,
                showWallpaper);

        private bool SaveWizardAppearance(string palette, string wallpaper)
        {
            if (additionalProfile == null)
                return Settings.SaveAppearance(palette, wallpaper) &&
                    (profiles.SignedIn?.NeedsAppearanceSetup != true || profiles.Store.CompleteAppearanceSetup());

            additionalProfile.Settings.Palette = palette;
            additionalProfile.Settings.Wallpaper = wallpaper;
            return true;
        }

        private void ReturnToAdditionalAvatar()
        {
            additionalProfile = null;
            profilesScreen.ResumeAdditionalAvatar();
        }

        private void ReturnToAppearanceSetup()
        {
            if (!OpenAppearanceSetup(showWallpaper: true)) return;
            wizardPreferences.Hide();
            shell.FocusContent();
            shell.ShowHintsNow();
        }

        private void FinishWizardAppearance()
        {
            if (additionalProfile != null)
            {
                publishDisplay(additionalProfile.Settings.Clone());
                wizardPreferences.Open(additionalProfile.Settings);
                return;
            }

            if (profiles.SignedIn?.NeedsPreferencesSetup == true && wizardPreferences.Open()) return;
            FinishProfileWizard();
        }

        private bool SaveWizardPreferences(ArtemisSettings draft) => additionalProfile == null
            ? Settings.SaveFirstRunPreferences(draft) && profiles.Store.CompletePreferencesSetup()
            : profiles.Store.AddCompleted(additionalProfile);

        private void FinishProfileWizard()
        {
            if (additionalProfile == null)
            {
                FinishWizardStartup();
                return;
            }

            var id = additionalProfile.Profile.Id;
            additionalProfile = null;
            publishDisplay(Settings.Current);
            profilesScreen.FinishAdditionalSetup(id);
        }

        private void FinishWizardStartup()
        {
            shell.FocusContent();
            shell.ShowHintsNow();
            FinishStartup();
        }

        private void FinishStartup(bool fromCheck = false)
        {
            var window = Application.Current.MainWindow;
            trophies?.Refresh();
            trophySetup?.StartLater();
            popUps?.Attach(window);
            steam?.Connection.Start();
            if (profiles.AskAtStart)
            {
                profilesScreen.Open(true);
                ProfileFromStream(DateTime.UtcNow);
            }

            intro.Play(window);
            if (fromCheck)
            {
                ResourceWriter.Set(Application.Current.Resources, "ArtemisCheckingAddons", false);
                if (!profilesScreen.IsOpen) shell.FocusContent();
            }
            idle.Attach(window);
            sounds.PlayStartup(Settings.Current.StartupSound);
            ApplySquares();
            updater?.StartLater();
        }

        private void ProfileFromStream(DateTime started)
        {
            var streams = shell.Streams;
            if (streams == null) return;
            Action decide = null;
            decide = () =>
            {
                streams.Checked -= decide;
                var id = StreamDevices.StartupProfile(streams.Status, streams.Active, DateTime.UtcNow - started, p => profiles.Store.Find(p) != null);
                if (id != null && profilesScreen.SignInAtStart(id.Value))
                    ArtemisLog.Info("Streaming: " + streams.Active.Label + " signed in its profile at start");
            };
            if (streams.HasChecked) decide();
            else streams.Checked += decide;
        }

        // Start after Playnite loads its games, so the active screen can give its games priority.
        private void ApplySquares()
        {
            var current = Settings.Current;
            squares.Apply(current.UsesSquareArt, keys.KeyFor(current), null);
            home.ApplyTiles(current);
            library.ApplySquareTiles(current);
        }

        private LaunchMusic ConnectMusic(Dispatcher dispatcher) =>
            LaunchMusic.Connect(PlayniteApi, id => launch != null && launch.Waiting(id), dispatcher);

        // Before Playnite runs the game's play action, so what is already running can be told from what the start opens.
        public override void OnGameStarting(OnGameStartingEventArgs args)
        {
            if (!active) return;
            launch?.Starting(args.Game, args.SourceAction);
            var game = args.Game;
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                launchMusic?.Play(game);
                if (launchMusic?.Sounding != true) sounds?.PlayLaunch();
                idle?.Reset();
                page?.InterruptTrailerPreview();
                trailer?.Close("a game is starting");
                shell?.CloseGamePopups();
                if (shell != null) sessionCard?.Starting(game.Id, game.Name, shell.Origin);
            }));
        }

        public override void OnGameStarted(OnGameStartedEventArgs args)
        {
            if (!active) return;
            running.Started(args.Game.Id, args.StartedProcessId);
            if (playing.Add(args.Game.Id) && playing.Count == 1) steam?.Connection.GameStarted();
            launch?.Started(args.Game.Id, args.StartedProcessId);
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                launchMusic?.Play(args.Game);
                idle?.Reset();
                page?.InterruptTrailerPreview();
                sessionCard?.Started(args.Game.Id);
                profiles?.GameStarted(args.Game.Id);
                home?.RefreshActions();
                page?.RefreshAction();
                runningView?.Refresh();
            }));
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            if (!active) return;
            running.Stopped(args.Game.Id);
            if (playing.Remove(args.Game.Id) && playing.Count == 0) steam?.Connection.GameStopped();
            trophies?.Refresh();
            var cancelled = launch != null && launch.WasCancelled(args.Game.Id);
            launch?.Stopped(args.Game.Id);
            shell?.AfterGame();
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                launchMusic?.Silence();
                pauser?.Stopped(args.Game.Id);
                page?.RefreshAction();
                sessionCard?.Stopped(args.Game.Id, args.ElapsedSeconds, cancelled);
            }));
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            if (!active) return;
            metadataProgress?.Dispose();
            Application.Current?.Dispatcher.Invoke(new Action(() =>
            {
                launch?.Shutdown();
                launchMusic?.Dispose();
                page?.ReleaseTrailerPreview();
                idle?.Dispose();
                pauser?.Stop();
                sounds?.Dispose();
            }));
            shell?.Streams?.Dispose();
            steam?.Connection.Stop();
            settingsWatcher?.Dispose();
            wallpaperWatcher?.Dispose();
            Input?.Dispose();
            ArtemisLog.Info("Artemis Core stopped");
        }

        private static string ReadFullscreenTheme(IPlayniteAPI api)
        {
            try { return api.ApplicationSettings.FullscreenTheme; }
            catch (Exception) { return null; }
        }
    }
}
