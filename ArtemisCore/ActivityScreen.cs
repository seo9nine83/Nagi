using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;

namespace Artemis.Core
{
    public sealed class ActivityList : Observable
    {
        private ActivityLine[] lines = Array.Empty<ActivityLine>();

        internal ActivityList(string title) => Title = title;

        public string Title { get; }
        public IReadOnlyList<ActivityLine> Lines => lines;
        public Visibility Visibility => lines.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        internal ListBox View { get; set; }
        internal int Index { get; set; }
        internal ActivityLine Selected => lines.ElementAtOrDefault(Index);

        internal void Update(IReadOnlyList<ActivityLine> contents)
        {
            var previous = Selected;
            lines = contents?.ToArray() ?? Array.Empty<ActivityLine>();
            var index = previous == null ? -1 : Array.FindIndex(lines, line => line.SameLine(previous));
            Index = index >= 0 ? index : Math.Max(0, Math.Min(Index, lines.Length - 1));
            Notify(null);
        }
    }

    // The profile header: who it is, the three figures and the trophy bar.
    public sealed class ActivityHeader : Observable
    {
        private ProfileIdentity identity = new ProfileIdentity();
        private ProfileSummary summary = new ProfileSummary();

        private static bool Spanish => Words.Language == "es";

        internal bool SameAccount(ProfileIdentity who) => identity.Online == (who?.Online == true) && identity.AvatarKey == who?.AvatarKey;

        internal void Update(ProfileIdentity who, ProfileSummary what)
        {
            identity = who ?? new ProfileIdentity();
            summary = what ?? new ProfileSummary();
            Notify(null);
        }

        public AvatarView Avatar => identity.Avatar;
        public string Name => identity.Name?.ToUpper(Words.Culture);
        public Visibility LevelVisibility => identity.Level > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string Level => (Spanish ? "NIVEL " : "LEVEL ") + identity.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public Visibility OnlineVisibility => identity.Online ? Visibility.Visible : Visibility.Collapsed;
        public string Subtitle => string.IsNullOrEmpty(summary.LastGame) ? null
            : (Spanish ? "\u00daltima actividad: " : "Last played: ") + summary.LastGame;
        public string HoursLabel => Spanish ? "HORAS TOTALES" : "TOTAL HOURS";
        public string GamesLabel => Spanish ? "BIBLIOTECA" : "LIBRARY";
        public string TrophyLabel => Spanish ? "TROFEOS" : "TROPHIES";
        public string PlatinumLabel => Spanish ? "PLATINOS" : "PLATINUMS";
        public string AverageLabel => Spanish ? "MEDIA LOGROS" : "AVERAGE";
        public string WeekTitle => Spanish ? "ACTIVIDAD \u00daLTIMOS 7 D\u00cdAS" : "LAST 7 DAYS";
        public string TopTitle => Spanish ? "JUEGOS M\u00c1S JUGADOS" : "MOST PLAYED";
        public string TopNote => Spanish ? "Hist\u00f3rico" : "All time";
        public string RecentTitle => Spanish ? "\u00daLTIMOS JUGADOS Y PROGRESO" : "RECENTLY PLAYED";
        public string RecentNote => Spanish ? "Sesiones recientes" : "Recent sessions";
        public string TrophiesTitle => Spanish ? "\u00daLTIMOS TROFEOS OBTENIDOS" : "LATEST TROPHIES";
        public string CompletedTitle => Spanish ? "\u00daLTIMOS JUEGOS COMPLETADOS AL 100%" : "LATEST GAMES COMPLETED";
        public string Hours => summary.Hours;
        public string Games => summary.Games + (Spanish ? " juegos" : " games");
        public string Unlocked => summary.Unlocked;
        public string Platinums => summary.Platinums;
        public string Average => summary.Average;
        public IReadOnlyList<ActivityDay> Week => summary.Week;
        public string Percent => summary.Percent;
        public string Completed => Spanish ? "Completado" : "Complete";
        public string Ultra => Count(0);
        public string Rare => Count(1);
        public string Uncommon => Count(2);
        public string Common => Count(3);
        private string Count(int tier) => summary.Tiers[tier].ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        public Brush BarBrush
        {
            get
            {
                var colors = new[] { SoftBar.Theme("ArtemisGradeGoldBrush", 0xE3, 0xB5, 0x3E), SoftBar.Theme("ArtemisGradeSilverBrush", 0xB9, 0xBD, 0xC2),
                    SoftBar.Theme("ArtemisGradeBronzeBrush", 0xD0, 0x8A, 0x6C), SoftBar.Theme("ArtemisGradeCommonBrush", 0x7F, 0x88, 0x96) };
                return SoftBar.Brush(summary.Tiers.Select((n, i) => new KeyValuePair<double, Color>(n, colors[i])));
            }
        }
        public GridLength BarDone => new GridLength(Math.Max(0.0001, summary.Fraction), GridUnitType.Star);
        public GridLength BarRest => new GridLength(Math.Max(0.0001, 1 - summary.Fraction), GridUnitType.Star);
        public Visibility TrophiesVisibility => summary.HasTrophies ? Visibility.Visible : Visibility.Collapsed;
    }

