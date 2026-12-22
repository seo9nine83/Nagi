using System;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace Nagi.Core
{
    public enum GamePageZone { Actions, Shots, Viewer }

    public sealed class GamePageShots : Observable
    {
        private readonly ObservableCollection<StoreShot> shots = new ObservableCollection<StoreShot>();
        private GamePageZone zone;
        private bool isLoading;
        private ImageSource viewed;
        private int shotIndex;
        private ImageSource trailerPicture;

        public GamePageShots() => Shots = new ReadOnlyObservableCollection<StoreShot>(shots);

        public string Title => HasTrailer ? Words.Say("NagiCoreTextMedia") : Words.Say("NagiCoreTextScreenshots");
        public ReadOnlyObservableCollection<StoreShot> Shots { get; }
        public bool HasShots => Shots.Count > 0;
        public bool HasTrailer => TrailerPath != null;
        public bool HasMedia => HasTrailer || HasShots;
        public bool TrailerFocused => Zone == GamePageZone.Shots && shotIndex == -1;
        public ImageSource TrailerPicture { get => trailerPicture; internal set => Set(ref trailerPicture, value); }
        public bool IsLoading { get => isLoading; internal set => Set(ref isLoading, value); }
        public GamePageZone Zone => zone;
        public bool ViewerOpen => Zone == GamePageZone.Viewer;
        public ImageSource Viewed { get => viewed; internal set => Set(ref viewed, value); }
        private ImageSource large;
        public ImageSource Large { get => large; internal set => Set(ref large, value); }
        public string PositionText => Zone == GamePageZone.Actions ? null
            : (shotIndex + 1 + (HasTrailer ? 1 : 0)) + " / " + (Shots.Count + (HasTrailer ? 1 : 0));
        public string ViewedCount => ViewerOpen ? (shotIndex + 1) + " / " + Shots.Count : null;

        internal int ShotIndex => shotIndex;
        internal string TrailerPath { get; private set; }
        internal StoreShot FocusedShot => Zone != GamePageZone.Actions && shotIndex >= 0 ? Shots[shotIndex] : null;

        internal bool SetTrailer(string path)
        {
            if (TrailerPath == path) return false;
            if (TrailerFocused) ReturnToActions();
            TrailerPath = path;
            TrailerPicture = null;
            Notify(nameof(HasTrailer));
            Notify(nameof(HasMedia));
            Notify(nameof(Title));
            return true;
        }

        internal bool BeginLookup(bool loading)
        {
            var restoreFocus = Zone != GamePageZone.Actions && !TrailerFocused;
            if (restoreFocus) ReturnToActions();
            IsLoading = loading;
            shots.Clear();
            Notify(nameof(HasShots));
            Notify(nameof(HasMedia));
            return restoreFocus;
        }

        internal void Show(StoreShot[] found)
        {
            foreach (var shot in found) shots.Add(shot);
            Notify(nameof(HasShots));
            Notify(nameof(HasMedia));
            IsLoading = false;
        }

        internal void ReturnToActions() => Select(GamePageZone.Actions, 0);

        internal void FocusTrailer() => Select(GamePageZone.Shots, -1);

        internal void OpenRow() => Select(GamePageZone.Shots, HasTrailer ? -1 : 0);

        internal bool Handle(NagiInput input, Action<int> stepTab, Action playTrailer = null)
        {
            var press = input.Kind == InputKind.Press;
            var moves = press || input.Kind == InputKind.Repeat;
            switch (input.Action)
            {
                case NagiAction.MoveDown when Zone == GamePageZone.Actions && HasMedia && moves:
                    Select(GamePageZone.Shots, HasTrailer ? -1 : 0);
                    return true;
                case NagiAction.MoveUp when Zone == GamePageZone.Shots:
                case NagiAction.MoveDown when Zone == GamePageZone.Shots:
                    return true;
                case NagiAction.MoveLeft when Zone != GamePageZone.Actions && moves:
                case NagiAction.MoveRight when Zone != GamePageZone.Actions && moves:
                    var index = shotIndex + (input.Action == NagiAction.MoveRight ? 1 : -1);
                    var first = Zone == GamePageZone.Shots && HasTrailer ? -1 : 0;
                    Select(Zone, Math.Max(first, Math.Min(Shots.Count - 1, index)));
                    return true;
                case NagiAction.Confirm when Zone != GamePageZone.Actions:
                    if (Zone == GamePageZone.Shots && press)
                    {
                        if (TrailerFocused) playTrailer?.Invoke();
                        else Select(GamePageZone.Viewer, shotIndex);
                    }
                    return true;
                case NagiAction.Back when Zone == GamePageZone.Shots:
                    if (press) ReturnToActions();
                    return true;
                case NagiAction.Back when ViewerOpen:
                    if (press) Select(GamePageZone.Shots, shotIndex);
                    return true;
                case NagiAction.PreviousTab when Zone != GamePageZone.Actions:
                case NagiAction.NextTab when Zone != GamePageZone.Actions:
                    if (moves)
                    {
                        var least = Zone == GamePageZone.Shots && HasTrailer ? -1 : 0;
                        Select(Zone, Math.Max(least, Math.Min(Shots.Count - 1, shotIndex + (input.Action == NagiAction.NextTab ? 1 : -1))));
                    }
                    return true;
                default:
                    return false;
            }
        }

        private void Select(GamePageZone next, int index)
        {
            if (next == zone && index == shotIndex) return;
            var before = FocusedShot;
            if (before != null) before.IsFocused = false;
            shotIndex = index;
            Set(ref zone, next, nameof(Zone));
            var focused = FocusedShot;
            if (focused != null) focused.IsFocused = true;
            Viewed = ViewerOpen ? focused.Picture : null;
            Large = Zone == GamePageZone.Actions ? null : TrailerFocused ? TrailerPicture : focused?.Picture;
            Notify(nameof(PositionText));
            Notify(nameof(ViewerOpen));
            Notify(nameof(ViewedCount));
            Notify(nameof(TrailerFocused));
        }
    }
}
