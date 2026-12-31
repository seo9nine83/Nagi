using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Artemis.Core
{
    public sealed class Hint : Observable
    {
        private double holdProgress;

        public Hint(string key, string label, string secondKey = null, PadButton holdButton = PadButton.None)
        {
            Key = key;
            LabelKey = label;
            SecondKey = secondKey;
            HoldButton = holdButton;
        }

        public string Key { get; }

        // A pair such as LB and RB, shown as two caps before one label.
        public string SecondKey { get; }

        public string English => Words.English(LabelKey);
        internal string LabelKey { get; }

        public string Label => Words.Say(LabelKey);

        internal PadButton HoldButton { get; }
        public DoubleCollection HoldDash { get; private set; }

        internal void SetHoldProgress(double progress)
        {
            if (holdProgress == progress) return;
            holdProgress = progress;
            HoldDash = progress > 0 ? TrophyCount.DashFor(progress, size: 38, thickness: 2) : null;
            Notify(nameof(HoldDash));
        }
    }

    public enum HintPlace { None, HomeShelf, HomeActions, TopBar, TopBarCard, Library, LibraryEmpty, LibrarySort, LibraryRail, SettingsGroups, SettingsSwitch, SettingsValue, SettingsLink, SettingsEntry, QuickMenu, QuickVolume, QuickOutput, QuickMusic, QuickConfirm, GamePage, GamePageAbout, GamePagePopup, RunningGame, SessionCard, WhoIsPlaying, WhoIsPlayingAdd, FirstProfileName, ProfileName, ProfileAvatar, ProfileAvatarPages, QuickMenuProfile, WizardTheme, WizardPreferences, ThemesList, ThemesTile, ThemesEditing, Friends, FriendsMe, FriendsSignIn, FriendStatus, FriendProfile, FriendProfileGame, FriendProfileStoreGame, FriendProfileFailed, SteamSignIn, SteamSignInFailed, ChatKeys,  ChatMessages, ChatRetry, ChatLoadAgain, Trophies, TrophiesEmpty, TrophiesOrder, GamePageTrophies, GamePageTrophiesHidden, GamePageTimeline, GamePageTimelineTrophy, GamePageTimelineTrophies, TrophyDetail, TrophyDetailHidden, Store, StorePage, StorePageWishlist, StoreShot, StoreSearchKeys, StoreSearchResults, StorePrices, StorePricesGgDeals, Activity, ActivityEmpty, SettingsInfo, SettingsOpen, AchievementsPage, AchievementsPageHidden, GamePageShot, WallpaperPicker, Trailer, TrailerPaused, TrailerFailed, GamePageCapture, CaptureViewer, CaptureViewerClip, GamePageTimelineCapture, StorePricesEmpty, StorePricesEmptyGgDeals, LibraryFilters, ProfileNameWithDelete, Confirmation, GameMenu, GameMenuList, Keyboard, LibraryFiltersList, NewsArticle, NewsRow, NewsRowTrailer, NewsButtons, NewsTrailer, NewsArticleVideo, Collections }

    public static class ButtonLabels
    {
        public static readonly PadButton[] Published =
        {
            PadButton.A, PadButton.B, PadButton.X, PadButton.Y, PadButton.LB, PadButton.RB, PadButton.LT, PadButton.RT,
            PadButton.Start, PadButton.View, PadButton.L3, PadButton.R3
        };

        public static string PlaynitePromptKey(PadButton button)
        {
            switch (button)
            {
                case PadButton.View: return "ButtonPromptBack";
                case PadButton.L3: return "ButtonPromptLS";
                case PadButton.R3: return "ButtonPromptRS";
                default: return "ButtonPrompt" + button;
            }
        }

        // Playnite reads controllers through SDL 2, which by default names a Nintendo controller's face buttons by their
        // printed letters, so those stay A, B, X, Y and only the shoulders, triggers and menu buttons change.
        public static string For(PadButton button, ButtonStyle? style)
        {
            if (!style.HasValue) return KeyboardLabel(button);
            if (style == ButtonStyle.PlayStation)
            {
                switch (button)
                {
                    case PadButton.A: return "✕";
                    case PadButton.B: return "◯";
                    case PadButton.X: return "▢";
                    case PadButton.Y: return "△";
                    case PadButton.LB: return "L1";
                    case PadButton.RB: return "R1";
                    case PadButton.LT: return "L2";
                    case PadButton.RT: return "R2";
                    case PadButton.L3: return "L3";
                    case PadButton.R3: return "R3";
                }
            }
            else if (style == ButtonStyle.Nintendo)
            {
                switch (button)
                {
                    case PadButton.LB: return "L";
                    case PadButton.RB: return "R";
                    case PadButton.LT: return "ZL";
                    case PadButton.RT: return "ZR";
                    case PadButton.Start: return "+";
                    case PadButton.View: return "−";
                }
            }

            switch (button)
            {
                case PadButton.Start: return "≡";
                case PadButton.View: return "⧉";
                case PadButton.L3: return "LS";
                case PadButton.R3: return "RS";
                default: return button.ToString();
            }
        }

        private static string KeyboardLabel(PadButton button)
        {
            switch (button)
            {
                case PadButton.A: return Words.Say("ArtemisCoreTextEnter");
                case PadButton.B: return Words.Say("ArtemisCoreTextEsc");
                case PadButton.X: return "M";
                case PadButton.Y: return "F";
                case PadButton.LB: return "Q";
                case PadButton.RB: return "E";
                case PadButton.LT: return Words.Say("ArtemisCoreTextPgUp");
                case PadButton.RT: return Words.Say("ArtemisCoreTextPgDn");
                case PadButton.Start: return Words.Say("ArtemisCoreTextTab");
                case PadButton.View: return "V";
                case PadButton.L3: return Words.Say("ArtemisCoreTextHome");
                case PadButton.R3: return "J";
                case PadButton.Guide: return "G";
                default: return button.ToString();
            }
        }
    }

    // Only buttons that act where focus is. Section switching shows in the top bar itself, so it is not repeated here.
    public static class HintSets
    {
        public const string LeftRight = "←→";
        public const string UpDown = "↑↓";
        // The focused item does nothing on A.
        internal const string Nothing = "";
        public const string GameSettings = "ArtemisCoreTextGameSettings";

        // Home's shelf and the first level of each section offer no B: there is nothing to go back to.
        internal static bool BackGoesNowhere(HintPlace place)
        {
            switch (place)
            {
                case HintPlace.HomeShelf:
                case HintPlace.Library:
                case HintPlace.LibraryEmpty:
                case HintPlace.Trophies:
                case HintPlace.TrophiesEmpty:
                case HintPlace.Activity:
                case HintPlace.ActivityEmpty:
                case HintPlace.Collections:
                case HintPlace.Store:
                case HintPlace.NewsRow:
                case HintPlace.NewsRowTrailer:
                case HintPlace.NewsButtons:
                case HintPlace.NewsTrailer:
                    return true;
                default:
                    return false;
            }
        }

        // On the game page A reads as the focused action.
        public static IList<Hint> For(HintPlace place, ButtonStyle? style, bool canReset = false, string action = null, string trailerAudio = null)
        {
            Hint On(PadButton button, string label) => new Hint(ButtonLabels.For(button, style), label);
            Hint Tabs(string label) => new Hint(ButtonLabels.For(PadButton.LB, style), label, ButtonLabels.For(PadButton.RB, style));
            Hint HoldView() => new Hint(ButtonLabels.For(PadButton.View, style), "ArtemisCoreTextHomeHoldToSort", holdButton: PadButton.View);
            List<Hint> WithTrailerAudio(List<Hint> pageHints)
            {
                if (trailerAudio != null) pageHints.Insert(pageHints.Count - 2, On(PadButton.R3, trailerAudio));
                return pageHints;
            }

            List<Hint> hints;
            switch (place)
            {
                case HintPlace.HomeShelf:
                    hints = new List<Hint>();
                    if (action != null)
                    {
                        hints.Add(On(PadButton.A, action));
                        if (action != "ArtemisCoreTextDetails") hints.Add(On(PadButton.X, "ArtemisCoreTextDetails"));
                        hints.Add(On(PadButton.Y, GameSettings));
                    }
                    hints.Add(On(PadButton.View, "ArtemisCoreTextLibrary"));
                    return hints;
                case HintPlace.Library:
                case HintPlace.LibraryEmpty:
                    hints = new List<Hint>();
                    if (place == HintPlace.Library)
                        hints.Add(On(PadButton.A, action ?? "ArtemisCoreTextOpen"));
                    hints.Add(On(PadButton.X, "ArtemisCoreTextSearch"));
                    if (place == HintPlace.Library)
                        hints.Add(On(PadButton.Y, GameSettings));
                    hints.Add(Tabs("ArtemisCoreTextTabs"));
                    if (style.HasValue)
                        hints.Add(new Hint(ButtonLabels.For(PadButton.L3, style), "ArtemisCoreTextFiltersHoldForQuick", holdButton: PadButton.L3));
                    else
                    {
                        hints.Add(On(PadButton.L3, "ArtemisCoreTextFilters"));
                        hints.Add(new Hint("P", "ArtemisCoreTextQuickFilters"));
                    }
                    hints.Add(HoldView());
                    return hints;
                case HintPlace.LibraryFilters:
                    return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.LibraryFiltersList:
                    return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.LibrarySort: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSort"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.LibraryRail: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextJump"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.TopBar:
                case HintPlace.HomeActions: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.TopBarCard: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.GamePageShot:
                case HintPlace.GamePagePopup: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.GamePageAbout: return WithTrailerAudio(new List<Hint> { new Hint(UpDown, "ArtemisCoreTextScroll"), On(PadButton.B, "ArtemisCoreTextClose") });
                case HintPlace.GamePage:
                    var confirmAction = action ?? "ArtemisCoreTextSelect";
                    hints = new List<Hint>();
                    if (action != Nothing) hints.Add(On(PadButton.A, confirmAction));
                    if (action != GameSettings) hints.Add(On(PadButton.Y, GameSettings));
                    hints.Add(On(PadButton.B, "ArtemisCoreTextBack"));
                    return WithTrailerAudio(hints);
                case HintPlace.RunningGame:
                    if (action == RunningViewModel.CancelLabel) return new List<Hint> { On(PadButton.B, RunningViewModel.CancelLabel) };
                    hints = new List<Hint> { On(PadButton.A, action ?? RunningViewModel.BackLabel) };
                    if (hints[0].LabelKey != RunningViewModel.BackLabel) hints.Add(On(PadButton.B, RunningViewModel.BackLabel));
                    return hints;
                case HintPlace.SessionCard: return new List<Hint> { On(PadButton.A, action ?? "ArtemisCoreTextSelect"), On(PadButton.B, SessionText.CloseLabel) };
                case HintPlace.WhoIsPlaying: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSignIn"), On(PadButton.X, "ArtemisCoreTextEdit") };
                case HintPlace.WhoIsPlayingAdd: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextAddProfile") };
                case HintPlace.FirstProfileName: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect") };
                case HintPlace.ProfileAvatarPages:
                    return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), Tabs("ArtemisCoreTextSwitchPage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ProfileNameWithDelete: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.Y, "ArtemisCoreTextRemove"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ProfileName:
                case HintPlace.ProfileAvatar: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.QuickMenuProfile: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSwitchProfile"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.SettingsGroups: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.QuickMenu: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.QuickVolume: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextVolume"), On(PadButton.A, action ?? "ArtemisCoreTextMute"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.QuickMusic: return new List<Hint> { On(PadButton.A, action ?? "ArtemisCoreTextPlay"), new Hint(LeftRight, "ArtemisCoreTextTrack"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.QuickOutput: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextOutput"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.QuickConfirm:
                case HintPlace.Confirmation:
                case HintPlace.Keyboard: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextCancel") };
                case HintPlace.GameMenu: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.GameMenuList: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.SettingsLink: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpenInBrowser"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.SettingsInfo: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.SettingsOpen: return new List<Hint> { On(PadButton.A, action ?? "ArtemisCoreTextOpen"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.WizardTheme: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextChoose") };
                case HintPlace.WizardPreferences: return new List<Hint>
                    { new Hint(LeftRight, "ArtemisCoreTextChange"), On(PadButton.A, action ?? "ArtemisCoreTextNext"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ThemesList: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextChoose"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ThemesTile:
                    if (action == "ArtemisCoreTextDone") return new List<Hint> { On(PadButton.A, action), On(PadButton.B, "ArtemisCoreTextWallpapers") };
                    return new List<Hint> { On(PadButton.A, "ArtemisCoreTextChange"), On(PadButton.X, "ArtemisCoreTextDone"), On(PadButton.B, "ArtemisCoreTextWallpapers") };
                case HintPlace.WallpaperPicker: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextUse"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ThemesEditing: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextKeep"), On(PadButton.B, "ArtemisCoreTextCancel") };
                case HintPlace.Friends: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.X, "ArtemisCoreTextMessage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.Trophies: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), HoldView() };
                case HintPlace.TrophiesEmpty: return new List<Hint> { On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.NewsArticle: return new List<Hint> { new Hint(UpDown, "ArtemisCoreTextScroll"), On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.NewsArticleVideo: return new List<Hint> { new Hint(UpDown, "ArtemisCoreTextScroll"), On(PadButton.Y, "ArtemisCoreTextTrailer"), On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.NewsRow: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextBrowse"), On(PadButton.A, "ArtemisCoreTextDetails"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.NewsRowTrailer: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextBrowse"), On(PadButton.A, "ArtemisCoreTextDetails"), On(PadButton.Y, "ArtemisCoreTextTrailer"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.NewsButtons: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.NewsTrailer: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextSelect"), On(PadButton.A, "ArtemisCoreTextPlay"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.Activity: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.ActivityEmpty: return new List<Hint> { On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.Collections: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), Tabs("ArtemisCoreTextFilters"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.TrophiesOrder: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.AchievementsPage:
                case HintPlace.AchievementsPageHidden:
                    hints = new List<Hint> { On(PadButton.A, "ArtemisCoreTextDetails"), On(PadButton.X, "ArtemisCoreTextGamePage"), On(PadButton.View, "ArtemisCoreTextShow"), On(PadButton.B, "ArtemisCoreTextBack") };
                    if (place == HintPlace.AchievementsPageHidden) hints.Insert(2, On(PadButton.Y, "ArtemisCoreTextReveal"));
                    return hints;
                case HintPlace.GamePageTrophies:
                case HintPlace.GamePageTrophiesHidden:
                    hints = new List<Hint> { On(PadButton.A, "ArtemisCoreTextDetails"), On(PadButton.View, "ArtemisCoreTextShow"), On(PadButton.B, "ArtemisCoreTextClose") };
                    if (place == HintPlace.GamePageTrophiesHidden) hints.Insert(1, On(PadButton.Y, "ArtemisCoreTextReveal"));
                    return WithTrailerAudio(hints);
                case HintPlace.GamePageTimelineCapture:
                    return WithTrailerAudio(new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), new Hint(UpDown, "ArtemisCoreTextDays"), On(PadButton.B, "ArtemisCoreTextBack") });
                case HintPlace.GamePageTimeline:
                case HintPlace.GamePageTimelineTrophy:
                case HintPlace.GamePageTimelineTrophies:
                    hints = new List<Hint> { new Hint(UpDown, "ArtemisCoreTextDays"), On(PadButton.B, "ArtemisCoreTextBack") };
                    if (place == HintPlace.GamePageTimelineTrophies) hints.Insert(0, new Hint(LeftRight, "ArtemisCoreTextAchievements"));
                    if (place != HintPlace.GamePageTimeline) hints.Insert(0, On(PadButton.A, "ArtemisCoreTextDetails"));
                    return WithTrailerAudio(hints);
                case HintPlace.Store: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.X, "ArtemisCoreTextSearch"), On(PadButton.Y, "ArtemisCoreTextSteamStore"), Tabs("ArtemisCoreTextTabs"), On(PadButton.View, "ArtemisCoreTextHome") };
                case HintPlace.StorePage: return new List<Hint> { On(PadButton.A, action ?? "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StorePageWishlist: return new List<Hint> { On(PadButton.A, action ?? "ArtemisCoreTextSelect"), On(PadButton.Y, "ArtemisCoreTextWishlist"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StoreShot: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextBrowse"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.GamePageCapture:
                    return WithTrailerAudio(new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.Y, GameSettings), On(PadButton.B, "ArtemisCoreTextBack") });
                case HintPlace.CaptureViewer: return new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextBrowse"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.CaptureViewerClip: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextPlay"), new Hint(LeftRight, "ArtemisCoreTextBrowse"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.Trailer: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextPause"), new Hint(LeftRight, "ArtemisCoreText10S"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.TrailerPaused: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextResume"), new Hint(LeftRight, "ArtemisCoreText10S"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.TrailerFailed: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StoreSearchKeys: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextType"), On(PadButton.X, "ArtemisCoreTextErase"), On(PadButton.Y, "ArtemisCoreTextSpace"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.StoreSearchResults: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpen"), On(PadButton.X, "ArtemisCoreTextErase"), On(PadButton.Y, "ArtemisCoreTextSpace"), On(PadButton.B, "ArtemisCoreTextClose") };
                case HintPlace.StorePricesEmpty: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StorePricesEmptyGgDeals:
                    return new List<Hint> { On(PadButton.Y, "ArtemisCoreTextGGDeals"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StorePrices: return new List<Hint> { new Hint(UpDown, "ArtemisCoreTextShops"), On(PadButton.A, "ArtemisCoreTextOpenShop"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.StorePricesGgDeals:
                    return new List<Hint> { new Hint(UpDown, "ArtemisCoreTextShops"), On(PadButton.A, "ArtemisCoreTextOpenShop"), On(PadButton.Y, "ArtemisCoreTextGGDeals"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.TrophyDetail: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.TrophyDetailHidden: return new List<Hint> { On(PadButton.Y, "ArtemisCoreTextReveal"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendsMe: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextStatus"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendsSignIn: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSignIn"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendStatus: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendProfile: return new List<Hint> { On(PadButton.X, "ArtemisCoreTextMessage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendProfileGame: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpenGamePage"), On(PadButton.X, "ArtemisCoreTextMessage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendProfileStoreGame: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextOpenStorePage"), On(PadButton.X, "ArtemisCoreTextMessage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.FriendProfileFailed: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextTryAgain"), On(PadButton.X, "ArtemisCoreTextMessage"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.SteamSignIn: return new List<Hint> { On(PadButton.B, "ArtemisCoreTextCancel") };
                case HintPlace.SteamSignInFailed: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextTryAgain"), On(PadButton.B, "ArtemisCoreTextCancel") };
                case HintPlace.ChatKeys: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSelect"), On(PadButton.View, "ArtemisCoreTextOpenInSteam"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ChatMessages: return new List<Hint> { On(PadButton.LB, "ArtemisCoreTextOlder"), On(PadButton.RB, "ArtemisCoreTextNewer"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ChatRetry: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextSendAgain"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.ChatLoadAgain: return new List<Hint> { On(PadButton.A, "ArtemisCoreTextTryAgain"), On(PadButton.B, "ArtemisCoreTextBack") };
                case HintPlace.SettingsSwitch:
                    hints = new List<Hint> { On(PadButton.A, "ArtemisCoreTextSwitch"), On(PadButton.B, "ArtemisCoreTextBack") };
                    break;
                case HintPlace.SettingsValue:
                    hints = new List<Hint> { new Hint(LeftRight, "ArtemisCoreTextChange"), On(PadButton.B, "ArtemisCoreTextBack") };
                    break;
                case HintPlace.SettingsEntry:
                    hints = new List<Hint> { On(PadButton.A, action ?? (canReset ? "ArtemisCoreTextChange" : "ArtemisCoreTextAdd")), On(PadButton.B, "ArtemisCoreTextBack") };
                    break;
                default: return new List<Hint>();
            }

            if (canReset) hints.Insert(1, On(PadButton.X, place == HintPlace.SettingsEntry ? "ArtemisCoreTextRemove" : "ArtemisCoreTextReset"));
            return hints;
        }
    }

    // Publishes the hints for the place that has focus; Playnite shows its own footer prompts only when no Artemis place
    // has focus.
    public sealed class HintBar
    {
        private readonly ResourceDictionary resources;
        private readonly LiveState live;
        private readonly HintList hints = new HintList();
        private readonly HintList quickMenuHints = new HintList();
        private readonly HintList settingsHints = new HintList();
        private readonly HintList themesHints = new HintList();
        private ButtonStyle preference = ButtonStyle.Automatic;
        private ButtonStyle? inputStyle = ButtonStyle.Xbox;
        private readonly Dictionary<PadButton, double> heldHints = new Dictionary<PadButton, double>();
        private bool showFooterHints = true;
        private bool reducedMotion;
        private HintPlace place;
        private bool canReset;
        private HintList overlayHints;
        private readonly List<HintPlace> modals = new List<HintPlace>();
        private string action;
        private string trailerAudioAction;
        internal ButtonStyle? Style { get; private set; } = ButtonStyle.Xbox;
        internal event System.Action StyleChanged;

        public HintBar(ResourceDictionary resources, LiveState live)
        {
            this.resources = resources;
            this.live = live;
            ResourceWriter.Set(resources, "ArtemisHints", hints);
            ResourceWriter.Set(resources, "ArtemisQuickMenuHints", quickMenuHints);
            ResourceWriter.Set(resources, "ArtemisSettingsHints", settingsHints);
            ResourceWriter.Set(resources, "ArtemisThemesHints", themesHints);
            Publish();
        }

        public void Apply(ArtemisSettings settings)
        {
            showFooterHints = settings.ShowButtonHints;
            ResourceWriter.Set(resources, "ArtemisFooterHintsVisibility", showFooterHints ? Visibility.Visible : Visibility.Collapsed);
            var footerHeight = new GridLength(showFooterHints ? 80 : 0);
            ResourceWriter.Set(resources, "ArtemisFooterRowHeight", footerHeight);
            ResourceWriter.Set(resources, "ArtemisLibraryFooterRowHeight", showFooterHints ? footerHeight : GridLength.Auto);
            preference = settings.ButtonStyle;
            reducedMotion = settings.Motion == MotionStyle.Reduced;
            if (!UpdateStyle()) Publish();
        }

        internal void ObserveInput(ButtonStyle? style)
        {
            if (inputStyle == style) return;
            inputStyle = style;
            UpdateStyle();
        }

        private bool UpdateStyle()
        {
            var next = InputPrompts.Effective(preference, inputStyle);
            if (next == Style) return false;
            Style = next;
            foreach (var button in ButtonLabels.Published)
                ResourceWriter.Set(resources, "ArtemisKey" + button, ButtonLabels.For(button, Style));
            ResourceWriter.Set(resources, "ArtemisKeyKeyboardPaste", Style.HasValue
                ? ButtonLabels.For(PadButton.R3, Style) : Words.Say("ArtemisCoreTextCtrlV"));
            Publish();
            StyleChanged?.Invoke();
            return true;
        }

        // With its Button Prompts setting on PlayStation, Playnite puts its default theme's prompt templates over the
        // theme's. Artemis takes the keys back so its own Button style decides every prompt.
        public void ClaimPlaynitePrompts()
        {
            foreach (var button in ButtonLabels.Published) ResourceWriter.Set(resources, ButtonLabels.PlaynitePromptKey(button), KeyCap(button));
        }

        internal bool BackGoesNowhere => modals.Count == 0 && HintSets.BackGoesNowhere(place);

        internal void SetHoldProgress(PadButton button, double progress)
        {
            if (button == PadButton.None) return;
            if (progress > 0) heldHints[button] = progress;
            else heldHints.Remove(button);
            var hint = hints.OfType<Hint>().FirstOrDefault(item => item.HoldButton == button);
            hint?.SetHoldProgress(reducedMotion && progress > 0 ? 1 : progress);
        }

        private static DataTemplate KeyCap(PadButton button)
        {
            var cap = new FrameworkElementFactory(typeof(ContentControl));
            cap.SetResourceReference(FrameworkElement.StyleProperty, "ArtemisKeyCapStyle");
            cap.SetResourceReference(ContentControl.ContentProperty, "ArtemisKey" + button);
            var template = new DataTemplate { VisualTree = cap };
            template.Seal();
            return template;
        }

        public void Show(HintPlace next, bool reset = false, string nextAction = null, string trailerAudio = null) =>
            Show(next, reset, nextAction, null, trailerAudio);

        internal void ShowQuickMenu(HintPlace next, string nextAction = null) => Show(next, false, nextAction, quickMenuHints);

        internal void ShowSettings(HintPlace next, bool reset, string nextAction) => Show(next, reset, nextAction, settingsHints);

        internal void ShowThemes(HintPlace next, string nextAction = null) => Show(next, false, nextAction, themesHints);

        // A Playnite window (confirmation, game menu, list or keyboard) covers the screen; its hints replace the
        // screen's until it closes. Windows can stack, so the newest one wins.
        internal void ShowModal(HintPlace modal, bool open)
        {
            if (open) modals.Add(modal);
            else
            {
                var index = modals.LastIndexOf(modal);
                if (index < 0) return;
                modals.RemoveAt(index);
            }
            Publish();
        }

        private void Show(HintPlace next, bool reset, string nextAction, HintList overlay, string trailerAudio = null)
        {
            if (next == place && reset == canReset && nextAction == action && overlay == overlayHints
                && trailerAudio == trailerAudioAction) return;
            place = next;
            overlayHints = overlay;
            if (place != HintPlace.Library && place != HintPlace.LibraryEmpty) heldHints.Clear();
            canReset = reset;
            action = nextAction;
            trailerAudioAction = trailerAudio;
            Publish();
        }

        private void Publish()
        {
            var next = !showFooterHints ? Enumerable.Empty<Hint>()
                : modals.Count > 0 ? HintSets.For(modals[modals.Count - 1], Style)
                : HintSets.For(place, Style, canReset, action, trailerAudioAction);
            // A Playnite window draws the main list over itself, even when it opens from Artemis settings or Themes.
            if (overlayHints == null || overlayHints == quickMenuHints || modals.Count > 0) hints.ReplaceAll(next);
            overlayHints?.ReplaceAll(next);
            foreach (var hint in hints.OfType<Hint>())
                if (heldHints.TryGetValue(hint.HoldButton, out var progress))
                    hint.SetHoldProgress(reducedMotion ? 1 : progress);
            live.PlayniteHintsVisibility = showFooterHints && place == HintPlace.None && modals.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
