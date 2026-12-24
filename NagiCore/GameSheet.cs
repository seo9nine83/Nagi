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
using System.Windows.Media.Effects;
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

    public sealed class SheetBeatTime
    {
        public string Value { get; set; }
        public string Label { get; set; }
    }

    public sealed class SheetBeat
    {
        public string You { get; set; }
        public IList<SheetBeatTime> Times { get; set; }
        public double Fill { get; set; }
        public IList<BeatMark> Marks { get; set; }
        public string Next { get; set; }
    }

    public sealed class SheetTrophies
    {
        public string Header { get; set; }
        public string LastUnlock { get; set; }
        public string Percent { get; set; }
        public string Count { get; set; }
        public DoubleCollection RingDash { get; set; }
        public double Fraction { get; set; }
        public string Summary { get; set; }
        public string LastName { get; set; }
        public string LastDescription { get; set; }
        public string NextName { get; set; }
        public string NextRarity { get; set; }
        public string LastLabel { get; set; }
        public string NextLabel { get; set; }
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

        public string Header { get; set; }
        public string CloseText { get; set; }
        public string Name { get; set; }
        public string Line { get; set; }
        public string Score { get; set; }
        public string Synopsis { get; set; }
        public string SynopsisTitle { get; set; }
        public string Credits { get; set; }
        public string FeaturesTitle { get; set; }
        public string MediaTitle { get; set; }
        public string BeatTitle { get; set; }
        public IList<LibraryFact> Features { get; set; }
        public ObservableCollection<SheetMedia> Media { get; } = new ObservableCollection<SheetMedia>();
        public ICommand Close { get; set; }
        public ICommand CloseViewer { get; set; }
        public ICommand OpenTrophies { get; set; }

        public string Reviews { get => reviews; set => Set(ref reviews, value); }
        public ImageSource Cover { get => cover; set => Set(ref cover, value); }
        public ImageSource Viewed { get => viewed; set => Set(ref viewed, value); }
        public string ViewedCaption { get => viewedCaption; set => Set(ref viewedCaption, value); }
        public bool ViewerOpen { get => viewerOpen; set => Set(ref viewerOpen, value); }
        public bool TrophiesFocused { get => trophiesFocused; set => Set(ref trophiesFocused, value); }
        public SheetBeat Beat { get => beat; set { Set(ref beat, value); Layout(); } }
        public SheetTrophies Trophies { get => trophies; set { Set(ref trophies, value); Layout(); } }
        public bool Loaded { get => loaded; set { Set(ref loaded, value); Layout(); } }

        // Without trophies or times the sheet opens on the cover and the synopsis, and the pictures go last.
        public bool Plain => loaded && beat == null && trophies == null;
        public bool HasBeat => beat != null;
        public bool HasTrophies => trophies != null;
        // A missing card's place goes to the features.
        public bool FeaturesBeforeTrophies => loaded && beat == null && trophies != null && Features.Count > 0;
        public bool FeaturesAfterBeat => loaded && trophies == null && Features.Count > 0;
        public bool MediaOnTop => !Plain && Media.Count > 0;
        public bool MediaAtEnd => Plain && Media.Count > 0;

        public void Layout()
        {
            foreach (var name in new[] { nameof(Plain), nameof(HasBeat), nameof(HasTrophies), nameof(FeaturesBeforeTrophies),
                nameof(FeaturesAfterBeat), nameof(MediaOnTop), nameof(MediaAtEnd) })
                Notify(name);
        }
    }

    // "Ficha y progreso": the side sheet of one game, with its pictures, trailer and a minimal viewer.
    public sealed class GameSheet
    {
        public const string HostName = "NagiSheetHost";
        private const string PanelName = "NagiSheetPanel";
        private const string ScrollName = "NagiSheetScroll";
        private const string TrophiesName = "NagiSheetTrophies";
        private const int Columns = 3;
        private const int MostShots = 8;
        private const double RingUnits = 72 / 6.0 * Math.PI - Math.PI;

        private readonly IPlayniteAPI api;
        private readonly MotionPublisher motion;
        private readonly Func<NagiSettings> settings;
        private readonly GameScreenshotSources screenshots;
        private readonly StorePictures pictures;
        private readonly CapturePictures clips = new CapturePictures();
        private ContentControl host;
        private FrameworkElement behind;
        private SheetModel model;
        private Game game;
        private ScrollGlide glide;
        private int focus;
        private int viewed;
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
        public Action<Guid, Action> AchievementsRequested { get; set; }
        public event Action Changed;

        public bool IsOpen { get; private set; }
        public bool ViewerOpen => IsOpen && model.ViewerOpen;

        public bool Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            behind = VisualTree.Named<FrameworkElement>(window, HomeScreen.HostName);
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
            var developer = game.Developers?.Select(d => d.Name).FirstOrDefault();
            var publisher = game.Publishers?.Select(p => p.Name).FirstOrDefault();
            var score = game.CriticScore ?? game.CommunityScore;
            var genres = game.Genres == null ? "" : string.Join(" \u00b7 ", game.Genres.Take(2).Select(g => g.Name));
            var credits = new List<string>();
            if (publisher != null) credits.Add(T("Publisher: ", "Editor: ") + publisher);
            if (genres.Length > 0) credits.Add(T("Genre: ", "G\u00e9nero: ") + genres);
            var synopsis = PlainDescription.From(game.Description)?.Trim();
            model = new SheetModel
            {
                Header = T("DETAILS & PROGRESS", "FICHA Y PROGRESO"),
                CloseText = T("Close", "Cerrar"),
                Name = game.Name,
                Line = string.Join(" \u00b7 ", new[] { developer, info.PlatformText, InstallText.Size(game.InstallSize) }.Where(p => !string.IsNullOrWhiteSpace(p))),
                Score = score > 0 ? "\u2605 " + score : null,
                Synopsis = string.IsNullOrEmpty(synopsis) ? T("No description.", "Sin descripci\u00f3n.") : synopsis.Length > 620 ? synopsis.Substring(0, 620).TrimEnd() + "\u2026" : synopsis,
                SynopsisTitle = T("SYNOPSIS", "SINOPSIS Y FICHA T\u00c9CNICA"),
                Credits = string.Join("   ", credits),
                FeaturesTitle = T("FEATURES", "CARACTER\u00cdSTICAS"),
                MediaTitle = T("MEDIA", "SCREENSHOTS DEL JUEGO"),
                BeatTitle = "HOW LONG TO BEAT",
                Features = Features(game),
                Close = new ActionCommand(Close),
                CloseViewer = new ActionCommand(CloseViewer),
                OpenTrophies = new ActionCommand(Achievements)
            };

            IsOpen = true;
            focus = -1;
            host.Content = model;
            host.Visibility = Visibility.Visible;
            host.UpdateLayout();
            glide = null;
            if (behind != null && behind.IsVisible) behind.Effect = new BlurEffect { Radius = 22, RenderingBias = RenderingBias.Performance };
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

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ticket++;
            host.Visibility = Visibility.Collapsed;
            host.Content = null;
            model = null;
            if (behind != null) behind.Effect = null;
            var then = closed;
            closed = null;
            then?.Invoke();
            Changed?.Invoke();
        }

        private void SlideIn()
        {
            var panel = VisualTree.Named<FrameworkElement>(host, PanelName);
            if (panel == null || !motion.Profile.Slide) return;
            var slide = new TranslateTransform(panel.ActualWidth > 0 ? panel.ActualWidth : 560, 0);
            panel.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, motion.Paced(new DoubleAnimation(0, motion.Profile.Move) { EasingFunction = motion.MoveEase }));
        }

        internal static IList<LibraryFact> Features(Game game)
        {
            var facts = new List<LibraryFact>();
            void Add(string label, IEnumerable<string> values)
            {
                var text = values == null ? "" : string.Join(", ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Take(3));
                if (text.Length > 0 && facts.Count < 6) facts.Add(new LibraryFact(label, text));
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
            Add(T("Age rating", "CLASIFICACI\u00d3N"), game.AgeRatings?.Select(a => a.Name));
            Add(T("Series", "SERIE"), game.Series?.Select(s => s.Name));
            return facts;
        }

        private bool Current(int opened) => IsOpen && opened == ticket;

        private void OnUi(int opened, Action action) => host.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (Current(opened)) action();
        }));

        private void LoadCover()
        {
            var path = string.IsNullOrEmpty(game.CoverImage) ? null : api.Database.GetFullFilePath(game.CoverImage);
            var shown = model;
            if (path == null) return;
            var opened = ticket;
            Task.Run(() =>
            {
                var image = ArtLoader.Decode(path, 320);
                if (image != null) OnUi(opened, () => shown.Cover = image);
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
                var set = achievements?.For(id);
                var times = hltb?.Read(id);
                OnUi(opened, () =>
                {
                    model.Beat = Beat(times, mode, played, set != null && set.Total > 0 && set.Unlocked >= set.Total);
                    model.Trophies = Trophies(set);
                    model.Loaded = true;
                    // With cards the pictures come first and take the focus; without, the sheet reads down to them.
                    if (model.MediaOnTop) Focus(0, false);
                    else if (model.Media.Count == 0 && model.HasTrophies) Focus(0, false);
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
            double largest = parts.Max(p => p.Seconds);
            var ahead = parts.OrderBy(p => p.Seconds).FirstOrDefault(p => (ulong)p.Seconds > playedSeconds);
            var next = complete ? T("100% complete", "100 % completado")
                : ahead == null ? T("Past every time", "Superaste todos los tiempos")
                : "\u2248 " + HltbText.Number(ahead.Seconds - (long)playedSeconds) + " h " + T("to ", "para ") + ahead.Goal;
            var minutes = playedSeconds / 60;
            return new SheetBeat
            {
                You = T("You: ", "T\u00fa: ") + (minutes >= 60 ? minutes / 60 + " h " + minutes % 60 + " min" : minutes + " min"),
                Times = parts.Select(p => new SheetBeatTime { Value = HltbText.Number(p.Seconds) + " h", Label = p.Label }).ToList(),
                Fill = complete ? 1 : Math.Min(1.0, playedSeconds / largest),
                Marks = parts.Where(p => p.Seconds < largest).Select(p => new BeatMark(p.Seconds / largest)).ToList(),
                Next = next
            };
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
            return new SheetTrophies
            {
                Header = T("TROPHIES", "TROFEOS"),
                LastUnlock = TrophyText.LastUnlock(set.LastUnlock, DateTime.Now),
                Percent = set.Share + "%",
                Count = set.Unlocked + "/" + set.Total,
                RingDash = new DoubleCollection { RingUnits * fraction, 1000 },
                Fraction = fraction,
                Summary = string.Join(" \u00b7 ", summary),
                LastLabel = T("LATEST", "\u00daLTIMO LOGRO"),
                LastName = last?.Name ?? "\u2014",
                LastDescription = last?.Description,
                NextLabel = T("NEXT CHALLENGE", "PR\u00d3XIMO DESAF\u00cdO"),
                NextName = next?.Name ?? T("All done", "Todo completado"),
                NextRarity = next?.Rarity == null ? null : "(" + Math.Round(next.Rarity.Value, 1) + T("% of players)", "% de jugadores)")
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
            if (focus >= 0 && focus < model.Media.Count) Focus(focus, false);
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
                    if (focus < 0 && model.MediaOnTop) Focus(0, false);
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

        // The stops are the pictures, then the trophy card; -1 is none.
        private int Stops => model.Media.Count + (model.HasTrophies ? 1 : 0);

        private void Focus(int at, bool reveal = true)
        {
            focus = Math.Max(-1, Math.Min(Stops - 1, at));
            for (var i = 0; i < model.Media.Count; i++) model.Media[i].IsFocused = i == focus;
            model.TrophiesFocused = model.HasTrophies && focus == model.Media.Count;
            if (reveal) Reveal();
        }

        private void Reveal()
        {
            var scroller = VisualTree.Named<ScrollViewer>(host, ScrollName);
            if (scroller == null || !(scroller.Content is Visual content) || focus < 0) return;
            FrameworkElement target = null;
            if (model.TrophiesFocused) target = VisualTree.Named<FrameworkElement>(host, TrophiesName);
            else
            {
                var list = VisualTree.Named<ItemsControl>(host, model.MediaOnTop ? "NagiSheetMediaTop" : "NagiSheetMediaEnd");
                target = list?.ItemContainerGenerator.ContainerFromIndex(focus) as FrameworkElement;
            }

            if (target == null) return;
            host.UpdateLayout();
            var y = target.TransformToAncestor(content).Transform(new Point()).Y;
            glide = glide ?? new ScrollGlide(scroller, motion);
            if (y - 48 < scroller.VerticalOffset) glide.GlideTo(y - 160);
            else if (y + target.ActualHeight + 32 > scroller.VerticalOffset + scroller.ViewportHeight)
                glide.GlideTo(y + target.ActualHeight + 32 - scroller.ViewportHeight);
        }

        private bool ScrollBy(int direction, bool repeating)
        {
            var scroller = VisualTree.Named<ScrollViewer>(host, ScrollName);
            if (scroller == null) return false;
            var room = direction > 0 ? scroller.ScrollableHeight - scroller.VerticalOffset : scroller.VerticalOffset;
            if (room < 1) return false;
            glide = glide ?? new ScrollGlide(scroller, motion);
            glide.Step(direction, repeating);
            return true;
        }

        private void Down(bool repeating)
        {
            var count = model.Media.Count;
            if (focus >= 0 && focus < count)
            {
                if (focus / Columns < (count - 1) / Columns) Focus(Math.Min(count - 1, focus + Columns));
                else if (model.HasTrophies && model.MediaOnTop) Focus(count);
                else ScrollBy(1, repeating);
            }
            else if (!ScrollBy(1, repeating) && focus < 0 && Stops > 0) Focus(0);
        }

        private void Up(bool repeating)
        {
            var count = model.Media.Count;
            if (focus >= 0 && focus == count && model.HasTrophies && count > 0) Focus((count - 1) / Columns * Columns);
            else if (focus >= Columns && focus < count) Focus(focus - Columns);
            else if (!ScrollBy(-1, repeating) && model.MediaAtEnd) Focus(-1);
        }

        private void Activate()
        {
            if (focus < 0) return;
            if (focus >= model.Media.Count)
            {
                Achievements();
                return;
            }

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

        private void Achievements()
        {
            var id = game.Id;
            var then = closed;
            closed = null;
            Close();
            if (AchievementsRequested == null) then?.Invoke();
            // Leaving the achievements brings the sheet back.
            else AchievementsRequested(id, () => Open(id, then));
        }

        private void Show(int at)
        {
            var item = model.Media[at];
            var shots = model.Media.Where(m => !m.IsVideo).ToList();
            viewed = at;
            var opened = ticket;
            model.Viewed = item.Picture;
            model.ViewedCaption = game.Name + "  \u00b7  " + (shots.IndexOf(item) + 1) + " / " + shots.Count;
            model.ViewerOpen = true;
            pictures.Decode(item.Url, StorePage.ViewerDecodeWidth).ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    OnUi(opened, () => { if (model.ViewerOpen && viewed == at) model.Viewed = t.Result; });
            });
            Changed?.Invoke();
        }

        private void CloseViewer()
        {
            if (model == null || !model.ViewerOpen) return;
            model.ViewerOpen = false;
            model.Viewed = null;
            Focus(viewed);
            Changed?.Invoke();
        }

        public bool Handle(NagiInput input)
        {
            if (!IsOpen) return false;
            var press = input.Kind == InputKind.Press;
            var acts = press || input.Kind == InputKind.Repeat;
            var repeating = input.Kind == InputKind.Repeat;
            if (input.Action == NagiAction.QuickMenu)
            {
                if (press) Close();
                return false;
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
                    if (acts && focus > 0 && focus < model.Media.Count) Focus(focus - 1);
                    break;
                case NagiAction.MoveRight:
                    if (acts && focus >= 0 && focus < model.Media.Count - 1) Focus(focus + 1);
                    break;
                case NagiAction.MoveDown:
                    if (acts) Down(repeating);
                    break;
                case NagiAction.MoveUp:
                    if (acts) Up(repeating);
                    break;
                case NagiAction.Confirm:
                    if (press) Activate();
                    break;
            }

            return true;
        }
    }
}