    public sealed class ActivityModel : Observable
    {
        private ActivityHistory history;
        private DateTime historyDay;
        private string summaryKey;
        private string openError;

        public ActivityHeader Header { get; } = new ActivityHeader();
        public string Title => Words.Say("ArtemisCoreTextActivity");
        // The three columns, then the row of completed games under them.
        public ActivityList Top { get; } = new ActivityList("top");
        public ActivityList Recent { get; } = new ActivityList("recent");
        public ActivityList Trophies { get; } = new ActivityList("trophies");
        public ActivityList Completed { get; } = new ActivityList("completed");
        private ActivityList[] Columns => new[] { Top, Recent, Trophies };

        internal ActivityList[] AvailableLists { get; private set; } = Array.Empty<ActivityList>();
        public ActivityList FocusedList { get; private set; }
        public int FocusedIndex => FocusedList?.Index ?? -1;
        internal bool HasGames => AvailableLists.Length > 0;
        internal bool AtTop => !HasGames || (FocusedList == Completed ? Columns.All(list => list.Lines.Count == 0) : FocusedIndex == 0);
        internal ListBox FocusedView => FocusedList?.View;
        internal Guid? FocusedGame => FocusedList?.Selected?.GameId;
        public Visibility ListsVisibility => HasGames ? Visibility.Visible : Visibility.Collapsed;
        public string Note => openError;
        public Visibility NoteVisibility => string.IsNullOrEmpty(Note) ? Visibility.Collapsed : Visibility.Visible;

        internal bool AlreadyShowing(ActivityHistory snapshot, DateTime day, string key = "") =>
            openError == null && historyDay == day && summaryKey == key && snapshot?.SameDisplay(history) == true;

        internal void Show(ActivityHistory snapshot, DateTime now, ProfileSummary summary = null, ProfileIdentity who = null)
        {
            history = snapshot;
            historyDay = now.Date;
            summary = summary ?? new ProfileSummary();
            summaryKey = summary.Key;
            Header.Update(who, summary);
            Top.Update(summary.Top);
            Recent.Update(summary.Recent);
            Trophies.Update(summary.Trophies);
            Completed.Update(summary.Completed);
            AvailableLists = new[] { Top, Recent, Trophies, Completed }.Where(list => list.Lines.Count > 0).ToArray();
            if (FocusedList?.Selected == null) FocusedList = AvailableLists.FirstOrDefault();
            openError = null;
            Notify(null);
        }

        internal void Select(ActivityList list, int index)
        {
            FocusedList = list;
            list.Index = index;
            Notify(nameof(FocusedList));
            Notify(nameof(FocusedIndex));
        }

        internal bool Move(ArtemisAction action)
        {
            var list = FocusedList;
            if (list == null) return false;
            var row = list == Completed;
            var column = Array.IndexOf(Columns, list);
            switch (action)
            {
                case ArtemisAction.MoveUp:
                    if (!row) return list.Index > 0 && To(list, list.Index - 1);
                    // The column above the card, or the nearest one with rows.
                    var above = Columns.Select((other, at) => new { other, at }).Where(x => x.other.Lines.Count > 0)
                        .OrderBy(x => Math.Abs(x.at - list.Index)).FirstOrDefault();
                    return above != null && To(above.other, above.other.Lines.Count - 1);
                case ArtemisAction.MoveDown:
                    if (row) return false;
                    return list.Index < list.Lines.Count - 1 ? To(list, list.Index + 1) : To(Completed, column);
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                    var step = action == ArtemisAction.MoveRight ? 1 : -1;
                    if (row) return list.Index + step >= 0 && list.Index + step < list.Lines.Count && To(list, list.Index + step);
                    for (var at = column + step; at >= 0 && at < Columns.Length; at += step)
                        if (Columns[at].Lines.Count > 0) return To(Columns[at], list.Index);
                    return false;
                case ArtemisAction.JumpToFirst:
                    return (list != AvailableLists[0] || list.Index != 0) && To(AvailableLists[0], 0);
                default:
                    return false;
            }
        }

