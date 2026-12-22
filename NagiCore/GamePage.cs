using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    public enum GamePagePopup { None, Overview, About }

    public sealed class BeatMark
    {
        public BeatMark(double at)
        {
            Before = new GridLength(at, GridUnitType.Star);
            After = new GridLength(1 - at, GridUnitType.Star);
        }

        public GridLength Before { get; }
        public GridLength After { get; }
    }

    public sealed class PageTabItem : Observable
    {
        private bool isCurrent;

        public PageTabItem(GamePageTab tab, Action<GamePageTab> pick)
        {
            Tab = tab;
            Label = PageTabs.Label(tab);
            Pick = new ActionCommand(() => pick(tab));
        }

        public GamePageTab Tab { get; }
        public string Label { get; }
        public ICommand Pick { get; }

        public bool IsCurrent
        {
            get => isCurrent;
            set => Set(ref isCurrent, value);
        }
    }

    // What the theme's NagiGamePage layer binds to.
    public sealed class GamePageModel : Observable
    {
        public const double RingSize = 112;
        public const double RingThickness = 10;

        private BeatCard beat;
        private GamePageTab tab;
        private GamePagePopup popup;
        private TrophyRow largeTrophy;
        private GameHighlight highlight;
        private string trophyGrades;
        private string trophyLastUnlock;
        private string trophySummary;
        private bool isPlatinum;
        private string nextName;
        private string nextProgress;
        private Brush trophyBar;
        private string description;
        internal Lazy<Task<string>> DescriptionWithImages { get; set; }

        public GamePageModel(HomeGame info, string backLabel, IList<GameFact> facts, IList<GameFact> allFacts, bool hasDescription,
            Action<GamePageTab> pickTab, TrophyTabModel trophies = null, IReadOnlyList<GamePageTab> tabs = null,
            TimelineTabModel timeline = null, GamePageShots screenshots = null, CapturesTabModel captures = null, CaptureViewerModel captureViewer = null)
        {
            Info = info;
            Trophies = trophies ?? new TrophyTabModel();
            Timeline = timeline ?? new TimelineTabModel();
            Screenshots = screenshots ?? new GamePageShots();
            Captures = captures ?? new CapturesTabModel();
            CaptureViewer = captureViewer ?? new CaptureViewerModel();
            TabOrder = tabs ?? PageTabs.For(false);
            BackLabel = backLabel;
            InstallText = Core.InstallText.For(info.Game.IsInstalled, info.Game.InstallSize);
            Facts = facts;
            AllFacts = allFacts;
            HasDescription = hasDescription;
            Tabs = TabOrder.Select(t => new PageTabItem(t, pickTab)).ToList();
            Tabs[0].IsCurrent = true;
            info.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(HomeGame.FriendRows))
                {
                    Notify(nameof(HasCards));
                    Notify(nameof(HasOverviewCards));
                }
                if (e.PropertyName != nameof(HomeGame.Trophies)) return;
                Notify(nameof(TrophyRingDash));
                Notify(nameof(TrophyPercentText));
                Notify(nameof(TrophyCountText));
                Notify(nameof(HasCards));
                Notify(nameof(HasOverviewCards));
            };
        }

        public HomeGame Info { get; }
        public string BackLabel { get; }
        public string InstallText { get; }
        public ImageSource Hero { get; internal set; }
        private IList<AboutTile> aboutTiles;
        public IList<AboutTile> AboutTiles { get => aboutTiles; internal set => Set(ref aboutTiles, value); }
        public string FirstParagraph => (DescriptionText ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim()).FirstOrDefault(line => line.Length > 80) ?? DescriptionText;
        private StoreDetails store;
        public string DeveloperName => Info.Game.Developers?.FirstOrDefault()?.Name ?? store?.Developer;
        public bool HasDeveloper => !string.IsNullOrEmpty(DeveloperName);
        public string OnlineSuffix => IsSpanish ? "en l\u00ednea" : "online";

        // What Playnite has nothing on (often a game never installed) is filled from its Steam page.
        internal void ApplyStore(StoreDetails details)
        {
            store = details;
            if (!HasDescription && !string.IsNullOrEmpty(details.Description))
            {
                Description = details.Description;
                HasDescription = true;
                Notify(nameof(HasDescription));
            }

            Notify(nameof(DeveloperName));
            Notify(nameof(HasDeveloper));
            Notify(nameof(GenresShort));
            Notify(nameof(HasGenres));
            Notify(nameof(FirstParagraph));
        }

        public string OptionsLabel => IsSpanish ? "OPCIONES" : "OPTIONS";
        public string AboutTitle => IsSpanish ? "Acerca de" : "About";
        public string GenresShort => Info.Game.Genres?.Count > 0 ? string.Join(", ", Info.Game.Genres.Take(2).Select(g => g.Name))
            : string.Join(", ", (store?.Genres ?? new string[0]).Take(2));
        public bool HasGenres => GenresShort.Length > 0;
        public string MediaText => Screenshots.HasShots ? Screenshots.Shots.Count + (IsSpanish ? " capturas" : " screenshots")
            : Screenshots.HasTrailer ? "Trailer" : (IsSpanish ? "Sin capturas" : "No media");
        internal void RefreshMedia() => Notify(nameof(MediaText));
        public string LatestTitle => IsSpanish ? "\u00daLTIMO TROFEO" : "LATEST TROPHY";
        public string LatestName => Highlight?.Unlock != null ? Highlight.Headline : (IsSpanish ? "Sin trofeos a\u00fan" : "No trophies yet");
        public string TrophyCountText => Info.Trophies?.Text ?? (IsSpanish ? "Sin logros" : "No achievements");
        public IList<GameFact> Facts { get; }
        public IList<GameFact> AllFacts { get; }
        public bool HasFacts => Facts.Count > 0;
        public bool HasDescription { get; private set; }
        public ImageSource Artwork { get; internal set; }
        public bool UsesNativeArtwork { get; internal set; }
        public string Description { get => description; internal set { Set(ref description, value); Notify(nameof(DescriptionText)); } }
        public string DescriptionText => PlainDescription.From(description);
        public IList<PageTabItem> Tabs { get; }
        public TrophyTabModel Trophies { get; }
        public TimelineTabModel Timeline { get; }
        public IReadOnlyList<GamePageTab> TabOrder { get; }
        public GamePageShots Screenshots { get; }
        public CapturesTabModel Captures { get; }
        public CaptureViewerModel CaptureViewer { get; }

        public GameHighlight Highlight
        {
            get => highlight;
            internal set
            {
                Set(ref highlight, value);
                Notify(nameof(HasHighlight));
                Notify(nameof(LatestName));
                Notify(nameof(HasOverviewCards));
            }
        }

        public bool HasHighlight => highlight != null;
        public string TrophyGrades { get => trophyGrades; internal set => Set(ref trophyGrades, value); }
        public string TrophyLastUnlock { get => trophyLastUnlock; internal set => Set(ref trophyLastUnlock, value); }
        public string TrophySummary { get => trophySummary; private set => Set(ref trophySummary, value); }
        public string NextName { get => nextName; private set { Set(ref nextName, value); Notify(nameof(HasNext)); Notify(nameof(ShowNext)); } }
        public string NextProgress { get => nextProgress; private set => Set(ref nextProgress, value); }
        public Brush TrophyBar { get => trophyBar; private set => Set(ref trophyBar, value); }
        public bool HasNext => !string.IsNullOrEmpty(nextName);
        public string NextLabel => IsSpanish ? "Pr\u00f3ximo desaf\u00edo:" : "Next challenge:";
        public string TrophiesTitle => IsSpanish ? "LOGROS Y TROFEOS" : "ACHIEVEMENTS & TROPHIES";
        private static bool IsSpanish => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        // The grade colors live in the theme, so the bar follows them.
        private static Color GradeColor(string key, byte r, byte g, byte b) =>
            (System.Windows.Application.Current?.TryFindResource(key) as SolidColorBrush)?.Color ?? Color.FromRgb(r, g, b);

        public bool IsPlatinum { get => isPlatinum; private set { Set(ref isPlatinum, value); Notify(nameof(ShowNext)); } }
        public bool ShowNext => HasNext && !isPlatinum;
        public string PlatinumLabel => IsSpanish ? "Platino" : "Platinum";

        // The summary line, the segmented bar and the next trophy to chase, read from the game's trophy set.
        internal void ReadTrophyExtras(TrophySet set)
        {
            if (set == null || set.Total == 0)
            {
                TrophySummary = null; NextName = null; NextProgress = null; TrophyBar = null; IsPlatinum = false;
                return;
            }

            IsPlatinum = set.Platinum;

            var pending = set.Trophies.Where(t => !t.Unlocked).ToList();
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(TrophyGrades)) parts.Add(TrophyGrades.Replace(" \u00b7 ", " \u2022 "));
            if (pending.Count > 0) parts.Add(pending.Count + (IsSpanish ? " pendientes" : " pending"));
            TrophySummary = string.Join(" \u2022 ", parts);

            double Fraction(Trophy t) => t.ProgressOf > 0 ? Math.Min(1.0, (double)(t.Progress ?? 0) / t.ProgressOf.Value) : 0;
            var next = pending.Where(t => !t.Hidden).OrderByDescending(Fraction).ThenBy(t => t.Order).FirstOrDefault();
            NextName = next?.Name;
            if (next == null) NextProgress = null;
            else if (next.ProgressOf > 0) NextProgress = "(" + (int)Math.Round(Fraction(next) * 100) + (IsSpanish ? "% de progreso)" : "% progress)");
            else if (next.Rarity.HasValue) NextProgress = "(" + Math.Round(next.Rarity.Value, 1).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + (IsSpanish ? "% de jugadores)" : "% of players)");
            else NextProgress = null;

            var segments = new List<KeyValuePair<int, Color>>
            {
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Platinum), GradeColor("NagiGradePlatinumBrush", 0x5B, 0xB8, 0xF5)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Gold), GradeColor("NagiGradeGoldBrush", 0xE3, 0xB5, 0x3E)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Silver), GradeColor("NagiGradeSilverBrush", 0xB9, 0xBD, 0xC2)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Bronze), GradeColor("NagiGradeBronzeBrush", 0xD0, 0x8A, 0x6C)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Common), GradeColor("NagiGradeCommonBrush", 0x7F, 0x88, 0x96)),
                new KeyValuePair<int, Color>(pending.Count, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            };
            var other = set.Unlocked - segments.Take(5).Sum(x => x.Key);
            if (other > 0) segments.Insert(5, new KeyValuePair<int, Color>(other, Color.FromRgb(0x9F, 0xB4, 0xD0)));
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            double at = 0;
            foreach (var seg in segments)
            {
                if (seg.Key <= 0) continue;
                var end = at + (double)seg.Key / set.Total;
                brush.GradientStops.Add(new GradientStop(seg.Value, at));
                brush.GradientStops.Add(new GradientStop(seg.Value, end));
                at = end;
            }
            brush.Freeze();
            TrophyBar = brush;
        }

        // One trophy large over the page, from the Trophies or the Timeline tab.
        public TrophyRow LargeTrophy { get => largeTrophy; set { Set(ref largeTrophy, value); Notify(nameof(HasLargeTrophy)); } }
        public bool HasLargeTrophy => largeTrophy != null;

        public BeatCard Beat
        {
            get => beat;
            set
            {
                Set(ref beat, value);
                Notify(nameof(BeatMarks));
                Notify(nameof(HasBeat));
                Notify(nameof(HasCards));
                Notify(nameof(HasOverviewCards));
            }
        }

        public bool HasBeat => beat != null;

        public IList<BeatMark> BeatMarks => beat?.Marks.Select(m => new BeatMark(m)).ToList() ?? new List<BeatMark>();

        public DoubleCollection TrophyRingDash => Info.Trophies == null ? null : TrophyCount.DashFor(Info.Trophies.Fraction, RingSize, RingThickness);

        public string TrophyPercentText =>
            Info.Trophies == null ? null : Words.Say("NagiCoreTextPercent", Info.Trophies.Percent);

        public bool HasCards => beat != null || HasFacts || Info.Trophies != null || Info.HasFriendRows;
        public bool HasOverviewCards => HasHighlight || Info.Trophies != null;

        public GamePageTab Tab
        {
            get => tab;
            set
            {
                Set(ref tab, value);
                foreach (var item in Tabs) item.IsCurrent = item.Tab == value;
                Notify(nameof(IsAbout));
                Notify(nameof(IsTrophies));
                Notify(nameof(IsCaptures));
                Notify(nameof(IsTimeline));
            }
        }

        // The Overview and About pop-ups open over the page; the tab underneath stays as it was.
        public GamePagePopup Popup
        {
            get => popup;
            internal set
            {
                Set(ref popup, value);
                Notify(nameof(IsAbout));
                Notify(nameof(IsOverviewPopup));
                Notify(nameof(PopupOpen));
            }
        }

        public bool IsAbout => popup == GamePagePopup.About;
        public bool IsOverviewPopup => popup == GamePagePopup.Overview;
        public bool PopupOpen => popup != GamePagePopup.None;
        public bool HasTimeline => TabOrder.Contains(GamePageTab.Timeline);
        public bool IsTrophies => tab == GamePageTab.Trophies;
        public bool IsCaptures => tab == GamePageTab.Captures;
        public bool IsTimeline => tab == GamePageTab.Timeline;
    }

    // Nagi's game page: Playnite's details view (PART_ElemGameDetails) with the theme's NagiGamePage layer, which Nagi Core
    // fills when the view opens. Playnite keeps opening it, closing it on B and filling its own parts (art, description).
    public sealed class GamePage
    {
        public const string DetailsName = "PART_ElemGameDetails";
        public const string PageName = "NagiGamePage";
        private const string AboutScrollName = "NagiGamePageAboutScroll";
        public const string ShotsName = "NagiGamePageShots";
        private const string MainName = "NagiGamePageMain";
        private const string TabsName = "NagiGamePageTabs";
        private const string BackName = "NagiGamePageBack";
        private const string MediaRowName = "ShotsRow";
        private const string TrailerName = "NagiGamePageTrailer";
        private const string GameMenuName = "NagiGamePageGameMenu";
        private const double EntranceTravel = 12;
        private const string MediaName = "NagiGamePageMedia";
        private const string LatestName = "NagiGamePageLatest";
        private const string AboutName = "NagiGamePageAbout";
        private const string TrophiesName = "NagiGamePageTrophies";
                private static readonly string[] ActionNames = { MainName, GameMenuName, MediaName, LatestName, TrophiesName, AboutName };
        // The buttons row, the three cards, About.
        private static readonly int[] RowStarts = { 0, 2, 5 };

        // Play, the game menu and the round buttons; the timeline button only exists when the timeline does.

        private TrailerPlayer trailer;

        public TrailerPlayer Trailer
        {
            get => trailer;
            set
            {
                trailer = value;
                captureViewer.Player = value;
            }
        }

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly MotionPublisher motion;
        private readonly Action<TimeSpan> follow;
        private readonly IEasingFunction exitFade = new SineEase { EasingMode = EasingMode.EaseInOut };
        private readonly RunningGames running;
        private readonly Func<NagiSettings> settings;
        private readonly Action silenceMusic;
        private readonly GameScreenshotSources screenshotSources;
        private readonly StorePictures storePictures;
        private readonly DescriptionImages descriptionImages;
        private Window window;
        private PlayniteMain playnite;
        private AddonData addons;
        private Func<string> backLabel;
        private Action<bool> coverScreen;
        private FrameworkElement details;
        private FrameworkElement page;
        private FrameworkElement tabBody;
        private DispatcherOperation opening;
        private DispatcherOperation entrance;
        private DispatcherOperation prewarmArtwork;
        private readonly PictureCache<ImageSource> artwork = new PictureCache<ImageSource>(6);
        private readonly Dictionary<string, Task<ImageSource>> artworkLoading = new Dictionary<string, Task<ImageSource>>();
        private GamePageModel model;
        private readonly TrophyPictures icons = new TrophyPictures();
        private string previousBackLabel;
        private int opened;
        private bool closing;
        private bool immediateClose;
        private GameScreenshotSources.Request shotRequest;
        private int actionIndex;
        private ScrollGlide glide;
        private DispatcherTimer countRefresh;
        private GamePageTrailerPreview trailerPreview;
        private bool trailerPreviewsEnabled;
        private bool hasActiveGame;
        private GamePageTab nextTab = GamePageTab.Overview;
        private string nextAction;
        private Trophy nextTrophy;
        private readonly TrophyTab trophyTab;
        private readonly TimelineTab timelineTab;
        private readonly CapturePictures capturePictures = new CapturePictures();
        private readonly CapturesTab capturesTab;
        private readonly CaptureViewer captureViewer;
        private Task<IReadOnlyList<Capture>> pageCaptures;
        private string nextCapture;

        internal GamePage(IPlayniteAPI api, LiveState live, MotionPublisher motion, RunningGames running, Func<NagiSettings> settings,
            GameScreenshotSources screenshotSources, StorePictures storePictures, string descriptionPictureFolder,
            Action<TimeSpan> follow, Action silenceMusic)
        {
            this.api = api;
            this.live = live;
            this.motion = motion;
            this.follow = follow;
            this.running = running;
            this.settings = settings;
            this.silenceMusic = silenceMusic;
            this.screenshotSources = screenshotSources;
            this.storePictures = storePictures;
            descriptionImages = new DescriptionImages(pictureFolder: descriptionPictureFolder);
            trophyTab = new TrophyTab(icons);
            timelineTab = new TimelineTab(icons, null, capturePictures);
            timelineTab.FocusMoved += () => FocusMoved?.Invoke();
            timelineTab.LeftDays += () => FocusAction(actionIndex);
            trophyTab.Model.PropertyChanged += (s, e) => ShowLargeTrophy(e.PropertyName);
            timelineTab.Model.PropertyChanged += (s, e) => ShowLargeTrophy(e.PropertyName);
            trophyTab.FocusMoved += () => FocusMoved?.Invoke();
            trophyTab.LeftList += () => FocusAction(actionIndex);
            trophyTab.SummaryActivated += () =>
            {
                var gameId = model?.Info.Game.Id;
                if (gameId == null || playnite?.OpenAchievements == null || playnite.CanOpenAchievements?.Invoke() != true) return;
                playnite.OpenAchievements(gameId.Value, null);
            };
            capturesTab = new CapturesTab(capturePictures);
            captureViewer = new CaptureViewer(capturePictures);
            capturesTab.FocusMoved += () => FocusMoved?.Invoke();
            capturesTab.LeftGrid += () => FocusAction(actionIndex);
            capturesTab.Opened += (items, at) => captureViewer.Open(items, at, model?.Info.Name, capturesTab.FocusAt);
            timelineTab.CaptureOpened += (items, at) => captureViewer.Open(items, at, model?.Info.Name, timelineTab.FocusCapture);
            captureViewer.Changed += () => FocusMoved?.Invoke();
        }

        public event Action FocusMoved;

        public bool IsOpen => !closing && details != null && details.IsVisible && model != null;
        internal Guid? DisplayedGameId => IsOpen ? model.Info.Game.Id : (Guid?)null;
        internal Guid? OpeningGameId { get; private set; }
        internal bool MediaOpen => IsOpen && (captureViewer.IsOpen || model.Screenshots.ViewerOpen);
        internal bool TrailerPreviewAudible => trailerPreview?.IsAudible == true;
        internal string TrailerAudioHint => trailerPreview?.AudioHint;

        public HintPlace HintPlace =>
            captureViewer.IsOpen ? captureViewer.HintPlace
            : model?.Popup == GamePagePopup.About ? HintPlace.GamePageAbout
            : model?.PopupOpen == true ? HintPlace.GamePagePopup
            : model?.Tab == GamePageTab.Trophies && trophyTab.HintPlace != HintPlace.None ? trophyTab.HintPlace
            : model?.Tab == GamePageTab.Captures && capturesTab.HintPlace != HintPlace.None ? capturesTab.HintPlace
            : model?.Tab == GamePageTab.Timeline && timelineTab.HintPlace != HintPlace.None ? timelineTab.HintPlace
            : model?.Screenshots.Zone == GamePageZone.Viewer ? HintPlace.StoreShot
            : model?.Screenshots.Zone == GamePageZone.Shots ? HintPlace.GamePageShot
            : HintPlace.GamePage;

        public string ActionLabel => model?.Screenshots.TrailerFocused == true ? "NagiCoreTextTrailer"
            : actionIndex == 0 ? model?.Info.MainAction : actionIndex == 1 ? HintSets.GameSettings : null;


        public bool Attach(Window mainWindow, PlayniteMain playniteMain, AddonData addonData, Func<string> back,
            Action<bool> cover = null, Func<bool> previewInFront = null)
        {
            window = mainWindow;
            playnite = playniteMain;
            addons = addonData;
            backLabel = back;
            coverScreen = cover;
            details = VisualTree.Named<FrameworkElement>(window, DetailsName);
            if (details == null || playnite == null)
            {
                NagiLog.Info("Game page: the theme has no " + DetailsName + "; details stay Playnite's");
                return false;
            }

            live.GamePageVisibility = Visibility.Visible;
            live.GamePagePlayniteVisibility = Visibility.Collapsed;
            details.IsVisibleChanged += (s, e) =>
            {
                if (closing) return;
                if ((bool)e.NewValue) QueueOpening();
                else if (!immediateClose && model != null && details.Opacity > 0 && details.Visibility != Visibility.Visible)
                    BeginClosing();
                else Closed();
            };
            playnite.DetailsOpened += Reopen;
            details.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClicked));
            trophyTab.Attach(details);
            timelineTab.Attach(details, motion);
            capturesTab.Attach(details, motion);
            captureViewer.Attach(details.Dispatcher);
            if (previewInFront != null)
            {
                trailerPreview = new GamePageTrailerPreview(details.Dispatcher,
                    () => !hasActiveGame && !running.Current.HasValue && model?.LargeTrophy == null
                        && !trophyTab.Model.ChoicesOpen && previewInFront());
                trailerPreview.AudioChanged += () => FocusMoved?.Invoke();
                RefreshPreviewGameState();
                window.Activated += (s, e) => trailerPreview?.Refresh();
                window.Deactivated += (s, e) => trailerPreview?.Interrupt();
            }
            api.Database.Games.ItemUpdated += (s, e) =>
            {
                if (e.UpdatedItems == null) return;
                var shown = model?.Info.Game.Id;
                var rebuild = shown.HasValue && e.UpdatedItems.Any(u => u.NewData?.Id == shown);
                var gameStateChanged = trailerPreview != null && e.UpdatedItems.Any(u =>
                    u.OldData?.IsLaunching != u.NewData?.IsLaunching || u.OldData?.IsRunning != u.NewData?.IsRunning);
                if (!rebuild && !gameStateChanged) return;
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gameStateChanged) RefreshPreviewGameState();
                    if (rebuild) Rebuild(shown.Value);
                }), DispatcherPriority.Background);
            };
            if (details.IsVisible) QueueOpening();
            else details.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!details.IsVisible) FindPage();
            }), DispatcherPriority.ApplicationIdle);
            return true;
        }

        private FrameworkElement FindPage()
        {
            if (page != null && VisualTree.IsInside(details, page)) return page;
            details.ApplyTemplate();
            return page = VisualTree.Named<FrameworkElement>(details, PageName);
        }

        private void QueueOpening()
        {
            opening?.Abort();
            MotionPublisher.Hold(details, UIElement.OpacityProperty, 0d);
            opening = details.Dispatcher.BeginInvoke(new Action(Opened), DispatcherPriority.DataBind);
        }

        private bool InFront => IsOpen && window.IsActive && !playnite.GameStatusOpen;

        public bool Owns(PadButton button) => InFront && button != PadButton.Guide
            && (button != PadButton.B || model.Screenshots.ViewerOpen || captureViewer.IsOpen || model.PopupOpen
            || model.Tab != GamePageTab.Overview || model.Screenshots.Zone != GamePageZone.Actions);

        // Playnite handles B unless an overlay on the page takes it. Guide opens the Quick menu.
        public bool Handle(NagiInput input)
        {
            if (!InFront) return false;
            var press = input.Kind == InputKind.Press;
            var acts = press || input.Kind == InputKind.Repeat;
            if (captureViewer.IsOpen) return captureViewer.Handle(input);
            if (input.Button == PadButton.R3)
            {
                if (press) trailerPreview?.ToggleAudio(silenceMusic);
                return true;
            }

            if (model.PopupOpen) return HandlePopup(input);
            if (model.Tab == GamePageTab.Captures && capturesTab.Handle(input)) return true;
            if (model.Tab == GamePageTab.Trophies && trophyTab.Handle(input.Action == NagiAction.SwitchScreen
                ? new NagiInput(input.Button, NagiAction.SortFilter, input.Kind, input.Source) : input)) return true;
            if (model.Tab == GamePageTab.Timeline && timelineTab.Handle(input)) return true;
            if (model.Tab == GamePageTab.Overview && HandleShots(input)) return true;
            switch (input.Action)
            {
                case NagiAction.Back when model.Tab != GamePageTab.Overview:
                    if (press)
                    {
                        ShowTab(GamePageTab.Overview);
                        FocusAction(Array.IndexOf(ActionNames, TrophiesName));
                    }
                    break;
                case NagiAction.Back:
                case NagiAction.QuickMenu:
                    return false;
                case NagiAction.PreviousTab:
                case NagiAction.NextTab:
                    if (press) StepSection(input.Action == NagiAction.NextTab ? 1 : -1);
                    break;
                case NagiAction.Search:
                    if (press) Activate(GameMenuName);
                    break;
                case NagiAction.MoveLeft:
                case NagiAction.MoveRight:
                    if (acts) MoveAcross(input.Action == NagiAction.MoveRight ? 1 : -1);
                    break;
                case NagiAction.MoveUp:
                case NagiAction.MoveDown:
                    if (acts && model.Tab == GamePageTab.Overview) MoveRow(input.Action == NagiAction.MoveDown ? 1 : -1);
                    break;
                case NagiAction.Confirm:
                    if (press) Activate(ActionNames[Math.Min(actionIndex, ActionNames.Length - 1)]);
                    break;
            }

            return true;
        }

        private bool HandlePopup(NagiInput input)
        {
            var press = input.Kind == InputKind.Press;
            switch (input.Action)
            {
                case NagiAction.QuickMenu:
                    return false;
                case NagiAction.Back:
                case NagiAction.Confirm:
                    if (press) ClosePopup();
                    break;
                case NagiAction.MoveUp:
                case NagiAction.MoveDown:
                    if ((press || input.Kind == InputKind.Repeat) && model.IsAbout)
                        glide?.Step(input.Action == NagiAction.MoveDown ? 1 : -1, !press);
                    break;
            }

            return true;
        }

        private void ShowPopup(GamePagePopup popup)
        {
            if (model == null) return;
            if (model.Tab != GamePageTab.Overview) ShowTab(GamePageTab.Overview);
            model.Popup = popup;
            glide?.Reset();
            if (popup == GamePagePopup.About) LoadDescription(model);
            trailerPreview?.Refresh();
            FocusMoved?.Invoke();
        }

        private void ClosePopup()
        {
            if (model == null || !model.PopupOpen) return;
            model.Popup = GamePagePopup.None;
            trailerPreview?.Refresh();
            FocusAction(actionIndex);
        }

        public void Focus() => details?.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsOpen) return;
            if (model.Tab == GamePageTab.Trophies && trophyTab.InList) VisualTree.Named<FrameworkElement>(details, TrophyTab.FocusName)?.Focus();
            else if (captureViewer.IsOpen) FocusMoved?.Invoke();
            else if (model.Tab == GamePageTab.Captures && capturesTab.InGrid) capturesTab.TakeFocus();
            else if (model.Tab == GamePageTab.Timeline && timelineTab.InDays) timelineTab.TakeFocus();
            else if (model.Screenshots.Zone == GamePageZone.Shots) FocusShot();
            else if (model.Screenshots.ViewerOpen) FocusMoved?.Invoke();
            else FocusAction(actionIndex);
        }), DispatcherPriority.ContextIdle);

        public void RefreshAction()
        {
            if (model == null) return;
            model.Info.RefreshAction();
            FocusMoved?.Invoke();
        }

        private async void Opened()
        {
            opening = null;
            if (model != null || !details.IsVisible) return;
            if (!((playnite.RequestedDetailsGame ?? playnite.SelectedGameId) is Guid id) || !(api.Database.Games.Get(id) is Game game))
            {
                details.BeginAnimation(UIElement.OpacityProperty, null);
                return;
            }

            var ticket = ++opened;
            OpeningGameId = id;
            var path = game.BackgroundImage;
            var nativeArt = Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
            var picture = nativeArt ? null : await ReadArtwork(path);
            if (ticket != opened || !details.IsVisible) return;
            OpeningGameId = null;
            trophyTab.Start(nextTrophy);
            timelineTab.Start();
            capturesTab.Start(nextCapture);
            capturePictures.Clear();
            pageCaptures = null;
            var built = Build(game, picture, nativeArt);
            nextTab = GamePageTab.Overview;
            nextTrophy = null;
            nextCapture = null;
            var action = nextAction;
            nextAction = null;
            if (!built)
            {
                details.BeginAnimation(UIElement.OpacityProperty, null);
                return;
            }
            previousBackLabel = live.BackLabel;
            live.BackLabel = model.BackLabel;
            actionIndex = 0;
            Reveal(ticket, Array.IndexOf(ActionNames, action));
            _ = details.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ticket != opened) return;
                var country = StoreCurrencies.For(settings().StoreCountry, StoreCurrencies.WindowsRegion()).Country;
                RefreshScreenshots(screenshotSources.RequestFor(game, country));
            }), DispatcherPriority.Background);
        }

        private void Reveal(int ticket, int action)
        {
            var profile = motion.Profile;
            var offset = profile.Slide ? EntranceTravel : 0;
            var opacity = profile.Slide ? 0.72 : 0.62;
            entrance = details.Dispatcher.BeginInvoke(new Action(() =>
            {
                entrance = null;
                if (ticket != opened || !details.IsVisible) return;
                // The prepared artwork is visible from the first frame. Only the foreground needs to move.
                motion.Reveal(page, y: offset, opacity: opacity, duration: profile.Details);
                if (VisualTree.Named<FrameworkElement>(details, "NagiCardBackdrop")?.IsVisible == true)
                    coverScreen?.Invoke(true);
                details.BeginAnimation(UIElement.OpacityProperty, null);
                if (offset != 0) follow?.Invoke(profile.Details.TimeSpan);
                FocusAction(action);
                WatchTrailerPreview();
            }), DispatcherPriority.Loaded);
        }

        private async Task<ImageSource> ReadArtwork(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                var fullPath = api.Database.GetFullFilePath(path);
                if (!ArtLoader.IsLocalFile(fullPath)) return null;
                var width = Math.Min(2560, DisplayRate.WidthOf(window));
                var key = fullPath + "|" + System.IO.File.GetLastWriteTimeUtc(fullPath).Ticks + "|" + width;
                var cached = artwork.Get(key);
                if (cached != null) return cached;
                if (artworkLoading.TryGetValue(key, out var pending)) return await pending;
                var load = Task.Run<ImageSource>(() => ArtLoader.Decode(fullPath, width));
                artworkLoading.Add(key, load);
                try
                {
                    var picture = await load;
                    artwork.Add(key, picture);
                    return picture;
                }
                finally { artworkLoading.Remove(key); }
            }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                NagiLog.Info($"Game page: art unavailable ({error.GetType().Name})");
                return null;
            }
        }

        internal void PrewarmArtwork(Game game)
        {
            if (details == null || string.IsNullOrEmpty(game?.BackgroundImage)) return;
            prewarmArtwork?.Abort();
            prewarmArtwork = details.Dispatcher.BeginInvoke(new Action(() => _ = ReadArtwork(game.BackgroundImage)), DispatcherPriority.Background);
        }

        // The open page goes to its Captures tab, read again for what the last session saved, with this capture focused.
        public void ShowCaptures(string path)
        {
            if (model == null) return;
            pageCaptures = null;
            var wasInGrid = capturesTab.InGrid;
            capturesTab.Start(path);
            if (wasInGrid) FocusAction(actionIndex);
            if (model.Tab == GamePageTab.Captures) capturesTab.Show(PageCaptures());
            else ShowTab(GamePageTab.Captures);
        }

        // The tab the page opens on next, and the trophy focused there; Overview otherwise.
        public void OpenNextOn(GamePageTab tab, Trophy trophy)
        {
            nextTab = tab;
            nextTrophy = trophy;
        }

        internal Action RememberForReopen(Guid gameId)
        {
            var tab = model.Tab;
            var action = ActionNames[Math.Min(actionIndex, ActionNames.Length - 1)];
            return () =>
            {
                OpenNextOn(tab, null);
                nextAction = action;
                if (playnite.OpenDetails(gameId)) return;
                OpenNextOn(GamePageTab.Overview, null);
                nextAction = null;
            };
        }

        // The Captures tab with this capture focused, when the page opens next.
        public void OpenNextOnCapture(string path)
        {
            nextTab = GamePageTab.Captures;
            nextCapture = path;
        }

        public PlayerCounts Counts { get; set; }

        public FriendsOnGames Friends { get; set; }

        public IEnumerable<HomeGame> ShownGames => model == null ? Enumerable.Empty<HomeGame>() : new[] { model.Info };

        internal void CloseImmediately()
        {
            if (closing) Closed();
            if (playnite?.DetailsOpen != true) return;
            immediateClose = true;
            playnite.CloseDetails();
            if (playnite.DetailsOpen) immediateClose = false;
        }

        private void Reopen()
        {
            if (!closing) return;
            Closed();
            if (details.IsVisible) QueueOpening();
        }

        private void BeginClosing()
        {
            closing = true;
            trailerPreview?.EndVisit();
            var ticket = ++opened;
            var profile = motion.Profile;
            var opacity = details.Opacity;
            // Playnite has closed the page logically. Keep its visuals alive while input returns to the revealed section.
            MotionPublisher.Hold(details, UIElement.IsHitTestVisibleProperty, false);
            MotionPublisher.Hold(details, UIElement.VisibilityProperty, Visibility.Visible);
            coverScreen?.Invoke(false);
            live.BackLabel = previousBackLabel;
            glide?.Stop();
            countRefresh?.Stop();

            var fade = motion.Tween(opacity, 0, profile.DetailsExit, ease: exitFade);
            fade.FillBehavior = FillBehavior.HoldEnd;
            fade.Completed += (s, e) =>
            {
                if (ticket == opened) Closed();
            };
            if (profile.Slide && MotionPublisher.TranslationOf(page) is TranslateTransform shift)
            {
                var end = (double)shift.GetAnimationBaseValue(TranslateTransform.YProperty) + EntranceTravel;
                var glideOut = motion.Tween(shift.Y, end, profile.DetailsExit, leaving: true);
                glideOut.FillBehavior = FillBehavior.HoldEnd;
                MotionPublisher.Start(shift, TranslateTransform.YProperty, glideOut);
                follow?.Invoke(profile.DetailsExit.TimeSpan);
            }
            MotionPublisher.Start(details, UIElement.OpacityProperty, fade);
        }

        private void Closed()
        {
            trailerPreview?.EndVisit();
            opening?.Abort();
            opening = null;
            OpeningGameId = null;
            entrance?.Abort();
            entrance = null;
            opened++;
            coverScreen?.Invoke(false);
            if (model != null && !closing) live.BackLabel = previousBackLabel;
            previousBackLabel = null;
            details.BeginAnimation(UIElement.OpacityProperty, null);
            page?.BeginAnimation(UIElement.OpacityProperty, null);
            if (page?.RenderTransform is TranslateTransform shift && !shift.IsFrozen)
                shift.BeginAnimation(TranslateTransform.YProperty, null);
            tabBody?.BeginAnimation(UIElement.OpacityProperty, null);
            glide?.Stop();
            glide = null;
            captureViewer.Close();
            model = null;
            // The hidden HTML view otherwise keeps rendering the last description when the palette changes.
            if (page != null) page.DataContext = null;
            pageCaptures = null;
            countRefresh?.Stop();
            Counts?.Leave(PlayerCounts.Page);
            if (closing)
            {
                details.BeginAnimation(UIElement.VisibilityProperty, null);
                details.BeginAnimation(UIElement.IsHitTestVisibleProperty, null);
                closing = false;
            }
            immediateClose = false;
        }

        private bool Build(Game game, ImageSource picture, bool nativeArt)
        {
            if (FindPage() == null)
            {
                NagiLog.Info("Game page: the details view has no " + PageName);
                return false;
            }

            // About is a pop-up now, not a tab.
            var tabs = PageTabs.For(settings().Timeline).Where(t => t != GamePageTab.About).ToList();
            var tab = model?.Tab ?? nextTab;
            if (!tabs.Contains(tab)) tab = GamePageTab.Overview;
            var info = new HomeGame(game, key => details.TryFindResource(key) as Geometry)
            {
                LogoPath = HomeGame.LogoPathFor(api, game)
            };
            info.RefreshMeta(DateTime.Now);
            info.RefreshAction();
            info.LoadLogo();
            var coverFile = string.IsNullOrEmpty(game.CoverImage) ? null : api.Database.GetFullFilePath(game.CoverImage);
            if (ArtLoader.IsLocalFile(coverFile)) info.Cover = ArtLoader.Decode(coverFile, 420);
            var source = GameFactSource.From(game);
            var markup = game.Description;
            var textOnly = DescriptionImages.WithoutImages(markup);
            var previous = model;
            model = new GamePageModel(info, previous?.BackLabel ?? backLabel(), GameFacts.Card(source), GameFacts.About(source),
                PlainDescription.From(markup).Length > 0, ShowTab, trophyTab.Model, tabs, timelineTab.Model, previous?.Screenshots, capturesTab.Model, captureViewer.Model)
            {
                Tab = tab,
                Artwork = picture,
                Hero = picture ?? (nativeArt ? new BitmapImage(new Uri(game.BackgroundImage)) : null),
                UsesNativeArtwork = nativeArt,
                Description = textOnly,
                DescriptionWithImages = null, // the About text is plain, so the pictures aren't downloaded
                Highlight = previous?.Highlight,
                Popup = previous?.Popup ?? GamePagePopup.None
            };
            RefreshAgeRating();
            ShowLargeTrophy(nameof(TrophyTabModel.Detail));
            if (tab == GamePageTab.Timeline) ShowTimeline();
            if (tab == GamePageTab.Captures) capturesTab.Show(PageCaptures());
            LoadTrailerThumbnail(model.Screenshots, GameTrailer.PathFor(api, game));
            page.DataContext = model;
            tabBody = VisualTree.Named<FrameworkElement>(page, TextEntrance.AsideName);
            if (model.IsAbout) LoadDescription(model);
            if (glide == null && VisualTree.Named<ScrollViewer>(page, AboutScrollName) is ScrollViewer about)
                glide = new ScrollGlide(about, motion);
            ReadAddons(model);
            ShowAboutTiles(model);
            Friends?.Apply(info);
            Counts?.Show(PlayerCounts.Page, info);
            if (countRefresh == null)
            {
                countRefresh = new DispatcherTimer(DispatcherPriority.Background, details.Dispatcher) { Interval = TimeSpan.FromSeconds(60) };
                countRefresh.Tick += (s, e) => Counts?.Refresh(PlayerCounts.Page);
            }

            countRefresh.Stop();
            countRefresh.Start();
            NagiLog.Info($"Game page: {game.Name}, {model.InstallText}, from {model.BackLabel}, facts {model.Facts.Count}, about {model.AllFacts.Count}");
            return true;
        }

        // A metadata download or an install changes the game while its page is open.
        private void Rebuild(Guid id)
        {
            if (!IsOpen || model.Info.Game.Id != id) return;
            var game = api.Database.Games.Get(id);
            if (game != null && Build(game, model.Artwork, model.UsesNativeArtwork))
            {
                Focus();
                WatchTrailerPreview();
            }
        }

        internal void RefreshAgeRating() =>
            model?.Info.ApplyAgeRating(settings().ShowAgeRating, id => api.Database.AgeRatings.Get(id)?.Name);

        internal void ApplyTrailerPreviewSettings(NagiSettings effective)
        {
            var enabled = TrailerPreviewVisit.Enabled(effective);
            if (enabled == trailerPreviewsEnabled) return;
            trailerPreviewsEnabled = enabled;
            WatchTrailerPreview();
        }

        internal void InterruptTrailerPreview()
        {
            trailerPreview?.Interrupt();
            if (trailerPreview != null) RefreshPreviewGameState();
        }

        internal void ReleaseTrailerPreview()
        {
            trailerPreview?.Dispose();
            trailerPreview = null;
        }

        private void RefreshPreviewGameState()
        {
            hasActiveGame = api.Database.Games.Any(game => game.IsLaunching || game.IsRunning);
            trailerPreview?.Refresh();
        }

        private void WatchTrailerPreview()
        {
            if (trailerPreview == null) return;
            var path = trailerPreviewsEnabled && IsOpen && entrance == null ? model.Screenshots.TrailerPath : null;
            var host = path == null ? null : VisualTree.Named<Grid>(details, GamePageTrailerPreview.HostName);
            trailerPreview.Watch(host, path, model?.Tab == GamePageTab.Overview);
        }

        private void ReadAddons(GamePageModel shown)
        {
            var achievements = addons?.Achievements;
            var hltb = addons?.Hltb;
            if (achievements == null && hltb == null)
            {
                NagiLog.Info("Game page: no HowLongToBeat or Playnite Achievements data");
                trophyTab.Use(null);
                ReadHighlight(shown, null);
                return;
            }

            var game = shown.Info.Game;
            Task.Run(() =>
            {
                var set = achievements?.For(game.Id);
                var trophies = set?.Count;
                var times = hltb?.Read(game.Id);
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (shown != model || !IsOpen) return;
                    shown.Info.Trophies = trophies;
                    shown.TrophyGrades = GameTrophyText.Grades(set);
                    shown.TrophyLastUnlock = TrophyText.LastUnlock(set?.LastUnlock, DateTime.Now);
                    shown.ReadTrophyExtras(set);
                    trophyTab.Use(set);
                    ReadHighlight(shown, set);
                    shown.Beat = BeatCard.For(times, settings().HltbTimes, game.Playtime);
                    NagiLog.Info($"Game page: {game.Name} cards: times {(shown.Beat != null ? "yes" : "no")}, facts {(shown.HasFacts ? "yes" : "no")}, trophies {(trophies != null ? trophies.Text : "no")}");
                }));
            }).ContinueWith(t => NagiLog.Error("Game page: add-on data failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private async void ReadHighlight(GamePageModel shown, TrophySet set)
        {
            var captures = PageCaptures();
            try
            {
                var source = addons?.Sessions;
                var id = shown.Info.Game.Id;
                var history = await Task.Run(() => source != null && source.Read(id, out var sessions) == PlaySessionFileState.Readable
                    ? sessions : null);
                IReadOnlyList<Capture> media = null;
                try { media = await captures; }
                catch (Exception e) { NagiLog.Error("Game page: personal captures unavailable", e); }
                if (shown != model || !IsOpen) return;
                var card = GameHighlight.For(set?.Trophies, media, history, DateTime.Now);
                shown.Highlight = card;
                if (card.Unlock != null) icons.Load(new[] { card.Unlock }, details.Dispatcher);
                if (card.Preview != null) card.Preview.Picture = await capturePictures.Tile(card.Preview.Capture);
            }
            catch (Exception e) { NagiLog.Error("Game page: highlight unavailable", e); }
        }

        internal void RefreshScreenshots(GameScreenshotSources.Request request)
        {
            if (model?.Info.Game.Id != request.GameId || !screenshotSources.IsCurrent(request)) return;
            var openedAs = opened;
            shotRequest = request;
            var shots = model.Screenshots;
            var hidden = request.Choice.Source == ScreenshotSource.Hidden;
            if (shots.BeginLookup(!hidden)) FocusAction(actionIndex);
            if (hidden) return;

            request.Images.ContinueWith(task =>
            {
                if (task.IsFaulted) NagiLog.Error("Game page: screenshots failed", task.Exception);
                var found = task.Status == TaskStatus.RanToCompletion
                    ? task.Result.Select(url => new StoreShot(url)).ToArray()
                    : Array.Empty<StoreShot>();
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsShownScreenshotRequest(openedAs, request)) return;
                    var hadMedia = shots.HasMedia;
                    shots.Show(found);
                    model.RefreshMedia();
                    if (!hadMedia && shots.HasMedia && model.Tab == GamePageTab.Overview)
                        motion.Reveal(VisualTree.Named<FrameworkElement>(page, MediaRowName), opacity: 0, duration: motion.Profile.Chip);
                    foreach (var shot in found)
                        LoadShotPicture(shot, StorePage.ShotDecodeWidth, openedAs, request, picture =>
                        {
                            shot.Picture = picture;
                            if (shots.ViewerOpen && shots.FocusedShot == shot && shots.Viewed == null) shots.Viewed = picture;
                        });
                }));
            }, TaskScheduler.Default);
        }

        private bool IsShownScreenshotRequest(int openedAs, GameScreenshotSources.Request request) =>
            opened == openedAs && shotRequest == request && screenshotSources.IsCurrent(request);

        private void LoadTrailerThumbnail(GamePageShots shots, string path)
        {
            if (!shots.SetTrailer(path) || path == null) return;
            capturePictures.ClipTile(path).ContinueWith(task =>
            {
                if (task.IsFaulted) NagiLog.Error("Game page: trailer thumbnail failed", task.Exception);
                if (task.Status != TaskStatus.RanToCompletion || task.Result == null) return;
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (model?.Screenshots == shots && shots.TrailerPath == path) shots.TrailerPicture = task.Result;
                }));
            }, TaskScheduler.Default);
        }

        private void LoadShotPicture(StoreShot shot, int width, int openedAs, GameScreenshotSources.Request request, Action<ImageSource> show)
        {
            storePictures.Decode(shot.Url, width).ContinueWith(task =>
            {
                if (task.IsFaulted) NagiLog.Error("Game page: screenshot picture failed", task.Exception);
                if (task.Status != TaskStatus.RanToCompletion || task.Result == null) return;
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsShownScreenshotRequest(openedAs, request)) show(task.Result);
                }));
            }, TaskScheduler.Default);
        }

        private bool HandleShots(NagiInput input)
        {
            var shots = model.Screenshots;
            var before = shots.Zone;
            if (before == GamePageZone.Actions) return false;
            var index = shots.ShotIndex;
            if (!shots.Handle(input, LeaveMedia, PlayTrailer)) return false;
            if (before == shots.Zone && index == shots.ShotIndex) return true;
            trailerPreview?.Refresh();

            if (shots.Zone == GamePageZone.Actions)
                FocusAction(input.Action == NagiAction.MoveUp || input.Action == NagiAction.Back ? actionIndex : 0);
            else if (shots.Zone == GamePageZone.Shots) FocusShot();
            else
            {
                var shot = shots.FocusedShot;
                LoadShotPicture(shot, StorePage.ViewerDecodeWidth, opened, shotRequest, picture =>
                {
                    if (shots.ViewerOpen && shots.FocusedShot == shot) shots.Viewed = picture;
                });
                FocusMoved?.Invoke();
            }

            return true;
        }

        private const double MediaPitch = 172;
        private const int MediaVisible = 7;

        private void FocusShot()
        {
            var shots = model.Screenshots;
            var scroller = VisualTree.Named<ScrollViewer>(details, ShotsName);
            scroller?.Focus();
            FocusMoved?.Invoke();
            var picked = shots.FocusedShot;
            if (picked != null)
                LoadShotPicture(picked, StorePage.ViewerDecodeWidth, opened, shotRequest, picture =>
                {
                    if (shots.Zone == GamePageZone.Shots && shots.FocusedShot == picked) shots.Large = picture;
                });
            if (scroller == null) return;
            details.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (model?.Screenshots != shots || shots.Zone != GamePageZone.Shots) return;
                if (shots.TrailerFocused)
                {
                    scroller.ScrollToHorizontalOffset(0);
                    return;
                }
                // Always five whole tiles: the row only moves by whole tiles, so the first one is never cut and the
                // last one ends where the cards above end.
                var tiles = (shots.HasTrailer ? 1 : 0) + shots.Shots.Count;
                var at = (shots.HasTrailer ? 1 : 0) + shots.ShotIndex;
                var top = (int)Math.Round(scroller.HorizontalOffset / MediaPitch);
                if (at < top) top = at;
                else if (at > top + MediaVisible - 1) top = at - MediaVisible + 1;
                top = Math.Max(0, Math.Min(top, tiles - MediaVisible));
                scroller.ScrollToHorizontalOffset(top * MediaPitch);
            }), DispatcherPriority.Loaded);
        }

        private void ShowLargeTrophy(string changed)
        {
            if (changed != nameof(TrophyTabModel.Detail) || model == null) return;
            model.LargeTrophy = trophyTab.Model.Detail ?? timelineTab.Model.Detail;
            trailerPreview?.Refresh();
        }

        private void ShowTimeline()
        {
            var game = model.Info.Game;
            var sessions = addons?.Sessions;
            var achievements = addons?.Achievements;
            var playtime = game.Playtime;
            var added = game.Added;
            var captures = PageCaptures();
            timelineTab.Show(() =>
            {
                var played = sessions?.For(game.Id);
                var trophies = achievements?.For(game.Id)?.Trophies;
                var taken = captures.Status == TaskStatus.Faulted ? null : captures.Result;
                return new TimelineRead(GameTimeline.Build(played, trophies, playtime, added, taken), sessions != null, achievements != null);
            });
        }

        // The game's captures, read once per page for the Captures tab and the timeline.
        private Task<IReadOnlyList<Capture>> PageCaptures()
        {
            if (pageCaptures != null) return pageCaptures;
            pageCaptures = Task.Run(CaptureIndex.Reader(api, model.Info.Game));
            return pageCaptures;
        }


        private async void LoadDescription(GamePageModel shown)
        {
            if (!shown.HasDescription || shown.DescriptionWithImages == null) return;
            try
            {
                var loaded = await shown.DescriptionWithImages.Value;
                if (model == shown && shown.IsAbout) shown.Description = loaded;
            }
            catch (Exception error)
            {
                NagiLog.Error("Game page: description images failed", error);
            }
        }

        private Func<string, Task<int?>> FindAppId => name => SteamSearch?.Invoke(name) ?? Task.FromResult<int?>(null);

        // Looks a game without a Steam link up by name, for its reviews.
        internal Func<string, Task<int?>> SteamSearch { get; set; }

        internal Func<int, string, Task<StoreDetails>> StoreInfo { get; set; }

        private async void ShowAboutTiles(GamePageModel shown)
        {
            var game = shown.Info.Game;
            var spanish = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
            Func<string, Geometry> icon = key => details.TryFindResource(key) as Geometry;
            shown.AboutTiles = AboutTile.For(game, null, spanish, icon);
            try
            {
                var appId = SteamAppIds.Known(game);
                if (appId == null && SteamAppIds.MaySearch(game)) appId = await FindAppId(game.Name);
                if (appId == null) return;
                var percent = await SteamReviews.Percent(appId.Value);
                if (percent != null && model == shown) shown.AboutTiles = AboutTile.For(game, percent, spanish, icon);
                if (StoreInfo == null) return;
                var country = StoreCurrencies.For(settings().StoreCountry, StoreCurrencies.WindowsRegion()).Country;
                var found = await StoreInfo(appId.Value, country);
                if (found == null || model != shown) return;
                shown.ApplyStore(found);
                shown.AboutTiles = AboutTile.For(game, percent, spanish, icon, found);
            }
            catch (Exception error)
            {
                NagiLog.Error("Game page: reviews failed", error);
            }
        }

        // LB and RB move among Media, the latest trophy and the achievements.
        private void StepSection(int step)
        {
            if (model.Tab != GamePageTab.Overview)
            {
                ShowTab(GamePageTab.Overview);
                FocusAction(Array.IndexOf(ActionNames, MediaName));
                if (model.Screenshots.HasMedia) Activate(MediaName);
                return;
            }

            var first = RowStarts[1];
            var count = RowStarts[2] - first;
            var next = RowOf(actionIndex) == 1 ? (actionIndex - first + step + count) % count : step > 0 ? 0 : count - 1;
            FocusAction(first + next);
        }

        // From the media row, LB and RB go to the achievements.
        private void LeaveMedia(int step)
        {
            ShowTab(GamePageTab.Trophies);
            FocusAction(0);
        }

        private void ShowTab(GamePageTab tab)
        {
            if (model == null || model.Tab == tab) return;
            model.Popup = GamePagePopup.None;
            var previous = model.Tabs.FirstOrDefault(item => item.IsCurrent);
            if (model.Tab == GamePageTab.Trophies) trophyTab.TabLeft();
            var wasInShots = model.Screenshots.Zone != GamePageZone.Actions;
            model.Screenshots.ReturnToActions();
            model.Tab = tab;
            WatchTrailerPreview();
            motion.SelectChip(VisualTree.Named<ItemsControl>(page, TabsName), previous, model.Tabs.FirstOrDefault(item => item.IsCurrent));
            if (model.IsAbout) LoadDescription(model);
            if (tab == GamePageTab.Timeline) ShowTimeline();
            else timelineTab.TabLeft();
            if (tab == GamePageTab.Captures) capturesTab.Show(PageCaptures());
            else capturesTab.TabLeft();
            glide?.Reset();
            motion.Reveal(tabBody, opacity: 0.28, duration: motion.Profile.Chip);
            if (wasInShots || (tab != GamePageTab.Overview && RowOf(actionIndex) > 0)) FocusAction(0);
            else FocusMoved?.Invoke();
        }

        private static int RowOf(int at) => at >= RowStarts[2] ? 2 : at >= RowStarts[1] ? 1 : 0;

        private static int RowEnd(int row) => row == RowStarts.Length - 1 ? ActionNames.Length - 1 : RowStarts[row + 1] - 1;

        private void MoveAcross(int step)
        {
            var row = RowOf(actionIndex);
            FocusAction(Math.Max(RowStarts[row], Math.Min(RowEnd(row), actionIndex + step)));
        }

        private void MoveRow(int step)
        {
            var row = RowOf(actionIndex);
            var next = Math.Max(0, Math.Min(RowStarts.Length - 1, row + step));
            if (next != row) FocusAction(Math.Min(RowEnd(next), RowStarts[next] + actionIndex - RowStarts[row]));
        }

        private void FocusAction(int at)
        {
            actionIndex = Math.Max(0, Math.Min(ActionNames.Length - 1, at));
            // The cards only show on Overview.
            if (model != null && model.Tab != GamePageTab.Overview && RowOf(actionIndex) > 0) actionIndex = 0;
            details.UpdateLayout();
            VisualTree.Named<Control>(details, ActionNames[actionIndex])?.Focus();
            FocusMoved?.Invoke();
        }

        private void Activate(string action)
        {
            var game = model?.Info.Game;
            if (game == null) return;
            if (action == AboutName)
            {
                ShowPopup(GamePagePopup.About);
                return;
            }

            if (action == TrophiesName || action == LatestName)
            {
                ShowTab(GamePageTab.Trophies);
                FocusAction(0);
                return;
            }

            // Until Media has its pop-up, its card opens the media row in place of the cards.
            if (action == MediaName)
            {
                if (!model.Screenshots.HasMedia) return;
                model.Screenshots.OpenRow();
                trailerPreview?.Refresh();
                details.UpdateLayout();
                FocusShot();
                return;
            }

            if (action == GameMenuName)
            {
                playnite.OpenGameMenu(game.Id, Focus);
                trailerPreview?.Refresh();
                NagiLog.Info("Game page: game menu of " + game.Name);
                return;
            }

            NagiLog.Info($"Game page: {model.Info.MainAction} {game.Name}");
            if (game.IsRunning) running.Resume(game.Id);
            else if (!game.IsInstalled) api.InstallGame(game.Id);
            else api.StartGame(game.Id);
        }

        private void PlayTrailer()
        {
            var shots = model?.Screenshots;
            if (shots?.TrailerPath == null || Trailer == null) return;
            trailerPreview?.Interrupt(manual: true);
            Trailer.Open(shots.TrailerPath, model.Info.Name, () =>
            {
                if (model?.Screenshots == shots && model.Tab == GamePageTab.Overview) FocusShot();
            });
        }

        private void OnClicked(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is FrameworkElement element)) return;
            if (element.Name == BackName)
            {
                e.Handled = true;
                if (InFront && !MediaOpen) playnite.CloseDetails();
                return;
            }
            if (element.Name == TrailerName && model?.Tab == GamePageTab.Overview && model.Screenshots.HasTrailer)
            {
                model.Screenshots.FocusTrailer();
                FocusShot();
                PlayTrailer();
                return;
            }
            var at = Array.IndexOf(ActionNames, element.Name);
            if (at < 0) return;
            if (model != null && model.Screenshots.Zone != GamePageZone.Actions)
            {
                model.Screenshots.ReturnToActions();
                FocusAction(at);
            }
            else actionIndex = at;
            Activate(element.Name);
        }
    }

    // Up and Down glide the description by a fifth of its height, a repeat continuing from where the last glide is going.
    public sealed class ScrollGlide
    {
        private static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(ScrollGlide),
            new PropertyMetadata(0.0, (d, e) => (d as ScrollViewer)?.ScrollToVerticalOffset((double)e.NewValue)));

        private readonly ScrollViewer scroller;
        private readonly MotionPublisher motion;
        private double target;

        public ScrollGlide(ScrollViewer scroller, MotionPublisher motion)
        {
            this.scroller = scroller;
            this.motion = motion;
        }

        public void Step(int direction, bool repeating = false)
        {
            var from = scroller.VerticalOffset;
            if (Math.Abs(target - from) > scroller.ViewportHeight) target = from;
            target = Math.Max(0, Math.Min(scroller.ScrollableHeight, target + direction * Math.Max(40, scroller.ViewportHeight / 5)));
            if (!motion.Profile.Slide)
            {
                Stop();
                scroller.ScrollToVerticalOffset(target);
                return;
            }

            // A held direction restarts the glide every repeat: an ease-out would surge and slow each time, while a linear
            // glide over two repeat intervals settles at one steady speed.
            var glide = repeating
                ? new DoubleAnimation(from, target, new Duration(TimeSpan.FromMilliseconds(2 * ButtonGrammar.FastRepeatMs)))
                : new DoubleAnimation(from, target, motion.Profile.Move) { EasingFunction = motion.MoveEase };
            scroller.BeginAnimation(OffsetProperty, motion.Paced(glide));
        }

        public void GlideTo(double offset)
        {
            var from = scroller.VerticalOffset;
            target = Math.Max(0, Math.Min(scroller.ScrollableHeight, offset));
            if (!motion.Profile.Slide)
            {
                Stop();
                scroller.ScrollToVerticalOffset(target);
                return;
            }

            scroller.BeginAnimation(OffsetProperty, motion.Paced(new DoubleAnimation(from, target, motion.Profile.Move) { EasingFunction = motion.MoveEase }));
        }

        public void Reset()
        {
            Stop();
            target = 0;
            scroller.ScrollToVerticalOffset(0);
        }

        public void Stop() => scroller.BeginAnimation(OffsetProperty, null);
    }
}
