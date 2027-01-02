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

namespace Artemis.Core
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
        public string Tag => Kind.ToUpper(Words.Culture);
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
            return date.ToString("d MMM yyyy", Words.Culture);
        }
    }

    public sealed class NewsModel : Observable
    {
        private NewsCard story;
        private List<NewsCard> shown = new List<NewsCard>();
        private bool loading = true;
        private bool hasTrailer;
        private bool readFocused;
        private bool articleOpen;

        public static bool Spanish => Words.Language == "es";

        public List<NewsCard> All { get; private set; } = new List<NewsCard>();
        public NewsCard Story { get => story; set => Set(ref story, value); }
        // The four in the row under the line.
        public List<NewsCard> Shown { get => shown; set => Set(ref shown, value); }
        public bool HasTrailer { get => hasTrailer; set => Set(ref hasTrailer, value); }
        public bool ReadFocused { get => readFocused; set => Set(ref readFocused, value); }
        public bool ArticleOpen { get => articleOpen; set => Set(ref articleOpen, value); }
        private List<NewsBlock> blocks;
        // The open article, paragraph and picture by picture.
        public List<NewsBlock> Blocks { get => blocks; set => Set(ref blocks, value); }
        private ImageSource cover;
        // The picture over the open article: the one Steam's own pop-up shows.
        public ImageSource Cover { get => cover; set => Set(ref cover, value); }
        public bool HasStory => story != null;
        public string Message => loading ? (Spanish ? "Cargando noticias\u2026" : "Loading news\u2026")
            : (Spanish ? "No hay noticias disponibles" : "No news available");
        public string Latest => Spanish ? "NOTICIAS" : "NEWS";
        public string ReadLabel => Spanish ? "Leer art\u00edculo completo" : "Read full article";
        public ICommand Read { get; set; }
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
        public const string HostName = "ArtemisNewsHost";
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
        // Entered before the news arrived: focus goes to it once it does.
        private bool waiting;

        public NewsScreen(IPlayniteAPI api, LiveState live, NewsFeed feed, StorePictures pictures)
        {
            this.api = api;
            this.live = live;
            this.feed = feed;
            this.pictures = pictures;
            model.Read = new ActionCommand(Browse);
            model.Close = new ActionCommand(CloseArticle);
        }

        public OnlineTrailers Trailers { get; set; }
        public Action<string> OpenPage { get; set; }
        public Action<Uri, string, Action> PlayTrailer { get; set; }
        public Func<bool> CanFocus { get; set; }
        public NewsCache Cache { get; set; }
        public event Action FocusMoved;
        public event Action FocusEmpty;

        public bool AtTop => onButtons && !model.ArticleOpen;
        public bool HasNews => model.Story != null;
        public HintPlace HintPlace => model.ArticleOpen
            ? (model.Blocks?.Any(b => b.Video != null) == true ? HintPlace.NewsArticleVideo : HintPlace.NewsArticle)
            : onButtons ? HintPlace.NewsButtons
            : model.HasTrailer ? HintPlace.NewsRowTrailer : HintPlace.NewsRow;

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
                ArtemisLog.Info($"News: the theme has no {HostName}");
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

        // For the Hub's news card.
        internal IReadOnlyList<NewsCard> Cards => model.All;
        internal event Action Delivered;
        internal void PictureFor(NewsCard card)
        {
            if (card != null) LoadPicture(card);
        }

        internal void Bring(NewsCard card)
        {
            var index = model.All.IndexOf(card);
            if (index >= 0) Select(index, false);
        }

        public void Refresh()
        {
            if (shown) Load();
        }

        // Read ahead of the first visit, shortly after start, so the section opens with its news.
        public void Preload() => Load();

        private async void Load()
        {
            if (loading || host == null || (HasNews && DateTime.Now - loadedAt < Fresh)) return;
            loading = true;
            var owner = feed.Owner;
            if (!HasNews && Cache != null)
            {
                var kept = await Task.Run(() => Cache.Read(owner));
                if (kept.Count > 0 && !HasNews && owner == feed.Owner) Deliver(kept, NewsModel.Spanish);
            }

            var games = api.Database.Games.Where(g => !g.Hidden)
                .OrderByDescending(g => g.LastActivity ?? DateTime.MinValue).ThenByDescending(g => g.Added ?? DateTime.MinValue)
                .Select(g => new NewsGame { Id = g.Id, PluginId = g.PluginId, GameId = g.GameId, Name = g.Name, Installed = g.IsInstalled }).ToList();
            var spanish = NewsModel.Spanish;
            stale = false;
            // With news already on screen, the first partial answer would only shorten the list.
            Action<List<NewsPost>> early = null;
            if (!HasNews) early = posts => host.Dispatcher.BeginInvoke(new Action(() => Deliver(posts, spanish)));
            _ = Task.Run(() => feed.Read(games, early)).ContinueWith(task => host.Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false;
                if (task.IsFaulted) ArtemisLog.Error("News: could not read the news", task.Exception);
                var posts = task.Status == TaskStatus.RanToCompletion ? task.Result : new List<NewsPost>();
                loadedAt = feed.Provisional || stale ? DateTime.MinValue : DateTime.Now;
                Deliver(posts, spanish);
                if (posts.Count > 0 && !feed.Provisional && !stale && Cache != null) _ = Task.Run(() => Cache.Keep(owner, posts));
            })));
        }

        private void Deliver(List<NewsPost> posts, bool spanish)
        {
            // A second, fuller answer mustn't throw away what is already on screen for an empty one.
            if (posts.Count == 0 && HasNews) return;
            var focused = host.IsKeyboardFocusWithin;
            Publish(posts.Select(p => new NewsCard(p, spanish)).ToList());
            Delivered?.Invoke();
            if ((focused || waiting) && HasNews) Focus();
        }

        // A fuller list keeps the news in front, the article being read and where focus is.
        private void Publish(List<NewsCard> cards)
        {
            var kept = model.Story;
            var moved = at > 0 || onButtons || model.ArticleOpen;
            var keep = moved && kept != null ? cards.FindIndex(c => c.Post.Url == kept.Post.Url) : -1;
            if (keep >= 0) cards[keep].Picture = kept.Picture;
            var buttons = keep >= 0 && onButtons;
            var reading = keep >= 0 && model.ArticleOpen;
            at = 0;
            first = 0;
            onButtons = false;
            loadingPictures.Clear();
            model.ArticleOpen = false;
            // A note already on screen keeps its picture when the list is replaced.
            foreach (var card in cards)
                card.Picture = card.Picture ?? model.All.FirstOrDefault(old => old.Post.Url == card.Post.Url)?.Picture;
            for (var i = 0; i < cards.Count; i++)
            {
                var index = i;
                cards[i].Pick = new ActionCommand(() =>
                {
                    if (at == index) OpenArticle();
                    else Select(index, false);
                });
            }

            model.Show(cards);
            Select(Math.Max(0, keep), buttons);
            model.ArticleOpen = reading;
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

        // The note's header as its article shows it: the wide banner, else the cover when it is not a poster. Only a
        // note without one takes a picture from its text, then the game's art.
        private async void LoadPicture(NewsCard card)
        {
            if (card.Picture != null || !loadingPictures.Add(card)) return;
            var page = await feed.Page(card.Post);
            var picture = await Picture(page?.Banner, card, false) ?? await Picture(page?.Capsule, card, true);
            if (picture == null)
            {
                var inNote = NewsFeed.PicturesOf(NewsFeed.Blocks(page?.Body)).Select(b => b.Image).FirstOrDefault();
                picture = await Picture(inNote, card, true)
                    ?? await Picture(card.Post.Image, card, true)
                    ?? await Picture(card.Post.Art, card, false)
                    ?? await Picture(card.Post.Header, card, false)
                    ?? await Picture(card.Post.Image, card, false);
            }

            card.Picture = picture;
            loadingPictures.Remove(card);
        }

        private async Task<ImageSource> Picture(string url, NewsCard card, bool shaped)
        {
            if (url == null) return null;
            try
            {
                var picture = await pictures.Decode(url, 1920);
                if (picture == null) return null;
                var shape = picture.Height > 0 ? picture.Width / picture.Height : 0;
                return shaped && (shape < 0.8 || shape > 3.5) ? null : picture;
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"News: no picture for {card.Game} ({error.GetType().Name})");
                return null;
            }
        }

        // Steam's event carries the note as its pop-up shows it, videos included; the news service's copy stands in until then.
        private async void LoadBlocks(NewsCard card)
        {
            var blocks = WithPlay(NewsFeed.Blocks(card.Post.Raw), card);
            model.Blocks = blocks;
            model.Cover = null;
            LoadCover(card);
            var page = await feed.Page(card.Post);
            if (model.Story != card) return;
            if (!string.IsNullOrWhiteSpace(page?.Body))
            {
                model.Blocks = blocks = WithPlay(NewsFeed.Blocks(page.Body), card);
                FocusMoved?.Invoke();
            }

            foreach (var block in NewsFeed.PicturesOf(blocks).ToList())
            {
                if (model.Blocks != blocks) return;
                try
                {
                    block.Picture = await pictures.Decode(block.Image, 599);
                }
                catch (Exception error)
                {
                    ArtemisLog.Info($"News: a picture of {card.Game}'s note did not load ({error.GetType().Name})");
                }
            }
        }

        private List<NewsBlock> WithPlay(List<NewsBlock> blocks, NewsCard card)
        {
            foreach (var block in blocks.Where(b => b.Video != null))
                block.Play = new ActionCommand(() => PlayVideo(block, card));
            return blocks;
        }

        private void PlayVideo(NewsBlock block, NewsCard card) => PlayTrailer?.Invoke(new Uri(block.Video), card.Game, () => Focus());

        // The video on screen, else the next one down, else the last.
        private void PlayNoteVideo()
        {
            var scroll = Part("ArtemisNewsArticle") as ScrollViewer;
            var videos = model.Blocks?.Where(b => b.Video != null).ToList();
            if (scroll == null || videos == null || videos.Count == 0) return;
            var shown = new List<FrameworkElement>();
            void Walk(DependencyObject node)
            {
                if (node is Button button && button.DataContext is NewsBlock block && block.Video != null) shown.Add(button);
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i));
            }

            Walk(scroll);
            var next = shown.FirstOrDefault(e => e.TransformToAncestor(scroll).Transform(new Point(0, e.ActualHeight)).Y > 40);
            PlayVideo(next?.DataContext as NewsBlock ?? videos.Last(), model.Story);
        }

        // What Steam's pop-up shows on top: the event's banner, else its cover; never the game's own art.
        private async void LoadCover(NewsCard card)
        {
            var page = await feed.Page(card.Post);
            var picture = await Picture(page?.Banner, card, false) ?? await Picture(page?.Capsule, card, false);
            if (model.Story == card) model.Cover = picture;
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
                            FocusMoved?.Invoke();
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
                Part("ArtemisNewsFocus")?.Focus();
                Mark();
                FocusMoved?.Invoke();
            }), DispatcherPriority.Loaded);
        }

        private void Mark()
        {
            model.ReadFocused = onButtons;
        }

        private void Select(int index, bool buttons)
        {
            var count = model.All.Count;
            if (count == 0) return;
            index = Math.Max(0, Math.Min(count - 1, index));
            var changed = model.Story != model.All[index] || !model.All[index].IsCurrent;
            at = index;
            onButtons = buttons;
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
            LoadBlocks(model.Story);
            model.ArticleOpen = true;
            (Part("ArtemisNewsArticle") as ScrollViewer)?.ScrollToTop();
            FocusMoved?.Invoke();
        }

        private void CloseArticle()
        {
            model.ArticleOpen = false;
            FocusMoved?.Invoke();
        }

        private void Browse()
        {
            if (model.Story != null) OpenPage?.Invoke(model.Story.Post.Url);
        }

        private void Watch()
        {
            if (storyTrailer != null) PlayTrailer?.Invoke(new Uri(storyTrailer.Url), model.Story.Game, () => Focus());
        }

        public bool Handle(ArtemisInput input)
        {
            if (!HasNews || (input.Kind != InputKind.Press && input.Kind != InputKind.Repeat)) return true;
            var press = input.Kind == InputKind.Press;
            if (model.ArticleOpen)
            {
                var text = Part("ArtemisNewsArticle") as ScrollViewer;
                if (input.Action == ArtemisAction.MoveDown) text?.ScrollToVerticalOffset(text.VerticalOffset + ScrollStep);
                else if (input.Action == ArtemisAction.MoveUp) text?.ScrollToVerticalOffset(text.VerticalOffset - ScrollStep);
                else if (input.Action == ArtemisAction.Back && press) CloseArticle();
                else if (input.Action == ArtemisAction.Confirm && press) Browse();
                else if (input.Action == ArtemisAction.Search && press) PlayNoteVideo();
                return true;
            }

            switch (input.Action)
            {
                case ArtemisAction.MoveLeft:
                    if (!onButtons) Select(at - 1, false);
                    else Select(at, true);
                    break;
                case ArtemisAction.MoveRight:
                    if (!onButtons) Select(at + 1, false);
                    else Select(at, true);
                    break;
                case ArtemisAction.MoveDown:
                    Select(at, false);
                    break;
                case ArtemisAction.MoveUp:
                    Select(at, true);
                    break;
                case ArtemisAction.JumpToFirst:
                    Select(0, false);
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (!onButtons) OpenArticle();
                    else Browse();
                    break;
                case ArtemisAction.GameMenu:
                    if (press && !onButtons) OpenArticle();
                    break;
                case ArtemisAction.Search:
                    if (press) Watch();
                    break;
            }

            return true;
        }
    }
}
