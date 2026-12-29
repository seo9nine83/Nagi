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
using Playnite.SDK;

namespace Nagi.Core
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

        // Series and genres fan out their first covers; platforms and sources keep their icon.
        internal bool Fans => Filter.Key.StartsWith("series", StringComparison.Ordinal) || Filter.Key.StartsWith("category", StringComparison.Ordinal);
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

        public string Title => "MY COLLECTIONS";
        public IReadOnlyList<CollectionsTab> Tabs { get => tabs; internal set => Set(ref tabs, value); }
        public IReadOnlyList<CollectionCard> Shown { get => shown; internal set => Set(ref shown, value); }
    }

    // The Collections section: the library's filters as cards, each opening Home's pop-up of covers.
    public sealed class CollectionsScreen
    {
        public const string HostName = "NagiCollectionsHost";
        private const string FocusName = "NagiCollectionsFocus";
        private const int Columns = 4;
        private const int Rows = 6;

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

        public CollectionsScreen(IPlayniteAPI api, LiveState live)
        {
            this.live = live;
            popup = new HomeCollections(api);
            popup.Closed += () => Focus();
        }

        public Action<Guid> SheetRequested { set => popup.SheetRequested = value; }
        public Action<Guid> PlayRequested { set => popup.PlayRequested = value; }
        public Func<Guid, bool> IsPlatinum { set => popup.IsPlatinum = value; }
        public Func<bool> CanFocus { get; set; }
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

        // Six whole rows show; they move by rows to keep the focused card inside.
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
            }).ContinueWith(t => NagiLog.Error("Collections: covers failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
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

        public bool Handle(NagiInput input)
        {
            if (PopupOpen) return popup.Handle(input);
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            switch (input.Action)
            {
                case NagiAction.MoveLeft:
                    if (onTabs) Choose(tab - 1);
                    else if (at % Columns > 0) MoveTo(at - 1);
                    Refresh();
                    break;
                case NagiAction.MoveRight:
                    if (onTabs) Choose(tab + 1);
                    else if (at % Columns < Columns - 1) MoveTo(at + 1);
                    Refresh();
                    break;
                case NagiAction.MoveUp:
                    if (at >= Columns && !onTabs) MoveTo(at - Columns);
                    else
                    {
                        onTabs = true;
                        Refresh();
                    }

                    break;
                case NagiAction.MoveDown:
                    if (onTabs) MoveTo(at);
                    else if (cards.Count > 0 && at / Columns < (cards.Count - 1) / Columns) MoveTo(at + Columns);
                    break;
                case NagiAction.PreviousTab:
                    if (press) Choose(tab - 1);
                    break;
                case NagiAction.NextTab:
                    if (press) Choose(tab + 1);
                    break;
                case NagiAction.Confirm:
                    if (!press) break;
                    if (onTabs) MoveTo(at);
                    else if (at < cards.Count) popup.Open(cards[at].Filter);
                    break;
            }

            return true;
        }
    }
}
