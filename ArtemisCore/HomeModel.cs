using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            Notify(name);
        }

        protected void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public enum ArtKind { Background, Cover, None }

    public sealed class LibraryFact
    {
        public LibraryFact(string label, string value)
        {
            Label = label;
            Value = value;
        }

        public string Label { get; }

        public string Value { get; }

        public string Caps => Label.ToUpper(System.Globalization.CultureInfo.CurrentUICulture);
    }

    public sealed class HomeGame : Observable
    {
        private ImageSource cover;
        private ImageSource square;
        private ImageSource logo;
        private string meta;
        private string ageRating;
        private TrophyCount trophies;
        private string mainAction;
        private string trailerPath;
        private HltbShown hltb;
        private PlayingNowShown playingNow;

        public HomeGame(Game game, Func<string, Geometry> icon)
        {
            Game = game;
            Name = game.Name;
            IsInstalled = game.IsInstalled;
            var badge = PlatformBadge.KeyFor(game.Platforms, game.Source?.Name, out var badgeName);
            Badge = badge == null ? null : icon(badge);
            BadgeName = badgeName;
            BadgeIsOutline = badge == PlatformBadge.PcIcon;
        }

        public Game Game { get; }

        public string Name { get; }

        public bool IsInstalled { get; }

        public Geometry Badge { get; }

        public string BadgeName { get; }

        // Store and console logos are filled shapes; the PC icon is a Lucide outline.
        public bool BadgeIsOutline { get; }

        public ImageSource Cover
        {
            get => cover;
            set
            {
                if (ReferenceEquals(cover, value)) return;
                Set(ref cover, value);
                var color = CoverAccent.Of(value);
                if (color == null) return;
                accentColor = color.Value;
                var brush = new SolidColorBrush(color.Value);
                brush.Freeze();
                accent = brush;
                Notify(nameof(Accent));
                Notify(nameof(AccentColor));
            }
        }

        // The cover's color, for its glow and the title; white until the cover says otherwise.
        private Brush accent = Brushes.White;
        private Color accentColor = Colors.White;
        public Brush Accent => accent;
        public Color AccentColor => accentColor;

        private TitleParts title;
        public TitleParts Title => title ?? (title = TitleParts.Of(Name));

        public string PlaytimeCaps => Caps(PlaytimeLabel);
        public string LastPlayedCaps => Caps(LastPlayedLabel);
        public string PlayersCaps => Caps(PlayersLabel);
        public string PlatformCaps => Caps(PlatformLabel);
        private static string Caps(string text) => text.ToUpper(System.Globalization.CultureInfo.CurrentUICulture);

        // Square tiles' art; without it the tile shows the top of the cover.
        public ImageSource Square
        {
            get => square;
            set => Set(ref square, value);
        }

        // Extra Metadata Loader's logo, decoded the first time the game's title shows.
        public string LogoPath { get; set; }

        public static string LogoPathFor(IPlayniteAPI api, Game game) =>
            Path.Combine(api.Paths.ConfigurationPath, "ExtraMetadata", "games", game.Id.ToString(), "Logo.png");

        private bool logoTried;
        private Size logoSize;
        private Size bandLogoSize;

        // Read on the UI thread once the selection settles, so the logo is there when the text enters.
        public void LoadLogo()
        {
            if (logoTried) return;
            logoTried = true;
            Logo = ArtLoader.DecodeLogo(LogoPath);
        }

        public double LogoWidth => logoSize.Width;
        public double LogoHeight => logoSize.Height;
        public double BandLogoWidth => bandLogoSize.Width;
        public double BandLogoHeight => bandLogoSize.Height;

        public ImageSource Logo
        {
            get => logo;
            set
            {
                if (ReferenceEquals(logo, value)) return;
                logoSize = value == null ? new Size() : LogoShape.Fit(value.Width, value.Height, LogoBox.Home);
                bandLogoSize = value == null ? new Size() : LogoShape.Fit(value.Width, value.Height, LogoBox.Band);
                Set(ref logo, value);
                Notify(nameof(LogoWidth));
                Notify(nameof(LogoHeight));
                Notify(nameof(BandLogoWidth));
                Notify(nameof(BandLogoHeight));
                Notify(nameof(HasLogo));
            }
        }

        public bool HasLogo => logo != null;

        private static bool Spanish => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public string PlatformText => string.IsNullOrWhiteSpace(BadgeName) ? "PC" : BadgeName.ToUpperInvariant();

        // The first two genres and the developer, after the platform.
        public string FactsRest
        {
            get
            {
                var parts = new List<string>();
                if (Game.Genres != null) parts.AddRange(Game.Genres.Take(2).Select(g => g.Name));
                if (Game.Developers != null) parts.AddRange(Game.Developers.Take(1).Select(d => d.Name));
                parts = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
                return parts.Count == 0 ? "" : "  \u2022  " + string.Join("  \u2022  ", parts);
            }
        }

        // First two genres and the score (Playnite's critic score, else the community's), as " \u2022 " entries after the platform.
        public string GenresText
        {
            get
            {
                var names = Game.Genres == null ? new List<string>() : Game.Genres.Take(2).Select(g => g.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
                return names.Count == 0 ? "" : "  \u2022  " + string.Join("  \u2022  ", names);
            }
        }

        public string RatingText
        {
            get
            {
                var score = Game.CriticScore ?? Game.CommunityScore ?? Game.UserScore;
                return score > 0 ? "  \u2022  \u2605 " + score : "";
            }
        }

        public bool HasLastPlayed => Game.LastActivity != null;

        public string LastPlayedLabel => Spanish ? "\u00daltima sesi\u00f3n" : "Last played";

        public string LastPlayedText => Game.LastActivity == null ? "" : MetaText.Ago(Local(Game.LastActivity).Value, DateTime.Now);

        // The Library band's single row of facts, in the order the theme shows them (the platform comes before and the players online after).
        public IList<LibraryFact> LibraryFacts => LibraryAbout.Concat(LibraryStats).ToList();

        // What the game is.
        public IList<LibraryFact> LibraryAbout
        {
            get
            {
                var facts = new List<LibraryFact>();
                Fact(facts, Spanish ? "Lanzamiento" : "Released", ReleasedText());
                var developer = Game.Developers == null ? null : Game.Developers.Select(d => d.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                Fact(facts, Spanish ? "Desarrollador" : "Developer", developer == null ? null : developer.Trim());
                var genres = Game.Genres == null ? new List<string>() : Game.Genres.Take(2).Select(g => g.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
                Fact(facts, Spanish ? "G\u00e9neros" : "Genres", genres.Count == 0 ? null : string.Join(" / ", genres));
                return facts;
            }
        }

        // How it has been played.
        public IList<LibraryFact> LibraryStats
        {
            get
            {
                var facts = new List<LibraryFact>();
                var seconds = Game.Playtime;
                Fact(facts, Spanish ? "Tiempo jugado" : "Time played", (seconds / 3600) + "H " + (seconds % 3600 / 60) + "M");
                if (HasAchievements) Fact(facts, Spanish ? "Trofeos" : "Trophies", trophies.Text + " (" + trophies.Percent + "%)");
                if (Game.LastActivity != null)
                {
                    var then = Local(Game.LastActivity).Value;
                    Fact(facts, Spanish ? "\u00daltima partida" : "Last played", Spanish ? SpanishAgo(then, DateTime.Now) : MetaText.Ago(then, DateTime.Now));
                }

                return facts;
            }
        }

        private static void Fact(List<LibraryFact> facts, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) facts.Add(new LibraryFact(label, value));
        }

        private string ReleasedText()
        {
            var date = Game.ReleaseDate;
            if (!(date is ReleaseDate known) || known.Year <= 0) return null;
            var culture = System.Globalization.CultureInfo.CurrentUICulture;
            if (known.Month is int month && month >= 1 && month <= 12)
            {
                if (known.Day is int day && day >= 1 && day <= DateTime.DaysInMonth(known.Year, month))
                    return new DateTime(known.Year, month, day).ToString("dd MMM yyyy", culture).Replace(".", "").ToUpper(culture);
                return new DateTime(known.Year, month, 1).ToString("MMM yyyy", culture).Replace(".", "").ToUpper(culture);
            }

            return known.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string SpanishAgo(DateTime then, DateTime now)
        {
            var elapsed = now - then;
            if (elapsed < TimeSpan.FromMinutes(1)) return "Ahora";
            if (elapsed < TimeSpan.FromHours(1)) return "Hace " + (int)elapsed.TotalMinutes + " min";
            var days = (now.Date - then.Date).Days;
            if (days <= 0) return "Hace " + (int)elapsed.TotalHours + " h";
            if (days == 1) return "Ayer";
            return "Hace " + days.ToString("N0", System.Globalization.CultureInfo.CurrentUICulture) + " d\u00edas";
        }

        // Home's line under the logo.
        public string MetaGenres => Game.Genres == null ? "" : string.Join(" \u00b7 ", Game.Genres.Take(2).Select(g => g.Name));
        public string MetaDeveloper => Game.Developers?.Select(d => d.Name).FirstOrDefault() ?? "";
        public string MetaScore => Game.CriticScore > 0 ? "\u2605 " + Game.CriticScore + " Metacritic" : "";
        public string ScoreBadge => (Game.CriticScore ?? Game.CommunityScore) > 0 ? "\u2605 " + (Game.CriticScore ?? Game.CommunityScore) : "";

        public string MetaInstall
        {
            get
            {
                if (!Game.IsInstalled) return Spanish ? "No instalado" : "Not installed";
                var size = InstallText.Size(Game.InstallSize);
                return (Spanish ? "Instalado" : "Installed") + (size == null ? "" : " \u00b7 " + size);
            }
        }

        private string metaReviews;

        // Steam's share of positive reviews once it arrives; else Playnite's community score.
        public string MetaReviews => metaReviews ?? ReviewText(Game.CommunityScore ?? 0);

        private static string ReviewText(int percent) => percent > 0 ? percent + "% " + (Spanish ? "Rese\u00f1as" : "Reviews") : "";

        internal void ShowReviews(int percent)
        {
            if (percent > 0) Set(ref metaReviews, ReviewText(percent), nameof(MetaReviews));
        }

        // The selected cover of Home's row.
        private bool isFront;

        public bool IsFront { get => isFront; internal set => Set(ref isFront, value); }

        public string PlatformLabel => Spanish ? "Plataforma" : "Platform";

        public string PlayersLabel => Spanish ? "Jugadores en l\u00ednea" : "Players online";

        // Selene's button: Jugar, or Reanudar once the game has time played; Install stays for a game that is not installed.
        public string PlayLabel
        {
            get
            {
                if (Game.IsRunning || Game.IsLaunching) return Spanish ? "Reanudar" : "Resume";
                if (!Game.IsInstalled) return Spanish ? "Instalar" : MainAction;
                var played = Game.Playtime > 0;
                return Spanish ? (played ? "Reanudar" : "Jugar") : (played ? "Resume" : "Play");
            }
        }

        public string PlaytimeLabel => Spanish ? "Tiempo de juego" : "Playtime";

        public string TrophiesLabel => Spanish ? "Trofeos" : "Trophies";

        public string PlaytimeText
        {
            get
            {
                var seconds = Game.Playtime;
                var hours = seconds / 3600;
                var minutes = seconds % 3600 / 60;
                return hours > 0 ? hours + " h " + minutes + " min" : minutes + " min";
            }
        }

        // Read in the background after the shelf loads; null while unread or when Playnite Achievements has nothing.
        public TrophyCount Trophies
        {
            get => trophies;
            set
            {
                Set(ref trophies, value);
                Notify(nameof(HasAchievements));
                Notify(nameof(LibraryFacts));
                Notify(nameof(LibraryStats));
            }
        }

        public bool HasAchievements => trophies?.Total > 0;

        private FriendsGlance friendsGlance;
        private IList<FriendRow> friendRows;
        private string friendsTitle;

        // Null when no friend plays the game (friends).
        public FriendsGlance FriendsGlance
        {
            get => friendsGlance;
            set
            {
                WantsFriends = true;
                Set(ref friendsGlance, value);
            }
        }

        // Shown once: friends follow it from then on.
        public bool WantsFriends { get; private set; }

        public IList<FriendRow> FriendRows
        {
            get => friendRows;
            set
            {
                WantsFriends = true;
                Set(ref friendRows, value);
                Notify(nameof(HasFriendRows));
            }
        }

        public bool HasFriendRows => friendRows != null && friendRows.Count > 0;

        public string FriendsTitle
        {
            get => friendsTitle;
            set => Set(ref friendsTitle, value);
        }

        // Null when the game has no Steam app id: no space for it; otherwise the count, once it arrives (live-player-count).
        public PlayingNowShown PlayingNow
        {
            get => playingNow;
            set => Set(ref playingNow, value);
        }

        // HowLongToBeat's times, read in the background after the shelf loads; what shows of them follows the setting.
        public BeatTimes Beat { get; set; }

        public HltbShown Hltb
        {
            get => hltb;
            private set
            {
                Set(ref hltb, value);
                Notify(nameof(History));
                Notify(nameof(HistoryWithAgeRating));
            }
        }

        public void ShowTimes(HltbTimes mode) => Hltb = HltbText.For(Beat, mode, Game.Playtime);

        // Worked out each time the title shows, so "2 h ago" stays true.
        public string Meta
        {
            get => meta;
            private set
            {
                Set(ref meta, value);
                Notify(nameof(LibraryFacts));
                Notify(nameof(LibraryStats));
                Notify(nameof(History));
                Notify(nameof(HistoryWithAgeRating));
                Notify(nameof(MetaWithAgeRating));
            }
        }

        public string History => MetaText.Home(Meta, Hltb);

        public string HistoryWithAgeRating => MetaText.Append(History, ageRating);

        public string MetaWithAgeRating => MetaText.Append(Meta, ageRating);

        internal void ApplyAgeRating(bool show, Func<Guid, string> ratingName)
        {
            var name = show ? Game.AgeRatingIds?.Select(ratingName).FirstOrDefault(label => !string.IsNullOrWhiteSpace(label)) : null;
            var text = name == null ? null : Words.Say("ArtemisCoreTextAgeRating0", name.Trim());
            if (ageRating == text) return;
            ageRating = text;
            Notify(nameof(HistoryWithAgeRating));
            Notify(nameof(MetaWithAgeRating));
        }

        public string MainAction
        {
            get => mainAction;
            private set
            {
                Set(ref mainAction, value);
                Notify(nameof(PlayLabel));
            }
        }

        // Extra Metadata Loader's trailer, looked up when the selection settles; null hides the Trailer button.
        public string TrailerPath
        {
            get => trailerPath;
            set
            {
                if (trailerPath == value) return;
                trailerPath = value;
                Notify(nameof(TrailerPath));
                Notify(nameof(TrailerVisibility));
            }
        }

        public Visibility TrailerVisibility => trailerPath == null ? Visibility.Collapsed : Visibility.Visible;

        public void RefreshMeta(DateTime now) =>
            Meta = MetaText.For(Game.Playtime, Local(Game.LastActivity), Local(Game.Added), now);

        public string MainActionKey => HomeActions.MainLabelKey(Game.IsRunning || Game.IsLaunching, Game.IsInstalled);

        public void RefreshAction() => MainAction = HomeActions.MainLabel(Game.IsRunning || Game.IsLaunching, Game.IsInstalled);

        private static DateTime? Local(DateTime? date) =>
            date?.Kind == DateTimeKind.Utc ? date.Value.ToLocalTime() : date;
    }

    // What Home's theme templates bind to: ArtemisHomeTemplate (info and shelf) and ArtemisHomeArtTemplate (the art).
    public sealed class HomeModel : Observable
    {
        private HomeGame selected;
        private HomeGame info;
        private string art;
        private bool artIsCover;
        private string emptyMessage;

        public ResettableCollection<HomeGame> Games { get; } = new ResettableCollection<HomeGame>();
        // The platform and category cards in view, after the fixed first card.
        public ResettableCollection<CollectionFilter> Filters { get; } = new ResettableCollection<CollectionFilter>();

        public HomeGame Selected
        {
            get => selected;
            set => Set(ref selected, value);
        }

        // The game whose title shows; it follows Selected a moment after the art so text never leads its picture.
        public HomeGame Info
        {
            get => info;
            set => Set(ref info, value);
        }

        // A file path: Playnite's FadeImage decodes and caches it.
        public string Art
        {
            get => art;
            set => Set(ref art, value);
        }

        private System.Windows.Media.ImageSource softArt;
        private System.Windows.Media.ImageSource softArtUnder;

        // The art blurred down to its colours, and the one before it, which shows while the new one fades in.
        public System.Windows.Media.ImageSource SoftArt
        {
            get => softArt;
            set
            {
                if (ReferenceEquals(softArt, value)) return;
                SoftArtUnder = value == null ? null : softArt;
                Set(ref softArt, value);
            }
        }

        public System.Windows.Media.ImageSource SoftArtUnder
        {
            get => softArtUnder;
            private set => Set(ref softArtUnder, value);
        }

        private double sharpArtOpacity;

        public double SharpArtOpacity
        {
            get => sharpArtOpacity;
            set => Set(ref sharpArtOpacity, value);
        }

        public bool ArtIsCover
        {
            get => artIsCover;
            set => Set(ref artIsCover, value);
        }

        private string counter;

        // "01 / 05" above the coverflow, with its two arrows.
        public string Counter { get => counter; set => Set(ref counter, value); }
        public ICommand Previous { get; set; }

        public string RandomTitle => "Random pick";
        public string RandomLine => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "\u00bfA qu\u00e9 juego?" : "What do I play?";
        public ICommand Next { get; set; }

        public ObservableCollection<ShelfTab> Tabs { get; } = new ObservableCollection<ShelfTab>();

        // Null while the shelf has games.
        public string EmptyMessage
        {
            get => emptyMessage;
            set => Set(ref emptyMessage, value);
        }
    }

    public sealed class ShelfTab : Observable
    {
        private bool isCurrent;

        public ShelfTab(string key, string label, string emptyMessage, Func<IEnumerable<Game>, List<Game>> games,
            Func<int> countGames, Action<ShelfTab> pick)
        {
            Key = key;
            Label = label;
            EmptyMessage = Words.Say(emptyMessage);
            Games = games;
            CountGames = countGames;
            Pick = new ActionCommand(() => pick(this));
        }

        public ICommand Pick { get; }

        public string Key { get; }
        public string Label { get; }
        public string EmptyMessage { get; }
        public Func<IEnumerable<Game>, List<Game>> Games { get; }
        public Func<int> CountGames { get; }
        public int? Count { get; set; }

        public Guid? RememberedGame { get; set; }
        public int RememberedIndex { get; set; }

        public bool IsCurrent
        {
            get => isCurrent;
            set => Set(ref isCurrent, value);
        }
    }

    public enum HomeAction { Details, GameMenu }

    public static class HomeActions
    {
        public static string MainLabel(bool running, bool installed) => Words.Say(MainLabelKey(running, installed));

        internal static string MainLabelKey(bool running, bool installed) => running ? "ArtemisCoreTextResume" : installed ? "ArtemisCoreTextPlay" : "ArtemisCoreTextInstall";

        public static HomeAction? ForShelfInput(ArtemisInput input)
        {
            if (input.Kind != InputKind.Press) return null;
            switch (input.Action)
            {
                case ArtemisAction.Confirm: return HomeAction.Details;
                case ArtemisAction.GameMenu: return HomeAction.Details;
                case ArtemisAction.Search: return HomeAction.GameMenu;
                default: return null;
            }
        }
    }

    public static class HomeShelves
    {
        public const int ShelfSize = 30;

        // Played games, most recent first; a library with nothing played yet shows what was added last.
        public static List<Game> JumpBackIn(IEnumerable<Game> games)
        {
            var visible = games.Where(g => !g.Hidden).ToList();
            var played = visible.Where(g => g.LastActivity != null).OrderByDescending(g => g.LastActivity).ToList();
            var shelf = played.Count > 0 ? played : visible.OrderByDescending(g => g.Added ?? DateTime.MinValue).ToList();
            return shelf.Take(ShelfSize).ToList();
        }

        public static bool IsInstalled(Game game) => !game.Hidden && game.IsInstalled;
        public static bool IsFavorite(Game game) => !game.Hidden && game.Favorite;
        public static bool IsUnplayed(Game game) => !game.Hidden && game.LastActivity == null && game.Playtime == 0;

        public static List<Game> Installed(IEnumerable<Game> games) => RecentFirst(games.Where(IsInstalled));

        public static List<Game> Favorites(IEnumerable<Game> games) => RecentFirst(games.Where(IsFavorite));

        public static List<Game> NeverPlayed(IEnumerable<Game> games) =>
            games.Where(IsUnplayed)
                .OrderByDescending(g => g.Added ?? DateTime.MinValue).ThenBy(SortName, NameOrder)
                .Take(ShelfSize).ToList();

        // A preset's games, already filtered by Playnite, in the preset's own order (by name when it has none).
        public static List<Game> Preset(IEnumerable<Game> matching, bool showsHidden, SortOrder? order, SortOrderDirection? direction)
        {
            var games = matching.Where(g => showsHidden || !g.Hidden);
            var key = SortKey(order);
            var descending = direction == SortOrderDirection.Descending;
            var sorted = key == null
                ? (descending ? games.OrderByDescending(SortName, NameOrder) : games.OrderBy(SortName, NameOrder))
                : (descending ? games.OrderByDescending(key, ValueOrder) : games.OrderBy(key, ValueOrder)).ThenBy(SortName, NameOrder);
            return sorted.Take(ShelfSize).ToList();
        }

        private static readonly StringComparer NameOrder = StringComparer.CurrentCultureIgnoreCase;
        private static readonly Comparer<IComparable> ValueOrder = Comparer<IComparable>.Default;

        private static string SortName(Game game) => string.IsNullOrEmpty(game.SortingName) ? game.Name ?? "" : game.SortingName;

        private static List<Game> RecentFirst(IEnumerable<Game> games) =>
            games.OrderByDescending(g => g.LastActivity ?? DateTime.MinValue).ThenBy(SortName, NameOrder).Take(ShelfSize).ToList();

        private static Func<Game, IComparable> SortKey(SortOrder? order)
        {
            switch (order)
            {
                case SortOrder.LastActivity:
                case SortOrder.RecentActivity: return g => g.LastActivity;
                case SortOrder.Added: return g => g.Added;
                case SortOrder.Modified: return g => g.Modified;
                case SortOrder.ReleaseDate: return g => g.ReleaseDate?.Date;
                case SortOrder.Playtime: return g => g.Playtime;
                case SortOrder.PlayCount: return g => g.PlayCount;
                case SortOrder.UserScore: return g => g.UserScore;
                case SortOrder.CriticScore: return g => g.CriticScore;
                case SortOrder.CommunityScore: return g => g.CommunityScore;
                case SortOrder.InstallSize: return g => g.InstallSize;
                default: return null;
            }
        }

        // The kept game where it now is; if it left the shelf, its old place, which is now its nearest neighbour.
        public static int IndexToKeep(IList<Guid> shelf, Guid? kept, int oldIndex)
        {
            if (shelf.Count == 0) return -1;
            var at = kept.HasValue ? shelf.IndexOf(kept.Value) : -1;
            return at >= 0 ? at : Math.Max(0, Math.Min(shelf.Count - 1, oldIndex));
        }

        public static ArtKind ArtFor(bool hasBackground, bool hasCover) =>
            hasBackground ? ArtKind.Background : hasCover ? ArtKind.Cover : ArtKind.None;
    }
}
