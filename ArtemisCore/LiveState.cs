using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace Artemis.Core
{
    public sealed class LiveState : INotifyPropertyChanged
    {
        private Visibility homeVisibility = Visibility.Collapsed;
        private Visibility libraryVisibility = Visibility.Visible;
        private Visibility friendsVisibility = Visibility.Collapsed;
        private string backLabel;
        private Visibility trophiesVisibility = Visibility.Collapsed;
        private Visibility storeVisibility = Visibility.Collapsed;
        private Visibility activityVisibility = Visibility.Collapsed;
        private Visibility newsVisibility = Visibility.Collapsed;
        private Visibility collectionsVisibility = Visibility.Collapsed;
        private Visibility hubVisibility = Visibility.Collapsed;
        private Visibility quickMenuVisibility = Visibility.Collapsed;
        private bool quickMenuActive;
        private Visibility settingsVisibility = Visibility.Collapsed;
        private Visibility profilesVisibility = Visibility.Collapsed;
        private AvatarView profileAvatar;
        private Visibility sessionCardVisibility = Visibility.Collapsed;
        private Visibility trailerVisibility = Visibility.Collapsed;
        private Visibility gamePageVisibility = Visibility.Collapsed;
        private Visibility gamePagePlayniteVisibility = Visibility.Visible;
        private Visibility chatVisibility = Visibility.Collapsed;
        private Visibility themesVisibility = Visibility.Collapsed;
        private Visibility wizardPreferencesVisibility = Visibility.Collapsed;
        private Visibility signInVisibility = Visibility.Collapsed;
        private Visibility storePageVisibility = Visibility.Collapsed;
        private Visibility storeSearchVisibility = Visibility.Collapsed;
        private Visibility storePricesVisibility = Visibility.Collapsed;
        private Visibility runningVisibility = Visibility.Collapsed;
        private Visibility runningPlayniteVisibility = Visibility.Visible;
        private Visibility introVisibility = Visibility.Collapsed;
        private Visibility playniteHintsVisibility = Visibility.Visible;
        private Visibility statusVisibility = Visibility.Collapsed;
        private Visibility clockVisibility = Visibility.Collapsed;
        private string clockText = "";
        private Visibility friendsPillVisibility = Visibility.Collapsed;
        private Visibility friendsOnlineDot = Visibility.Collapsed;
        private string friendsOnlineText = "0";
        private Visibility friendsUnreadVisibility = Visibility.Collapsed;
        private string friendsUnreadText = "";

        public event PropertyChangedEventHandler PropertyChanged;

        public Visibility HomeVisibility
        {
            get => homeVisibility;
            set => Set(ref homeVisibility, value);
        }

        private Visibility artVisibility = Visibility.Collapsed;

        // Home's background, which the pages of the top bar share.
        public Visibility ArtVisibility
        {
            get => artVisibility;
            set => Set(ref artVisibility, value);
        }

        public Visibility LibraryVisibility
        {
            get => libraryVisibility;
            set => Set(ref libraryVisibility, value);
        }

        public Visibility FriendsVisibility
        {
            get => friendsVisibility;
            set => Set(ref friendsVisibility, value);
        }

        // One trophy large over the whole window; everything behind it blurs.
        private object trophyPopup;
        public object TrophyPopup
        {
            get => trophyPopup;
            set
            {
                if (ReferenceEquals(trophyPopup, value)) return;
                Set(ref trophyPopup, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrophyPopupVisibility)));
            }
        }

        public Visibility TrophyPopupVisibility => trophyPopup == null ? Visibility.Collapsed : Visibility.Visible;

        private System.Windows.Input.ICommand trophyPopupClose;
        public System.Windows.Input.ICommand TrophyPopupClose { get => trophyPopupClose; set => Set(ref trophyPopupClose, value); }

        public Visibility SectionsVisibility => backLabel == null ? Visibility.Visible : Visibility.Collapsed;

        public string BackLabel
        {
            get => backLabel;
            set
            {
                if (backLabel == value) return;
                Set(ref backLabel, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SectionsVisibility)));
            }
        }

        public Visibility TrophiesVisibility
        {
            get => trophiesVisibility;
            set => Set(ref trophiesVisibility, value);
        }

        public Visibility StoreVisibility
        {
            get => storeVisibility;
            set => Set(ref storeVisibility, value);
        }

        public Visibility ActivityVisibility
        {
            get => activityVisibility;
            set => Set(ref activityVisibility, value);
        }

        public Visibility HubVisibility
        {
            get => hubVisibility;
            set => Set(ref hubVisibility, value);
        }

        public Visibility CollectionsVisibility
        {
            get => collectionsVisibility;
            set => Set(ref collectionsVisibility, value);
        }

        public Visibility NewsVisibility
        {
            get => newsVisibility;
            set => Set(ref newsVisibility, value);
        }

        public Visibility QuickMenuVisibility
        {
            get => quickMenuVisibility;
            set => Set(ref quickMenuVisibility, value);
        }

        public bool QuickMenuActive
        {
            get => quickMenuActive;
            set => Set(ref quickMenuActive, value);
        }

        public Visibility SettingsVisibility
        {
            get => settingsVisibility;
            set => Set(ref settingsVisibility, value);
        }

        public Visibility ProfilesVisibility
        {
            get => profilesVisibility;
            set => Set(ref profilesVisibility, value);
        }

        public AvatarView ProfileAvatar
        {
            get => profileAvatar;
            set => Set(ref profileAvatar, value);
        }

        public Visibility SessionCardVisibility
        {
            get => sessionCardVisibility;
            set => Set(ref sessionCardVisibility, value);
        }

        public Visibility TrailerVisibility
        {
            get => trailerVisibility;
            set => Set(ref trailerVisibility, value);
        }

        public Visibility GamePageVisibility
        {
            get => gamePageVisibility;
            set => Set(ref gamePageVisibility, value);
        }

        public Visibility GamePagePlayniteVisibility
        {
            get => gamePagePlayniteVisibility;
            set => Set(ref gamePagePlayniteVisibility, value);
        }

        public Visibility ChatVisibility
        {
            get => chatVisibility;
            set => Set(ref chatVisibility, value);
        }

        public Visibility ThemesVisibility
        {
            get => themesVisibility;
            set => Set(ref themesVisibility, value);
        }

        public Visibility WizardPreferencesVisibility
        {
            get => wizardPreferencesVisibility;
            set => Set(ref wizardPreferencesVisibility, value);
        }

        public Visibility SignInVisibility
        {
            get => signInVisibility;
            set => Set(ref signInVisibility, value);
        }

        public Visibility StorePageVisibility
        {
            get => storePageVisibility;
            set => Set(ref storePageVisibility, value);
        }

        public Visibility StoreSearchVisibility
        {
            get => storeSearchVisibility;
            set => Set(ref storeSearchVisibility, value);
        }

        public Visibility StorePricesVisibility
        {
            get => storePricesVisibility;
            set => Set(ref storePricesVisibility, value);
        }

        public Visibility RunningVisibility
        {
            get => runningVisibility;
            set => Set(ref runningVisibility, value);
        }

        public Visibility RunningPlayniteVisibility
        {
            get => runningPlayniteVisibility;
            set => Set(ref runningPlayniteVisibility, value);
        }

        public Visibility IntroVisibility
        {
            get => introVisibility;
            set => Set(ref introVisibility, value);
        }

        public Visibility PlayniteHintsVisibility
        {
            get => playniteHintsVisibility;
            set => Set(ref playniteHintsVisibility, value);
        }

        public Visibility StatusVisibility
        {
            get => statusVisibility;
            set => Set(ref statusVisibility, value);
        }

        public Visibility ClockVisibility
        {
            get => clockVisibility;
            set => Set(ref clockVisibility, value);
        }

        public string ClockText
        {
            get => clockText;
            set => Set(ref clockText, value);
        }

        public Visibility FriendsPillVisibility
        {
            get => friendsPillVisibility;
            set => Set(ref friendsPillVisibility, value);
        }

        public Visibility FriendsOnlineDot
        {
            get => friendsOnlineDot;
            set => Set(ref friendsOnlineDot, value);
        }

        public string FriendsOnlineText
        {
            get => friendsOnlineText;
            set => Set(ref friendsOnlineText, value);
        }

        public Visibility FriendsUnreadVisibility
        {
            get => friendsUnreadVisibility;
            set => Set(ref friendsUnreadVisibility, value);
        }

        public string FriendsUnreadText
        {
            get => friendsUnreadText;
            set => Set(ref friendsUnreadText, value);
        }

        private void Set<T>(ref T field, T value, [CallerMemberName] string property = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }
}
