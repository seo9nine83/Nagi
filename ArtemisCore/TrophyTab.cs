using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Artemis.Core
{
    public enum TrophyShow { All, Unlocked, Locked }

    public enum TrophyListOrder { Default, NewestUnlocked, RarestFirst }

    public static class TrophyListing
    {
        public static readonly string[] Shows = { "ArtemisCoreTextAll", "ArtemisCoreTextUnlocked", "ArtemisCoreTextLocked" };
        public static readonly string[] Orders = { "ArtemisCoreTextDefaultOrder", "ArtemisCoreTextNewestUnlocked", "ArtemisCoreTextRarestFirst" };
        public static readonly string[] GradeNames = { "ArtemisCoreTextCommon", "ArtemisCoreTextUncommon", "ArtemisCoreTextRare", "ArtemisCoreTextUltraRare", "ArtemisCoreTextPlatinum" };

        public static IReadOnlyList<Trophy> Of(IEnumerable<Trophy> trophies, TrophyShow show, TrophyListOrder order)
        {
            var shown = trophies.Where(t => show == TrophyShow.All || t.Unlocked == (show == TrophyShow.Unlocked));
            switch (order)
            {
                case TrophyListOrder.NewestUnlocked:
                    return shown.OrderBy(t => t.Unlocked ? 0 : 1).ThenByDescending(t => t.UnlockedAt ?? DateTime.MinValue).ThenBy(t => t.Order).ToList();
                case TrophyListOrder.RarestFirst:
                    return shown.OrderBy(t => t.Rarity.HasValue ? 0 : 1).ThenBy(t => t.Rarity ?? 0).ThenBy(t => t.Order).ToList();
                default:
                    return shown.OrderBy(t => t.Order).ToList();
            }
        }

        // Reads like Library's and Achievements' "Sort: …" label, after what the list shows.
        public static string Label(TrophyShow show, TrophyListOrder order) =>
            Words.Say(Shows[(int)show]) + " · " + Words.Say("ArtemisCoreTextSort0", Words.Say(Orders[(int)order]));

        public static string GradeName(TrophyGrade grade) => Words.Say(GradeNames[(int)grade]);

        // When it was unlocked, else how far along a locked trophy that counts is.
        public static string When(Trophy trophy)
        {
            if (trophy.Unlocked) return trophy.UnlockedAt.HasValue ? TrophyText.Date(trophy.UnlockedAt.Value) : null;
            return trophy.ProgressOf > 0 ? TrophyText.Number(trophy.Progress ?? 0) + " / " + TrophyText.Number(trophy.ProgressOf.Value) : null;
        }

        public static string Key(Trophy trophy) => trophy.Order + "|" + trophy.Name;
    }

    public sealed class TrophyRow : Observable
    {
        private bool revealed;
        private bool isFocused;
        private ImageSource icon;

        public TrophyRow(Trophy trophy, bool revealed)
        {
            Trophy = trophy;
            this.revealed = revealed;
            GradeName = TrophyListing.GradeName(trophy.Grade);
            RarityLine = TrophyGrades.RarityLine(trophy);
            When = TrophyListing.When(trophy);
            Percent = !trophy.Rarity.HasValue ? null : Words.Say("ArtemisCoreTextPercent",
                trophy.Rarity.Value < 10 ? trophy.Rarity.Value.ToString("0.0", Words.Culture) : Math.Round(trophy.Rarity.Value).ToString("0", Words.Culture));
            Status = When ?? Words.Say("ArtemisCoreTextStillLocked");
        }

        public Trophy Trophy { get; }
        public TrophyGrade Grade => Trophy.Grade;
        public string GradeName { get; }
        public string RarityLine { get; }
        public string When { get; }
        public string Percent { get; }

        // The two-column pop-up's second line: the unlock date, else what it takes.
        public string Line => Concealed ? When : Trophy.Unlocked ? When ?? Description : Description ?? When;

        // The large view's last line: the unlock date, the progress, or "Still locked".
        public string Status { get; }

        public bool Locked => !Trophy.Unlocked;
        public bool Concealed => Trophy.Hidden && !Trophy.Unlocked && !revealed;
        public string Name => Concealed ? Words.Say("ArtemisCoreTextHiddenAchievement") : Trophy.Name;
        public string Description => Concealed ? null : Trophy.Description;
        public ImageSource Icon { get => icon; set { Set(ref icon, value); Notify(nameof(HasIcon)); } }
        public bool HasIcon => icon != null && !Concealed;
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }

        public void Reveal()
        {
            if (!Concealed) return;
            revealed = true;
            Notify(nameof(Concealed));
            Notify(nameof(Name));
            Notify(nameof(Description));
            Notify(nameof(Line));
            Notify(nameof(HasIcon));
        }
    }

    public sealed class TrophyTabModel : Observable
    {
        private bool hasSet;
        private string note;
        private string countText;
        private string share;
        private string lastUnlock;
        private DoubleCollection ringDash;
        private ImageSource ringImage;
        private bool platinum;
        private IReadOnlyList<TrophyGradeCount> grades = new TrophyGradeCount[0];
        private string label;
        private bool choicesOpen;
        private TrophyRow detail;
        private bool inList;

        public bool HasSet { get => hasSet; set => Set(ref hasSet, value); }
        public string Note { get => note; set => Set(ref note, value); }
        public string CountText { get => countText; set => Set(ref countText, value); }
        // The same summary as Achievements > game: count and share in the ring, the last unlock under it.
        public string Share { get => share; set => Set(ref share, value); }
        public string LastUnlock { get => lastUnlock; set => Set(ref lastUnlock, value); }
        public DoubleCollection RingDash { get => ringDash; set => Set(ref ringDash, value); }
        public ImageSource RingImage { get => ringImage; set => Set(ref ringImage, value); }
        public bool Platinum { get => platinum; set => Set(ref platinum, value); }
        public IReadOnlyList<TrophyGradeCount> Grades { get => grades; set => Set(ref grades, value); }
        public ObservableCollection<TrophyRow> Rows { get; } = new ObservableCollection<TrophyRow>();
        public string Label { get => label; set => Set(ref label, value); }
        public bool ChoicesOpen { get => choicesOpen; set => Set(ref choicesOpen, value); }

        public IReadOnlyList<TrophyChoice> Choices { get; } = TrophyListing.Shows.Select((s, i) => new TrophyChoice(s, i == 0 ? "ArtemisCoreTextShow" : null))
            .Concat(TrophyListing.Orders.Select((o, i) => new TrophyChoice(o, i == 0 ? "Order" : null))).ToList();

        public TrophyRow Detail { get => detail; set { Set(ref detail, value); Notify(nameof(HasDetail)); } }
        public bool HasDetail => detail != null;

        // A trophy row has focus; the rows draw their ring only then.
        public bool InList { get => inList; set => Set(ref inList, value); }
    }

    public sealed class TrophyTab
    {
        public const string FocusName = "ArtemisGamePageTrophiesFocus";
        public const string ListName = "ArtemisGamePageTrophyList";
        private const int PageSize = 24;
        private const double RowRoom = 8;

        // Both the pop-up and Achievements list the trophies in two columns; the page is taller.
        private const int Columns = 2;
        private int VisibleRows => Standalone ? 10 : 7;
        private bool open;
        private readonly TrophyPictures icons;
        private readonly HashSet<string> revealed = new HashSet<string>();
        private FrameworkElement details;
        private string listName;
        private TrophySet set;
        private IReadOnlyList<Trophy> listed = new Trophy[0];
        private TrophyShow show;
        private TrophyListOrder order;
        private int row;
        private int choice;
        private Trophy wanted;

        public TrophyTab(TrophyPictures icons = null, bool standalone = false)
        {
            Standalone = standalone;
            this.icons = icons ?? new TrophyPictures();
        }

        public TrophyTabModel Model { get; } = new TrophyTabModel();

        public event Action FocusMoved;

        public bool Standalone { get; }

        // The sheet's pop-up has no large view of one trophy.
        public bool ListOnly { get; set; }

        public bool InList => Model.InList;

        public bool Concealed => FocusedRow?.Concealed == true;

        public HintPlace HintPlace =>
            Model.HasDetail ? (Model.Detail.Concealed ? HintPlace.TrophyDetailHidden : HintPlace.TrophyDetail)
            : Model.ChoicesOpen ? HintPlace.TrophiesOrder
            : Standalone ? (Concealed ? HintPlace.AchievementsPageHidden : HintPlace.AchievementsPage)
            : open || Model.InList ? (Concealed ? HintPlace.GamePageTrophiesHidden : HintPlace.GamePageTrophies)
            : HintPlace.None;

        private TrophyRow FocusedRow => Model.InList && row < Model.Rows.Count ? Model.Rows[row] : null;

        public void Attach(FrameworkElement view, string itemsName = ListName)
        {
            details = view;
            listName = itemsName;
        }

        // A new page: All in the default order, nothing revealed; trophy, when given, is focused once the data is read.
        public void Start(Trophy focus)
        {
            show = TrophyShow.All;
            order = TrophyListOrder.Default;
            revealed.Clear();
            wanted = focus;
            if (Standalone) row = 0;
            open = false;
            set = null;
            Model.ChoicesOpen = false;
            Model.Detail = null;
            Model.InList = false;
            Model.HasSet = false;
            Model.Note = null;
            Model.Rows.Clear();
        }

        public void Use(TrophySet trophies)
        {
            set = trophies != null && trophies.Total > 0 ? trophies : null;
            Model.HasSet = set != null;
            Model.Note = set == null ? Words.Say("ArtemisCoreTextNoAchievementsForThisGame") : null;
            if (set != null)
            {
                var count = set.Count;
                Model.CountText = count.Text;
                Model.RingDash = TrophyCount.DashFor(count.Fraction, GamePageModel.RingSize, GamePageModel.RingThickness);
                Model.RingImage = TierColors.Ring(TierColors.Of(set), count.Fraction);
                Model.Share = Words.Say("ArtemisCoreTextPercent", set.Share);
                Model.LastUnlock = TrophyText.LastUnlock(set.LastUnlock, DateTime.Now) ?? Words.Say("ArtemisCoreTextNoUnlocksYet");
                Model.Platinum = set.Platinum;
            }

            Model.Grades = set == null ? Array.Empty<TrophyGradeCount>() : TrophyText.Grades(new[] { set })
                .Where(g => g.Grade != TrophyGrade.Platinum).ToArray();
            var keep = FocusedRow?.Trophy;
            List(keep);
            if (wanted != null && set != null)
            {
                var at = listed.ToList().FindIndex(t => TrophyListing.Key(t) == TrophyListing.Key(wanted));
                wanted = null;
                if (at >= 0)
                {
                    row = at;
                    EnsureRows(row);
                    Model.InList = true;
                    if (!Standalone) TakeFocus();
                }
            }

            if (Standalone)
            {
                Model.InList = listed.Count > 0;
                if (set == null) Model.ChoicesOpen = false;
                if (Model.HasDetail)
                {
                    var detail = FocusedRow;
                    Model.Detail = detail != null && TrophyListing.Key(detail.Trophy) == TrophyListing.Key(Model.Detail.Trophy)
                        ? detail : null;
                }
            }

            if (open && !Model.InList && Model.Rows.Count > 0) Enter();
            ShowFocus();
        }

        // The game page's pop-up: focus starts on the first trophy.
        public void Open()
        {
            if (open) return;
            open = true;
            row = 0;
            if (Model.Rows.Count > 0) Enter();
            ShowFocus();
            ScrollToTop();
        }

        // Leaving the tab closes what is open over the list and hides revealed trophies again.
        public void TabLeft()
        {
            open = false;
            Model.ChoicesOpen = false;
            Model.Detail = null;
            Model.InList = false;
            if (revealed.Count > 0)
            {
                revealed.Clear();
                List(null);
            }

            ShowFocus();
        }

        public bool Handle(ArtemisInput input)
        {
            var press = input.Kind == InputKind.Press;
            var acts = press || input.Kind == InputKind.Repeat;
            if (Model.HasDetail) return HandleDetail(input.Action, press);
            if (Model.ChoicesOpen) return HandleChoices(input.Action, press, acts);

            switch (input.Action)
            {
                case ArtemisAction.SortFilter:
                    if (press && set != null) OpenChoices();
                    return set != null;
                case ArtemisAction.MoveDown:
                    if (!Model.InList)
                    {
                        if (press && Model.Rows.Count > 0) Enter();
                        return true;
                    }

                    // Onto a shorter last row, focus lands on its only trophy.
                    if (acts) MoveTo(row / Columns < (listed.Count - 1) / Columns ? Math.Min(row + Columns, listed.Count - 1) : row);
                    return true;
                case ArtemisAction.MoveUp:
                    if (!Model.InList) return false;
                    if (acts) MoveTo(row - Columns);
                    return true;
                case ArtemisAction.MoveLeft:
                    if (Model.InList && acts && row % Columns > 0) MoveTo(row - 1);
                    return Model.InList;
                case ArtemisAction.MoveRight:
                    if (Model.InList && acts && row % Columns < Columns - 1) MoveTo(row + 1);
                    return Model.InList;
                case ArtemisAction.GameMenu:
                    return Model.InList;
                case ArtemisAction.Confirm:
                    if (!Model.InList) return false;
                    if (press && !ListOnly && FocusedRow != null) Model.Detail = FocusedRow;
                    FocusMoved?.Invoke();
                    return true;
                case ArtemisAction.Search:
                    if (press) Reveal(FocusedRow);
                    return true;
                case ArtemisAction.PreviousTab:
                case ArtemisAction.NextTab:
                    return true;
                default:
                    return false;
            }
        }

        private bool HandleDetail(ArtemisAction action, bool press)
        {
            if (!press) return action != ArtemisAction.QuickMenu;
            if (action == ArtemisAction.Back || action == ArtemisAction.Confirm)
            {
                Model.Detail = null;
                FocusMoved?.Invoke();
            }
            else if (action == ArtemisAction.Search) Reveal(Model.Detail);

            return action != ArtemisAction.QuickMenu;
        }

        private bool HandleChoices(ArtemisAction action, bool press, bool acts)
        {
            switch (action)
            {
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    if (acts) choice = Math.Max(0, Math.Min(Model.Choices.Count - 1, choice + (action == ArtemisAction.MoveDown ? 1 : -1)));
                    ShowChoices();
                    return true;
                case ArtemisAction.Confirm:
                    if (press) Pick(choice);
                    return true;
                case ArtemisAction.Back:
                case ArtemisAction.SortFilter:
                    if (press)
                    {
                        Model.ChoicesOpen = false;
                        ShowFocus();
                    }

                    return true;
                case ArtemisAction.QuickMenu:
                    return false;
                default:
                    return true;
            }
        }

        private void OpenChoices()
        {
            choice = (int)show;
            Model.ChoicesOpen = true;
            ShowFocus();
            ShowChoices();
        }

        private void ShowChoices()
        {
            for (var i = 0; i < Model.Choices.Count; i++)
            {
                Model.Choices[i].IsFocused = i == choice;
                Model.Choices[i].IsCurrent = i < TrophyListing.Shows.Length ? i == (int)show : i - TrophyListing.Shows.Length == (int)order;
            }

            FocusMoved?.Invoke();
        }

        private void Pick(int at)
        {
            if (at < TrophyListing.Shows.Length) show = (TrophyShow)at;
            else order = (TrophyListOrder)(at - TrophyListing.Shows.Length);
            Model.ChoicesOpen = false;
            row = 0;
            List(null);
            Model.InList = Model.Rows.Count > 0;
            if (!Standalone && Model.InList) TakeFocus();
            ShowFocus();
            ScrollToTop();
        }

        private void List(Trophy keep)
        {
            listed = set == null ? new Trophy[0] : TrophyListing.Of(set.Trophies, show, order);
            Model.Label = set == null ? null : TrophyListing.Label(show, order);
            Model.Rows.Clear();
            if (keep != null)
            {
                var at = listed.ToList().FindIndex(t => TrophyListing.Key(t) == TrophyListing.Key(keep));
                row = at >= 0 ? at : Math.Min(row, Math.Max(0, listed.Count - 1));
            }

            EnsureRows(Math.Max(row, 0));
        }

        // Rows are built a page at a time as focus nears the end, so a game with a thousand trophies opens at once.
        private void EnsureRows(int index)
        {
            var target = Math.Min(listed.Count, (index / PageSize + 2) * PageSize);
            var added = new List<TrophyRow>();
            while (Model.Rows.Count < target)
            {
                var trophy = listed[Model.Rows.Count];
                var item = new TrophyRow(trophy, revealed.Contains(TrophyListing.Key(trophy)));
                Model.Rows.Add(item);
                added.Add(item);
            }

            icons.Load(added, details?.Dispatcher);
        }

        private void MoveTo(int index)
        {
            if (index < 0 || index >= listed.Count) return;
            row = index;
            EnsureRows(row);
            ShowFocus();
        }

        private void Enter()
        {
            row = Math.Min(row, Model.Rows.Count - 1);
            if (row < 0) return;
            Model.InList = true;
            TakeFocus();
            ShowFocus();
        }

        private void Reveal(TrophyRow target)
        {
            if (target == null || !target.Concealed) return;
            revealed.Add(TrophyListing.Key(target.Trophy));
            target.Reveal();
            FocusMoved?.Invoke();
        }

        private void TakeFocus() => details?.Dispatcher.BeginInvoke(new Action(() => VisualTree.Named<FrameworkElement>(details, FocusName)?.Focus()),
            DispatcherPriority.Loaded);

        private void ShowFocus()
        {
            for (var i = 0; i < Model.Rows.Count; i++) Model.Rows[i].IsFocused = Model.InList && !Model.ChoicesOpen && i == row;
            BringIntoView();
            FocusMoved?.Invoke();
        }

        private void BringIntoView()
        {
            if (details == null || !Model.InList) return;
            var index = row;
            details.Dispatcher.BeginInvoke(new Action(() =>
            {
                var list = VisualTree.Named<ItemsControl>(details, listName);
                var first = list?.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                if (!(list?.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement item) || first == null) return;
                if (!(list.Parent is ScrollViewer scroller))
                {
                    item.BringIntoView(new Rect(-RowRoom, -RowRoom, item.ActualWidth + 2 * RowRoom, item.ActualHeight + 2 * RowRoom));
                    return;
                }

                // Always whole rows: the window only moves by whole rows, so nothing is cut at either end.
                var second = list.ItemContainerGenerator.ContainerFromIndex(Columns) as FrameworkElement;
                var pitch = second != null
                    ? second.TransformToAncestor(list).Transform(new Point(0, 0)).Y - first.TransformToAncestor(list).Transform(new Point(0, 0)).Y
                    : first.ActualHeight;
                if (pitch <= 0) return;
                var top = (int)Math.Round(scroller.VerticalOffset / pitch);
                var line = index / Columns;
                if (line < top) top = line;
                else if (line > top + VisibleRows - 1) top = line - VisibleRows + 1;
                if (Model.Rows.Count == listed.Count) top = Math.Min(top, Math.Max(0, (Model.Rows.Count + Columns - 1) / Columns - VisibleRows));
                scroller.ScrollToVerticalOffset(Math.Max(0, top) * pitch);
            }), DispatcherPriority.Loaded);
        }

        private void ScrollToTop() => details?.Dispatcher.BeginInvoke(new Action(() =>
        {
            var list = VisualTree.Named<ItemsControl>(details, listName);
            (list?.Parent as ScrollViewer)?.ScrollToTop();
        }), DispatcherPriority.Loaded);
    }
}