        private bool To(ActivityList list, int index)
        {
            if (list.Lines.Count == 0) return false;
            Select(list, Math.Max(0, Math.Min(index, list.Lines.Count - 1)));
            return true;
        }

        public void OpenFailed()
        {
            openError = Words.Say("ArtemisCoreTextCouldNotOpenThisGamesPage");
            Notify(nameof(Note));
            Notify(nameof(NoteVisibility));
        }
    }

    public sealed class ActivityScreen : IDisposable
    {
        public const string HostName = "ArtemisActivityHost";

        private readonly IPlayniteAPI api;
        private readonly LiveState live;
        private readonly ActivityModel model = new ActivityModel();
        private ContentControl host;
        private ActivityRefresh refresh;
        private bool shown;
        private bool preloaded;
        private ActivityHistory latest;
        private readonly MotionPublisher motion;
        private readonly Action<TimeSpan> follow;

        public ActivityScreen(IPlayniteAPI api, LiveState live, MotionPublisher motion, Action<TimeSpan> follow = null)
        {
            this.api = api;
            this.live = live;
            this.motion = motion;
            this.follow = follow;
        }

        public Func<Guid, bool> OpenGame { get; set; }
        public Func<ProfileIdentity> Identity { get; set; }
        public Func<IReadOnlyList<TrophySet>> Trophies { get; set; }
        // Asks for a fresh all-games read on each visit: games read one by one would leave the lists partial.
        public Action TrophiesDue { get; set; }
        public Func<bool> CanFocus { get; set; }
        public event Action FocusMoved;
        public event Action FocusEmpty;

        public bool AtTop => model.AtTop;
        public bool PopupOpen { get; private set; }
        private readonly TrophyPictures pictures = new TrophyPictures();
        public bool HasGames => model.HasGames;

        internal ListBoxItem FocusedElement =>
            model.FocusedView?.ItemContainerGenerator.ContainerFromIndex(model.FocusedIndex) as ListBoxItem;

