using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Playnite.SDK;

namespace Nagi.Core
{
    public sealed class NewsCard : Observable
    {
        private ImageSource picture;
        private bool current;
        private string number;

        public NewsCard(NewsPost post, bool spanish)
        {
            Post = post;
            Kind = KindOf(post.Title, spanish);
            var minutes = Math.Max(2, (int)Math.Round((post.Text ?? "").Split(' ').Length / 200.0));
            Read = minutes + (spanish ? " min de lectura" : " min read");
            Ago = AgoText(post.Date, DateTime.Now, spanish);
        }

        public NewsPost Post { get; }
        public string Title => Post.Title;
        public string Text => Post.Text;
        public string Game => Post.Game;
        public string Kind { get; }
        public string Ago { get; }
        public string Read { get; }
        public string Meta => Ago + "  \u2022  " + Read;
        public string Footer => Read + "  \u2022  " + Game;
        public ImageSource Picture { get => picture; set => Set(ref picture, value); }
        public string Body => string.IsNullOrEmpty(Post.Body) ? Post.Text : Post.Body;
        public string Tag => Kind.ToUpper(CultureInfo.CurrentUICulture);
        public string Number { get => number; set => Set(ref number, value); }
        public string Label => Number + "  \u00b7  " + Tag;
        public string Source => Game + "  \u00b7  " + Read;
        public bool IsCurrent { get => current; set => Set(ref current, value); }
        public ICommand Pick { get; set; }

        public static string KindOf(string title, bool spanish)
        {
            var t = (title ?? "").ToLowerInvariant();
            if (t.Contains("update") || t.Contains("patch") || t.Contains("hotfix") || t.Contains("actualiza") || t.Contains("parche"))
                return spanish ? "Actualizaci\u00f3n" : "Update";
            if (t.Contains("event") || t.Contains("season") || t.Contains("temporada")) return spanish ? "Evento" : "Event";
            if (t.Contains("sale") || t.Contains("% off") || t.Contains("oferta")) return spanish ? "Oferta" : "Sale";
            return spanish ? "Noticia" : "News";
        }

        public static string AgoText(DateTime date, DateTime now, bool spanish)
        {
            var hours = (int)Math.Max(0, (now - date).TotalHours);
            if (hours < 1) return spanish ? "Hace unos minutos" : "Just now";
            if (hours < 24) return spanish ? "Hace " + hours + (hours == 1 ? " hora" : " horas") : hours + (hours == 1 ? " hour ago" : " hours ago");
            var days = hours / 24;
            if (days <= 30) return spanish ? "Hace " + days + (days == 1 ? " d\u00eda" : " d\u00edas") : days + (days == 1 ? " day ago" : " days ago");
            return date.ToString("d MMM yyyy", CultureInfo.CurrentUICulture);
        }
    }

    public sealed class NewsModel : Observable
    {
        private NewsCard story;
        private List<NewsCard> shown = new List<NewsCard>();
        private bool loading = true;
        private bool hasTrailer;
        private bool readFocused;
        private bool trailerFocused;
        private bool articleOpen;

        public static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public List<NewsCard> All { get; private set; } = new List<NewsCard>();
        public NewsCard Story { get => story; set => Set(ref story, value); }
        // The four in the row under the line.
        public List<NewsCard> Shown { get => shown; set => Set(ref shown, value); }
        public bool HasTrailer { get => hasTrailer; set => Set(ref hasTrailer, value); }
        public bool ReadFocused { get => readFocused; set => Set(ref readFocused, value); }
        public bool TrailerFocused { get => trailerFocused; set => Set(ref trailerFocused, value); }
        public bool ArticleOpen { get => articleOpen; set => Set(ref articleOpen, value); }
        public bool HasStory => story != null;
        public string Message => loading ? (Spanish ? "Cargando noticias\u2026" : "Loading news\u2026")
            : (Spanish ? "No hay noticias disponibles" : "No news available");
        public string Latest => Spanish ? "DESPACHOS Y EVENTOS ACTIVOS" : "LATEST POSTS";
        public string ReadLabel => Spanish ? "Leer art\u00edculo completo" : "Read full article";
        public ICommand Read { get; set; }
        public ICommand Trailer { get; set; }
        public ICommand Close { get; set; }

        public void Show(List<NewsCard> cards)
        {
            loading = false;
            All = cards;
            for (var i = 0; i < cards.Count; i++) cards[i].Number = (i + 1).ToString("00");
            Story = cards.FirstOrDefault();
            Shown = cards.Take(NewsScreen.Across).ToList();
            Notify(nameof(HasStory));
            Notify(nameof(Message));
        }
    }

