using System.Windows.Input;
using Playnite.SDK.Events;

namespace Artemis.Core
{
    public enum PadButton { None, A, B, X, Y, LB, RB, LT, RT, Start, View, Guide, L3, R3, Up, Down, Left, Right, FilterPresetsKey }

    public enum ArtemisAction
    {
        None, Confirm, Back, GameMenu, Search, PreviousTab, NextTab, PreviousSection, NextSection, SortFilter, SwitchScreen,
        QuickMenu, JumpToFirst, LetterJump, MoveUp, MoveDown, MoveLeft, MoveRight, Guide, LibraryFilters, LibraryFilterPresets
    }

    public static class ButtonGrammar
    {
        public const int FastRepeatMs = 50;

        public static ArtemisAction ActionFor(PadButton button)
        {
            switch (button)
            {
                case PadButton.A: return ArtemisAction.Confirm;
                case PadButton.B: return ArtemisAction.Back;
                case PadButton.X: return ArtemisAction.GameMenu;
                case PadButton.Y: return ArtemisAction.Search;
                case PadButton.LB: return ArtemisAction.PreviousTab;
                case PadButton.RB: return ArtemisAction.NextTab;
                case PadButton.LT: return ArtemisAction.PreviousSection;
                case PadButton.RT: return ArtemisAction.NextSection;
                case PadButton.Start: return ArtemisAction.QuickMenu;
                case PadButton.View: return ArtemisAction.SwitchScreen;
                case PadButton.Guide: return ArtemisAction.Guide;
                case PadButton.L3: return ArtemisAction.JumpToFirst;
                case PadButton.R3: return ArtemisAction.LetterJump;
                case PadButton.Up: return ArtemisAction.MoveUp;
                case PadButton.Down: return ArtemisAction.MoveDown;
                case PadButton.Left: return ArtemisAction.MoveLeft;
                case PadButton.Right: return ArtemisAction.MoveRight;
                case PadButton.FilterPresetsKey: return ArtemisAction.LibraryFilterPresets;
                default: return ArtemisAction.None;
            }
        }

        public static bool Repeats(PadButton button) =>
            button == PadButton.Up || button == PadButton.Down || button == PadButton.Left || button == PadButton.Right;

        // Held directions repeat after 400 ms, every 100 ms, then every 50 ms once held for 600 ms.
        public static int RepeatsDue(double heldMs)
        {
            if (heldMs < 400) return 0;
            if (heldMs < 600) return 1 + (int)((heldMs - 400) / 100);
            return 3 + (int)((heldMs - 600) / FastRepeatMs);
        }

        public static PadButton FromController(ControllerInput input)
        {
            switch (input)
            {
                case ControllerInput.A: return PadButton.A;
                case ControllerInput.B: return PadButton.B;
                case ControllerInput.X: return PadButton.X;
                case ControllerInput.Y: return PadButton.Y;
                case ControllerInput.LeftShoulder: return PadButton.LB;
                case ControllerInput.RightShoulder: return PadButton.RB;
                case ControllerInput.TriggerLeft: return PadButton.LT;
                case ControllerInput.TriggerRight: return PadButton.RT;
                case ControllerInput.Start: return PadButton.Start;
                case ControllerInput.Back: return PadButton.View;
                case ControllerInput.Guide: return PadButton.Guide;
                case ControllerInput.LeftStick: return PadButton.L3;
                case ControllerInput.RightStick: return PadButton.R3;
                case ControllerInput.DPadUp:
                case ControllerInput.LeftStickUp: return PadButton.Up;
                case ControllerInput.DPadDown:
                case ControllerInput.LeftStickDown: return PadButton.Down;
                case ControllerInput.DPadLeft:
                case ControllerInput.LeftStickLeft: return PadButton.Left;
                case ControllerInput.DPadRight:
                case ControllerInput.LeftStickRight: return PadButton.Right;
                default: return PadButton.None;
            }
        }

        // While text is being written, keys that type stay text; only these still act as buttons.
        public static PadButton FromKeyWhileTyping(Key key, ModifierKeys modifiers)
        {
            switch (key)
            {
                case Key.Escape:
                case Key.Up:
                case Key.Down:
                case Key.Left:
                case Key.Right:
                case Key.PageUp:
                case Key.PageDown:
                case Key.Tab:
                case Key.Home:
                    return FromKey(key, modifiers);
                default:
                    return PadButton.None;
            }
        }

        // Keyboard keys reach every button; Ctrl and Alt combinations stay Windows' and Playnite's.
        public static PadButton FromKey(Key key, ModifierKeys modifiers)
        {
            if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0) return PadButton.None;
            var shift = (modifiers & ModifierKeys.Shift) != 0;
            switch (key)
            {
                case Key.Enter:
                case Key.Space: return PadButton.A;
                case Key.Escape:
                case Key.Back:
                case Key.BrowserBack: return PadButton.B;
                case Key.M:
                case Key.Apps: return PadButton.X;
                case Key.F:
                case Key.F3:
                case Key.BrowserSearch: return PadButton.Y;
                case Key.Q: return PadButton.LB;
                case Key.E: return PadButton.RB;
                case Key.PageUp: return PadButton.LT;
                case Key.PageDown: return PadButton.RT;
                case Key.Tab: return shift ? PadButton.None : PadButton.Start;
                case Key.V: return PadButton.View;
                case Key.G: return PadButton.Guide;
                case Key.Home: return PadButton.L3;
                case Key.J: return PadButton.R3;
                case Key.P: return PadButton.FilterPresetsKey;
                case Key.Up: return PadButton.Up;
                case Key.Down: return PadButton.Down;
                case Key.Left: return PadButton.Left;
                case Key.Right: return PadButton.Right;
                default: return PadButton.None;
            }
        }
    }
}
