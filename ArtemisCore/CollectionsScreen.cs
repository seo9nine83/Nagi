using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    public sealed class CollectionsTab : Observable
    {
        private bool isCurrent;
        private bool isFocused;

        internal string Key { get; set; }
        public string Label { get; internal set; }
        public bool IsCurrent { get => isCurrent; set => Set(ref isCurrent, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }
    }

    public sealed class CollectionCard : Observable
    {
        private bool isFocused;
        private ImageSource first;
        private ImageSource second;
        private ImageSource third;

        // Series and genres fan out their first covers unless they have a picture; platforms and sources keep their icon.
        internal bool Fans => !Filter.HasOwnArt &&
            (Filter.Key.StartsWith("series", StringComparison.Ordinal) || Filter.Key.StartsWith("category", StringComparison.Ordinal));
        internal bool CoversAsked { get; set; }
        public ImageSource First { get => first; internal set { Set(ref first, value); Notify(nameof(FanVisibility)); Notify(nameof(IconVisibility)); } }
        public ImageSource Second { get => second; internal set { Set(ref second, value); Notify(nameof(SecondVisibility)); } }
        public ImageSource Third { get => third; internal set { Set(ref third, value); Notify(nameof(ThirdVisibility)); } }
        public Visibility FanVisibility => first != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IconVisibility => first == null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility SecondVisibility => second != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ThirdVisibility => third != null ? Visibility.Visible : Visibility.Collapsed;

        public CollectionFilter Filter { get; internal set; }
        public string Count => Filter.Line.ToUpper(CultureInfo.CurrentCulture);
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }
    }

    public sealed class CollectionsModel : Observable
    {
        private IReadOnlyList<CollectionsTab> tabs = new CollectionsTab[0];
        private IReadOnlyList<CollectionCard> shown = new CollectionCard[0];

        private ImageSource art;
        private ImageSource artUnder;
        private string kicker;
        private string total;
        private string name;
        private string counter;

        // A picture of one of the focused collection's games, and the one it fades in over.
        public ImageSource Art { get => art; internal set => Set(ref art, value); }
        public ImageSource ArtUnder { get => artUnder; internal set => Set(ref artUnder, value); }
        public string Kicker { get => kicker; internal set => Set(ref kicker, value); }
        public string Total { get => total; internal set => Set(ref total, value); }
        public string Name { get => name; internal set => Set(ref name, value); }
        public string Counter { get => counter; internal set => Set(ref counter, value); }
        public ICommand Previous { get; internal set; }
        public ICommand Next { get; internal set; }
        public IReadOnlyList<CollectionsTab> Tabs { get => tabs; internal set => Set(ref tabs, value); }
        public IReadOnlyList<CollectionCard> Shown { get => shown; internal set => Set(ref shown, value); }
    }

    // The Collections section: the library's filters as cards, each opening Home's pop-up of covers.
    public sealed class CollectionsScreen
    {
        public const string HostName = "ArtemisCollectionsHost";
        private const string FocusName = "ArtemisCollectionsFocus";
        private const int Columns = 4;
        private const int Rows = 4;

        private const int FanDecodeWidth = 112;

        private readonly Dictionary<string, BitmapSource> pictures = new Dictionary<string, BitmapSource>();
        private readonly LiveState live;
        private readonly HomeCollections popup;
        private readonly CollectionsModel model = new CollectionsModel();
        private List<CollectionCard> all = new List<CollectionCard>();
        private List<CollectionCard> cards = new List<CollectionCard>();
        private ContentControl host;
        private bool shown;
        private bool onTabs;
        private int tab;
        private int at;
        private int top;
        private readonly Random random = new Random();
        private DispatcherTimer artDelay;
        private CollectionFilter artOf;

        public CollectionsScreen(IPlayniteAPI api, LiveState live)
        {
            this.live = live;
            popup = new HomeCollections(api);
            popup.Closed += () => Focus();
            model.Previous = new ActionCommand(() => MoveTo(at - 1));
            model.Next = new ActionCommand(() => MoveTo(at + 1));
        }

        public Action<Guid> SheetRequested { set => popup.SheetRequested = value; }
        public Action<Guid> PlayRequested { set => popup.PlayRequested = value; }
        public Func<Guid, bool> IsPlatinum { set => popup.IsPlatinum = value; }
        public Func<bool> CanFocus { get; set; }
        // Home's background blur setting, 0 to 100.
        public Func<int> Blur { get; set; }
        public event Action FocusEmpty;

        public bool PopupOpen => popup.IsOpen;
        public void ClosePopup() => popup.Close();
        public bool AtTop => onTabs;

        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
        private static string T(string english, string spanish) => Spanish ? spanish : english;

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null) return;
            host.Content = model;
            popup.Attach(window);
            host.MouseWheel += (s, e) =>
            {
                if (PopupOpen) return;
                MoveTo(at + (e.Delta > 0 ? -Columns : Columns));
                e.Handled = true;
            };
        }

        public void Show(bool visible)
        {
            live.CollectionsVisibility = visible ? Visibility.Visible : Visibility.Hidden;
            if (visible == shown) return;
            shown = visible;
            if (visible) Build();
            else popup.Close();
        }

        private void Build()
        {
            var focused = at < cards.Count ? cards[at].Filter.Key : null;
            var kind = tab < model.Tabs.Count ? model.Tabs[tab].Key : null;
            // Platforms and sources are one group, by name; a name found in both is one card.
            var platforms = popup.Filters("platform", "source").GroupBy(f => f.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .Select(Merge).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
            all = platforms.Concat(popup.Filters("series", "category"))
                .Select(filter => new CollectionCard { Filter = filter }).ToList();
            foreach (var card in all)
            {
                var own = card;
                card.Pick = new ActionCommand(() => Click(own));
            }

            var names = new[]
            {
                new { Key = (string)null, Label = T("All", "Todos") },
                new { Key = "platform", Label = T("Platforms", "Plataformas") },
                new { Key = "series", Label = T("Series", "Series") },
                new { Key = "category", Label = T("Genres", "G\u00e9neros") }
            };
            model.Tabs = names.Select(n => new { n.Key, n.Label, Count = Of(n.Key).Count() })
                .Where(n => n.Key == null || n.Count > 0)
                .Select((n, i) => new CollectionsTab { Key = n.Key, Label = n.Label + " (" + n.Count + ")", Pick = new ActionCommand(() => Choose(i)) })
                .ToList();
            tab = Math.Max(0, model.Tabs.ToList().FindIndex(t => t.Key == kind));
            artOf = null;
            Fill(focused);
        }

        private static CollectionFilter Merge(IGrouping<string, CollectionFilter> same)
        {
            var filter = same.First();
            if (same.Count() == 1) return filter;
            filter.Games = same.SelectMany(f => f.Games).Distinct().ToList();
            filter.Line = HomeCollections.Count(filter.Games.Count);
            return filter;
        }

        private IEnumerable<CollectionCard> Of(string kind) =>
            all.Where(card => kind == null || card.Filter.Key.StartsWith(kind, StringComparison.Ordinal)
                || kind == "platform" && card.Filter.Key.StartsWith("source", StringComparison.Ordinal));

        private void Choose(int index)
        {
            if (index < 0 || index >= model.Tabs.Count || index == tab) return;
            tab = index;
            Fill(null);
        }

        private void Fill(string keep)
        {
            cards = Of(model.Tabs[tab].Key).ToList();
            at = Math.Max(0, cards.FindIndex(c => c.Filter.Key == keep));
            top = 0;
            if (cards.Count == 0) onTabs = true;
            Refresh();
        }

        // Four whole rows show; they move by rows to keep the focused card inside.
        private void Refresh()
        {
            var line = at / Columns;
            if (line < top) top = line;
            else if (line > top + Rows - 1) top = line - Rows + 1;
            for (var i = 0; i < model.Tabs.Count; i++)
            {
                model.Tabs[i].IsCurrent = i == tab;
                model.Tabs[i].IsFocused = onTabs && i == tab;
            }

            for (var i = 0; i < cards.Count; i++) cards[i].IsFocused = !onTabs && i == at;
            var view = cards.Skip(top * Columns).Take(Rows * Columns).ToList();
            if (!view.SequenceEqual(model.Shown)) model.Shown = view;
            LoadFans(view);
            ShowHero();
        }

        private void ShowHero()
        {
            var filter = at < cards.Count ? cards[at].Filter : null;
            model.Name = filter?.Name.ToUpper(CultureInfo.CurrentCulture);
            model.Kicker = filter == null ? null : (filter.Kind + " \u2022 " + filter.Line).ToUpper(CultureInfo.CurrentCulture);
            model.Total = (cards.Count + " " + (cards.Count == 1 ? T("collection", "colecci\u00f3n") : T("collections", "colecciones")))
                .ToUpper(CultureInfo.CurrentCulture);
            model.Counter = filter == null ? null : (at + 1).ToString("00") + " / " + cards.Count.ToString("00");
            if (filter == artOf || host == null) return;
            artOf = filter;
            if (artDelay == null)
            {
                artDelay = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = TimeSpan.FromMilliseconds(180) };
                artDelay.Tick += (s, e) =>
                {
                    artDelay.Stop();
                    LoadArt(artOf);
                };
            }

            // Moving through the cards quickly reads only the one it stops on.
            artDelay.Stop();
            artDelay.Start();
        }

        // A background picked at random from the collection's games, softened as Home's is.
        private void LoadArt(CollectionFilter filter)
        {
            if (filter == null)
            {
                model.ArtUnder = model.Art = null;
                return;
            }

            var paths = popup.BackgroundPaths(filter).OrderBy(_ => random.Next()).ToList();
            var blur = Math.Max(0, Math.Min(100, Blur?.Invoke() ?? 40));
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                BitmapSource picture = null;
                foreach (var path in paths.Where(ArtLoader.IsLocalFile).Take(5))
                {
                    picture = ArtLoader.Decode(path, blur == 0 ? 1920 : 480);
                    if (picture != null) break;
                }

                if (picture != null && blur > 0) picture = GradientArt.Soften(picture, blur);
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (artOf != filter) return;
                    model.ArtUnder = picture == null ? null : model.Art;
                    model.Art = picture;
                }));
            }).ContinueWith(t => ArtemisLog.Error("Collections: the background failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        // Only the cards on screen read their covers, small and off the UI thread.
        private void LoadFans(List<CollectionCard> view)
        {
            var wanted = view.Where(card => card.Fans && !card.CoversAsked).ToList();
            if (wanted.Count == 0 || host == null) return;
            var asked = wanted.Select(card =>
            {
                card.CoversAsked = true;
                return new { Card = card, Paths = popup.CoverPaths(card.Filter, 3) };
            }).ToList();
            var known = new Dictionary<string, BitmapSource>(pictures);
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                foreach (var item in asked)
                {
                    var found = new List<KeyValuePair<string, BitmapSource>>();
                    foreach (var path in item.Paths)
                    {
                        if (!known.TryGetValue(path, out var picture)) known[path] = picture = ArtLoader.Decode(path, FanDecodeWidth);
                        if (picture != null) found.Add(new KeyValuePair<string, BitmapSource>(path, picture));
                    }

                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        foreach (var pair in found) pictures[pair.Key] = pair.Value;
                        if (found.Count > 1) item.Card.Second = found[1].Value;
                        if (found.Count > 2) item.Card.Third = found[2].Value;
                        if (found.Count > 0) item.Card.First = found[0].Value;
                    }));
                }
            }).ContinueWith(t => ArtemisLog.Error("Collections: covers failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private void MoveTo(int next)
        {
            if (cards.Count == 0) return;
            at = Math.Max(0, Math.Min(cards.Count - 1, next));
            onTabs = false;
            Refresh();
        }

        private void Click(CollectionCard card)
        {
            var index = cards.IndexOf(card);
            if (index < 0) return;
            MoveTo(index);
            popup.Open(card.Filter);
        }

        public void Focus()
        {
            if (host == null || !shown || CanFocus?.Invoke() == false) return;
            host.UpdateLayout();
            var target = VisualTree.Named<FrameworkElement>(host, FocusName);
            if (target == null || !target.Focus()) FocusEmpty?.Invoke();
        }

        public bool Handle(ArtemisInput input)
        {
            if (PopupOpen) return popup.Handle(input);
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            switch (input.Action)
            {
                case ArtemisAction.MoveLeft:
                    if (onTabs) Choose(tab - 1);
                    else if (at % Columns > 0) MoveTo(at - 1);
                    Refresh();
                    break;
                case ArtemisAction.MoveRight:
                    if (onTabs) Choose(tab + 1);
                    else if (at % Columns < Columns - 1) MoveTo(at + 1);
                    Refresh();
                    break;
                case ArtemisAction.MoveUp:
                    if (at >= Columns && !onTabs) MoveTo(at - Columns);
                    else
                    {
                        onTabs = true;
                        Refresh();
                    }

                    break;
                case ArtemisAction.MoveDown:
                    if (onTabs) MoveTo(at);
                    else if (cards.Count > 0 && at / Columns < (cards.Count - 1) / Columns) MoveTo(at + Columns);
                    break;
                case ArtemisAction.PreviousTab:
                    if (press) Choose(tab - 1);
                    break;
                case ArtemisAction.NextTab:
                    if (press) Choose(tab + 1);
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (onTabs) MoveTo(at);
                    else if (at < cards.Count) popup.Open(cards[at].Filter);
                    break;
            }

            return true;
        }
    }
}
