using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Artemis.Core
{
    public sealed class WizardPreferencesModel : Observable
    {
        private string problem;
        private bool finishFocused;

        internal WizardPreferencesModel(IReadOnlyList<SettingRow> rows, Action back, Action finish)
        {
            Rows = rows;
            Back = new ActionCommand(back);
            Finish = new ActionCommand(finish);
        }

        public IReadOnlyList<SettingRow> Rows { get; }
        public ActionCommand Back { get; }
        public ActionCommand Finish { get; }
        public string FinishLabel => Words.Say("ArtemisCoreTextFinishSetup");
        public IReadOnlyList<bool> WizardSteps { get; } = Core.WizardSteps.At(Core.WizardSteps.Settings);
        public bool FinishFocused { get => finishFocused; internal set => Set(ref finishFocused, value); }
        public string Problem { get => problem; internal set => Set(ref problem, value); }
    }

    public sealed class WizardPreferences
    {
        private readonly LiveState live;
        private readonly SettingsStore settings;
        private readonly Func<ArtemisSettings, bool> complete;
        private readonly SettingRow[] rows;
        private ArtemisSettings draft;
        private WizardPreferencesModel model;
        private ContentControl host;
        private int position;

        internal WizardPreferences(LiveState live, SettingsStore settings, Func<ArtemisSettings, bool> complete)
        {
            this.live = live;
            this.settings = settings;
            this.complete = complete;
            var catalog = SettingsCatalog.Build(Array.Empty<Palette>()).SelectMany(group => group.Rows).ToList();
            rows = new[] { "ArtemisCoreTextDisplayGameArtFullScreen", "ArtemisCoreTextMotion", "ArtemisCoreTextCoverSize", "ArtemisCoreTextInterfaceSounds" }
                .Select(key => catalog.Single(row => row.LabelKey == key)).ToArray();
            for (var index = 0; index < rows.Length; index++)
            {
                var at = index;
                rows[at].Pick = new ActionCommand(() => ChangeRow(at, rows[at].Activated()));
            }
        }

        public bool IsOpen { get; private set; }
        internal string HintAction => position == rows.Length ? "ArtemisCoreTextFinishSetup" : "ArtemisCoreTextChange";

        internal event Action FocusMoved;
        internal event Action BackRequested;
        internal event Action Finished;

        internal void Attach(Window window) => host = VisualTree.Named<ContentControl>(window, "ArtemisWizardPreferencesHost");

        internal bool CanOpen => host != null && !IsOpen;

        internal bool Open(ArtemisSettings profileDraft = null)
        {
            if (!CanOpen) return false;
            draft = profileDraft ?? draft ?? settings.Current.Clone();
            position = 0;
            model = new WizardPreferencesModel(rows, Back, Finish);
            foreach (var row in rows) row.Refresh(draft);
            host.Content = model;
            IsOpen = true;
            live.WizardPreferencesVisibility = Visibility.Visible;
            Focus();
            ShowFocus();
            return true;
        }

        internal void Focus() => host?.Focus();

        internal bool Owns(PadButton button) => IsOpen;

        internal bool Handle(ArtemisInput input)
        {
            if (!IsOpen) return false;
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            switch (input.Action)
            {
                case ArtemisAction.MoveUp:
                case ArtemisAction.MoveDown:
                    position = Math.Max(0, Math.Min(rows.Length, position + (input.Action == ArtemisAction.MoveDown ? 1 : -1)));
                    ShowFocus();
                    break;
                case ArtemisAction.MoveLeft:
                case ArtemisAction.MoveRight:
                    if (position < rows.Length)
                        ChangeRow(position, rows[position].Stepped(input.Action == ArtemisAction.MoveRight ? 1 : -1));
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (position < rows.Length) ChangeRow(position, rows[position].Activated());
                    else Finish();
                    break;
                case ArtemisAction.Back:
                    if (press) Back();
                    break;
            }

            return true;
        }

        private void ChangeRow(int index, object value)
        {
            if (!IsOpen) return;
            position = index;
            rows[index].Write(draft, value);
            rows[index].Refresh(draft);
            ShowFocus();
        }

        private void ShowFocus()
        {
            for (var i = 0; i < rows.Length; i++) rows[i].IsFocused = position == i;
            model.FinishFocused = position == rows.Length;
            FocusMoved?.Invoke();
        }

        private void Back()
        {
            if (IsOpen) BackRequested?.Invoke();
        }

        private void Finish()
        {
            if (!IsOpen) return;
            position = rows.Length;
            ShowFocus();
            if (!complete(draft))
            {
                model.Problem = Words.Say("ArtemisCoreTextWizardPreferencesSaveFailed");
                return;
            }

            Hide();
            draft = null;
            Finished?.Invoke();
        }

        internal void Hide()
        {
            IsOpen = false;
            live.WizardPreferencesVisibility = Visibility.Collapsed;
        }
    }
}
