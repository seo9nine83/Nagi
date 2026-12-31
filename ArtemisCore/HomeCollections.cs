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
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    // One filter of the library as a card: a platform, a source, a series or a category.
    public sealed class CollectionFilter
    {
        public string Name { get; internal set; }
        public string Kind { get; internal set; }
        public string Line { get; internal set; }
        public ImageSource Icon { get; internal set; }
        public Brush IconFill { get; internal set; }
        public Brush IconEdge { get; internal set; }
        // A picture fills the box; a line icon sits inside it.
        internal bool IsArt { get; set; }
        internal bool HasOwnArt { get; set; }
        public double IconBoxSize => IsArt ? 72 : 62;
        public double IconSize => IsArt ? 70 : 34;
        public double ChipIconSize => IsArt ? 38 : 26;
        internal List<Guid> Games { get; set; }
        internal string Key { get; set; }
    }

    public sealed class CollectionTile : Observable
    {
        private bool isFocused;
        private bool platinum;
        private ImageSource cover;

        public Guid GameId { get; internal set; }
        public string Name { get; internal set; }
        public string Meta { get; internal set; }
        public bool Installed { get; internal set; }
        internal string CoverPath { get; set; }
        public TitleParts Title => TitleParts.Of(Name, false);
        public string TitleTail => SheetModel.Tail(Name, Title);
        public Brush Accent { get; private set; } = Brushes.White;
        public ImageSource Cover
        {
            get => cover;
            set
            {
                if (ReferenceEquals(cover, value)) return;
                Set(ref cover, value);
                var color = CoverAccent.Of(value);
                if (color == null) return;
                var brush = new SolidColorBrush(color.Value);
                brush.Freeze();
                Accent = brush;
                Notify(nameof(Accent));
            }
        }
        public bool Platinum { get => platinum; set => Set(ref platinum, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }
    }

    public sealed class CollectionModel : Observable
    {
        private IReadOnlyList<CollectionTile> shown = new CollectionTile[0];
        private CollectionTile focused;

        public string Kicker { get; internal set; }
        public string Name { get; internal set; }
        public string CloseText { get; internal set; }
        public string SheetText { get; internal set; }
        public string PlayText { get; internal set; }
        // Tall enough for one row of covers, or two when the games need it.
        public double ListHeight { get; internal set; }
        public IReadOnlyList<CollectionTile> Shown { get => shown; internal set => Set(ref shown, value); }
        public CollectionTile Focused { get => focused; internal set => Set(ref focused, value); }
        public ICommand Close { get; internal set; }
        public ICommand Sheet { get; internal set; }
        public ICommand Play { get; internal set; }
    }

    // The library's platforms and categories as Home's cards, and the pop-up one of them opens.
    public sealed class HomeCollections
    {
        public const string HostName = "ArtemisCollectionHost";
        private const int Columns = 6;
        private const int Rows = 2;
        private const double RowHeight = 305;
        private const int CoverDecodeWidth = 320;

        private readonly IPlayniteAPI api;
        private readonly Dictionary<string, ImageSource> pictures = new Dictionary<string, ImageSource>();
        private ContentControl host;
        private CollectionIcons icons;
        private CollectionModel model;
        private List<CollectionTile> tiles = new List<CollectionTile>();
        private int at;
        private int top;

        public HomeCollections(IPlayniteAPI api)
        {
            this.api = api;
        }

        public Action<Guid> SheetRequested { get; set; }
        public Action<Guid> PlayRequested { get; set; }
        public Func<Guid, bool> IsPlatinum { get; set; }
        public event Action Closed;
        public bool IsOpen => model != null;

        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
        private static string T(string english, string spanish) => Spanish ? spanish : english;

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null) return;
            host.MouseWheel += (s, e) =>
            {
                if (!IsOpen) return;
                Move(e.Delta > 0 ? -Columns : Columns);
                e.Handled = true;
            };
        }

        // The library's filters of the kinds asked for, each kind by name; hidden games count for none.
        public List<CollectionFilter> Filters(params string[] kinds)
        {
            var games = api.Database.Games.Where(g => !g.Hidden).ToList();
            var filters = new List<CollectionFilter>();
            foreach (var kind in kinds)
                switch (kind)
                {
                    case "platform":
                        filters.AddRange(Group(games, kind, T("Platform", "Plataforma"), g => g.PlatformIds, id => api.Database.Platforms.Get(id)?.Name));
                        break;
                    case "source":
                        filters.AddRange(Group(games, kind, T("Platform", "Plataforma"),
                            g => g.SourceId == Guid.Empty ? null : new List<Guid> { g.SourceId }, id => api.Database.Sources.Get(id)?.Name));
                        break;
                    case "series":
                        filters.AddRange(Group(games, kind, T("Series", "Serie"), g => g.SeriesIds, id => api.Database.Series.Get(id)?.Name));
                        break;
                    case "category":
                        filters.AddRange(Group(games, kind, T("Genre", "G\u00e9nero"), g => g.CategoryIds, id => api.Database.Categories.Get(id)?.Name));
                        break;
                }

            if (icons == null) icons = new CollectionIcons(Path.Combine(api.Paths.ConfigurationPath, "Themes", "Fullscreen",
                ArtemisActivation.ThemeId, "Images", "CollectionIcons"),
                api.Paths.ExtensionsDataPath is string data ? Path.Combine(data, ArtemisCorePlugin.PluginId.ToString(), "CollectionIcons") : null);
            foreach (var filter in filters)
            {
                var icon = icons.Find(filter.Name);
                if (icon == null) continue;
                filter.Icon = icon.Image;
                filter.IconFill = icon.Fill;
                filter.IconEdge = icon.Edge;
                filter.IsArt = icon.IsArt;
                // The general "collections" picture does not count as a series' or category's own.
                filter.HasOwnArt = icon.IsArt && icon.Key != "collections";
            }

            return filters;
        }

        private static IEnumerable<CollectionFilter> Group(List<Game> games, string key, string kind, Func<Game, List<Guid>> ids, Func<Guid, string> name) =>
            games.SelectMany(g => (ids(g) ?? new List<Guid>()).Select(id => new { Id = id, Game = g.Id }))
                .GroupBy(x => x.Id)
                .Select(x => new CollectionFilter
                {
                    Key = key + x.Key,
                    Name = name(x.Key),
                    Kind = kind,
                    Line = Count(x.Count()),
                    Games = x.Select(v => v.Game).ToList()
                })
                .Where(f => !string.IsNullOrWhiteSpace(f.Name))
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);

        internal static string Count(int games) => games + " " + (games == 1 ? T("game", "juego") : T("games", "juegos"));

        // The covers of a filter's first games by name, for its card's fan.
        public List<string> CoverPaths(CollectionFilter filter, int count) =>
            filter.Games.Select(id => api.Database.Games.Get(id)).Where(g => g != null && !string.IsNullOrEmpty(g.CoverImage))
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Take(count)
                .Select(g => api.Database.GetFullFilePath(g.CoverImage)).ToList();

        public List<string> BackgroundPaths(CollectionFilter filter) =>
            filter.Games.Select(id => api.Database.Games.Get(id)).Where(g => g != null && !string.IsNullOrEmpty(g.BackgroundImage))
                .Select(g => api.Database.GetFullFilePath(g.BackgroundImage)).ToList();

        public void Open(CollectionFilter filter)
        {
            if (host == null || filter == null) return;
            var games = filter.Games.Select(id => api.Database.Games.Get(id)).Where(g => g != null)
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (games.Count == 0) return;

            tiles = games.Select((game, index) => new CollectionTile
            {
                GameId = game.Id,
                Name = game.Name,
                Meta = Meta(game),
                Installed = game.IsInstalled,
                CoverPath = string.IsNullOrEmpty(game.CoverImage) ? null : api.Database.GetFullFilePath(game.CoverImage),
                Pick = new ActionCommand(() => Click(index))
            }).ToList();
            foreach (var tile in tiles)
                if (tile.CoverPath != null && pictures.TryGetValue(tile.CoverPath, out var known)) tile.Cover = known;

            model = new CollectionModel
            {
                ListHeight = RowHeight * Math.Min(Rows, (games.Count + Columns - 1) / Columns),
                Kicker = (filter.Kind + " \u2022 " + games.Count + " " + (games.Count == 1 ? T("title", "t\u00edtulo") : T("titles", "t\u00edtulos")))
                    .ToUpper(CultureInfo.CurrentCulture),
                Name = filter.Name.ToUpper(CultureInfo.CurrentCulture),
                CloseText = T("Close", "Cerrar"),
                SheetText = T("Details & progress", "Ficha y progreso"),
                PlayText = T("PLAY", "JUGAR"),
                Close = new ActionCommand(Close),
                Sheet = new ActionCommand(OpenSheet),
                Play = new ActionCommand(Play)
            };
            at = 0;
            top = 0;
            Show();
            host.Content = model;
            host.Visibility = Visibility.Visible;
            LoadPlatinums(tiles);
        }

        public void Close()
        {
            if (model == null) return;
            model = null;
            tiles = new List<CollectionTile>();
            if (host != null)
            {
                host.Visibility = Visibility.Collapsed;
                host.Content = null;
            }

            Closed?.Invoke();
        }

        public bool Handle(ArtemisInput input)
        {
            if (input.Action == ArtemisAction.QuickMenu) return false;
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            switch (input.Action)
            {
                case ArtemisAction.MoveLeft:
                    if (at % Columns > 0) Move(-1);
                    break;
                case ArtemisAction.MoveRight:
                    if (at % Columns < Columns - 1) Move(1);
                    break;
                case ArtemisAction.MoveUp:
                    if (at >= Columns) Move(-Columns);
                    break;
                case ArtemisAction.MoveDown:
                    if (at / Columns < (tiles.Count - 1) / Columns) Move(Columns);
                    break;
                case ArtemisAction.Confirm:
                    if (press) OpenSheet();
                    break;
                case ArtemisAction.GameMenu:
                    if (press) Play();
                    break;
                case ArtemisAction.Back:
                    if (press) Close();
                    break;
            }

            return true;
        }

        private void Click(int index)
        {
            if (index == at) OpenSheet();
            else
            {
                at = index;
                Show();
            }
        }

        private void Move(int by)
        {
            var next = Math.Max(0, Math.Min(tiles.Count - 1, at + by));
            if (next == at) return;
            at = next;
            Show();
        }

        private void OpenSheet()
        {
            if (at < tiles.Count) SheetRequested?.Invoke(tiles[at].GameId);
        }

        private void Play()
        {
            if (at >= tiles.Count) return;
            var id = tiles[at].GameId;
            Close();
            PlayRequested?.Invoke(id);
        }

        // Two whole rows show; they move by rows to keep the focused cover inside.
        private void Show()
        {
            var line = at / Columns;
            if (line < top) top = line;
            else if (line > top + Rows - 1) top = line - Rows + 1;
            for (var i = 0; i < tiles.Count; i++) tiles[i].IsFocused = i == at;
            model.Shown = tiles.Skip(top * Columns).Take(Rows * Columns).ToList();
            model.Focused = tiles[at];
            LoadCovers(model.Shown);
        }

        private static string Meta(Game game)
        {
            var parts = new List<string>();
            var source = game.Source?.Name;
            if (!string.IsNullOrWhiteSpace(source)) parts.Add(source.ToUpper(CultureInfo.CurrentCulture));
            var genres = game.Genres?.Take(2).Select(g => g.Name).ToList();
            if (genres != null && genres.Count > 0) parts.Add(string.Join(" \u00b7 ", genres));
            var minutes = game.Playtime / 60;
            parts.Add(minutes == 0 ? T("Not played yet", "Sin jugar")
                : (minutes >= 60 ? minutes / 60 + " h " : "") + minutes % 60 + T(" min played", " min jugados"));
            return string.Join(" \u2022 ", parts);
        }

        private void LoadCovers(IReadOnlyList<CollectionTile> wanted)
        {
            var missing = wanted.Where(t => t.Cover == null && t.CoverPath != null).ToList();
            if (missing.Count == 0) return;
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                foreach (var tile in missing)
                {
                    var picture = ArtLoader.Decode(tile.CoverPath, CoverDecodeWidth);
                    if (picture == null) continue;
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        pictures[tile.CoverPath] = picture;
                        tile.Cover = picture;
                    }));
                }
            }).ContinueWith(t => ArtemisLog.Error("Home: collection covers failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private void LoadPlatinums(List<CollectionTile> wanted)
        {
            var reader = IsPlatinum;
            if (reader == null) return;
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                foreach (var tile in wanted)
                    if (reader(tile.GameId)) dispatcher.BeginInvoke(new Action(() => tile.Platinum = true));
            }).ContinueWith(t => ArtemisLog.Error("Home: collection trophies failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
