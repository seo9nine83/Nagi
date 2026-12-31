using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace Artemis.Core
{
    public enum RowKind { Switch, Choice, Slider, Link, Entry, Info, Action }

    public sealed class SettingOption
    {
        private readonly Func<string> shown;

        public SettingOption(object value, string label, Func<string> shown = null)
        {
            Value = value;
            LabelKey = label;
            this.shown = shown;
        }

        public object Value { get; }

        public string Key => Words.English(LabelKey);
        internal string LabelKey { get; }

        public string Label => shown?.Invoke() ?? Words.Say(LabelKey);
    }

    public sealed class SettingRow : Observable
    {
        private static readonly ArtemisSettings Defaults = new ArtemisSettings();

        private readonly Func<object, object> get;
        private readonly Action<object, object> set;
        private object value;
        private string valueText;
        private bool isChanged;
        private bool isEnabled = true;
        private bool isFocused;
        private double fill;

        private readonly string baseDescription;
        private string description;

        private SettingRow(string label, string description, RowKind kind, Func<object, object> get, Action<object, object> set)
        {
            LabelKey = label;
            baseDescription = description;
            this.description = description;
            Kind = kind;
            this.get = get;
            this.set = set;
        }

        internal static SettingRow ForSource<T>(string label, string description, RowKind kind, T source,
            Func<T, object> get, Action<T, object> set, SettingOption[] options, bool restart)
        {
            return new SettingRow(label, description, kind, s => get((T)s), (s, v) => set((T)s, v))
            {
                Options = options ?? new SettingOption[0], openingValue = get(source), external = true, RestartNeeded = restart
            };
        }

        internal Func<object, string> UnlistedLabel { get; set; }
        private bool external;
        private object openingValue;
        internal Func<bool> Visible { get; set; }
        internal Func<ArtemisSettings, bool> EnabledWhen { get; set; }
        public bool RestartNeeded { get; private set; }
        public bool ShowRestartNote => RestartNeeded && IsChanged;
        public string RestartNote => Words.Say("ArtemisCoreTextAppliesAfterPlayniteRestarts");

        public static SettingRow Switch(string label, string description, Func<ArtemisSettings, bool> get, Action<ArtemisSettings, bool> set,
            Func<ArtemisSettings, bool> enabledWhen = null) =>
            new SettingRow(label, description, RowKind.Switch, s => get((ArtemisSettings)s), (s, v) => set((ArtemisSettings)s, (bool)v))
            { EnabledWhen = enabledWhen };

        public static SettingRow Choice<T>(string label, string description, Func<ArtemisSettings, T> get, Action<ArtemisSettings, T> set,
            params SettingOption[] options) =>
            new SettingRow(label, description, RowKind.Choice, s => get((ArtemisSettings)s), (s, v) => set((ArtemisSettings)s, (T)v)) { Options = options };

        public static SettingRow Slider(string label, string description, Func<ArtemisSettings, int> get, Action<ArtemisSettings, int> set,
            int min, int max, int step, Func<int, string> format) =>
            new SettingRow(label, description, RowKind.Slider, s => get((ArtemisSettings)s), (s, v) => set((ArtemisSettings)s, (int)v))
            { Min = min, Max = max, Step = step, sliderText = format };

        public static SettingRow PaletteChoice(IEnumerable<Palette> palettes)
        {
            var options = palettes.Select(p => new SettingOption(p.Id, p.Name, () => p.Name)).ToArray();
            var row = Choice("ArtemisCoreTextPalette", "ArtemisCoreTextPaletteDescription", s => s.Palette, (s, v) => s.Palette = v, options);
            row.OpensThemes = true;
            return row;
        }

        // A link is not a setting: A opens its address.
        public static SettingRow Link(string label, string description, string url) =>
            new SettingRow(label, description, RowKind.Link, s => null, (s, v) => { }) { Url = url };

        // An entry row's value is a status worked out from the settings; A asks for text through Open, and writing any
        // value clears what was entered.
        public static SettingRow Entry(string label, string description, Func<ArtemisSettings, string> status, Func<ArtemisSettings, bool> isSet,
            Action<ArtemisSettings> clear) =>
            new SettingRow(label, description, RowKind.Entry, s => status((ArtemisSettings)s), (s, v) => clear((ArtemisSettings)s)) { isSet = isSet };

        public static SettingRow Info(string label, string description, Func<string> status) =>
            new SettingRow(label, description, RowKind.Info, s => status(), (s, v) => { });

        public static SettingRow ActionRow(Func<string> label, Func<string> status, Action open) =>
            new SettingRow("", "ArtemisCoreTextDevicePreferences", RowKind.Action, s => status(), (s, v) => { })
            {
                labelText = label,
                Open = open
            };

        // A row that does something on A and shows its outcome as its value.
        public static SettingRow Command(string label, string description, Func<string> status) =>
            new SettingRow(label, description, RowKind.Action, s => status(), (s, v) => { });

        public SettingRow UseDeviceValue(object defaultValue, Action<object> save)
        {
            deviceDefault = defaultValue;
            SaveDeviceValue = save;
            return this;
        }

        private Func<ArtemisSettings, bool> isSet;
        private Func<string> labelText;
        private object deviceDefault;

        public Action<object> SaveDeviceValue { get; private set; }

        // The English name used for diagnostics.
        public string Key => Words.English(LabelKey);
        internal string LabelKey { get; }

        public string Label => labelText?.Invoke() ?? Words.Say(LabelKey);

        public string Description
        {
            get => Words.Say(description);
            private set => Set(ref description, value);
        }

        // A description that depends on more than this row's own value.
        public Func<ArtemisSettings, string> Explain { get; set; }

        public Action Open { get; set; }

        // What A does on an entry or action row, when it is not Add, Change or Open.
        public Func<string> ActionLabel { get; set; }

        public RowKind Kind { get; }

        public string Url { get; private set; }

        public IReadOnlyList<SettingOption> Options { get; private set; } = new SettingOption[0];

        internal void SetOptions(IReadOnlyList<SettingOption> options) => Options = options;

        public int Min { get; private set; }

        public int Max { get; private set; }

        public int Step { get; private set; } = 1;

        private Func<int, string> sliderText;

        public bool IsSwitch => Kind == RowKind.Switch;

        public bool IsChoice => Kind == RowKind.Choice;

        public bool IsSlider => Kind == RowKind.Slider;

        public bool IsLink => Kind == RowKind.Link;

        public bool IsEntry => Kind == RowKind.Entry;

        public bool IsAction => Kind == RowKind.Action;

        public bool IsInfo => Kind == RowKind.Info;

        public bool ShowsStatus => IsEntry || IsAction || IsInfo;

        public ICommand Pick { get; set; }
        public ICommand PreviousValue { get; internal set; }
        public ICommand NextValue { get; internal set; }

        // A opens the Themes screen instead of moving to the next palette.
        public bool OpensThemes { get; private set; }

        public object Value => value;

        public bool IsOn => IsOnValue(value);

        public string ValueText
        {
            get => valueText;
            private set => Set(ref valueText, value);
        }

        public bool IsChanged
        {
            get => isChanged;
            private set => Set(ref isChanged, value);
        }

        public bool IsEnabled
        {
            get => isEnabled;
            private set => Set(ref isEnabled, value);
        }

        public bool IsFocused
        {
            get => isFocused;
            set => Set(ref isFocused, value);
        }

        // How full a slider's track is, 0 to 1.
        public double Fill
        {
            get => fill;
            private set => Set(ref fill, value);
        }

        public void Refresh(object settings)
        {
            var now = get(settings);
            var changedValue = !Equals(now, value);
            value = now;
            IsEnabled = EnabledWhen?.Invoke((ArtemisSettings)settings) ?? true;
            IsChanged = !IsInfo && !IsAction && (isSet?.Invoke((ArtemisSettings)settings) ?? !Equals(now, DefaultValue));
            Notify(nameof(ShowRestartNote));
            ValueText = TextOf(now);
            Description = Explain?.Invoke((ArtemisSettings)settings) ?? baseDescription;
            Fill = Kind == RowKind.Slider && Max > Min ? (Convert.ToInt32(now, CultureInfo.InvariantCulture) - Min) / (double)(Max - Min) : 0;
            if (changedValue) Notify(nameof(IsOn));
            if (labelText != null) Notify(nameof(Label));
        }

        // Until the next refresh, for an entry row's outcome ("Key not accepted").
        public void Say(string text) => ValueText = Words.Say(text);

        // Left and Right: a switch turns off or on, a choice moves to its neighbour, a slider moves one step; all stop at
        // their ends.
        public object Stepped(int by)
        {
            if (!IsEnabled) return value;
            switch (Kind)
            {
                case RowKind.Switch:
                    return by > 0;
                case RowKind.Choice:
                    var at = IndexOfValue();
                    if (at < 0 && value is double level && Options.All(o => o.Value is double))
                    {
                        var next = by > 0 ? Options.FirstOrDefault(o => (double)o.Value > level)
                            : Options.LastOrDefault(o => (double)o.Value < level);
                        return next?.Value ?? value;
                    }
                    return Options.Count == 0 ? value : Options[Math.Max(0, Math.Min(Options.Count - 1, at + by))].Value;
                case RowKind.Link:
                case RowKind.Entry:
                case RowKind.Info:
                case RowKind.Action:
                    return value;
                default:
                    var number = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                    return Math.Max(Min, Math.Min(Max, number + by * Step));
            }
        }

        // A: a switch flips and a choice moves on, coming back round to the first; a slider has nothing to do.
        public object Activated()
        {
            if (!IsEnabled) return value;
            switch (Kind)
            {
                case RowKind.Switch:
                    return !IsOn;
                case RowKind.Choice:
                    if (IndexOfValue() < 0 && value is double) return Stepped(1);
                    return Options.Count == 0 ? value : Options[(IndexOfValue() + 1) % Options.Count].Value;
                default:
                    return value;
            }
        }

        public object DefaultValue => external ? openingValue : SaveDeviceValue == null ? get(Defaults) : deviceDefault;

        public object ValueIn(ArtemisSettings settings) => get(settings);

        public void Write(object settings, object newValue)
        {
            if (EnabledWhen?.Invoke((ArtemisSettings)settings) != false) set(settings, newValue);
        }

        private int IndexOfValue()
        {
            for (var i = 0; i < Options.Count; i++)
            {
                if (Equals(Options[i].Value, value)) return i;
            }

            return external ? -1 : 0;
        }

        private string TextOf(object now)
        {
            switch (Kind)
            {
                case RowKind.Switch:
                    return Words.Say(IsOnValue(now) ? "ArtemisCoreTextOn" : "ArtemisCoreTextOff");
                case RowKind.Choice:
                    return Options.FirstOrDefault(o => Equals(o.Value, now))?.Label ?? UnlistedLabel?.Invoke(now) ?? (external ? Words.Say("ArtemisCoreTextOther") : Convert.ToString(now, CultureInfo.InvariantCulture));
                case RowKind.Link:
                    return Url.Replace("https://", "");
                case RowKind.Entry:
                case RowKind.Info:
                case RowKind.Action:
                    return Words.Say(now as string);
                case RowKind.Slider:
                    return sliderText((int)now);
                default:
                    return Convert.ToString(now, CultureInfo.InvariantCulture);
            }
        }

        private static bool IsOnValue(object now) => now is bool on && on;
    }

    public sealed class SettingsGroup : Observable
    {
        private bool isCurrent;
        private bool isFocused;
        private readonly Func<string> name;

        public SettingsGroup(string name, params SettingRow[] rows) : this(name, (IReadOnlyList<SettingRow>)rows) { }

        public SettingsGroup(string name, IReadOnlyList<SettingRow> rows, Func<string> label = null)
        {
            LabelKey = name;
            AllRows = rows;
            Rows = rows;
            this.name = label;
        }

        public string Key => Words.English(LabelKey);
        internal string LabelKey { get; }

        public string Name => name?.Invoke() ?? Words.Say(LabelKey);

        public void RefreshName() => Notify(nameof(Name));

        internal IReadOnlyList<SettingRow> AllRows { get; }
        public IReadOnlyList<SettingRow> Rows { get; private set; }

        internal void RefreshVisibility()
        {
            if (!AllRows.Any(r => r.Visible != null)) return;
            var visible = AllRows.Where(r => r.Visible == null || r.Visible()).ToList();
            if (visible.SequenceEqual(Rows)) return;
            Rows = visible;
            Notify(nameof(Rows));
        }

        // Only the About group has this; the theme shows the mark, wordmark and version above its rows.
        public AboutInfo About { get; set; }

        public ICommand Pick { get; set; }

        public bool IsCurrent
        {
            get => isCurrent;
            set => Set(ref isCurrent, value);
        }

        public bool IsFocused
        {
            get => isFocused;
            set => Set(ref isFocused, value);
        }
    }

    public sealed class AboutInfo
    {
        public AboutInfo(string version)
        {
            Version = version;
        }

        public string Version { get; }
    }

    // The settings screen's groups and rows. Rows whose effect belongs to a later screen (shelves, Library, HowLongToBeat)
    // are saved now and read when that screen lands.
    public static class SettingsCatalog
    {
        public static readonly SettingOption[] Accents =
        {
            new SettingOption("", "ArtemisCoreTextFromPalette"),
            new SettingOption("#9CCBFF", "ArtemisCoreTextSky"),
            new SettingOption("#7FD1AE", "ArtemisCoreTextJade"),
            new SettingOption("#F2B66D", "ArtemisCoreTextAmber"),
            new SettingOption("#F28C7A", "ArtemisCoreTextCoral"),
            new SettingOption("#B9A3F5", "ArtemisCoreTextLilac")
        };

        public const string RepositoryUrl = "https://github.com/seo9nine83/Nagi";

        private const string SquareTilesNeedAKeyKey = "ArtemisCoreTextSquareArtKeyRequired";
        public static string SquareTilesNeedAKey => Words.English(SquareTilesNeedAKeyKey);

        public static List<SettingsGroup> Build(IEnumerable<Palette> palettes, string version = "", Func<ArtemisSettings, KeySource> keys = null,
            Func<string> steamAccount = null, Func<SecretPurpose, bool> keyRefused = null, Func<ArtemisSettings> current = null,
            Func<string> updateStatus = null)
        {
            var behindLogo = SettingRow.Switch("ArtemisCoreTextWallpaperBehindTheLogo", "ArtemisCoreTextWallpaperBehindTheLogoDescription",
                s => s.WallpaperBehindLogo, (s, v) => s.WallpaperBehindLogo = v);
            behindLogo.Visible = () => current?.Invoke().StartupLogo ?? true;
            var keySource = keys ?? (s => SquareKeys.OwnKey(s) != null ? KeySource.Own : KeySource.None);
            var squareTiles = SettingRow.Switch("ArtemisCoreTextSquareTiles", "ArtemisCoreTextSquareTilesDescription",
                s => s.SquareTiles, (s, v) => s.SquareTiles = v);
            squareTiles.Explain = s => s.SquareTiles && keySource(s) == KeySource.None ? SquareTilesNeedAKeyKey : null;
            var librarySquareTiles = SettingRow.Switch("ArtemisCoreTextSquareTiles", "ArtemisCoreTextLibrarySquareTilesDescription",
                s => s.LibrarySquareTiles, (s, v) => s.LibrarySquareTiles = v);
            librarySquareTiles.Explain = s => s.LibrarySquareTiles && keySource(s) == KeySource.None ? SquareTilesNeedAKeyKey : null;
            return new List<SettingsGroup>
            {
                new SettingsGroup("ArtemisCoreTextLook",
                    SettingRow.PaletteChoice(palettes),
                    SettingRow.Choice("ArtemisCoreTextAccent", "ArtemisCoreTextAccentDescription", s => s.Accent, (s, v) => s.Accent = v, Accents),
                    SettingRow.Slider("ArtemisCoreTextCorners", "ArtemisCoreTextCornersDescription", s => s.Corners, (s, v) => s.Corners = v,
                        ArtemisSettings.MinCorners, ArtemisSettings.MaxCorners, 2, v => v.ToString(CultureInfo.InvariantCulture) + " px"),
                    SettingRow.Choice("ArtemisCoreTextMotion", "ArtemisCoreTextMotionDescription", s => s.Motion, (s, v) => s.Motion = v,
                        Options<MotionStyle>("ArtemisCoreTextFluid", "ArtemisCoreTextCalm", "ArtemisCoreTextSnappy", "ArtemisCoreTextReduced")),
                    SettingRow.Switch("ArtemisCoreTextPerformanceMode", "ArtemisCoreTextPerformanceModeDescription",
                        s => s.PerformanceMode, (s, v) => s.PerformanceMode = v),
                    SettingRow.Switch("ArtemisCoreTextDisplayGameArtFullScreen", "ArtemisCoreTextDisplayGameArtFullScreenDescription",
                        s => s.FullScreenGameArt, (s, v) => s.FullScreenGameArt = v),
                    SettingRow.Switch("ArtemisCoreTextStartUpLogo", "ArtemisCoreTextStartUpLogoDescription", s => s.StartupLogo,
                        (s, v) => s.StartupLogo = v), behindLogo,
                    SettingRow.Choice("ArtemisCoreTextIdleScreenAfter", "ArtemisCoreTextIdleScreenAfterDescription",
                        s => s.IdleScreenAfter, (s, v) => s.IdleScreenAfter = v,
                        Options<IdleDelay>("ArtemisCoreTextOff", "ArtemisCoreTextIdleFiveMinutes", "ArtemisCoreTextIdleTenMinutes", "ArtemisCoreTextIdleTwentyMinutes")),
                    SettingRow.Choice("ArtemisCoreTextIdleScreenStyle", "ArtemisCoreTextIdleScreenStyleDescription",
                        s => s.IdleScreenStyle, (s, v) => s.IdleScreenStyle = v,
                        Options<IdleStyle>("ArtemisCoreTextIdleGameArtwork", "ArtemisCoreTextIdleThemeWallpaper"))),
                new SettingsGroup("ArtemisCoreTextTopBar",
                    SettingRow.Switch("ArtemisCoreTextShowFriendsSection", "ArtemisCoreTextShowFriendsSectionDescription",
                        s => s.ShowFriendsSection, (s, v) => s.ShowFriendsSection = v),
                    SettingRow.Switch("ArtemisCoreTextShowAchievementsSection", "ArtemisCoreTextShowAchievementsSectionDescription",
                        s => s.ShowAchievementsSection, (s, v) => s.ShowAchievementsSection = v),
                    SettingRow.Switch("ArtemisCoreTextShowStoreSection", "ArtemisCoreTextShowStoreSectionDescription",
                        s => s.ShowStoreSection, (s, v) => s.ShowStoreSection = v),
                    SettingRow.Switch("ArtemisCoreTextShowActivitySection", "ArtemisCoreTextShowActivitySectionDescription",
                        s => s.ShowActivitySection, (s, v) => s.ShowActivitySection = v),
                    SettingRow.Switch("ArtemisCoreTextShowNewsSection", "ArtemisCoreTextShowNewsSectionDescription",
                        s => s.ShowNewsSection, (s, v) => s.ShowNewsSection = v),
                    SettingRow.Switch("ArtemisCoreTextClock", "ArtemisCoreTextClockDescription", s => s.Clock, (s, v) => s.Clock = v),
                    SettingRow.Switch("ArtemisCoreTextControllerBattery", "ArtemisCoreTextControllerBatteryDescription", s => s.ControllerBattery,
                        (s, v) => s.ControllerBattery = v)),
                new SettingsGroup("ArtemisCoreTextHome",
                    SettingRow.Choice("ArtemisCoreTextTabs", "ArtemisCoreTextTabsDescription",
                        s => s.TabSource, (s, v) => s.TabSource = v,
                        new SettingOption(TabSource.Artemis, "ArtemisCoreTextArtemiss"), new SettingOption(TabSource.Playnite, "ArtemisCoreTextPlaynitesPresets")),
                    SettingRow.Choice("ArtemisCoreTextDefaultShelf", "ArtemisCoreTextDefaultShelfDescription", s => s.DefaultShelf, (s, v) => s.DefaultShelf = v,
                        new SettingOption("JumpBackIn", "ArtemisCoreTextRecent"), new SettingOption("Installed", "ArtemisCoreTextLibraryFilterInstalled"),
                        new SettingOption("Favorites", "ArtemisCoreTextFavorites"), new SettingOption("NeverPlayed", "ArtemisCoreTextUnplayed")),
                    squareTiles,
                    SettingRow.Slider("ArtemisCoreTextHomeBlur", "ArtemisCoreTextHomeBlurDescription", s => s.HomeBlur, (s, v) => s.HomeBlur = v,
                        0, 100, 10, v => Words.Say("ArtemisCoreTextPercent", v))),
                new SettingsGroup("ArtemisCoreTextLibrary",
                    SettingRow.Choice("ArtemisCoreTextCoverSize", "ArtemisCoreTextCoverSizeDescription", s => s.CoverSize, (s, v) => s.CoverSize = v,
                        Options<CoverSize>("ArtemisCoreTextSmall", "ArtemisCoreTextMedium", "ArtemisCoreTextLarge")),
                    librarySquareTiles,
                    SettingRow.Switch("ArtemisCoreTextHideLibraryGameHeader", "ArtemisCoreTextHideLibraryGameHeaderDescription",
                        s => s.HideLibraryGameHeader, (s, v) => s.HideLibraryGameHeader = v),
                    SettingRow.Choice("ArtemisCoreTextDefaultSort", "ArtemisCoreTextDefaultSortDescription", s => s.DefaultSort, (s, v) => s.DefaultSort = v,
                        Options<LibrarySort>("ArtemisCoreTextLastPlayed", "ArtemisCoreTextNameAZ", "ArtemisCoreTextNameZA", "ArtemisCoreTextRecentlyAdded", "ArtemisCoreTextMostPlayed", "ArtemisCoreTextHowLongToBeat"))),
                new SettingsGroup("ArtemisCoreTextGames",
                    SettingRow.Choice("ArtemisCoreTextHowLongToBeatTimes", "ArtemisCoreTextHowLongToBeatTimesDescription", s => s.HltbTimes, (s, v) => s.HltbTimes = v,
                        Options<HltbTimes>("ArtemisCoreTextMainStoryLabel", "ArtemisCoreTextMainExtras", "ArtemisCoreTextMainExtras100", "ArtemisCoreTextCompletionist", "ArtemisCoreTextOff")),
                    SettingRow.Switch("ArtemisCoreTextPlayersOnline", "ArtemisCoreTextPlayersOnlineDescription", s => s.PlayersOnline, (s, v) => s.PlayersOnline = v),
                    SettingRow.Switch("ArtemisCoreTextTimeline", "ArtemisCoreTextTimelineDescription", s => s.Timeline,
                        (s, v) => s.Timeline = v),
                    SettingRow.Switch("ArtemisCoreTextShowAgeRating", "ArtemisCoreTextShowAgeRatingDescription",
                        s => s.ShowAgeRating, (s, v) => s.ShowAgeRating = v),
                    SettingRow.Switch("ArtemisCoreTextPauseGamesOnGuide", "ArtemisCoreTextPauseGamesOnGuideDescription",
                        s => s.PauseOnGuide, (s, v) => s.PauseOnGuide = v),
                    SettingRow.Switch("ArtemisCoreTextAutoplayTrailerPreviews", "ArtemisCoreTextAutoplayTrailerPreviewsDescription",
                        s => s.AutoplayTrailerPreviews, (s, v) => s.AutoplayTrailerPreviews = v),
                    SettingRow.Entry("ArtemisCoreTextSteamGridDBKey", "ArtemisCoreTextSteamGridDBKeyDescription",
                        s => KeyStatus(keySource(s)), s => SquareKeys.OwnKey(s) != null, s => s.SteamGridDbKey = "")),
                new SettingsGroup("ArtemisCoreTextFriends",
                    SettingRow.Entry("ArtemisCoreTextSteamAccount", "ArtemisCoreTextSteamAccountDescription",
                        s => steamAccount?.Invoke() ?? "ArtemisCoreTextNotSignedIn", s => false, s => { }),
                    SettingRow.Switch("ArtemisCoreTextUseSteamAvatarAndName", "ArtemisCoreTextUseSteamAvatarAndNameDescription",
                        s => s.UseSteamProfile, (s, v) => s.UseSteamProfile = v),
                    SettingRow.Switch("ArtemisCoreTextShowSteamStatusRing", "ArtemisCoreTextShowSteamStatusRingDescription",
                        s => s.ShowSteamStatusRing, (s, v) => s.ShowSteamStatusRing = v),
                    SettingRow.Switch("ArtemisCoreTextFriendComesOnline", "ArtemisCoreTextFriendComesOnlineDescription", s => s.FriendOnlinePopUps,
                        (s, v) => s.FriendOnlinePopUps = v),
                    SettingRow.Switch("ArtemisCoreTextFriendStartsAGame", "ArtemisCoreTextFriendStartsAGameDescription", s => s.FriendGamePopUps,
                        (s, v) => s.FriendGamePopUps = v),
                    SettingRow.Switch("ArtemisCoreTextFriendSendsAMessage", "ArtemisCoreTextFriendSendsAMessageDescription",
                        s => s.FriendMessagePopUps, (s, v) => s.FriendMessagePopUps = v)),
                new SettingsGroup("ArtemisCoreTextStore",
                    SettingRow.Choice("ArtemisCoreTextCurrency", "ArtemisCoreTextCurrencyDescription",
                        s => StoreCurrencies.For(s.StoreCountry, StoreCurrencies.WindowsRegion()).Country, (s, v) => s.StoreCountry = (string)v == RegionCountry() ? "" : (string)v, CurrencyOptions),
                    SettingRow.Entry("ArtemisCoreTextGGDealsKey", "ArtemisCoreTextGGDealsKeyDescription",
                        s => StoreKeyStatus(s.GgDealsKey, SecretPurpose.GgDeals, "GG.deals", keyRefused), s => s.GgDealsKey.Length > 0, s => s.GgDealsKey = ""),
                    SettingRow.Entry("ArtemisCoreTextIsThereAnyDealKey", "ArtemisCoreTextIsThereAnyDealKeyDescription",
                        s => StoreKeyStatus(s.IsThereAnyDealKey, SecretPurpose.IsThereAnyDeal, "IsThereAnyDeal", keyRefused), s => s.IsThereAnyDealKey.Length > 0,
                        s => s.IsThereAnyDealKey = ""),
                    SettingRow.Switch("ArtemisCoreTextKeyshopPrices", "ArtemisCoreTextKeyshopPricesDescription", s => s.KeyshopPrices,
                        (s, v) => s.KeyshopPrices = v)),
                new SettingsGroup("ArtemisCoreTextControls",
                    SettingRow.Switch("ArtemisCoreTextShowButtonHint", "ArtemisCoreTextShowButtonHintDescription",
                        s => s.ShowButtonHints, (s, v) => s.ShowButtonHints = v),
                    SettingRow.Choice("ArtemisCoreTextButtonStyle", "ArtemisCoreTextButtonStyleDescription", s => s.ButtonStyle, (s, v) => s.ButtonStyle = v,
                        new SettingOption(ButtonStyle.Automatic, "ArtemisCoreTextAutomatic"),
                        new SettingOption(ButtonStyle.Xbox, "ArtemisCoreTextXbox"),
                        new SettingOption(ButtonStyle.PlayStation, "ArtemisCoreTextPlayStation"),
                        new SettingOption(ButtonStyle.Nintendo, "ArtemisCoreTextNintendo"))),
                new SettingsGroup("ArtemisCoreTextSound",
                    SettingRow.Switch("ArtemisCoreTextStartUpSound", "ArtemisCoreTextStartUpSoundDescription", s => s.StartupSound, (s, v) => s.StartupSound = v),
                    SettingRow.Switch("ArtemisCoreTextInterfaceSounds", "ArtemisCoreTextInterfaceSoundsDescription", s => s.InterfaceSounds, (s, v) => s.InterfaceSounds = v),
                    SoundPackChoice(),
                    BrowseSoundPacks(),
                    SettingRow.Switch("ArtemisCoreTextGameMusic", "ArtemisCoreTextGameMusicDescription", s => s.GameMusic, (s, v) => s.GameMusic = v),
                    SettingRow.Slider("ArtemisCoreTextGameMusicVolume", "ArtemisCoreTextGameMusicVolumeDescription", s => s.GameMusicVolume, (s, v) => s.GameMusicVolume = v,
                        0, 100, 5, v => Words.Say("ArtemisCoreTextPercent", v))),
                new SettingsGroup("ArtemisCoreTextAbout",
                    SettingRow.Link("ArtemisCoreTextRepository", "ArtemisCoreTextRepositoryDescription", RepositoryUrl),
                    SettingRow.Switch("ArtemisCoreTextCheckForUpdatesAutomatically", "ArtemisCoreTextCheckForUpdatesAutomaticallyDescription",
                        s => s.CheckForUpdates, (s, v) => s.CheckForUpdates = v),
                    SettingRow.Command("ArtemisCoreTextCheckForUpdates", "ArtemisCoreTextCheckForUpdatesDescription", updateStatus ?? (() => "")))
                {
                    About = new AboutInfo(Words.Say("ArtemisCoreTextVersion0", version))
                }
            };
        }

        public static string KeyStatus(KeySource source)
        {
            switch (source)
            {
                case KeySource.Own: return "ArtemisCoreTextKeyAdded";
                case KeySource.Addon: return "ArtemisCoreTextUsingTheSteamGridDBAddOnsKey";
                default: return "ArtemisCoreTextNoKey";
            }
        }

        public static string StoreKeyStatus(string sealedKey, SecretPurpose purpose, string service, Func<SecretPurpose, bool> refused)
        {
            var key = Secret.Unprotect(sealedKey, purpose);
            if (string.IsNullOrEmpty(key)) return "ArtemisCoreTextNoKey";
            if (refused != null && refused(purpose)) return Words.Say("ArtemisCoreText0DidntAcceptTheKey", service);
            return Words.Say("ArtemisCoreTextKeyAdded0", Secret.LastFour(key));
        }

        // The region's own country is saved empty, so the Store keeps following Windows' region if it changes.
        private static string RegionCountry() => StoreCurrencies.For("", StoreCurrencies.WindowsRegion()).Country;

        private static SettingRow BrowseSoundPacks()
        {
            var row = SettingRow.Command("ArtemisCoreTextBrowseSoundPacks", "ArtemisCoreTextBrowseSoundPacksDescription", () => "");
            row.EnabledWhen = s => s.InterfaceSounds;
            return row;
        }

        internal static SettingRow SoundPackChoice()
        {
            var row = SettingRow.Choice("ArtemisCoreTextSoundPack", "ArtemisCoreTextSoundPackDescription",
                s => s.SoundPack, (s, v) => s.SoundPack = v, SoundPackOption(null));
            row.EnabledWhen = s => s.InterfaceSounds;
            row.UnlistedLabel = _ => Words.Say("ArtemisCoreTextSoundPackUnavailable");
            return row;
        }

        internal static SettingOption SoundPackOption(SoundPacks.Pack pack)
        {
            if (pack == null || pack.Id == SoundPacks.DefaultId) return new SettingOption(SoundPacks.DefaultId, "ArtemisCoreTextSoundPackArtemis");
            if (pack.Bundled)
            {
                var key = "ArtemisCoreTextSoundPack" + pack.Name;
                if (Words.English(key) != key) return new SettingOption(pack.Id, key);
            }
            return new SettingOption(pack.Id, pack.Name, () => pack.Name);
        }

        public static readonly SettingOption[] CurrencyOptions = StoreCurrencies.All.Select(c => new SettingOption(c.Country, c.CountryName, () => c.Label)).ToArray();

        private static SettingOption[] Options<T>(params string[] labels) where T : struct =>
            ((T[])Enum.GetValues(typeof(T))).Select((v, i) => new SettingOption(v, labels[i])).ToArray();
    }
}