    public sealed class NewsScreen
    {
        public const string HostName = "NagiNewsHost";
        private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30);
        internal const int Across = 4;
        private const double ScrollStep = 220;

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly NewsFeed feed;
        private readonly StorePictures pictures;
        private readonly NewsModel model = new NewsModel();
        private readonly HashSet<NewsCard> loadingPictures = new HashSet<NewsCard>();
        private ContentControl host;
        private DispatcherTimer trailerWait;
        private DateTime loadedAt;
        private bool stale;
        private bool loading;
        private bool shown;
        private OnlineTrailer storyTrailer;
        // The news in front, and whether focus is on the two buttons over it rather than on the row.
        private int at;
        private int first;
        private bool onButtons;
        private bool onTrailer;
        // Entered before the news arrived: focus goes to it once it does.
        private bool waiting;

        public NewsScreen(IPlayniteAPI api, LiveState live, NewsFeed feed, StorePictures pictures)
        {
            this.api = api;
            this.live = live;
            this.feed = feed;
            this.pictures = pictures;
            model.Read = new ActionCommand(OpenArticle);
            model.Trailer = new ActionCommand(Watch);
            model.Close = new ActionCommand(CloseArticle);
        }

        public OnlineTrailers Trailers { get; set; }
        public Action<Uri, string, Action> PlayTrailer { get; set; }
        public Func<bool> CanFocus { get; set; }
        public event Action FocusMoved;
        public event Action FocusEmpty;

        public bool AtTop => onButtons && !model.ArticleOpen;
        public bool HasNews => model.Story != null;
        public bool Reading => model.ArticleOpen;

