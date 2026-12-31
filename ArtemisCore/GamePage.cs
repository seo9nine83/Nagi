using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    public enum GamePagePopup { None, Overview, About, Latest }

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

    // What the theme's ArtemisGamePage layer binds to.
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
            Screenshots.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(GamePageShots.Zone) || e.PropertyName == nameof(GamePageShots.HasMedia)) NotifyRows();
            };
            info.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(HomeGame.FriendRows))
                {
                    Notify(nameof(HasCards));
                    Notify(nameof(HasOverviewCards));
                    NotifyRows();
                }
                if (e.PropertyName != nameof(HomeGame.Trophies)) return;
                Notify(nameof(TrophyRingDash));
                Notify(nameof(TrophyPercentText));
                Notify(nameof(TrophyCountText));
                Notify(nameof(HasCards));
                Notify(nameof(HasOverviewCards));
                NotifyRows();
            };
        }

        public HomeGame Info { get; }
        public string BackLabel { get; }
        public string InstallText { get; }
        public IList<GameFact> Facts { get; }
        public IList<GameFact> AllFacts { get; }
        public bool HasFacts => Facts.Count > 0;
        public bool HasDescription { get; private set; }

        internal void Fill(string text)
        {
            Description = text;
            HasDescription = true;
            Notify(nameof(HasDescription));
        }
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
                NotifyRows();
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
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Platinum), GradeColor("ArtemisGradePlatinumBrush", 0x5B, 0xB8, 0xF5)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Gold), GradeColor("ArtemisGradeGoldBrush", 0xE3, 0xB5, 0x3E)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Silver), GradeColor("ArtemisGradeSilverBrush", 0xB9, 0xBD, 0xC2)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Bronze), GradeColor("ArtemisGradeBronzeBrush", 0xD0, 0x8A, 0x6C)),
                new KeyValuePair<int, Color>(set.Earned(TrophyGrade.Common), GradeColor("ArtemisGradeCommonBrush", 0x7F, 0x88, 0x96)),
                new KeyValuePair<int, Color>(pending.Count, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            };
            var other = set.Unlocked - segments.Take(5).Sum(x => x.Key);
            if (other > 0) segments.Insert(5, new KeyValuePair<int, Color>(other, Color.FromRgb(0x9F, 0xB4, 0xD0)));
            TrophyBar = SoftBar.Brush(segments.Select(x => new KeyValuePair<double, Color>(x.Key, x.Value)));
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
                Notify(nameof(BeatTrackBrush));
                Notify(nameof(BeatFillBrush));
                Notify(nameof(HasBeat));
                Notify(nameof(HasCards));
                Notify(nameof(HasOverviewCards));
                NotifyRows();
            }
        }

        public bool HasBeat => beat != null;

        // How Long To Beat's sections (main story, extras, completionist) in three shades of the theme's accent.
        private Brush BeatSections(double width)
        {
            if (beat == null) return null;
            var accent = SoftBar.Theme("ArtemisAccentBrush", 0x7F, 0xA7, 0xFF);
            var colors = new[] { SoftBar.Mix(accent, Colors.Black, 0.3), accent, SoftBar.Mix(accent, Colors.White, 0.55) };
            var ends = beat.Marks.OrderBy(m => m).Take(colors.Length - 1).Concat(new[] { 1.0 }).ToList();
            double from = 0;
            var sections = new List<KeyValuePair<double, Color>>();
            for (var i = 0; i < ends.Count; i++)
            {
                sections.Add(new KeyValuePair<double, Color>(Math.Max(0, ends[i] - from), colors[i]));
                from = ends[i];
            }

            return SoftBar.Brush(sections, width);
        }

        public Brush BeatTrackBrush => BeatSections(1);
        // The fill is the whole bar scaled down, so its brush reaches past it to stay in step with the track.
        public Brush BeatFillBrush => BeatSections(1 / Math.Max(0.001, beat?.Fill ?? 1));
        public IList<BeatMark> BeatMarks => beat?.Marks.Select(m => new BeatMark(m)).ToList() ?? new List<BeatMark>();

        public DoubleCollection TrophyRingDash => Info.Trophies == null ? null : TrophyCount.DashFor(Info.Trophies.Fraction, RingSize, RingThickness);

        public string TrophyPercentText =>
            Info.Trophies == null ? null : Words.Say("ArtemisCoreTextPercent", Info.Trophies.Percent);

        public bool HasCards => beat != null || HasFacts || Info.Trophies != null || Info.HasFriendRows;
        public bool HasOverviewCards => HasHighlight || Info.Trophies != null;

        // The trophy cards and the media row share one place: the cards until Down goes into the media. A game without
        // trophies shows the media alone.
        public bool ShowsCardsRow => HasOverviewCards && Screenshots.Zone == GamePageZone.Actions;
        public bool ShowsMediaRow => Screenshots.HasMedia && !ShowsCardsRow;

        private void NotifyRows()
        {
            Notify(nameof(ShowsCardsRow));
            Notify(nameof(ShowsMediaRow));
        }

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
                Notify(nameof(ShowsLatest));
                Notify(nameof(PopupOpen));
            }
        }

        public bool IsAbout => popup == GamePagePopup.About;
        public bool ShowsLatest => popup == GamePagePopup.Latest;
        public string LatestTitle => IsSpanish ? "\u00daLTIMO LOGRO" : "LATEST ACHIEVEMENT";
        public string LatestName => Highlight?.Unlock != null ? Highlight.Headline : (IsSpanish ? "Sin logros a\u00fan" : "None yet");
        public string TrophyCountText => Info.Trophies?.Text ?? (IsSpanish ? "Sin logros" : "No achievements");
        public bool PopupOpen => popup != GamePagePopup.None;
        public bool HasTimeline => TabOrder.Contains(GamePageTab.Timeline);
        public bool IsTrophies => tab == GamePageTab.Trophies;
        public bool IsCaptures => tab == GamePageTab.Captures;
        public bool IsTimeline => tab == GamePageTab.Timeline;
    }

    // Artemis's game page: Playnite's details view (PART_ElemGameDetails) with the theme's ArtemisGamePage layer, which Artemis Core
    // fills when the view opens. Playnite keeps opening it, closing it on B and filling its own parts (art, description).
    public sealed class GamePage
    {
        public const string DetailsName = "PART_ElemGameDetails";
        public const string PageName = "ArtemisGamePage";
        private const string AboutScrollName = "ArtemisGamePageAboutScroll";
        public const string ShotsName = "ArtemisGamePageShots";
        private const string MainName = "ArtemisGamePageMain";
        private const string TabsName = "ArtemisGamePageTabs";
        private const string BackName = "ArtemisGamePageBack";
        private const string MediaRowName = "ShotsRow";
        private const string TrailerName = "ArtemisGamePageTrailer";
        private const string GameMenuName = "ArtemisGamePageGameMenu";
        private const double EntranceTravel = 12;
        private const string LatestName = "ArtemisGamePageLatest";
        private const string BeatName = "ArtemisGamePageBeat";
        private const string AboutName = "ArtemisGamePageAbout";
        private const string TrophiesName = "ArtemisGamePageTrophies";
                private static readonly string[] ActionNames = { MainName, GameMenuName, AboutName, LatestName, TrophiesName, BeatName };
        // The buttons, then the cards; the media row is under them.
        private const int CardsStart = 3;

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
        private readonly Func<ArtemisSettings> settings;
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

        internal GamePage(IPlayniteAPI api, LiveState live, MotionPublisher motion, RunningGames running, Func<ArtemisSettings> settings,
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

        public string ActionLabel => model?.Screenshots.TrailerFocused == true ? "ArtemisCoreTextTrailer"
            : actionIndex == 0 ? model?.Info.MainAction : actionIndex == 1 ? HintSets.GameSettings
            : ActionNames[actionIndex] == BeatName ? HintSets.Nothing : null;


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
                ArtemisLog.Info("Game page: the theme has no " + DetailsName + "; details stay Playnite's");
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
            && (button != PadButton.B || model.Screenshots.ViewerOpen || captureViewer.IsOpen || model.PopupOpen || model.Tab != GamePageTab.Overview);

        // Playnite handles B unless an overlay on the page takes it. Guide opens the Quick menu.
        public bool Handle(ArtemisInput input)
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
            if (model.Tab == GamePageTab.Trophies && trophyTab.Handle(input.Action == ArtemisAction.SwitchScreen
                ? new ArtemisInput(input.Button, ArtemisAction.SortFilter, input.Kind, input.Source) : input)) return true;
            // The achievements pop-up covers the page: only B and the Quick menu get past it.
            if (model.Tab == GamePageTab.Trophies && input.Action != ArtemisAction.Back && input.Action != ArtemisAction.QuickMenu) return true;
            if (model.Tab == GamePageTab.Timeline && timelineTab.Handle(input)) return true;
            if (model.Tab == GamePageTab.Overview && HandleShots(input)) return true;
            switch (input.Action)
            {
                case ArtemisAction.Back when model.Tab != GamePageTab.Overview:
                    if (press)
                    {
                        ShowTab(GamePageTab.Overview);
                        FocusAction(Array.IndexOf(ActionNames, TrophiesName));
                    }
                    break;
                case ArtemisAction.Back:
                case ArtemisAction.QuickMenu:
                    return false;
                case ArtemisAction.PreviousTab:
                case ArtemisAction.NextTab:
                    break; // the page has no tabs to step through
                case ArtemisAction.Search:
                    if (press) Activate(GameMenuName);
                    break;
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                    if (acts) MoveAcross(input.Action == ArtemisAction.MoveRight ? 1 : -1);
                    break;
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    if (acts && model.Tab == GamePageTab.Overview) MoveRow(input.Action == ArtemisAction.MoveDown);
                    break;
                case ArtemisAction.Confirm:
                    if (press) Activate(ActionNames[Math.Min(actionIndex, ActionNames.Length - 1)]);
                    break;
            }

            return true;
        }

        private bool HandlePopup(ArtemisInput input)
        {
            var press = input.Kind == InputKind.Press;
            switch (input.Action)
            {
                case ArtemisAction.QuickMenu:
                    return false;
                case ArtemisAction.Back:
                case ArtemisAction.Confirm:
                    if (press) ClosePopup();
                    break;
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    if ((press || input.Kind == InputKind.Repeat) && model.IsAbout)
                        glide?.Step(input.Action == ArtemisAction.MoveDown ? 1 : -1, !press);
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
            ShowLargeTrophy(nameof(TrophyTabModel.Detail));
            if (popup == GamePagePopup.About) LoadDescription(model);
            trailerPreview?.Refresh();
            FocusMoved?.Invoke();
        }

        private void ClosePopup()
        {
            if (model == null || !model.PopupOpen) return;
            model.Popup = GamePagePopup.None;
            ShowLargeTrophy(nameof(TrophyTabModel.Detail));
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
            var path = game.BackgroundImage;
            var nativeArt = Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
            var picture = nativeArt ? null : await ReadArtwork(path);
            if (ticket != opened || !details.IsVisible) return;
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
                if (VisualTree.Named<FrameworkElement>(details, "ArtemisCardBackdrop")?.IsVisible == true)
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
                ArtemisLog.Info($"Game page: art unavailable ({error.GetType().Name})");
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
            UnblurTrophy();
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
            UnblurTrophy();
            trailerPreview?.EndVisit();
            opening?.Abort();
            opening = null;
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
                ArtemisLog.Info("Game page: the details view has no " + PageName);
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
                UsesNativeArtwork = nativeArt,
                Description = textOnly,
                DescriptionWithImages = null, // the About text is plain, so the pictures aren't downloaded
                Highlight = previous?.Highlight,
                Popup = previous?.Popup ?? GamePagePopup.None
            };
            RefreshAgeRating();
            ShowLargeTrophy(nameof(TrophyTabModel.Detail));
            if (tab == GamePageTab.Trophies) trophyTab.Open();
            if (tab == GamePageTab.Timeline) ShowTimeline();
            if (tab == GamePageTab.Captures) capturesTab.Show(PageCaptures());
            ShowTrailer(model.Screenshots, game);
            page.DataContext = model;
            tabBody = VisualTree.Named<FrameworkElement>(page, TextEntrance.AsideName);
            if (model.IsAbout) LoadDescription(model);
            if (glide == null && VisualTree.Named<ScrollViewer>(page, AboutScrollName) is ScrollViewer about)
                glide = new ScrollGlide(about, motion);
            ReadAddons(model);
            FillDescription(model);
            Friends?.Apply(info);
            Counts?.Show(PlayerCounts.Page, info);
            if (countRefresh == null)
            {
                countRefresh = new DispatcherTimer(DispatcherPriority.Background, details.Dispatcher) { Interval = TimeSpan.FromSeconds(60) };
                countRefresh.Tick += (s, e) => Counts?.Refresh(PlayerCounts.Page);
            }

            countRefresh.Stop();
            countRefresh.Start();
            ArtemisLog.Info($"Game page: {game.Name}, {model.InstallText}, from {model.BackLabel}, facts {model.Facts.Count}, about {model.AllFacts.Count}");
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

        internal void ApplyTrailerPreviewSettings(ArtemisSettings effective)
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
            var path = trailerPreviewsEnabled && IsOpen && entrance == null && !IsOnline(model.Screenshots.TrailerPath) ? model.Screenshots.TrailerPath : null;
            var host = path == null ? null : VisualTree.Named<Grid>(details, GamePageTrailerPreview.HostName);
            trailerPreview.Watch(host, path, model?.Tab == GamePageTab.Overview);
        }

        private void ReadAddons(GamePageModel shown)
        {
            var achievements = addons?.Achievements;
            var hltb = addons?.Hltb;
            if (achievements == null && hltb == null)
            {
                ArtemisLog.Info("Game page: no HowLongToBeat or Playnite Achievements data");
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
                    shown.Beat = BeatCard.For(times, settings().HltbTimes, game.Playtime,
                        trophies != null && trophies.Total > 0 && trophies.Unlocked >= trophies.Total);
                    ArtemisLog.Info($"Game page: {game.Name} cards: times {(shown.Beat != null ? "yes" : "no")}, facts {(shown.HasFacts ? "yes" : "no")}, trophies {(trophies != null ? trophies.Text : "no")}");
                }));
            }).ContinueWith(t => ArtemisLog.Error("Game page: add-on data failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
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
                catch (Exception e) { ArtemisLog.Error("Game page: personal captures unavailable", e); }
                if (shown != model || !IsOpen) return;
                var card = GameHighlight.For(set?.Trophies, media, history, DateTime.Now);
                shown.Highlight = card;
                if (card.Unlock != null) icons.Load(new[] { card.Unlock }, details.Dispatcher);
                if (card.Preview != null) card.Preview.Picture = await capturePictures.Tile(card.Preview.Capture);
            }
            catch (Exception e) { ArtemisLog.Error("Game page: highlight unavailable", e); }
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
                if (task.IsFaulted) ArtemisLog.Error("Game page: screenshots failed", task.Exception);
                var found = task.Status == TaskStatus.RanToCompletion
                    ? task.Result.Select(url => new StoreShot(url)).ToArray()
                    : Array.Empty<StoreShot>();
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsShownScreenshotRequest(openedAs, request)) return;
                    var hadMedia = shots.HasMedia;
                    shots.Show(found);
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

        public OnlineTrailers OnlineTrailers { get; set; }

        private static bool IsOnline(string path) => path != null && (path.StartsWith("https:", StringComparison.Ordinal) || path.StartsWith("youtube:", StringComparison.Ordinal));

        // The local video first; without one, the trailer found online once Steam or YouTube answer.
        private void ShowTrailer(GamePageShots shots, Game game)
        {
            var local = GameTrailer.PathFor(api, game);
            var online = local == null ? OnlineTrailers?.Cached(game.Id) : null;
            LoadTrailerThumbnail(shots, local ?? online?.Url, online?.Thumbnail);
            if (local != null || online != null || OnlineTrailers == null) return;
            OnlineTrailers.Find(game).ContinueWith(task =>
            {
                if (task.Status != TaskStatus.RanToCompletion || task.Result == null) return;
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsOpen && model?.Screenshots == shots && model.Info.Game.Id == game.Id && shots.TrailerPath == null)
                        LoadTrailerThumbnail(shots, task.Result.Url, task.Result.Thumbnail);
                }));
            }, TaskScheduler.Default);
        }

        private void LoadTrailerThumbnail(GamePageShots shots, string path, string thumbnail)
        {
            if (!shots.SetTrailer(path) || path == null) return;
            var picture = !IsOnline(path) ? capturePictures.ClipTile(path)
                : thumbnail != null ? storePictures.Decode(thumbnail, 480).ContinueWith(t => (ImageSource)t.Result) : null;
            picture?.ContinueWith(task =>
            {
                if (task.IsFaulted) ArtemisLog.Error("Game page: trailer thumbnail failed", task.Exception);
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
                if (task.IsFaulted) ArtemisLog.Error("Game page: screenshot picture failed", task.Exception);
                if (task.Status != TaskStatus.RanToCompletion || task.Result == null) return;
                details.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsShownScreenshotRequest(openedAs, request)) show(task.Result);
                }));
            }, TaskScheduler.Default);
        }

        private bool HandleShots(ArtemisInput input)
        {
            var shots = model.Screenshots;
            var before = shots.Zone;
            if (before == GamePageZone.Actions && (input.Action != ArtemisAction.MoveDown || !shots.HasMedia || (actionIndex < CardsStart && model.HasOverviewCards)
                || VisualTree.Named<ScrollViewer>(details, ShotsName) == null)) return false;
            var index = shots.ShotIndex;
            if (!shots.Handle(input, _ => { }, PlayTrailer)) return false;
            if (before == shots.Zone && index == shots.ShotIndex) return true;
            trailerPreview?.Refresh();

            if (shots.Zone == GamePageZone.Actions)
                FocusAction(input.Action == ArtemisAction.MoveUp ? actionIndex : 0);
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

        private const double MediaPitch = 347.2;
        private const int MediaVisible = 5;

        private void FocusShot()
        {
            var shots = model.Screenshots;
            var scroller = VisualTree.Named<ScrollViewer>(details, ShotsName);
            details.UpdateLayout();
            scroller?.Focus();
            FocusMoved?.Invoke();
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

        private Action unblurTrophy;

        private void UnblurTrophy()
        {
            unblurTrophy?.Invoke();
            unblurTrophy = null;
        }

        private void ShowLargeTrophy(string changed)
        {
            if (changed != nameof(TrophyTabModel.Detail) || model == null) return;
            model.LargeTrophy = trophyTab.Model.Detail ?? timelineTab.Model.Detail
                ?? (model.ShowsLatest ? model.Highlight?.Unlock : null);
            if (model.LargeTrophy == null) UnblurTrophy();
            else if (unblurTrophy == null)
                // No dark layer underneath: the game's art behind the page has to stay.
                unblurTrophy = Backdrop.Blur(VisualTree.Named<FrameworkElement>(details, "TrophyDetail"), darkUnder: false);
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
                ArtemisLog.Error("Game page: description images failed", error);
            }
        }

        internal Func<int, string, Task<StoreDetails>> StoreInfo { get; set; }

        private async void FillDescription(GamePageModel shown)
        {
            var appId = SteamAppIds.Known(shown.Info.Game);
            if (shown.HasDescription || appId == null || StoreInfo == null) return;
            try
            {
                var country = StoreCurrencies.For(settings().StoreCountry, StoreCurrencies.WindowsRegion()).Country;
                var found = await StoreInfo(appId.Value, country);
                if (model == shown && !string.IsNullOrEmpty(found?.Description)) shown.Fill(found.Description);
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Game page: store description failed", error);
            }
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
            if (tab == GamePageTab.Trophies) trophyTab.Open();
            if (tab == GamePageTab.Timeline) ShowTimeline();
            else timelineTab.TabLeft();
            if (tab == GamePageTab.Captures) capturesTab.Show(PageCaptures());
            else capturesTab.TabLeft();
            glide?.Reset();
            motion.Reveal(tabBody, opacity: 0.28, duration: motion.Profile.Chip);
            if (wasInShots || (tab != GamePageTab.Overview && actionIndex >= CardsStart)) FocusAction(0);
            else FocusMoved?.Invoke();
        }

        private int LastCard => model?.HasBeat == true ? ActionNames.Length - 1 : ActionNames.Length - 2;

        private void MoveAcross(int step)
        {
            var cards = actionIndex >= CardsStart;
            var first = cards ? CardsStart : 0;
            var last = cards ? LastCard : CardsStart - 1;
            FocusAction(Math.Max(first, Math.Min(last, actionIndex + step)));
        }

        private void MoveRow(bool down)
        {
            if (down && actionIndex < CardsStart && model?.HasOverviewCards == true) FocusAction(Math.Min(LastCard, CardsStart + actionIndex));
            else if (!down && actionIndex >= CardsStart) FocusAction(actionIndex - CardsStart);
        }

        private void FocusAction(int at)
        {
            actionIndex = Math.Max(0, Math.Min(ActionNames.Length - 1, at));
            // The cards only show on Overview.
            if (model != null && (model.Tab != GamePageTab.Overview || !model.HasOverviewCards) && actionIndex >= CardsStart) actionIndex = 0;
            details.UpdateLayout();
            VisualTree.Named<Control>(details, ActionNames[actionIndex])?.Focus();
            FocusMoved?.Invoke();
        }

        private void Activate(string action)
        {
            var game = model?.Info.Game;
            if (game == null) return;
            if (action == AboutName || (action == LatestName && model.Highlight?.Unlock != null))
            {
                ShowPopup(action == AboutName ? GamePagePopup.About : GamePagePopup.Latest);
                return;
            }

            if (action == BeatName) return; // the card only informs

            if (action == TrophiesName || action == LatestName)
            {
                ShowTab(GamePageTab.Trophies);
                return;
            }

            if (action == GameMenuName)
            {
                playnite.OpenGameMenu(game.Id, Focus);
                trailerPreview?.Refresh();
                ArtemisLog.Info("Game page: game menu of " + game.Name);
                return;
            }

            ArtemisLog.Info($"Game page: {model.Info.MainAction} {game.Name}");
            if (game.IsRunning) running.Resume(game.Id);
            else if (!game.IsInstalled) api.InstallGame(game.Id);
            else api.StartGame(game.Id);
        }

        private void PlayTrailer()
        {
            var shots = model?.Screenshots;
            if (shots?.TrailerPath == null || Trailer == null) return;
            trailerPreview?.Interrupt(manual: true);
            Action back = () =>
            {
                if (model?.Screenshots == shots && model.Tab == GamePageTab.Overview) FocusShot();
            };
            if (IsOnline(shots.TrailerPath)) Trailer.OpenStream(new Uri(shots.TrailerPath), model.Info.Name, back);
            else Trailer.Open(shots.TrailerPath, model.Info.Name, back);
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
