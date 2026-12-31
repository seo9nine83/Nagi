using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Artemis.Core
{
    public sealed class FriendTile : Observable
    {
        private bool isFocused;
        private int unread;
        private ImageSource art;
        private string line;
        private string offlineLine;

        public FriendTile(SteamFriend friend, FriendFace face, DateTime now)
        {
            Friend = friend;
            Face = face;
            Age(now);
        }

        public SteamFriend Friend { get; }
        public FriendFace Face { get; }
        public string Name => Face.Name;
        public string Line { get => line; private set => Set(ref line, value); }
        public bool InGame => Friend.InGame;
        public bool IsOffline => !Friend.IsOnline;
        public string OfflineLine { get => offlineLine; private set => Set(ref offlineLine, value); }

        internal void Age(DateTime now)
        {
            Line = FriendsText.StateLine(Friend, now);
            OfflineLine = IsOffline ? Words.Capitalized(FriendsText.OfflineLine(Friend, now)) : null;
        }
        public ImageSource Art { get => art; set => Set(ref art, value); }

        public int Unread
        {
            get => unread;
            set
            {
                var hadUnread = HasUnread;
                Set(ref unread, value);
                if (hadUnread != HasUnread) Notify(nameof(HasUnread));
            }
        }

        public bool HasUnread => unread > 0;

        public bool IsFocused
        {
            get => isFocused;
            set => Set(ref isFocused, value);
        }
    }

    public sealed class StatusChoice : Observable
    {
        private bool isFocused;

        public StatusChoice(int status, string label, bool isCurrent)
        {
            Status = status;
            Label = Words.Say(label);
            IsCurrent = isCurrent;
        }

        public int Status { get; }
        public string Label { get; }
        public bool IsCurrent { get; }

        public bool IsFocused
        {
            get => isFocused;
            set => Set(ref isFocused, value);
        }
    }

    public sealed class RecentGameRow : Observable
    {
        private ImageSource picture;
        private bool isFocused;

        public RecentGameRow(RecentGame game, Guid? gameId = null)
        {
            Name = game.Name;
            Line = FriendsText.Hours(game.TwoWeeksMinutes);
            Total = FriendsText.Hours(game.TotalMinutes);
            AppId = game.AppId;
            GameId = gameId;
        }

        public string Name { get; }
        public string Line { get; }
        public string Total { get; }
        public int AppId { get; }
        public Guid? GameId { get; }
        public bool InLibrary => GameId.HasValue;
        public bool CanOpen => InLibrary || AppId > 0;
        public bool ShowName => Picture == null;
        public bool IsFocused { get => isFocused; internal set => Set(ref isFocused, value); }

        public ImageSource Picture
        {
            get => picture;
            set
            {
                if (picture == value) return;
                var showedName = ShowName;
                Set(ref picture, value);
                if (ShowName != showedName) Notify(nameof(ShowName));
            }
        }
    }

    public sealed class FriendProfileView : Observable
    {
        private bool loading;
        private bool failed;
        private bool isPrivate;
        private string facts;
        private IList<RecentGameRow> recent = Array.Empty<RecentGameRow>();
        private int focusIndex = -1;

        public FriendProfileView(FriendTile tile)
        {
            Tile = tile;
        }

        public FriendTile Tile { get; }
        public FriendFace Face => Tile.Face;
        public string Name => Tile.Name;
        public string Line => Tile.Line;
        public bool InGame => Tile.InGame;

        public bool Loading
        {
            get => loading;
            set => Set(ref loading, value);
        }

        public bool Failed
        {
            get => failed;
            set => Set(ref failed, value);
        }

        public bool IsPrivate
        {
            get => isPrivate;
            set => Set(ref isPrivate, value);
        }

        public string Facts
        {
            get => facts;
            set => Set(ref facts, value);
        }

        public IList<RecentGameRow> Recent
        {
            get => recent;
            set
            {
                var previous = FocusedGame;
                if (HasGameFocused) recent[focusIndex].IsFocused = false;
                recent = value;

                var next = -1;
                for (var i = 0; i < recent.Count; i++)
                {
                    if (!recent[i].CanOpen) continue;
                    if (next < 0) next = i;
                    if (previous == null || (previous.AppId > 0
                        ? recent[i].AppId != previous.AppId : recent[i].GameId != previous.GameId)) continue;
                    next = i;
                    break;
                }

                SetFocus(next);
                Notify(nameof(Recent));
                Notify(nameof(HasRecent));
            }
        }

        public bool HasRecent => recent.Count > 0;
        public int FocusIndex => focusIndex;
        public bool HasGameFocused => focusIndex >= 0;
        public RecentGameRow FocusedGame => HasGameFocused ? recent[focusIndex] : null;
        public HintPlace HintPlace => Failed ? HintPlace.FriendProfileFailed
            : !HasGameFocused ? HintPlace.FriendProfile
            : FocusedGame.InLibrary ? HintPlace.FriendProfileGame : HintPlace.FriendProfileStoreGame;

        public void MoveFocus(bool down)
        {
            if (!HasGameFocused) return;
            var direction = down ? 1 : -1;
            for (var i = focusIndex + direction; i >= 0 && i < recent.Count; i += direction)
            {
                if (!recent[i].CanOpen) continue;
                recent[focusIndex].IsFocused = false;
                SetFocus(i);
                return;
            }
        }

        private void SetFocus(int index)
        {
            var hadGameFocused = HasGameFocused;
            if (index >= 0) recent[index].IsFocused = true;
            Set(ref focusIndex, index, nameof(FocusIndex));
            if (HasGameFocused != hadGameFocused) Notify(nameof(HasGameFocused));
        }
    }

    public enum FriendsFocus { Button, Me, Tile }

    public sealed class FriendsModel : Observable
    {
        private bool signedIn;
        private string message;
        private bool hasButton;
        private bool buttonFocused;
        private FriendFace me;
        private string myName;
        private string myStatus;
        private bool meFocused;
        private string summary;
        private string notice;
        private bool statusOpen;
        private IReadOnlyList<StatusChoice> statuses = new StatusChoice[0];
        private FriendProfileView profile;
        private bool active;
        private bool inDetail;
        private bool onlineOnly;
        private int total;

        private static string T(string english, string spanish) =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? spanish : english;

        public bool InDetail { get => inDetail; set => Set(ref inDetail, value); }
        public bool OnlineOnly { get => onlineOnly; internal set => Set(ref onlineOnly, value); }
        public string AllLabel => T("All", "Todos");
        public string OnlineLabel => T("Online", "En línea");
        public string Count => string.Format(T("{0} ONLINE OF {1} FRIENDS", "{0} EN LÍNEA DE {1} AMIGOS"), Playing.Count + Online.Count, total);
        public Visibility CountVisibility => SignedIn && total > 0 ? Visibility.Visible : Visibility.Collapsed;
        public ICommand Close { get; internal set; }
        public ICommand ShowAll { get; internal set; }
        public ICommand ShowOnline { get; internal set; }

        public bool SignedIn { get => signedIn; set => Set(ref signedIn, value); }
        public string Message { get => message; set => Set(ref message, value); }
        public bool HasButton { get => hasButton; set => Set(ref hasButton, value); }
        public string ButtonLabel => Words.Say("ArtemisCoreTextSignIn");
        public bool ButtonFocused { get => buttonFocused; set => Set(ref buttonFocused, value); }
        public FriendFace Me { get => me; set => Set(ref me, value); }
        public string Title => Words.Say("ArtemisCoreTextFriends");
        public string MyName { get => myName; set => Set(ref myName, value); }
        public string MyStatus { get => myStatus; set => Set(ref myStatus, value); }
        public bool MeFocused { get => meFocused; set => Set(ref meFocused, value); }
        public string Summary { get => summary; set => Set(ref summary, value); }
        public string Notice { get => notice; set => Set(ref notice, value); }
        public IReadOnlyList<FriendTile> Tiles { get; private set; } = Array.Empty<FriendTile>();
        public IReadOnlyList<FriendTile> Playing { get; private set; } = Array.Empty<FriendTile>();
        public IReadOnlyList<FriendTile> Online { get; private set; } = Array.Empty<FriendTile>();
        public IReadOnlyList<FriendTile> Offline { get; private set; } = Array.Empty<FriendTile>();
        public bool HasPlaying => Playing.Count > 0;
        public bool HasOnline => Online.Count > 0;
        public bool HasOffline => Offline.Count > 0;
        public string PlayingHeading => Words.Say("ArtemisCoreTextInGame0", Playing.Count);
        public string OnlineHeading => Words.Say("ArtemisCoreTextOnline0", Online.Count);
        public string OfflineHeading => Words.Say("ArtemisCoreTextOffline0", Offline.Count);
        public bool StatusOpen { get => statusOpen; set => Set(ref statusOpen, value); }
        public IReadOnlyList<StatusChoice> Statuses { get => statuses; set => Set(ref statuses, value); }

        public FriendProfileView Profile
        {
            get => profile;
            set
            {
                Set(ref profile, value);
                Notify(nameof(ProfileOpen));
            }
        }

        public bool ProfileOpen => profile != null;

        public void SetTiles(IEnumerable<FriendTile> friends)
        {
            var groups = friends.ToLookup(tile => tile.IsOffline);
            Playing = groups[false].Where(tile => tile.InGame).ToArray();
            Online = groups[false].Where(tile => !tile.InGame).ToArray();
            Offline = groups[true].ToArray();
            Tiles = Playing.Concat(Online).Concat(OnlineOnly ? Enumerable.Empty<FriendTile>() : Offline).ToArray();
            total = Playing.Count + Online.Count + Offline.Count;
            Notify(nameof(Count));
            Notify(nameof(CountVisibility));

            Notify(nameof(Tiles));
            Notify(nameof(Playing));
            Notify(nameof(Online));
            Notify(nameof(Offline));
            Notify(nameof(HasPlaying));
            Notify(nameof(HasOnline));
            Notify(nameof(HasOffline));
            Notify(nameof(PlayingHeading));
            Notify(nameof(OnlineHeading));
            Notify(nameof(OfflineHeading));
        }

        public int RestoreFocus(ulong rememberedFriend, int previousIndex)
        {
            for (var i = 0; i < Tiles.Count; i++)
                if (Tiles[i].Friend.SteamId == rememberedFriend) return i;

            return Math.Min(previousIndex, Math.Max(0, Tiles.Count - 1));
        }

        // Focus marks show only while the section has keyboard focus, not while the top bar does.
        public bool Active { get => active; set => Set(ref active, value); }
    }

    // The Friends section (ArtemisFriendsHost, shown through ArtemisLive.FriendsVisibility): the player's own card with their Steam
    // status, then their friends as tiles. A on a friend opens their profile over the section; A on the card opens the
    // status list. Focus is drawn from the model; the host's ArtemisFriendsFocus holds keyboard focus.
    public sealed class FriendsScreen
    {
        public const string HostName = "ArtemisFriendsHost";
        public const string FocusName = "ArtemisFriendsFocus";
        public const string ListName = "ArtemisFriendsList";
        private const string PanelName = "ArtemisFriendsPanel";
        private const string ShadeName = "ArtemisFriendsShade";
        private const double PanelWidth = 480;
        private const int RecentShown = 3;

        public static readonly int[] StatusOrder = { SteamRules.Online, SteamRules.Away, SteamRules.Invisible, SteamRules.Offline };
        private static readonly string[] StatusLabels = { "ArtemisCoreTextOnline", "ArtemisCoreTextAway", "ArtemisCoreTextInvisible", "ArtemisCoreTextOffline" };

        private readonly LiveState live;
        private readonly SteamAccount steam;
        private readonly FriendsOnGames names;
        private readonly SteamLibraryIndex steamLibrary;
        private readonly FriendTileArt tileArt;
        private readonly PictureCache<Task<ImageSource>> profileBackgrounds = new PictureCache<Task<ImageSource>>(32);
        private readonly FriendsModel model = new FriendsModel();
        internal FriendsModel Model => model;
        private ContentControl host;
        private FrameworkElement focusElement;
        private FriendsFocus focus = FriendsFocus.Tile;
        private FriendTile focusedTile;
        private int tileIndex;
        private ulong rememberedFriend;
        private int statusIndex;
        private bool awaitingRefresh;
        private string shownSignature;
        private OverlayMotion transition;
        private Action unblur;
        private DispatcherTimer profileDelay;

        public FriendsScreen(LiveState live, SteamAccount steam, FriendsOnGames names, SteamLibraryIndex steamLibrary)
        {
            this.live = live;
            this.steam = steam;
            this.names = names;
            this.steamLibrary = steamLibrary;
            tileArt = new FriendTileArt(id => Task.Run<ImageSource>(() => ArtLoader.Decode(steamLibrary.Find(id)?.BackgroundPath, 720)), HeaderArt);
            live.FriendsVisibility = Visibility.Collapsed;
            model.Close = new ActionCommand(() => CloseRequested?.Invoke());
            model.ShowAll = new ActionCommand(() => Filter(false));
            model.ShowOnline = new ActionCommand(() => Filter(true));
            steam.Connection.Changed += () => Refresh(false);
            steam.Chat.Changed += ShowUnread;
            steam.Connection.LoginChanged += () =>
            {
                Close();
                Refresh(true);
            };
        }

        public event Action SignInRequested;

        public event Action<ulong> ChatRequested;

        public event Action<Guid> GameRequested;
        public event Action<RecentGameRow> StoreGameRequested;

        public event Action FocusMoved;

        public event Action CloseRequested;

        public bool IsShown { get; private set; }

        public bool AtTop => !model.InDetail && !model.StatusOpen && focus != FriendsFocus.Tile;

        public HintPlace HintPlace
        {
            get
            {
                if (model.InDetail && model.ProfileOpen) return model.Profile.HintPlace;
                if (model.StatusOpen) return HintPlace.FriendStatus;
                switch (focus)
                {
                    case FriendsFocus.Button: return model.HasButton ? HintPlace.FriendsSignIn : HintPlace.None;
                    case FriendsFocus.Me: return HintPlace.FriendsMe;
                    default: return model.Tiles.Count > 0 ? HintPlace.Friends : HintPlace.None;
                }
            }
        }

        public void Attach(Window window, MotionPublisher motion = null)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null)
            {
                ArtemisLog.Info($"Friends: the theme has no {HostName}");
                return;
            }

            host.Content = model;
            if (motion != null) transition = new OverlayMotion(motion, host, () => live.FriendsVisibility = Visibility.Hidden);
        }

        private void FindFocusElement()
        {
            var found = host == null ? null : VisualTree.Named<FrameworkElement>(host, FocusName);
            if (found == null || found == focusElement) return;
            focusElement = found;
            focusElement.IsKeyboardFocusWithinChanged += (s, e) => model.Active = focusElement.IsKeyboardFocusWithin;
        }

        public void Show(bool shown)
        {
            if (IsShown == shown) return;
            IsShown = shown;
            awaitingRefresh = shown;
            if (shown)
            {
                live.FriendsVisibility = Visibility.Visible;
                unblur?.Invoke();
                unblur = Backdrop.Blur(host);
                Slide();
                return;
            }

            profileDelay?.Stop();
            unblur?.Invoke();
            unblur = null;
            Close();
            if (transition != null) transition.Hide();
            else live.FriendsVisibility = Visibility.Hidden;
        }

        // The panel comes in from the right; the first time, its template applies first.
        private void Slide()
        {
            if (transition == null) return;
            host.UpdateLayout();
            var panel = VisualTree.Named<FrameworkElement>(host, PanelName);
            transition.Show(panel, x: PanelWidth, shade: VisualTree.Named<FrameworkElement>(host, ShadeName));
        }

        // Rebuilding every tile is what made Friends slow to slide in, so an unchanged list keeps its tiles and only their
        // times and unread marks move on.
        internal void RefreshAfterSwitch()
        {
            awaitingRefresh = false;
            if (shownSignature == null || shownSignature != CurrentSignature())
            {
                Refresh(true);
                return;
            }

            var now = DateTime.Now;
            foreach (var tile in model.Tiles) tile.Age(now);
            ShowUnread();
            ShowFocus();
        }

        // Coming from another section the template may not be applied yet, so the focus waits for it.
        public void Focus()
        {
            FindFocusElement();
            if (focusElement == null)
            {
                host?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsShown) return;
                    FindFocusElement();
                    if (focusElement != null) Focus();
                }), DispatcherPriority.Loaded);
                return;
            }

            focusElement.Focus();
            Keyboard.Focus(focusElement);
            ShowFocus();
        }

        private void Close()
        {
            model.StatusOpen = false;
            model.InDetail = false;
            model.Profile = null;
        }

        public bool Handle(ArtemisInput input)
        {
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            if (input.Action == ArtemisAction.QuickMenu) return false;
            if (model.InDetail && model.ProfileOpen) HandleProfile(model.Profile, input.Action, press);
            else if (model.StatusOpen) HandleStatus(input.Action, press);
            else HandleSection(input.Action, press);
            return true;
        }

        private void HandleSection(ArtemisAction action, bool press)
        {
            switch (action)
            {
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    Move(action);
                    break;
                case ArtemisAction.Back:
                    if (press) CloseRequested?.Invoke();
                    break;
                case ArtemisAction.PreviousTab:
                case ArtemisAction.NextTab:
                    if (press) Filter(action == ArtemisAction.NextTab);
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (focus == FriendsFocus.Button && model.HasButton) SignInRequested?.Invoke();
                    else if (focus == FriendsFocus.Me) OpenStatus();
                    else if (focus == FriendsFocus.Tile && tileIndex < model.Tiles.Count) OpenProfile(model.Tiles[tileIndex]);
                    break;
                case ArtemisAction.GameMenu:
                    if (press && focus == FriendsFocus.Tile && tileIndex < model.Tiles.Count) ChatRequested?.Invoke(model.Tiles[tileIndex].Friend.SteamId);
                    break;
            }
        }

        private void Move(ArtemisAction action)
        {
            var count = model.Tiles.Count;
            if (focus == FriendsFocus.Me)
            {
                if (action != ArtemisAction.MoveDown || count == 0) return;
                focus = FriendsFocus.Tile;
                tileIndex = Math.Min(tileIndex, count - 1);
            }
            else if (focus == FriendsFocus.Tile)
            {
                if (action == ArtemisAction.MoveDown) tileIndex = Math.Max(0, Math.Min(tileIndex + 1, count - 1));
                else if (tileIndex > 0) tileIndex--;
                else if (model.SignedIn) focus = FriendsFocus.Me;
            }
            else return;

            ShowFocus();
        }

        private void HandleStatus(ArtemisAction action, bool press)
        {
            switch (action)
            {
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    statusIndex = Math.Max(0, Math.Min(model.Statuses.Count - 1, statusIndex + (action == ArtemisAction.MoveDown ? 1 : -1)));
                    ShowFocus();
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    SetStatus(model.Statuses[statusIndex].Status);
                    model.StatusOpen = false;
                    ShowFocus();
                    break;
                case ArtemisAction.Back:
                    if (!press) break;
                    model.StatusOpen = false;
                    ShowFocus();
                    break;
            }
        }

        public void HandleProfile(FriendProfileView profile, ArtemisAction action, bool press)
        {
            if (action == ArtemisAction.MoveUp || action == ArtemisAction.MoveDown)
            {
                profile.MoveFocus(action == ArtemisAction.MoveDown);
                FocusMoved?.Invoke();
                return;
            }

            if (!press) return;
            switch (action)
            {
                case ArtemisAction.Back:
                    model.InDetail = false;
                    ShowFocus();
                    break;
                case ArtemisAction.GameMenu:
                    ChatRequested?.Invoke(profile.Tile.Friend.SteamId);
                    break;
                case ArtemisAction.Confirm:
                    if (profile.Failed)
                    {
                        steam.Profiles.Load(profile.Tile.Friend.SteamId, true);
                        FillProfile(profile);
                        FocusMoved?.Invoke();
                    }
                    else if (profile.FocusedGame is RecentGameRow game)
                    {
                        if (game.GameId is Guid gameId) GameRequested?.Invoke(gameId);
                        else StoreGameRequested?.Invoke(game);
                    }
                    break;
            }
        }

        private void OpenStatus()
        {
            var chosen = steam.Connection.ChosenStatus;
            model.Statuses = StatusOrder.Select((s, i) => new StatusChoice(s, StatusLabels[i], s == chosen)).ToList();
            statusIndex = Math.Max(0, Array.IndexOf(StatusOrder, chosen));
            model.StatusOpen = true;
            ShowFocus();
        }

        private void SetStatus(int status)
        {
            var name = Words.English(StatusLabels[Array.IndexOf(StatusOrder, status)]).ToLowerInvariant();
            ArtemisLog.Info("Friends: status " + name);
            if (Process.GetProcessesByName("steam").Length > 0)
            {
                try
                {
                    Process.Start("steam://friends/status/" + name);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
                {
                    ArtemisLog.Info("Friends: Steam desktop's status could not be set (" + e.GetType().Name + ")");
                }
            }

            steam.Connection.SetStatus(status);
            Refresh(true);
        }

        private void Filter(bool onlineOnly)
        {
            if (model.OnlineOnly == onlineOnly) return;
            model.OnlineOnly = onlineOnly;
            model.InDetail = false;
            Refresh(true);
        }

        private void OpenProfile(FriendTile tile)
        {
            ShowDetail(tile);
            profileDelay?.Stop();
            steam.Profiles.Load(tile.Friend.SteamId);
            FillProfile(model.Profile);
            model.InDetail = true;
            FocusMoved?.Invoke();
        }

        // The focused friend's details sit under the list; Steam is asked once the focus rests on them.
        private void ShowDetail(FriendTile tile)
        {
            var old = model.Profile;
            if (tile == null)
            {
                if (model.InDetail) return;
                model.Profile = null;
                return;
            }

            if (old != null && old.Tile == tile) return;
            var view = new FriendProfileView(tile);
            if (old != null && old.Tile.Friend.SteamId == tile.Friend.SteamId) view.Recent = old.Recent;
            else model.InDetail = false;
            FillProfile(view);
            model.Profile = view;
            if (host == null) return;
            if (profileDelay == null)
            {
                profileDelay = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
                profileDelay.Tick += (s, e) =>
                {
                    profileDelay.Stop();
                    if (!IsShown || model.Profile == null) return;
                    steam.Profiles.Load(model.Profile.Tile.Friend.SteamId);
                    FillProfile(model.Profile);
                };
            }

            profileDelay.Stop();
            profileDelay.Start();
        }

        private void FillProfile(FriendProfileView view)
        {
            var id = view.Tile.Friend.SteamId;
            var profile = steam.Profiles.For(id);
            var loading = steam.Profiles.Loading(id);
            view.Loading = loading;
            view.Failed = !loading && profile != null && profile.Failed;
            var facts = new List<string>();
            if (profile != null && !profile.Failed && profile.Public)
            {
                facts.Add(Words.Say("ArtemisCoreTextLevel0", profile.Level));
                facts.Add(Words.Count(profile.Badges, "ArtemisCoreText0Badge", "ArtemisCoreText0Badges"));
            }

            var since = steam.Profiles.FriendsSince(id);
            if (since != null) facts.Add(Words.Say("ArtemisCoreTextFriendsSince0", Dates.Day(since.Value.ToLocalTime(), DateTime.Now)));
            view.Facts = facts.Count == 0 ? null : string.Join(" · ", facts);
            view.IsPrivate = profile != null && !profile.Failed && !profile.Public;
            view.Recent = profile == null || profile.Failed ? new List<RecentGameRow>() : profile.Recent.Take(RecentShown).Select(RowFor).ToList();
        }

        private RecentGameRow RowFor(RecentGame game)
        {
            var libraryGame = game.AppId > 0 ? steamLibrary.Find((uint)game.AppId) : null;
            var row = new RecentGameRow(game, libraryGame?.GameId);
            if (!string.IsNullOrEmpty(libraryGame?.BackgroundPath))
                LoadProfileBackground(row, game.AppId, libraryGame.BackgroundPath);

            var header = game.AppId > 0 ? steam.AppDetails.Header((uint)game.AppId) : null;
            if (header != null)
            {
                var picture = steam.Headers.Get(header, ready => row.Picture = ready);
                if (picture != null) row.Picture = picture;
            }

            return row;
        }

        private async void LoadProfileBackground(RecentGameRow row, int appId, string path)
        {
            var key = appId + "|" + path;
            var loading = profileBackgrounds.Get(key);
            if (loading == null || loading.IsCompleted && (loading.Status != TaskStatus.RanToCompletion || loading.Result == null))
            {
                loading = Task.Run<ImageSource>(() => ArtLoader.Decode(path, 330));
                profileBackgrounds.Add(key, loading);
            }

            try
            {
                var picture = await loading;
                if (row.ShowName) row.Picture = picture;
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"Friends: could not load profile art for {appId} ({error.GetType().Name})");
            }
        }

        private async Task<ImageSource> HeaderArt(uint appId)
        {
            var header = steam.AppDetails.Header(appId) ?? (await steam.AppDetails.DetailAsync(appId))?.Header;
            return header == null ? null : await steam.Headers.GetAsync(header);
        }

        private async void LoadTileArt(FriendTile tile)
        {
            try
            {
                tile.Art = await tileArt.Get(tile.Friend.AppId);
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"Friends: could not load art for {tile.Friend.AppId} ({error.GetType().Name})");
            }
        }

        private void Refresh(bool force)
        {
            if (awaitingRefresh || (!IsShown && !force)) return;
            var friends = Friends();
            var state = steam.Connection.State;
            var signature = Signature(friends);
            if (!force && signature == shownSignature)
            {
                if (model.ProfileOpen)
                {
                    var previousHint = model.Profile.HintPlace;
                    FillProfile(model.Profile);
                    if (model.Profile.HintPlace != previousHint) FocusMoved?.Invoke();
                }

                return;
            }

            shownSignature = signature;
            var now = DateTime.Now;
            model.SignedIn = steam.SignedIn;
            if (!steam.SignedIn)
            {
                model.SetTiles(Array.Empty<FriendTile>());
                model.Me = null;
                model.Message = Words.Say("ArtemisCoreTextSignInToSteamToSeeYourFriends");
                model.HasButton = true;
                model.Summary = null;
                model.Notice = null;
                focus = FriendsFocus.Button;
                ShowFocus();
                return;
            }

            model.HasButton = false;
            var self = steam.Friends.Self();
            model.Me = self == null ? null : new FriendFace(self, steam.Avatars, FriendFace.RingOfStatus(steam.Connection.ChosenStatus));
            model.MyName = self?.Name ?? steam.Connection.Login?.AccountName;
            var chosen = steam.Connection.ChosenStatus;
            model.MyStatus = Words.Say(StatusLabels[Math.Max(0, Array.IndexOf(StatusOrder, chosen))]);
            foreach (var friend in friends.Where(f => f.InGame)) friend.GameName = names.GameNameOf(friend);
            model.SetTiles(friends.Select(f => new FriendTile(f, new FriendFace(f, steam.Avatars), now)));
            foreach (var tile in model.Playing.Where(t => t.Friend.AppId != 0)) LoadTileArt(tile);
            ShowUnread();
            model.Summary = friends.Count == 0 ? null : FriendsText.Summary(friends);
            var hiding = SteamRules.ForSession(chosen) < 0;
            model.Notice = state == SteamState.Reconnecting ? Words.Say("ArtemisCoreTextReconnectingToSteam")
                : hiding ? Words.Say("ArtemisCoreTextFriendsStatusesAreHiddenWhileYouAre0", model.MyStatus) : null;
            model.Message = !steam.Friends.HasList ? Words.Say("ArtemisCoreTextLoadingFriends") : friends.Count == 0 ? Words.Say("ArtemisCoreTextNoFriendsOnSteamYet") : null;
            tileIndex = model.RestoreFocus(rememberedFriend, tileIndex);
            if (focus == FriendsFocus.Button || focus == FriendsFocus.Tile && model.Tiles.Count == 0) focus = model.Tiles.Count == 0 ? FriendsFocus.Me : FriendsFocus.Tile;
            ShowFocus();
        }

        private void ShowUnread()
        {
            foreach (var tile in model.Tiles) tile.Unread = steam.Chat.Unread(tile.Friend.SteamId);
        }

        private List<SteamFriend> Friends() => steam.SignedIn ? steam.Friends.List() : new List<SteamFriend>();

        private string CurrentSignature() => Signature(Friends());

        private string Signature(List<SteamFriend> friends)
        {
            var self = steam.SignedIn ? steam.Friends.Self() : null;
            return steam.SignedIn + "|" + steam.Friends.HasList + "|" + steam.Connection.State + "|" + steam.Connection.ChosenStatus + "|" + self?.Name + ":" + self?.AvatarUrl + "|"
                + string.Join(";", friends.Select(f => f.SteamId + ":" + f.Name + ":" + f.State + ":" + f.StateKnown + ":" + f.AppId + ":" + f.GameName + ":" + f.AvatarUrl + ":" + f.LastOnline?.Ticks));
        }

        private void ShowFocus()
        {
            var tile = focus == FriendsFocus.Tile ? model.Tiles.ElementAtOrDefault(tileIndex) : null;
            if (model.SignedIn || model.Tiles.Count == 0) ShowDetail(tile ?? model.Tiles.ElementAtOrDefault(tileIndex));
            if (tile != null) rememberedFriend = tile.Friend.SteamId;
            if (focusedTile != tile)
            {
                if (focusedTile != null) focusedTile.IsFocused = false;
                focusedTile = tile;
                if (tile != null) tile.IsFocused = true;
            }
            model.ButtonFocused = focus == FriendsFocus.Button;
            model.MeFocused = focus == FriendsFocus.Me && !model.StatusOpen;
            for (var i = 0; i < model.Statuses.Count; i++) model.Statuses[i].IsFocused = i == statusIndex;
            BringIntoView();
            FocusMoved?.Invoke();
        }

        private void BringIntoView()
        {
            if (host == null || focus != FriendsFocus.Tile || tileIndex >= model.Tiles.Count) return;
            host.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsShown || focus != FriendsFocus.Tile || tileIndex >= model.Tiles.Count) return;
                var list = VisualTree.Named<ItemsControl>(host, ListName);
                if (list?.ItemContainerGenerator.ContainerFromIndex(tileIndex) is FrameworkElement row) row.BringIntoView();
            }), DispatcherPriority.Loaded);
        }
    }
}