        // The Steam account changed: the news shown belongs to the old one.
        public void Forget()
        {
            stale = true;
            loadedAt = DateTime.MinValue;
            Refresh();
        }

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null)
            {
                NagiLog.Info($"News: the theme has no {HostName}");
                return;
            }

            host.Content = model;
        }

        public void Show(bool visible)
        {
            if (visible == shown) return;
            shown = visible;
            if (!shown)
            {
                waiting = false;
                model.ArticleOpen = false;
            }
            live.NewsVisibility = shown ? Visibility.Visible : Visibility.Hidden;
        }

        public void Refresh()
        {
            if (!shown || loading || host == null || (HasNews && DateTime.Now - loadedAt < Fresh)) return;
            loading = true;
            var games = api.Database.Games.Where(g => !g.Hidden)
                .OrderByDescending(g => g.LastActivity ?? DateTime.MinValue).ThenByDescending(g => g.Added ?? DateTime.MinValue)
                .Select(g => new NewsGame { Id = g.Id, PluginId = g.PluginId, GameId = g.GameId, Name = g.Name }).ToList();
            var spanish = NewsModel.Spanish;
            stale = false;
            Task.Run(() => feed.Read(games)).ContinueWith(task => host.Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false;
                if (task.IsFaulted) NagiLog.Error("News: could not read the news", task.Exception);
                var posts = task.Status == TaskStatus.RanToCompletion ? task.Result : new List<NewsPost>();
                loadedAt = feed.Provisional || stale ? DateTime.MinValue : DateTime.Now;
                var focused = host.IsKeyboardFocusWithin;
                Publish(posts.Select(p => new NewsCard(p, spanish)).ToList());
                if ((focused || waiting) && HasNews) Focus();
            })));
        }

        private void Publish(List<NewsCard> cards)
        {
            at = 0;
            first = 0;
            onButtons = false;
            onTrailer = false;
            loadingPictures.Clear();
            model.ArticleOpen = false;
            for (var i = 0; i < cards.Count; i++)
            {
                var index = i;
                cards[i].Pick = new ActionCommand(() =>
                {
                    if (at == index) OpenArticle();
                    else Select(index, false, false);
                });
            }

            model.Show(cards);
            Select(0, false, false);
        }

        // The picture behind is the news in front's; the ones far from it are let go.
        private void LoadPictures()
        {
            for (var i = 0; i < model.All.Count; i++)
            {
                var card = model.All[i];
                if (Math.Abs(i - at) <= 1) LoadPicture(card);
                else if (Math.Abs(i - at) > 4) card.Picture = null;
            }
        }

        private async void LoadPicture(NewsCard card)
        {
            if (card.Picture != null || !loadingPictures.Add(card)) return;
            var hero = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + card.Post.AppId + "/library_hero.jpg";
            foreach (var url in new[] { card.Post.Image, hero, card.Post.Header })
            {
                if (url == null) continue;
                try
                {
                    var picture = await pictures.Decode(url, 1920);
                    if (picture == null) continue;
                    card.Picture = picture;
                    break;
                }
                catch (Exception error)
                {
                    NagiLog.Info($"News: no picture for {card.Game} ({error.GetType().Name})");
                }
            }

            loadingPictures.Remove(card);
        }

        private void FindTrailer()
        {
            model.HasTrailer = false;
            storyTrailer = null;
            if (host == null || Trailers == null) return;
            if (trailerWait == null)
            {
                trailerWait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                trailerWait.Tick += (s, e) =>
                {
                    trailerWait.Stop();
                    var story = model.Story;
                    var game = story == null ? null : api.Database.Games.Get(story.Post.GameId);
                    if (game == null) return;
                    Trailers.Find(game).ContinueWith(task =>
                    {
                        if (task.Status != TaskStatus.RanToCompletion || task.Result == null) return;
                        host.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (model.Story != story) return;
                            storyTrailer = task.Result;
                            model.HasTrailer = true;
                        }));
                    });
                };
            }

            trailerWait.Stop();
            trailerWait.Start();
        }

        private FrameworkElement Part(string name)
        {
            host.UpdateLayout();
            return VisualTree.Named<FrameworkElement>(host, name);
        }

        public void Focus()
        {
            if (!shown || host == null) return;
            if (!HasNews)
            {
                waiting = true;
                FocusEmpty?.Invoke();
                return;
            }

            waiting = false;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!shown || CanFocus?.Invoke() == false) return;
                Part("NagiNewsFocus")?.Focus();
                Mark();
                FocusMoved?.Invoke();
            }), DispatcherPriority.Loaded);
        }

        private void Mark()
        {
            model.ReadFocused = onButtons && !onTrailer;
            model.TrailerFocused = onButtons && onTrailer && model.HasTrailer;
        }

        private void Select(int index, bool buttons, bool trailerSide)
        {
            var count = model.All.Count;
            if (count == 0) return;
            index = Math.Max(0, Math.Min(count - 1, index));
            var changed = model.Story != model.All[index] || !model.All[index].IsCurrent;
            at = index;
            onButtons = buttons;
            onTrailer = trailerSide && model.HasTrailer;
            if (changed)
            {
                foreach (var card in model.All) card.IsCurrent = false;
                model.All[at].IsCurrent = true;
                model.Story = model.All[at];
                var next = at < first ? at : at > first + Across - 1 ? at - Across + 1 : first;
                if (next != first)
                {
                    first = next;
                    model.Shown = model.All.Skip(first).Take(Across).ToList();
                }

                LoadPictures();
                FindTrailer();
            }

            Mark();
            FocusMoved?.Invoke();
        }

        private void OpenArticle()
        {
            if (!HasNews) return;
            model.ArticleOpen = true;
            (Part("NagiNewsArticle") as ScrollViewer)?.ScrollToTop();
            FocusMoved?.Invoke();
        }

        private void CloseArticle()
        {
            model.ArticleOpen = false;
            FocusMoved?.Invoke();
        }

        private void Watch()
        {
            if (storyTrailer != null) PlayTrailer?.Invoke(new Uri(storyTrailer.Url), model.Story.Game, () => Focus());
        }

        public bool Handle(NagiInput input)
        {
            if (!HasNews || (input.Kind != InputKind.Press && input.Kind != InputKind.Repeat)) return true;
            var press = input.Kind == InputKind.Press;
            if (model.ArticleOpen)
            {
                var text = Part("NagiNewsArticle") as ScrollViewer;
                if (input.Action == NagiAction.MoveDown) text?.ScrollToVerticalOffset(text.VerticalOffset + ScrollStep);
                else if (input.Action == NagiAction.MoveUp) text?.ScrollToVerticalOffset(text.VerticalOffset - ScrollStep);
                else if (input.Action == NagiAction.Back && press) CloseArticle();
                return true;
            }

            switch (input.Action)
            {
                case NagiAction.MoveLeft:
                    if (!onButtons) Select(at - 1, false, false);
                    else Select(at, true, false);
                    break;
                case NagiAction.MoveRight:
                    if (!onButtons) Select(at + 1, false, false);
                    else Select(at, true, true);
                    break;
                case NagiAction.MoveDown:
                    Select(at, false, false);
                    break;
                case NagiAction.MoveUp:
                    Select(at, true, false);
                    break;
                case NagiAction.JumpToFirst:
                    Select(0, false, false);
                    break;
                case NagiAction.Confirm:
                    if (!press) break;
                    if (onButtons && onTrailer) Watch();
                    else OpenArticle();
                    break;
            }

            return true;
        }
    }
}
