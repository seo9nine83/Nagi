using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    public sealed class SheetMedia : Observable
    {
        private ImageSource picture;
        private bool isFocused;

        public bool IsVideo { get; set; }
        internal string Url { get; set; }
        public ImageSource Picture { get => picture; set => Set(ref picture, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Open { get; set; }
    }

    public sealed class SheetRelated : Observable
    {
        private ImageSource cover;
        private bool isFocused;

        internal Guid Id { get; set; }
        internal string CoverPath { get; set; }
        internal bool CoverAsked { get; set; }
        public string Name { get; set; }
        public ImageSource Cover { get => cover; set => Set(ref cover, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Open { get; set; }
    }

    // One group of related games; three of them are in sight at a time.
    public sealed class SheetRelatedRow : Observable
    {
        internal const int Across = 3;
        private int first;

        internal IList<SheetRelated> All { get; set; }
        public string Title { get; set; }
        public IList<SheetRelated> Shown => All.Skip(first).Take(Across).ToList();

        internal void Reveal(int at)
        {
            var next = Math.Max(at - Across + 1, Math.Min(first, at));
            if (next == first) return;
            first = next;
            Notify(nameof(Shown));
        }
    }

    public sealed class SheetBeatTime
    {
        public string Value { get; set; }
        public string Label { get; set; }
        public Geometry Icon { get; set; }
    }

    public sealed class SheetBeat
    {
        public string You { get; set; }
        public IList<SheetBeatTime> Times { get; set; }
        public double Fill { get; set; }
        // The part of the full-width gradient the time played has reached.
        public Geometry Reached { get; set; }
        public string Next { get; set; }
        public string Played { get; set; }
        public double MarkerLeft { get; set; }
        public double GoalFraction { get; set; }
    }

    public sealed class SheetTrophies
    {
        public string Header { get; set; }
        public string Score { get; set; }
        public double Fraction { get; set; }
        public int[] Tiers { get; set; } = new int[4];
        public System.Windows.Media.Brush Bar => TierColors.Bar(Tiers);
        public string Summary { get; set; }
        public string LastName { get; set; }
        public string LastDescription { get; set; }
        public string NextName { get; set; }
        public string NextRarity { get; set; }
        public string LastLabel { get; set; }
        public string NextLabel { get; set; }
        public TrophyRow Last { get; set; }
        public TrophyRow Next { get; set; }
    }

    // What the theme's NagiSheetTemplate binds to.
    public sealed class SheetModel : Observable
    {
        private SheetBeat beat;
        private SheetTrophies trophies;
        private bool loaded;
        private string reviews;
        private ImageSource cover;
        private ImageSource viewed;
        private string viewedCaption;
        private bool viewerOpen;
        private bool trophiesFocused;
        private bool playFocused;

        public string Name { get; set; }

        // The name as written, with Home's color on its second word and subtitle.
        internal static string Tail(string name, TitleParts parts)
        {
            var full = (name ?? "").Trim();
            var head = parts.First.Length + parts.Second.Length + parts.Rest.Length;
            return parts.Subtitle.Length > 0 && full.Length > head ? full.Substring(head) : "";
        }
        public TitleParts Title { get; set; }
        public string TitleTail { get; set; }
        private Brush accent = Brushes.White;
        public Brush Accent { get => accent; set => Set(ref accent, value); }
        private bool achievementsOpen;
        public bool AchievementsOpen { get => achievementsOpen; set => Set(ref achievementsOpen, value); }
        public TrophyTabModel Tab { get; set; }
        public string AchievementsTitle { get; set; }
        public string Platform { get; set; }
        public string Score { get; set; }
        public string Synopsis { get; set; }
        public string FeaturesTitle { get; set; }
        public string MediaTitle { get; set; }
        public string BeatTitle { get; set; }
        public IList<LibraryFact> Features { get; set; }
        public ObservableCollection<SheetMedia> Media { get; } = new ObservableCollection<SheetMedia>();
        internal IList<SheetRelatedRow> Related { get; set; } = new List<SheetRelatedRow>();
        internal int FirstRow { get; set; }
        // Two groups in sight; a third comes up from below.
        public IList<SheetRelatedRow> ShownRelated => Related.Skip(FirstRow).Take(2).ToList();
        public bool HasRelated => Plain && Related.Count > 0;
        public ICommand Close { get; set; }
        public ICommand CloseViewer { get; set; }
        public ICommand OpenTrophies { get; set; }
        internal string PlainHeader { get; set; }
        internal string CardsHeader { get; set; }

        public string Header => Plain ? PlainHeader : CardsHeader;
        public string Reviews { get => reviews; set => Set(ref reviews, value); }
        public string PlayText { get; set; }
        public ICommand Play { get; set; }
        public string SelectText { get; set; }
        public string BackText { get; set; }
        public bool PlayFocused { get => playFocused; set => Set(ref playFocused, value); }
        public ImageSource Cover { get => cover; set => Set(ref cover, value); }
        public ImageSource Viewed { get => viewed; set => Set(ref viewed, value); }
        public string ViewedCaption { get => viewedCaption; set => Set(ref viewedCaption, value); }
        public bool ViewerOpen { get => viewerOpen; set => Set(ref viewerOpen, value); }
        public bool TrophiesFocused { get => trophiesFocused; set => Set(ref trophiesFocused, value); }
        public SheetBeat Beat { get => beat; set { Set(ref beat, value); Layout(); } }
        public SheetTrophies Trophies { get => trophies; set { Set(ref trophies, value); Layout(); } }
        public bool Loaded { get => loaded; set { Set(ref loaded, value); Layout(); } }

        // Neither trophies nor times: the features get more room.
        public bool Plain => loaded && beat == null && trophies == null;
        public bool HasBeat => beat != null;
        public bool HasTrophies => trophies != null;
        public IList<LibraryFact> ShownFeatures => Features?.Take(8).ToList();
        // The features take the missing card's place.
        public bool FeaturesFirst => loaded && trophies == null && Features.Count > 0;
        public bool FeaturesSecond => loaded && trophies != null && beat == null && Features.Count > 0;
        public bool HasMedia => Media.Count > 0;

        public void Layout()
        {
            foreach (var name in new[] { nameof(Header), nameof(Plain), nameof(HasBeat), nameof(HasTrophies), nameof(ShownFeatures),
                nameof(FeaturesFirst), nameof(FeaturesSecond), nameof(HasMedia),
                nameof(ShownRelated), nameof(HasRelated) })
                Notify(name);
        }
    }

    // "Ficha y progreso": the bottom sheet of one game, with its pictures, trailer and a minimal viewer.
    public sealed class GameSheet
    {
        public const string HostName = "NagiSheetHost";
        private const string PanelName = "NagiSheetPanel";
        private const string TrophiesName = "NagiSheetTrophies";
        private const int LongSynopsis = 260;
        // The width of the times bar in the theme.
        private const double BarWidth = 358;
        // The focus is a picture's place, or one of these.
        private const int Nothing = -1;
        private const int Card = -2;
        private const int PlayAt = -3;
        private const int RelatedAt = -4;
        private const int MostShots = 8;

        private readonly IPlayniteAPI api;
        private readonly MotionPublisher motion;
        private readonly Func<NagiSettings> settings;
        private readonly GameScreenshotSources screenshots;
        private readonly StorePictures pictures;
        private readonly CapturePictures clips = new CapturePictures();
        private ContentControl host;
        private Action unblurBehind;
        private int row;
        private int column;
        private readonly TrophyPictures icons = new TrophyPictures();
        private TrophyTab trophyTab;
        private TrophySet set;
        private SheetModel model;
        private Game game;
        private int focus;
        private int firstColumn;
        // A picture and its gap.
        private const double ColumnStride = 261;
        private int lastShot;
        private int viewed;
        private Action unblur;
        private int ticket;
        private Action closed;

        internal GameSheet(IPlayniteAPI api, MotionPublisher motion, Func<NagiSettings> settings, GameScreenshotSources screenshots,
            StorePictures pictures)
        {
            this.api = api;
            this.motion = motion;
            this.settings = settings;
            this.screenshots = screenshots;
            this.pictures = pictures;
        }

        public AddonData Addons { get; set; }
        public TrailerPlayer Trailer { get; set; }
        public OnlineTrailers OnlineTrailers { get; set; }
        public SteamReviews Reviews { get; set; }
        public Action<Guid> PlayRequested { get; set; }
        public event Action Changed;

        public bool IsOpen { get; private set; }
        public bool ViewerOpen => IsOpen && model.ViewerOpen;

        public bool Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            trophyTab = new TrophyTab(icons) { ListOnly = true };
            trophyTab.FocusMoved += () => Changed?.Invoke();
            if (host == null) NagiLog.Info($"Sheet: the theme has no {HostName}");
            else host.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => e.Handled = true));
            return host != null;
        }

        private static bool Spanish => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        private static string T(string english, string spanish) => Spanish ? spanish : english;

        public bool Open(Guid gameId, Action onClosed = null)
        {
            var found = api.Database.Games.Get(gameId);
            if (host == null || found == null) return false;
            if (IsOpen) Close();
            game = found;
            closed = onClosed;
            var opened = ++ticket;
            var info = new HomeGame(game, _ => null);
            var synopsis = PlainDescription.From(game.Description)?.Trim();
            model = new SheetModel
            {
                PlainHeader = T("TITLE INFORMATION", "INFORMACI\u00d3N DEL T\u00cdTULO"),
                CardsHeader = T("DETAILS & PROGRESS", "FICHA Y PROGRESO"),
                Name = game.Name,
                Title = TitleParts.Of(game.Name, false),
                TitleTail = SheetModel.Tail(game.Name, TitleParts.Of(game.Name, false)),
                Platform = info.PlatformText?.ToUpperInvariant(),
                Score = game.CriticScore > 0 ? "\u2605 " + game.CriticScore + " Metacritic" : null,
                Synopsis = string.IsNullOrEmpty(synopsis) ? T("No description.", "Sin descripci\u00f3n.") : Brief(synopsis),
                FeaturesTitle = T("FEATURES", "CARACTER\u00cdSTICAS"),
                MediaTitle = "SCREENSHOTS",
                BeatTitle = "HOW LONG TO BEAT",
                Tab = trophyTab.Model,
                AchievementsTitle = T("Achievements", "Logros"),
                Features = Features(game),
                PlayText = PlayText(info),
                Play = new ActionCommand(Play),
                SelectText = T("Select", "Seleccionar"),
                BackText = T("Back", "Volver"),
                Close = new ActionCommand(Close),
                CloseViewer = new ActionCommand(CloseViewer),
                OpenTrophies = new ActionCommand(Achievements)
            };

            IsOpen = true;
            focus = PlayAt;
            model.PlayFocused = true;
            lastShot = 0;
            firstColumn = 0;
            row = 0;
            column = 0;
            host.Content = model;
            host.Visibility = Visibility.Visible;
            host.UpdateLayout();
            // Whatever screen or pop-up it was opened from.
            unblurBehind = Backdrop.Blur(host);
            SlideIn();
            LoadCover();
            LoadData(opened);
            LoadTrailer(opened);
            LoadShots(opened);
            LoadReviews(opened);
            NagiLog.Info("Sheet: " + game.Name);
            Changed?.Invoke();
            return true;
        }

        // The first lines of the description, cut between words.
        internal static string Brief(string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
            if (text.Length <= LongSynopsis) return text;
            var at = text.LastIndexOf(' ', LongSynopsis);
            return text.Substring(0, at > 0 ? at : LongSynopsis).TrimEnd(' ', ',', ';', ':', '.') + "\u2026";
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ticket++;
            Unblur();
            host.Visibility = Visibility.Collapsed;
            host.Content = null;
            model = null;
            unblurBehind?.Invoke();
            unblurBehind = null;
            trophyTab.TabLeft();
            set = null;
            var then = closed;
            closed = null;
            then?.Invoke();
            Changed?.Invoke();
        }

        private void SlideIn()
        {
            var panel = VisualTree.Named<FrameworkElement>(host, PanelName);
            if (panel == null || !motion.Profile.Slide) return;
            var slide = new TranslateTransform(0, panel.ActualHeight > 0 ? panel.ActualHeight : 440);
            panel.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty, motion.Paced(new DoubleAnimation(0, motion.Profile.Move) { EasingFunction = motion.MoveEase }));
        }

        internal static IList<LibraryFact> Features(Game game)
        {
            var facts = new List<LibraryFact>();
            void Add(string label, IEnumerable<string> values)
            {
                var text = values == null ? "" : string.Join(", ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Take(3));
                if (text.Length > 0 && facts.Count < 8) facts.Add(new LibraryFact(label, text));
            }

            var features = game.Features?.Select(f => f.Name).ToList() ?? new List<string>();
            bool Has(string name, params string[] parts) => parts.Any(p => name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0);
            var cloud = features.Where(f => Has(f, "cloud", "nube")).ToList();
            var pad = features.Where(f => Has(f, "controller", "mando")).ToList();
            Add(T("Modes", "MODOS"), features.Where(f => !cloud.Contains(f) && !pad.Contains(f) && Has(f, "player", "jugador", "co-op", "coop", "multi", "pvp")));
            Add(T("Controller", "CONTROLADOR"), pad);
            Add(T("Saves", "GUARDADO"), cloud);
            Add(T("Platform", "PLATAFORMA"), game.Platforms?.Select(p => p.Name));
            Add(T("Source", "ORIGEN"), game.Source == null ? null : new[] { game.Source.Name });
            Add(T("Released", "LANZAMIENTO"), game.ReleaseYear.HasValue ? new[] { game.ReleaseYear.Value.ToString() } : null);
            Add(T("Publisher", "EDITOR"), game.Publishers?.Select(p => p.Name));
            Add(T("Category", "CATEGOR\u00cdA"), game.Categories?.Select(g => g.Name));
            Add(T("Series", "SERIE"), game.Series?.Select(x => x.Name));
            Add(T("Region", "REGI\u00d3N"), game.Regions?.Select(r => r.Name));
            Add(T("Age rating", "CLASIFICACI\u00d3N"), game.AgeRatings?.Select(a => a.Name));
            return facts;
        }

        private bool Current(int opened) => IsOpen && opened == ticket;

        private void OnUi(int opened, Action action) => host.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (Current(opened)) action();
        }));

        private void LoadRelated()
        {
            model.Related = RelatedGames.Of(game, api.Database.Games).Select(group => new SheetRelatedRow
            {
                Title = (group.Key == RelatedKind.Series ? T("SAME SERIES", "MISMA SERIE")
                    : group.Key == RelatedKind.Developer ? T("SAME DEVELOPER", "MISMO DESARROLLADOR")
                    : T("SIMILAR", "SIMILARES")) + " \u00b7 " + group.Value.Count,
                All = group.Value.Select(Related).ToList()
            }).ToList();
            model.Layout();
            LoadRelatedCovers();
        }

        private SheetRelated Related(Game other)
        {
            var id = other.Id;
            return new SheetRelated
            {
                Id = id,
                Name = other.Name,
                CoverPath = string.IsNullOrEmpty(other.CoverImage) ? null : api.Database.GetFullFilePath(other.CoverImage),
                Open = new ActionCommand(() => OpenRelated(id))
            };
        }

        // Only the covers in sight are read.
        private void LoadRelatedCovers()
        {
            var opened = ticket;
            foreach (var item in model.ShownRelated.SelectMany(r => r.Shown).Where(i => !i.CoverAsked && i.CoverPath != null))
            {
                item.CoverAsked = true;
                var wanted = item;
                Task.Run(() =>
                {
                    var image = ArtLoader.Decode(wanted.CoverPath, 220);
                    if (image != null) OnUi(opened, () => wanted.Cover = image);
                });
            }
        }

        // The other game's sheet takes this one's place, and closing it goes where this one would have.
        private void OpenRelated(Guid id)
        {
            var then = closed;
            closed = null;
            if (!Open(id, then)) closed = then;
        }

        private void FocusRelated(int atRow, int atColumn)
        {
            if (model.Related.Count == 0) return;
            row = Math.Max(0, Math.Min(model.Related.Count - 1, atRow));
            column = Math.Max(0, Math.Min(model.Related[row].All.Count - 1, atColumn));
            model.FirstRow = Math.Max(row - 1, Math.Min(model.FirstRow, row));
            model.Related[row].Reveal(column);
            model.Layout();
            Focus(RelatedAt, false);
            LoadRelatedCovers();
        }

        private void LoadCover()
        {
            var path = string.IsNullOrEmpty(game.CoverImage) ? null : api.Database.GetFullFilePath(game.CoverImage);
            var shown = model;
            if (path == null) return;
            var opened = ticket;
            Task.Run(() =>
            {
                var image = ArtLoader.Decode(path, 320);
                if (image != null) OnUi(opened, () =>
                {
                    shown.Cover = image;
                    var color = CoverAccent.Of(image);
                    if (color == null) return;
                    var brush = new SolidColorBrush(color.Value);
                    brush.Freeze();
                    shown.Accent = brush;
                });
            });
        }

        private void LoadData(int opened)
        {
            var id = game.Id;
            var played = game.Playtime;
            var mode = settings().HltbTimes;
            var achievements = Addons?.Achievements;
            var hltb = Addons?.Hltb;
            Task.Run(() =>
            {
                var found = achievements?.For(id);
                var times = hltb?.Read(id);
                OnUi(opened, () =>
                {
                    model.Beat = Beat(times, mode, played, found != null && found.Total > 0 && found.Unlocked >= found.Total);
                    set = found;
                    var shown = Trophies(found);
                    var pictured = new[] { shown?.Last, shown?.Next }.Where(r => r != null).ToList();
                    if (pictured.Count > 0) icons.Load(pictured, host.Dispatcher);
                    model.Trophies = shown;
                    model.Loaded = true;
                    if (model.Plain) LoadRelated();
                });
            }).ContinueWith(t => NagiLog.Error("Sheet: add-on data failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        internal static SheetBeat Beat(BeatTimes times, HltbTimes mode, ulong playedSeconds, bool complete)
        {
            if (times == null || mode == HltbTimes.Off) return null;
            var parts = new[]
            {
                new { Seconds = times.MainStory, Label = T("Main story", "Historia"), Goal = T("finish the main story", "terminar la historia principal") },
                new { Seconds = times.MainExtras, Label = "+ Extras", Goal = T("finish the extras", "terminar los extras") },
                new { Seconds = times.Completionist, Label = T("Completionist", "Completista"), Goal = T("reach 100%", "llegar al 100%") }
            }.Where(p => p.Seconds > 0).ToList();
            if (parts.Count == 0) return null;
            var ahead = parts.OrderBy(p => p.Seconds).FirstOrDefault(p => (ulong)p.Seconds > playedSeconds);
            var next = complete ? T("100% complete", "100 % completado")
                : ahead == null ? T("Past every time", "Superaste todos los tiempos")
                : "\u2248 " + HltbText.Number(ahead.Seconds - (long)playedSeconds) + " h " + T("to ", "para ") + ahead.Goal;
            var minutes = playedSeconds / 60;
            var played = minutes >= 60 ? minutes / 60 + " h " + minutes % 60 + " min" : minutes + " min";
            var reach = complete ? 1 : Reach(parts.Select(p => (double)p.Seconds).ToList(), playedSeconds);
            return new SheetBeat
            {
                You = T("You: ", "T\u00fa: ") + played,
                Played = played,
                MarkerLeft = Math.Max(0, Math.Min(BarWidth - 90, BarWidth * reach - 45)),
                Times = parts.Select((p, i) => new SheetBeatTime { Value = HltbText.Number(p.Seconds) + " h", Label = p.Label, Icon = Geometry.Parse(TimeIcons[Math.Min(i, TimeIcons.Length - 1)]) }).ToList(),
                Fill = reach,
                Reached = Frozen(new RectangleGeometry(new Rect(0, 0, BarWidth * reach, 6), 3, 3)),
                GoalFraction = complete || ahead == null ? 1 : (double)playedSeconds / ahead.Seconds,
                Next = next
            };
        }

        // A book, a cup and a medal.
        private static readonly string[] TimeIcons =
        {
            "M 8,3 C 6,1 3,1 1,2 V 13 C 3,12 6,12 8,14 C 10,12 13,12 15,13 V 2 C 13,1 10,1 8,3 Z M 8,3 V 14",
            "M 4,1 H 12 V 5 C 12,11 4,11 4,5 Z M 4,3 H 1 C 1,6 2,7 4,7 M 12,3 H 15 C 15,6 14,7 12,7 M 8,10 V 13 M 5,14 H 11",
            "M 8,1 A 4.5,4.5 0 1 1 7.99,1 Z M 5,9 L 4,15 L 8,13 L 12,15 L 11,9"
        };

        // Where the time played sits when each of the times ends an equal stretch of the bar.
        internal static double Reach(IList<double> times, double played)
        {
            var ordered = times.OrderBy(t => t).ToList();
            double from = 0;
            for (var i = 0; i < ordered.Count; i++)
            {
                if (played < ordered[i]) return (i + (played - from) / (ordered[i] - from)) / ordered.Count;
                from = ordered[i];
            }

            return 1;
        }

        private static Geometry Frozen(Geometry shape)
        {
            shape.Freeze();
            return shape;
        }

        internal static SheetTrophies Trophies(TrophySet set)
        {
            if (set == null || set.Total == 0) return null;
            var fraction = (double)set.Unlocked / set.Total;
            var last = set.Trophies.Where(t => t.Unlocked && t.UnlockedAt.HasValue).OrderByDescending(t => t.UnlockedAt).FirstOrDefault();
            var next = set.Trophies.Where(t => !t.Unlocked && !t.Hidden).OrderByDescending(t => t.Rarity ?? 0).ThenBy(t => t.Order).FirstOrDefault();
            var summary = new List<string>();
            var grades = GameTrophyText.Grades(set);
            if (!string.IsNullOrEmpty(grades)) summary.Add(grades);
            summary.Add(set.Total - set.Unlocked + T(" pending", " pendientes"));
            var lastDay = last?.UnlockedAt == null ? null : TrophyText.Date(last.UnlockedAt.Value).ToUpper(System.Globalization.CultureInfo.CurrentUICulture);
            var lastLabel = T("LATEST", "\u00daLTIMO LOGRO");
            return new SheetTrophies
            {
                Tiers = TierColors.Of(set),
                Last = last == null ? null : new TrophyRow(last, false),
                Next = next == null ? null : new TrophyRow(next, false),
                Header = T("ACHIEVEMENTS & TROPHIES", "LOGROS Y TROFEOS"),
                Score = set.Share + "% (" + set.Unlocked + "/" + set.Total + ")",
                Fraction = fraction,
                Summary = string.Join(" \u00b7 ", summary),
                LastLabel = lastDay == null ? lastLabel : lastLabel + " \u00b7 " + lastDay,
                LastName = last?.Name ?? "\u2014",
                LastDescription = last?.Description,
                NextLabel = T("NEXT CHALLENGE", "PR\u00d3XIMO DESAF\u00cdO"),
                NextName = next?.Name ?? T("All done", "Todo completado"),
                NextRarity = next?.Rarity == null ? null : Math.Round(next.Rarity.Value, 1) + T("% of players", "% de jugadores")
            };
        }

        private SheetMedia Item(bool video, string url)
        {
            var item = new SheetMedia { IsVideo = video, Url = url };
            item.Open = new ActionCommand(() =>
            {
                var at = model?.Media.IndexOf(item) ?? -1;
                if (at < 0) return;
                Focus(at, false);
                Activate();
            });
            return item;
        }

        private void LoadTrailer(int opened)
        {
            var subject = game;
            var local = GameTrailer.PathFor(api, subject);
            if (local != null)
            {
                AddTrailer(local, null);
                return;
            }

            if (OnlineTrailers == null) return;
            var cached = OnlineTrailers.Cached(subject.Id);
            if (cached != null) AddTrailer(cached.Url, cached.Thumbnail);
            else OnlineTrailers.Find(subject).ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null) OnUi(opened, () => AddTrailer(t.Result.Url, t.Result.Thumbnail));
            });
        }

        private static bool IsOnline(string path) => path.StartsWith("https:", StringComparison.Ordinal) || path.StartsWith("youtube:", StringComparison.Ordinal);

        // The trailer is always the first tile.
        private void AddTrailer(string url, string thumbnail)
        {
            var item = Item(true, url);
            var opened = ticket;
            model.Media.Insert(0, item);
            if (focus >= 0) Focus(focus, false);
            model.Layout();
            var picture = !IsOnline(url) ? clips.ClipTile(url)
                : thumbnail != null ? pictures.Decode(thumbnail, 480).ContinueWith(t => (ImageSource)t.Result) : null;
            picture?.ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null) OnUi(opened, () => item.Picture = t.Result);
            });
        }

        private void LoadShots(int opened)
        {
            var choice = screenshots.RequestFor(game, StoreCurrencies.For(settings().StoreCountry, StoreCurrencies.WindowsRegion()).Country);
            if (choice.Choice.Source == ScreenshotSource.Hidden) return;
            choice.Images.ContinueWith(t =>
            {
                if (t.IsFaulted) NagiLog.Error("Sheet: screenshots failed", t.Exception);
                if (t.Status != TaskStatus.RanToCompletion) return;
                OnUi(opened, () =>
                {
                    foreach (var url in t.Result.Take(MostShots))
                    {
                        var item = Item(false, url);
                        model.Media.Add(item);
                        pictures.Decode(url, StorePage.ShotDecodeWidth).ContinueWith(d =>
                        {
                            if (d.Status == TaskStatus.RanToCompletion && d.Result != null) OnUi(opened, () => item.Picture = d.Result);
                        });
                    }

                    model.Layout();
                });
            });
        }

        private void LoadReviews(int opened)
        {
            Reviews?.For(game).ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result > 0)
                    OnUi(opened, () => model.Reviews = t.Result + T("% positive", "% positivas"));
            });
        }

        private void Focus(int at, bool reveal = true)
        {
            focus = at == Card || at == PlayAt || at == RelatedAt ? at : Math.Max(Nothing, Math.Min(model.Media.Count - 1, at));
            if (focus >= 0) lastShot = focus;
            for (var i = 0; i < model.Media.Count; i++) model.Media[i].IsFocused = i == focus;
            model.TrophiesFocused = focus == Card;
            model.PlayFocused = focus == PlayAt;
            for (var i = 0; i < model.Related.Count; i++)
                for (var j = 0; j < model.Related[i].All.Count; j++) model.Related[i].All[j].IsFocused = focus == RelatedAt && i == row && j == column;
            if (reveal) Reveal();
        }

        // Brings the focused card or picture into sight, along the rows of pictures.
        private void Reveal()
        {
            host.UpdateLayout();
            if (focus == Card) VisualTree.Named<FrameworkElement>(host, TrophiesName)?.BringIntoView();
            if (focus < 0) return;
            // Whole columns only, so no picture is cut at either side.
            var column = focus / 2;
            firstColumn = Math.Max(0, Math.Min(column, Math.Max(firstColumn, column - 1)));
            VisualTree.Named<ScrollViewer>(host, "NagiSheetShotsScroll")?.ScrollToHorizontalOffset(firstColumn * ColumnStride);
        }

        // Left to right: Play, the trophy card, the pictures in columns of two, then the related games.
        private void Left()
        {
            if (focus == RelatedAt)
            {
                if (column > 0) FocusRelated(row, column - 1);
                else if (model.HasMedia) Focus(Math.Min(lastShot, model.Media.Count - 1));
                else Focus(PlayAt);
            }
            else if (focus >= 2) Focus(focus - 2);
            else if (focus >= 0) Focus(model.HasTrophies ? Card : PlayAt);
            else if (focus == Card) Focus(PlayAt);
        }

        private void Right()
        {
            var last = model.Media.Count - 1;
            if (focus == RelatedAt) FocusRelated(row, column + 1);
            else if (focus == PlayAt && model.HasTrophies) Focus(Card);
            else if (focus == PlayAt || focus == Card)
            {
                if (model.HasMedia) Focus(Math.Min(lastShot, last));
                else if (model.HasRelated) FocusRelated(row, column);
            }
            // The last column may hold only its top picture.
            else if (focus >= 0 && focus / 2 < last / 2) Focus(Math.Min(focus + 2, last));
            else if (focus >= 0 && model.HasRelated) FocusRelated(row, 0);
        }

        private void Down()
        {
            if (focus == RelatedAt) FocusRelated(row + 1, column);
            else if (focus >= 0 && focus % 2 == 0 && focus + 1 < model.Media.Count) Focus(focus + 1);
        }

        private void Up()
        {
            if (focus == RelatedAt) FocusRelated(row - 1, column);
            else if (focus >= 0 && focus % 2 == 1) Focus(focus - 1);
        }

        private void Activate()
        {
            if (focus == Card)
            {
                Achievements();
                return;
            }

            if (focus == PlayAt)
            {
                Play();
                return;
            }

            if (focus == RelatedAt)
            {
                OpenRelated(model.Related[row].All[column].Id);
                return;
            }

            if (focus < 0) return;
            var item = model.Media[focus];
            if (!item.IsVideo)
            {
                Show(focus);
                return;
            }

            if (Trailer == null) return;
            if (IsOnline(item.Url)) Trailer.OpenStream(new Uri(item.Url), game.Name, () => Changed?.Invoke());
            else Trailer.Open(item.Url, game.Name, () => Changed?.Invoke());
        }

        // Resumes, installs or starts, as the game's state asks.
        private static string PlayText(HomeGame info)
        {
            info.RefreshAction();
            return info.PlayLabel;
        }

        private void Play()
        {
            var id = game.Id;
            Close();
            PlayRequested?.Invoke(id);
        }

        // The achievements pop-up over the sheet.
        private void Achievements()
        {
            if (set == null || model.AchievementsOpen) return;
            model.AchievementsOpen = true;
            trophyTab.Attach(host);
            trophyTab.Start(null);
            trophyTab.Use(set);
            host.UpdateLayout();
            trophyTab.Open();
            Changed?.Invoke();
        }

        private void CloseAchievements()
        {
            trophyTab.TabLeft();
            model.AchievementsOpen = false;
            Changed?.Invoke();
        }

        public HintPlace HintPlace => IsOpen && model.AchievementsOpen ? trophyTab.HintPlace : HintPlace.GamePagePopup;

        private void Show(int at)
        {
            var item = model.Media[at];
            var shots = model.Media.Where(m => !m.IsVideo).ToList();
            viewed = at;
            var opened = ticket;
            model.Viewed = item.Picture;
            model.ViewedCaption = game.Name + "  \u00b7  " + (shots.IndexOf(item) + 1) + " / " + shots.Count;
            model.ViewerOpen = true;
            if (unblur == null) unblur = Backdrop.Blur(host);
            pictures.Decode(item.Url, StorePage.ViewerDecodeWidth).ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    OnUi(opened, () => { if (model.ViewerOpen && viewed == at) model.Viewed = t.Result; });
            });
            Changed?.Invoke();
        }

        private void Unblur()
        {
            unblur?.Invoke();
            unblur = null;
        }

        private void CloseViewer()
        {
            if (model == null || !model.ViewerOpen) return;
            model.ViewerOpen = false;
            model.Viewed = null;
            Unblur();
            Focus(viewed);
            Changed?.Invoke();
        }

        public bool Handle(NagiInput input)
        {
            if (!IsOpen) return false;
            var press = input.Kind == InputKind.Press;
            var acts = press || input.Kind == InputKind.Repeat;
            if (input.Action == NagiAction.QuickMenu)
            {
                if (press) Close();
                return false;
            }

            if (model.AchievementsOpen)
            {
                if (trophyTab.Handle(input.Action == NagiAction.SwitchScreen
                    ? new NagiInput(input.Button, NagiAction.SortFilter, input.Kind, input.Source) : input)) return true;
                if (press && input.Action == NagiAction.Back) CloseAchievements();
                return true;
            }

            if (model.ViewerOpen)
            {
                if (press && (input.Action == NagiAction.Back || input.Action == NagiAction.Confirm)) CloseViewer();
                else if (acts && (input.Action == NagiAction.MoveLeft || input.Action == NagiAction.MoveRight))
                {
                    var next = viewed + (input.Action == NagiAction.MoveRight ? 1 : -1);
                    if (next >= 0 && next < model.Media.Count && !model.Media[next].IsVideo) Show(next);
                }

                return true;
            }

            switch (input.Action)
            {
                case NagiAction.Back:
                case NagiAction.GameMenu:
                    if (press) Close();
                    break;
                case NagiAction.MoveLeft:
                    if (acts) Left();
                    break;
                case NagiAction.MoveRight:
                    if (acts) Right();
                    break;
                case NagiAction.MoveDown:
                    if (acts) Down();
                    break;
                case NagiAction.MoveUp:
                    if (acts) Up();
                    break;
                case NagiAction.Confirm:
                    if (press) Activate();
                    break;
            }

            return true;
        }
    }
}
