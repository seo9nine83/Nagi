using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Artemis.Core
{
    public sealed class ActionCommand : ICommand
    {
        private readonly Action run;

        public ActionCommand(Action run) => this.run = run;

        public event EventHandler CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter) => run();
    }

    public sealed class SectionItem : Observable
    {
        private bool isCurrent;

        public SectionItem(ArtemisScreen screen, string label, Action<ArtemisScreen> pick)
        {
            Screen = screen;
            Label = Words.Say(label);
            Pick = new ActionCommand(() => pick(screen));
        }

        public ArtemisScreen Screen { get; }

        public string Label { get; }

        public ICommand Pick { get; }

        public bool IsCurrent
        {
            get => isCurrent;
            set => Set(ref isCurrent, value);
        }
    }

    public sealed class TopBar
    {
        public const string ElementName = "ArtemisTopBar";

        private readonly ResourceDictionary resources;
        private readonly LiveState live;
        private readonly SectionItem[] sections;
        private ArtemisScreen[] visibleOrder = SectionOrder;
        private readonly DispatcherTimer clock;
        private bool clockOn = true;
        private bool batteryShown;
        private int? friendsOnline;

        private static readonly ArtemisScreen[] SectionOrder =
            { ArtemisScreen.Hub, ArtemisScreen.Home, ArtemisScreen.Library, ArtemisScreen.Collections, ArtemisScreen.Friends, ArtemisScreen.Trophies, ArtemisScreen.News, ArtemisScreen.Store, ArtemisScreen.Activity };

        // The sections with a tab, Activity last. The others have their own button: the trophy and the friends pill.
        private static bool HasTab(ArtemisScreen screen) =>
            screen == ArtemisScreen.Hub || screen == ArtemisScreen.Home || screen == ArtemisScreen.Library || screen == ArtemisScreen.Collections || screen == ArtemisScreen.News || screen == ArtemisScreen.Store
            || screen == ArtemisScreen.Activity;

        public static string Name(ArtemisScreen screen) => Words.Say(SectionKey(screen));

        private static string SectionKey(ArtemisScreen screen)
        {
            switch (screen)
            {
                case ArtemisScreen.Home: return "ArtemisCoreTextHome";
                case ArtemisScreen.Library: return "ArtemisCoreTextLibrary";
                case ArtemisScreen.Friends: return "ArtemisCoreTextFriends";
                case ArtemisScreen.Trophies: return "ArtemisCoreTextAchievements";
                case ArtemisScreen.Store: return "ArtemisCoreTextStore";
                case ArtemisScreen.Activity: return "ArtemisCoreTextActivity";
                case ArtemisScreen.News: return "ArtemisCoreTextNews";
                case ArtemisScreen.Collections: return "ArtemisCoreTextCollections";
                case ArtemisScreen.Hub: return "ArtemisCoreTextHub";
                default: return screen.ToString();
            }
        }

        public TopBar(ResourceDictionary resources, LiveState live, Dispatcher dispatcher)
        {
            this.resources = resources;
            this.live = live;
            sections = SectionOrder.Select(screen => new SectionItem(screen, SectionKey(screen), Pick)).ToArray();
            PublishTabs();
            ResourceWriter.Set(resources, "ArtemisActivityOpen", new ActionCommand(() => Pick(ArtemisScreen.Activity)));
            ResourceWriter.Set(resources, "ArtemisAchievementsOpen", new ActionCommand(() => Pick(ArtemisScreen.Trophies)));
            ResourceWriter.Set(resources, "ArtemisUserInitial", InitialOf(Environment.UserName));
            ResourceWriter.Set(resources, "ArtemisFriendsPillOpen", new ActionCommand(() =>
            {
                if (IsVisible(ArtemisScreen.Friends)) FriendsRequested?.Invoke();
            }));
            ShowFriends(null);
            ShowUnread(0);
            clock = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            clock.Tick += (s, e) => Tick();
        }

        public event Action<ArtemisScreen> Picked;

        // The pill opens Friends over whatever section is showing.
        public event Action FriendsRequested;

        internal IEnumerable<ArtemisScreen> VisibleSections => visibleOrder;

        internal bool IsVisible(ArtemisScreen screen) => Array.IndexOf(visibleOrder, screen) >= 0;

        private void Pick(ArtemisScreen screen)
        {
            if (IsVisible(screen)) Picked?.Invoke(screen);
        }

        public void SetCurrent(ArtemisScreen screen)
        {
            foreach (var section in sections) section.IsCurrent = section.Screen == screen;
        }

        // LT and RT stop at the first and last section instead of wrapping.
        public ArtemisScreen Step(ArtemisScreen from, int by) =>
            HasTab(from) ? StepIn(visibleOrder.Where(HasTab).ToArray(), from, by) : ArtemisScreen.Home;

        public static ArtemisScreen StepIn(IList<ArtemisScreen> order, ArtemisScreen from, int by)
        {
            var at = order.IndexOf(from);
            if (at < 0) return from;
            return order[Math.Max(0, Math.Min(order.Count - 1, at + by))];
        }

        public int Direction(ArtemisScreen from, ArtemisScreen to) =>
            Math.Sign(Array.IndexOf(SectionOrder, to) - Array.IndexOf(SectionOrder, from));

        internal static ArtemisScreen[] VisibleOrder(ArtemisSettings settings) =>
            SectionOrder.Where(screen => IsEnabled(screen, settings)).ToArray();

        private static bool IsEnabled(ArtemisScreen screen, ArtemisSettings settings)
        {
            switch (screen)
            {
                case ArtemisScreen.Friends: return settings.ShowFriendsSection;
                case ArtemisScreen.Trophies: return settings.ShowAchievementsSection;
                case ArtemisScreen.Store: return settings.ShowStoreSection;
                case ArtemisScreen.Activity: return settings.ShowActivitySection;
                case ArtemisScreen.News: return settings.ShowNewsSection;
                default: return true;
            }
        }

        public void Apply(ArtemisSettings settings)
        {
            var order = VisibleOrder(settings);
            if (!visibleOrder.SequenceEqual(order))
            {
                visibleOrder = order;
                PublishTabs();
            }

            PublishFriendsVisibility();
            ResourceWriter.Set(resources, "ArtemisAchievementsButtonVisibility", Shown(ArtemisScreen.Trophies));
            clockOn = settings.Clock;
            live.ClockVisibility = clockOn ? Visibility.Visible : Visibility.Collapsed;
            PublishStatus();
            Tick();
        }

        private Visibility Shown(ArtemisScreen screen) => IsVisible(screen) ? Visibility.Visible : Visibility.Collapsed;

        private void PublishTabs()
        {
            var tabs = sections.Where(section => HasTab(section.Screen) && IsVisible(section.Screen)).ToList();
            ResourceWriter.Set(resources, "ArtemisSections", tabs.ToArray());
        }

        // The signed-in Steam account's picture, over the profile's own; null leaves the profile's.
        public void ShowSteamPicture(System.Windows.Media.ImageSource picture) =>
            ResourceWriter.Set(resources, "ArtemisSteamPicture", picture);

        // Null hides the pill: signed out of Steam, or the friend list not there yet.
        public void ShowFriends(int? online)
        {
            friendsOnline = online;
            PublishFriendsVisibility();
            live.FriendsOnlineText = (online ?? 0).ToString(Words.Culture);
            live.FriendsOnlineDot = online > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PublishFriendsVisibility() =>
            live.FriendsPillVisibility = friendsOnline.HasValue && IsVisible(ArtemisScreen.Friends)
                ? Visibility.Visible : Visibility.Collapsed;

        public void ShowUnread(int friends)
        {
            live.FriendsUnreadText = friends.ToString(Words.Culture);
            live.FriendsUnreadVisibility = friends > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowBattery(bool shown)
        {
            batteryShown = shown;
            PublishStatus();
        }

        private void PublishStatus() => live.StatusVisibility = clockOn || batteryShown ? Visibility.Visible : Visibility.Collapsed;

        public static string InitialOf(string userName) =>
            string.IsNullOrWhiteSpace(userName) ? "?" : userName.Trim().Substring(0, 1).ToUpper(CultureInfo.CurrentCulture);

        // Playnite sets the thread culture to its own language, which loses the user's Windows time format (12 or 24
        // hours, AM/PM marks); the user's locale with its overrides brings it back.
        public static CultureInfo WindowsCulture()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\International"))
                {
                    if (key?.GetValue("LocaleName") is string name && name.Length > 0) return new CultureInfo(name, true);
                }
            }
            catch (Exception error) when (error is CultureNotFoundException || error is System.Security.SecurityException)
            {
            }

            return CultureInfo.CurrentCulture;
        }

        public static string ClockText(DateTime now, CultureInfo culture) => now.ToString(culture.DateTimeFormat.ShortTimePattern, culture);

        private void Tick()
        {
            clock.Stop();
            if (!clockOn) return;
            var now = DateTime.Now;
            live.ClockText = ClockText(now, WindowsCulture());
            clock.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond) + TimeSpan.FromMilliseconds(50);
            clock.Start();
        }
    }
}