        public bool CanOpenFocusedGame => FocusedElement?.IsKeyboardFocused == true
            && model.FocusedGame is Guid game && ActivityGame.IsVisible(api.Database.Games.Get(game));

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null) return;
            model.Show(null, DateTime.Now);
            host.Content = model;
            refresh = new ActivityRefresh(window.Dispatcher, Publish);
            window.Closed += (sender, args) => Dispose();
        }

        public void Show(bool visible)
        {
            if (visible == shown) return;
            shown = visible;
            live.ActivityVisibility = shown ? Visibility.Visible : Visibility.Hidden;
            if (!shown)
            {
                preloaded = false;
                ClosePopup();
                refresh?.Hide();
            }
        }

        internal void Preload()
        {
            if (shown || refresh == null) return;
            preloaded = true;
            ReadHistory();
        }

        internal void RefreshAfterEntry()
        {
            TrophiesDue?.Invoke();
            // Idle preloading already started this visit's initial read.
            if (!preloaded) Refresh();
            preloaded = false;
        }

        public void Refresh()
        {
            if (!shown || refresh == null) return;
            ReadHistory();
        }

        private void ReadHistory()
        {
            var source = PlaySessions.Find(api);
            var games = ActivityGame.Capture(api.Database.Games, path => api.Database.GetFullFilePath(path));
            var today = DateTime.Today;
            refresh.Request(() => ActivityHistory.Read(source, games, today));
        }

        public void Focus()
        {
            if (!shown) return;
            if (!HasGames || model.FocusedView != null)
            {
                FocusLine(false);
                return;
            }

            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (shown && CanFocus?.Invoke() != false) FocusLine(false);
            }), DispatcherPriority.Loaded);
        }

        private void FocusLine(bool moved)
        {
            if (!shown) return;
            if (!HasGames)
            {
                FocusEmpty?.Invoke();
                return;
            }

            BindViews();
            var view = model.FocusedView;
            if (view != null)
            {
                view.SelectedIndex = model.FocusedIndex;
                if (FocusedElement == null) view.UpdateLayout();
                if (FocusedElement is ListBoxItem item) item.Focus();
                else
                {
                    view.Focus();
                    if (!moved) FocusLineWhenReady(view, model.FocusedIndex);
                }
            }

            FocusMoved?.Invoke();
        }

        private void FocusLineWhenReady(ListBox view, int index)
        {
            view.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!shown || CanFocus?.Invoke() == false || !view.IsKeyboardFocusWithin
                    || model.FocusedView != view || model.FocusedIndex != index) return;
                FocusedElement?.Focus();
            }), DispatcherPriority.Loaded);
        }

        public bool Handle(ArtemisInput input)
        {
            if (PopupOpen)
            {
                if (input.Kind == InputKind.Press && (input.Action == ArtemisAction.Back || input.Action == ArtemisAction.Confirm)) ClosePopup();
                return true;
            }

            if (!HasGames || (input.Kind != InputKind.Press && input.Kind != InputKind.Repeat)) return true;
            switch (input.Action)
            {
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                case ArtemisAction.JumpToFirst:
                    if (model.Move(input.Action)) FocusLine(true);
                    break;
                case ArtemisAction.Confirm:
                    if (input.Kind == InputKind.Press) Open();
                    break;
            }

            return true;
        }

        public void Dispose()
        {
            refresh?.Dispose();
            refresh = null;
            shown = false;
        }

        // The page is drawn with the trophies read so far; when more of them arrive it is drawn again.
        internal void TrophiesChanged()
        {
            if (latest != null) Publish(latest);
        }

        private void Publish(ActivityHistory history)
        {
            latest = history;
            var now = DateTime.Now;
            var who = Identity?.Invoke();
            var summary = ProfileSummary.Build(history, Trophies?.Invoke(), who?.Level ?? 0, now);
            if (model.AlreadyShowing(history, now.Date, summary.Key) && model.Header.SameAccount(who)) return;
            var focusContent = !HasGames || host.IsKeyboardFocusWithin;
            model.Show(history, now, summary, who);
            if (shown && focusContent && CanFocus?.Invoke() == true) Focus();
        }

        private void BindViews()
        {
            Bind(model.Top, "ArtemisActivityTop");
            Bind(model.Recent, "ArtemisActivityRecent");
            Bind(model.Trophies, "ArtemisActivityTrophies");
            Bind(model.Completed, "ArtemisActivityCompleted");
        }

        private void Bind(ActivityList list, string name)
        {
            if (list.View != null || host == null) return;
            list.View = VisualTree.Named<ListBox>(host, name);
            if (list.View != null) BindFocus(list.View, index => model.Select(list, index));
        }

        private void BindFocus(ListBox view, Action<int> select)
        {
            view.GotKeyboardFocus += (sender, args) =>
            {
                if (!(args.NewFocus is ListBoxItem item)) return;
                var index = view.ItemContainerGenerator.IndexFromContainer(item);
                if (index < 0) return;
                select(index);
                view.SelectedIndex = index;
                FocusMoved?.Invoke();
            };
            view.MouseDoubleClick += (sender, args) =>
            {
                if (args.ChangedButton != MouseButton.Left || !(args.OriginalSource is DependencyObject source)
                    || !(ItemsControl.ContainerFromElement(view, source) is ListBoxItem item)) return;
                item.Focus();
                args.Handled = true;
                Open();
            };
        }

        internal static double SnapOffset(IEnumerable<double> starts, double offset, double top, double bottom,
            double visibleHeight, bool moveUp)
        {
            if (moveUp || top < offset) return top;
            var minimum = Math.Max(offset, bottom - visibleHeight);
            foreach (var start in starts)
                if (start >= minimum) return Math.Min(start, top);
            return top;
        }

        private void ClosePopup()
        {
            if (!PopupOpen) return;
            PopupOpen = false;
            live.TrophyPopup = null;
            FocusMoved?.Invoke();
        }

        private void Open()
        {
            if (FocusedElement?.IsKeyboardFocused != true || !(model.FocusedGame is Guid game)) return;
            if (FocusedElement.DataContext is ActivityLine line && line.Trophy != null)
            {
                var row = new TrophyRow(line.Trophy, false);
                pictures.Load(new[] { row }, host.Dispatcher);
                PopupOpen = true;
                live.TrophyPopupClose = new ActionCommand(ClosePopup);
                live.TrophyPopup = row;
                FocusMoved?.Invoke();
                return;
            }

            if (!ActivityGame.IsVisible(api.Database.Games.Get(game)))
            {
                Refresh();
                return;
            }

            if (OpenGame?.Invoke(game) == true) return;
            if (!ActivityGame.IsVisible(api.Database.Games.Get(game)))
            {
                Refresh();
                return;
            }

            model.OpenFailed();
            Focus();
        }
    }
}
