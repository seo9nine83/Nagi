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
        private List<NewsCard> rest = new List<NewsCard>();
        private bool loading = true;
        private bool hasTrailer;

        public static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

        public NewsCard Story { get => story; private set => Set(ref story, value); }
        public List<NewsCard> Rest { get => rest; private set => Set(ref rest, value); }
        public bool HasTrailer
        {
            get => hasTrailer;
            set
            {
                Set(ref hasTrailer, value);
                Notify(nameof(TrailerVisibility));
            }
        }

        public Visibility TrailerVisibility => hasTrailer ? Visibility.Visible : Visibility.Collapsed;
        public Visibility StoryVisibility => story != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RestVisibility => rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility MessageVisibility => story == null ? Visibility.Visible : Visibility.Collapsed;
        public string Message => loading ? (Spanish ? "Cargando noticias\u2026" : "Loading news\u2026")
            : (Spanish ? "No hay noticias disponibles" : "No news available");
        public string Latest => Spanish ? "\u00daltimas publicaciones" : "Latest posts";
        public string ReadLabel => Spanish ? "Leer art\u00edculo completo" : "Read full article";
        public string TrailerLabel => Spanish ? "Ver tr\u00e1iler" : "Watch trailer";
        public string Pill => story == null ? null
            : (Spanish ? "Noticia destacada" : "Featured news") + "  \u2022  " + story.Kind + "  \u2022  " + story.Ago;

        public void Show(List<NewsCard> cards)
        {
            loading = false;
            Story = cards.FirstOrDefault();
            Rest = cards.Skip(1).ToList();
            foreach (var name in new[] { nameof(Pill), nameof(Message), nameof(StoryVisibility), nameof(RestVisibility), nameof(MessageVisibility) }) Notify(name);
        }
    }

    public sealed class NewsScreen
    {
        public const string HostName = "NagiNewsHost";
        private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30);
        private const double CardStep = 403;
        private const int Across = 4;

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly NewsFeed feed;
        private readonly StorePictures pictures;
        private readonly NewsModel model = new NewsModel();
        private readonly TranslateTransform slide = new TranslateTransform();
        private ContentControl host;
        private Button read;
        private Button trailerButton;
        private ListBox row;
        private DateTime loadedAt;
        private bool stale;
        private bool loading;
        private bool shown;
        private OnlineTrailer storyTrailer;
        // -1 and -2 are the two buttons; 0 and up are the cards.
        private int at = -1;
        private int first;
        // Entered before the news arrived: focus goes to it once it does.
        private bool waiting;

        public NewsScreen(IPlayniteAPI api, LiveState live, NewsFeed feed, StorePictures pictures)
        {
            this.api = api;
            this.live = live;
            this.feed = feed;
            this.pictures = pictures;
        }

        public OnlineTrailers Trailers { get; set; }
        public Action<string> OpenPage { get; set; }
        public Action<Uri, string, Action> PlayTrailer { get; set; }
        public Func<bool> CanFocus { get; set; }
        public event Action FocusMoved;
        public event Action FocusEmpty;

        public bool AtTop => at < 0;
        public bool HasNews => model.Story != null;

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
            if (!shown) waiting = false;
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
            at = -1;
            first = 0;
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            slide.X = 0;
            model.HasTrailer = false;
            storyTrailer = null;
            model.Show(cards);
            foreach (var card in cards) LoadPicture(card, card == model.Story ? 960 : 480);
            var story = model.Story;
            var game = story == null ? null : api.Database.Games.Get(story.Post.GameId);
            if (game == null || Trailers == null) return;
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
        }

        private void LoadPicture(NewsCard card, int width)
        {
            pictures.Decode(card.Post.Image ?? card.Post.Header, width).ContinueWith(async task =>
            {
                ImageSource picture = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                if (picture == null && card.Post.Image != null)
                {
                    try
                    {
                        picture = await pictures.Decode(card.Post.Header, width).ConfigureAwait(false);
                    }
                    catch (Exception error)
                    {
                        NagiLog.Info($"News: no picture for {card.Game} ({error.GetType().Name})");
                    }
                }

                if (picture != null) _ = host.Dispatcher.BeginInvoke(new Action(() => card.Picture = picture));
            });
        }

        private bool Bind()
        {
            host.UpdateLayout();
            read = VisualTree.Named<Button>(host, "NagiNewsRead");
            trailerButton = VisualTree.Named<Button>(host, "NagiNewsTrailer");
            var found = VisualTree.Named<ListBox>(host, "NagiNewsRow");
            if (found != null && found != row)
            {
                row = found;
                row.RenderTransform = slide;
                row.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    if (!(e.OriginalSource is DependencyObject source) || !(ItemsControl.ContainerFromElement(row, source) is ListBoxItem item)) return;
                    Select(row.ItemContainerGenerator.IndexFromContainer(item));
                    Open();
                };
                read.Click += (s, e) => { Select(-1); Open(); };
                trailerButton.Click += (s, e) => { Select(-2); Open(); };
            }

            return read != null;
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
                if (shown && CanFocus?.Invoke() != false && Bind()) Select(at);
            }), DispatcherPriority.Loaded);
        }

        private void Select(int index)
        {
            var count = model.Rest.Count;
            if (index >= count) index = count - 1;
            if (index == -2 && !model.HasTrailer) index = -1;
            at = index;
            if (at == -1) read?.Focus();
            else if (at == -2) trailerButton?.Focus();
            else if (row != null)
            {
                var next = at < first ? at : at > first + Across - 1 ? at - Across + 1 : first;
                if (next != first)
                {
                    first = next;
                    slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-first * CardStep, TimeSpan.FromMilliseconds(260))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }

                (row.ItemContainerGenerator.ContainerFromIndex(at) as ListBoxItem)?.Focus();
            }

            FocusMoved?.Invoke();
        }

        private void Open()
        {
            if (at == -2)
            {
                if (storyTrailer != null) PlayTrailer?.Invoke(new Uri(storyTrailer.Url), model.Story.Game, () => Focus());
                return;
            }

            var card = at < 0 ? model.Story : at < model.Rest.Count ? model.Rest[at] : null;
            if (card != null) OpenPage?.Invoke(card.Post.Url);
        }

        public bool Handle(NagiInput input)
        {
            if (!HasNews || (input.Kind != InputKind.Press && input.Kind != InputKind.Repeat)) return true;
            if (read == null && !Bind()) return true;
            switch (input.Action)
            {
                case NagiAction.MoveLeft:
                    if (at == -2) Select(-1);
                    else if (at > 0) Select(at - 1);
                    break;
                case NagiAction.MoveRight:
                    if (at == -1) Select(-2);
                    else if (at >= 0) Select(at + 1);
                    break;
                case NagiAction.MoveDown:
                    if (at < 0 && model.Rest.Count > 0) Select(first);
                    break;
                case NagiAction.MoveUp:
                    if (at >= 0) Select(-1);
                    break;
                case NagiAction.JumpToFirst:
                    Select(-1);
                    break;
                case NagiAction.Confirm:
                    if (input.Kind == InputKind.Press) Open();
                    break;
            }

            return true;
        }
    }
}
