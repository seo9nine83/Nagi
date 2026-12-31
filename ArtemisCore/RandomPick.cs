using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    // What the draw may choose from; kept between sessions.
    internal sealed class PickFilters
    {
        public const int AnyTime = 3;
        public const int AnyPlayed = 2;

        public int Time = AnyTime;      // under 3 h, under 10 h, 20 h or more, any
        public int Played = AnyPlayed;  // never, under an hour, any
        public bool Installed;
        public bool OffSteam;
        public string Scope = "";

        public bool Fits(bool installed, bool steam, ulong playedSeconds, long beatSeconds)
        {
            if (Installed && !installed) return false;
            if (OffSteam && steam) return false;
            if (Played == 0 && playedSeconds > 0) return false;
            if (Played == 1 && playedSeconds >= 3600) return false;
            if (Time == AnyTime) return true;
            if (beatSeconds <= 0) return false;
            if (Time == 0) return beatSeconds < 3 * 3600;
            if (Time == 1) return beatSeconds < 10 * 3600;
            return beatSeconds >= 20 * 3600;
        }

        public string Write() => string.Join("\n", "time=" + Time, "played=" + Played, "installed=" + (Installed ? 1 : 0),
            "offsteam=" + (OffSteam ? 1 : 0), "scope=" + Scope);

        public static PickFilters Read(string text)
        {
            var filters = new PickFilters();
            foreach (var line in (text ?? "").Split('\n'))
            {
                var at = line.IndexOf('=');
                if (at < 0) continue;
                var key = line.Substring(0, at);
                var value = line.Substring(at + 1).Trim();
                int.TryParse(value, out var number);
                if (key == "time" && number >= 0 && number <= AnyTime) filters.Time = number;
                if (key == "played" && number >= 0 && number <= AnyPlayed) filters.Played = number;
                if (key == "installed") filters.Installed = number == 1;
                if (key == "offsteam") filters.OffSteam = number == 1;
                if (key == "scope") filters.Scope = value;
            }

            return filters;
        }
    }

    public sealed class PickSlot : Observable
    {
        private ImageSource cover;

        public string Name { get; internal set; }
        public ImageSource Cover { get => cover; set => Set(ref cover, value); }
        internal Guid GameId { get; set; }
        internal string CoverPath { get; set; }
    }

    public sealed class PickChip : Observable
    {
        private bool isOn;
        private bool isFocused;

        public string Group { get; internal set; }
        public string Text { get; internal set; }
        public bool IsOn { get => isOn; set => Set(ref isOn, value); }
        public bool IsFocused { get => isFocused; set => Set(ref isFocused, value); }
        public ICommand Pick { get; internal set; }
        internal Action Apply { get; set; }
        internal Func<bool> On { get; set; }
    }

    public sealed class RandomPickModel : Observable
    {
        private PickSlot s0, s1, s2, s3, s4;
        private string scope, count, result;
        private IReadOnlyList<string> tags = new string[0];
        private string playText;
        private bool spinning, empty;

        public string Title { get; internal set; }
        public string Subtitle { get; internal set; }
        public string CloseText { get; internal set; }
        public string AgainText { get; internal set; }
        public string SheetText { get; internal set; }
        public IReadOnlyList<PickChip> Chips { get; internal set; }
        public PickSlot S0 { get => s0; internal set => Set(ref s0, value); }
        public PickSlot S1 { get => s1; internal set => Set(ref s1, value); }
        public PickSlot S2 { get => s2; internal set => Set(ref s2, value); }
        public PickSlot S3 { get => s3; internal set => Set(ref s3, value); }
        public PickSlot S4 { get => s4; internal set => Set(ref s4, value); }
        public string Scope { get => scope; internal set => Set(ref scope, value); }
        public string Count { get => count; internal set => Set(ref count, value); }
        public string Result { get => result; internal set => Set(ref result, value); }
        public IReadOnlyList<string> Tags { get => tags; internal set => Set(ref tags, value); }
        public string PlayText { get => playText; internal set => Set(ref playText, value); }
        public bool Spinning { get => spinning; internal set => Set(ref spinning, value); }
        public bool Empty { get => empty; internal set => Set(ref empty, value); }
        public ICommand Close { get; internal set; }
        public ICommand NextScope { get; internal set; }
        public ICommand Play { get; internal set; }
        public ICommand Again { get; internal set; }
        public ICommand Sheet { get; internal set; }
    }

    // Home's first card: draws one game of the library with a reel of five covers.
    public sealed class RandomPick
    {
        public const string HostName = "ArtemisRandomHost";
        private const int FastSteps = 14;
        private const int FastMs = 70;
        private static readonly int[] SlowMs = { 100, 150, 210, 280, 360 };
        private const int CoverDecodeWidth = 320;
        private const int ReelGames = 24;
        private static readonly Guid SteamLibrary = Guid.Parse("cb91dfc9-b977-43bf-8e70-55f46e410fab");

        // Programs added as games, matched by their whole name.
        private static readonly Regex Apps = new Regex(
            @"^\s*(discord|retroarch|(google )?chrome|(mozilla )?firefox|microsoft edge|spotify|steam( big picture)?|epic games launcher|gog galaxy|obs studio|netflix|youtube|kodi|emulationstation(-de)?|retrobat|launchbox|playnite|dolphin|pcsx2|rpcs3|cemu|yuzu|ryujinx|ppsspp|duckstation|xenia|mame)(\s*\(.*\))?\s*$",
            RegexOptions.IgnoreCase);

        private readonly IPlayniteAPI api;
        private readonly Random random = new Random();
        private readonly HashSet<Guid> seen = new HashSet<Guid>();
        private readonly Dictionary<string, ImageSource> pictures = new Dictionary<string, ImageSource>();
        private ContentControl host;
        private RandomPickModel model;
        private DispatcherTimer spin;
        private DispatcherTimer debounce;
        private PickFilters filters;
        private List<CollectionFilter> scopes = new List<CollectionFilter>();
        private List<Game> pool = new List<Game>();
        private List<PickSlot> reel = new List<PickSlot>();
        private readonly List<PickSlot> shown = new List<PickSlot>();
        private PickSlot winner;
        private int step;
        private int chip = -1;

        public RandomPick(IPlayniteAPI api)
        {
            this.api = api;
        }

        public Func<HltbReader> Times { get; set; }
        public Func<List<CollectionFilter>> Scopes { get; set; }
        public string DataFolder { get; set; }
        public Action<Guid> SheetRequested { get; set; }
        public Action<Guid> PlayRequested { get; set; }
        public event Action Closed;
        public bool IsOpen => model != null;

        private static bool Spanish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
        private static string T(string english, string spanish) => Spanish ? spanish : english;
        private string FiltersFile => DataFolder == null ? null : Path.Combine(DataFolder, "random-pick.txt");

        public void Attach(Window window)
        {
            host = VisualTree.Named<ContentControl>(window, HostName);
            if (host == null) return;
            spin = new DispatcherTimer(DispatcherPriority.Render, host.Dispatcher);
            spin.Tick += (s, e) => Step();
            // Several filters can be set before the reel turns again.
            debounce = new DispatcherTimer(DispatcherPriority.Normal, host.Dispatcher) { Interval = TimeSpan.FromMilliseconds(450) };
            debounce.Tick += (s, e) => Roll();
        }

        public void Open()
        {
            if (host == null || IsOpen) return;
            filters = Load();
            scopes = Scopes?.Invoke() ?? new List<CollectionFilter>();
            chip = -1;
            model = new RandomPickModel
            {
                Title = "Random picks",
                Subtitle = T("What shall we play tonight?", "\u00bfQu\u00e9 juego esta noche?"),
                CloseText = T("Close", "Cerrar"),
                AgainText = T("Draw again", "Volver a tirar"),
                SheetText = T("Details & progress", "Ficha y progreso"),
                Chips = Chips(),
                Close = new ActionCommand(Close),
                NextScope = new ActionCommand(() => StepScope(1)),
                Play = new ActionCommand(Play),
                Again = new ActionCommand(Roll),
                Sheet = new ActionCommand(OpenSheet)
            };
            Refresh();
            host.Content = model;
            host.Visibility = Visibility.Visible;
            Roll();
        }

        public void Close()
        {
            if (model == null) return;
            spin.Stop();
            debounce.Stop();
            model = null;
            host.Visibility = Visibility.Collapsed;
            host.Content = null;
            Closed?.Invoke();
        }

        public bool Handle(ArtemisInput input)
        {
            if (input.Action == ArtemisAction.QuickMenu) return false;
            var press = input.Kind == InputKind.Press;
            if (!press && input.Kind != InputKind.Repeat) return true;
            var chips = model.Chips;
            switch (input.Action)
            {
                case ArtemisAction.MoveUp:
                    if (chip < 0) FocusChip(0);
                    break;
                case ArtemisAction.MoveDown:
                    FocusChip(-1);
                    break;
                case ArtemisAction.MoveLeft:
                    if (chip > 0) FocusChip(chip - 1);
                    break;
                case ArtemisAction.MoveRight:
                    if (chip >= 0 && chip < chips.Count - 1) FocusChip(chip + 1);
                    break;
                case ArtemisAction.PreviousSection:
                    if (press) StepScope(-1);
                    break;
                case ArtemisAction.NextSection:
                    if (press) StepScope(1);
                    break;
                case ArtemisAction.Confirm:
                    if (!press) break;
                    if (chip >= 0) Choose(chips[chip]);
                    else Play();
                    break;
                case ArtemisAction.Search:
                    if (press) Roll();
                    break;
                case ArtemisAction.GameMenu:
                    if (press) OpenSheet();
                    break;
                case ArtemisAction.Back:
                    if (press) Close();
                    break;
            }

            return true;
        }

        private List<PickChip> Chips()
        {
            var chips = new List<PickChip>();
            void Add(string group, string text, Func<bool> on, Action apply)
            {
                var item = new PickChip { Group = group, Text = text, On = on, Apply = apply };
                item.Pick = new ActionCommand(() => Choose(item));
                chips.Add(item);
            }

            // Times come from the HowLongToBeat add-on; without it the group stays out.
            if (Times?.Invoke() != null)
            {
                Add(T("Length", "Tiempo"), "< 3 h", () => filters.Time == 0, () => filters.Time = 0);
                Add(null, "< 10 h", () => filters.Time == 1, () => filters.Time = 1);
                Add(null, T("Long (20 h+)", "Largo (\u2265 20 h)"), () => filters.Time == 2, () => filters.Time = 2);
                Add(null, T("Any", "Todos"), () => filters.Time == PickFilters.AnyTime, () => filters.Time = PickFilters.AnyTime);
            }
            else filters.Time = PickFilters.AnyTime;

            Add(T("Played", "Jugados"), T("Never", "Nunca"), () => filters.Played == 0, () => filters.Played = 0);
            Add(null, T("A little", "Poco"), () => filters.Played == 1, () => filters.Played = 1);
            Add(null, T("Any", "Todos"), () => filters.Played == PickFilters.AnyPlayed, () => filters.Played = PickFilters.AnyPlayed);
            Add(T("Options", "Opciones"), T("Installed", "Instalados"), () => filters.Installed, () => filters.Installed = !filters.Installed);
            Add(null, T("Not on Steam", "Fuera de Steam"), () => filters.OffSteam, () => filters.OffSteam = !filters.OffSteam);
            return chips;
        }

        private void FocusChip(int at)
        {
            chip = at;
            for (var i = 0; i < model.Chips.Count; i++) model.Chips[i].IsFocused = i == at;
        }

        private void Choose(PickChip item)
        {
            item.Apply();
            Changed();
        }

        private void StepScope(int by)
        {
            var at = scopes.FindIndex(s => s.Key == filters.Scope) + 1;
            at = (at + by + scopes.Count + 1) % (scopes.Count + 1);
            filters.Scope = at == 0 ? "" : scopes[at - 1].Key;
            Changed();
        }

        // The count moves at once; the reel waits for the last change.
        private void Changed()
        {
            spin.Stop();
            model.Spinning = false;
            winner = null;
            Refresh();
            model.Result = model.Empty ? NoneText() : T("Drawing\u2026", "Tirando\u2026");
            model.Tags = new string[0];
            Save();
            debounce.Stop();
            debounce.Start();
        }

        private void Refresh()
        {
            foreach (var item in model.Chips) item.IsOn = item.On();
            var scope = scopes.FirstOrDefault(s => s.Key == filters.Scope);
            if (scope == null) filters.Scope = "";
            model.Scope = scope?.Name ?? T("Whole library", "Toda la biblioteca");
            pool = Pool(filters, scope);
            model.Count = pool.Count + " " + (pool.Count == 1 ? T("possible game", "juego posible") : T("possible games", "juegos posibles"));
            model.Empty = pool.Count == 0;
        }

        private IEnumerable<Game> Source(CollectionFilter scope) =>
            (scope == null ? api.Database.Games.Where(g => !g.Hidden) : scope.Games.Select(id => api.Database.Games.Get(id)).Where(g => g != null))
                .Where(g => !Apps.IsMatch(g.Name ?? ""));

        private List<Game> Pool(PickFilters with, CollectionFilter scope)
        {
            var times = with.Time == PickFilters.AnyTime ? null : Times?.Invoke();
            return Source(scope).Where(g => with.Fits(g.IsInstalled, IsSteam(g), g.Playtime,
                times == null ? 0 : Beat(times, g.Id))).ToList();
        }

        private static long Beat(HltbReader times, Guid gameId)
        {
            var found = times.Read(gameId);
            return found == null ? 0 : found.MainStory > 0 ? found.MainStory : found.MainExtras;
        }

        private static bool IsSteam(Game game) =>
            game.PluginId == SteamLibrary || string.Equals(game.Source?.Name, "Steam", StringComparison.OrdinalIgnoreCase);

        // Names the one filter that, lifted, would give games again.
        private string NoneText()
        {
            var scope = scopes.FirstOrDefault(s => s.Key == filters.Scope);
            bool Without(Action<PickFilters> lift)
            {
                var other = PickFilters.Read(filters.Write());
                lift(other);
                return Pool(other, scope).Count > 0;
            }

            if (filters.Installed && Without(f => f.Installed = false)) return T("Nothing installed fits", "Nada instalado cumple el resto");
            if (filters.OffSteam && Without(f => f.OffSteam = false)) return T("Nothing outside Steam fits", "Nada fuera de Steam cumple el resto");
            if (filters.Time != PickFilters.AnyTime && Without(f => f.Time = PickFilters.AnyTime))
                return T("The length filter leaves nothing", "El filtro de tiempo no deja ning\u00fan juego");
            if (filters.Played != PickFilters.AnyPlayed && Without(f => f.Played = PickFilters.AnyPlayed))
                return T("The played filter leaves nothing", "El filtro de jugados no deja ning\u00fan juego");
            return T("No game fits these filters", "Ning\u00fan juego cumple estos filtros");
        }

        private void Roll()
        {
            if (model == null) return;
            debounce.Stop();
            spin.Stop();
            Refresh();
            winner = null;
            model.Tags = new string[0];
            if (pool.Count == 0)
            {
                model.Spinning = false;
                model.Result = NoneText();
                if (model.S0 == null) Set(Enumerable.Range(0, 5).Select(i => new PickSlot { Name = "" }).ToList());
                return;
            }

            // Games already drawn wait until the rest have had their turn.
            var fresh = pool.Where(g => !seen.Contains(g.Id)).ToList();
            if (fresh.Count == 0)
            {
                seen.Clear();
                fresh = pool;
            }

            var chosen = fresh[random.Next(fresh.Count)];
            seen.Add(chosen.Id);
            reel = pool.Where(g => g.Id != chosen.Id).OrderBy(g => random.Next()).Take(ReelGames).Select(Slot).ToList();
            var target = Slot(chosen);
            if (reel.Count == 0) reel.Add(Slot(chosen));
            LoadCovers(reel.Concat(new[] { target }).ToList());

            shown.Clear();
            for (var i = 0; i < 5; i++) shown.Add(Next(target));
            Set(shown);
            winner = target;
            step = 0;
            model.Spinning = true;
            model.Result = T("Drawing\u2026", "Tirando\u2026");
            spin.Interval = TimeSpan.FromMilliseconds(FastMs);
            spin.Start();
        }

        // Fourteen quick steps, then five slower ones; the winner enters at the third of those, so it stops in the middle.
        private void Step()
        {
            var slow = step - FastSteps;
            var next = slow == 2 ? winner : Next(winner);
            shown.RemoveAt(0);
            shown.Add(next);
            Set(shown);
            step++;
            if (slow == SlowMs.Length - 1)
            {
                spin.Stop();
                Land();
                return;
            }

            spin.Interval = TimeSpan.FromMilliseconds(slow < 0 ? FastMs : SlowMs[slow]);
        }

        private PickSlot Next(PickSlot keep)
        {
            var recent = shown.Skip(Math.Max(0, shown.Count - 4)).ToList();
            var open = reel.Where(s => !recent.Contains(s) && s.GameId != keep.GameId).ToList();
            if (open.Count == 0) open = reel;
            return open[random.Next(open.Count)];
        }

        private void Set(IList<PickSlot> slots)
        {
            model.S0 = slots[0];
            model.S1 = slots[1];
            model.S2 = slots[2];
            model.S3 = slots[3];
            model.S4 = slots[4];
        }

        private void Land()
        {
            var game = api.Database.Games.Get(winner.GameId);
            model.Spinning = false;
            if (game == null) return;
            model.Result = game.Name;
            var tags = new List<string> { game.IsInstalled ? T("Installed", "Instalado") : T("Not installed", "No instalado") };
            var platform = game.Platforms?.FirstOrDefault()?.Name;
            if (!string.IsNullOrWhiteSpace(platform)) tags.Add(platform);
            var times = Times?.Invoke();
            var beat = times == null ? 0 : Beat(times, game.Id);
            if (beat > 0) tags.Add("~" + Math.Max(1, (int)Math.Round(beat / 3600.0)) + " h");
            tags.Add(game.Playtime == 0 ? T("Never played", "Sin jugar")
                : (game.Playtime >= 3600 ? game.Playtime / 3600 + " h" : Math.Max(1UL, game.Playtime / 60) + " min") + T(" played", " jugados"));
            model.Tags = tags;
            model.PlayText = game.IsInstalled ? T("Play", "Jugar") : T("Install", "Instalar");
        }

        private bool Landed => winner != null && !model.Spinning;

        // An installed game starts; one that isn't opens its sheet.
        private void Play()
        {
            if (!Landed) return;
            var id = winner.GameId;
            var installed = api.Database.Games.Get(id)?.IsInstalled == true;
            Close();
            if (installed) PlayRequested?.Invoke(id);
            else SheetRequested?.Invoke(id);
        }

        private void OpenSheet()
        {
            if (!Landed) return;
            var id = winner.GameId;
            Close();
            SheetRequested?.Invoke(id);
        }

        private PickSlot Slot(Game game)
        {
            var slot = new PickSlot
            {
                GameId = game.Id,
                Name = game.Name,
                CoverPath = string.IsNullOrEmpty(game.CoverImage) ? null : api.Database.GetFullFilePath(game.CoverImage)
            };
            if (slot.CoverPath != null && pictures.TryGetValue(slot.CoverPath, out var known)) slot.Cover = known;
            return slot;
        }

        private void LoadCovers(List<PickSlot> wanted)
        {
            var missing = wanted.Where(s => s.Cover == null && s.CoverPath != null).Reverse().ToList();
            if (missing.Count == 0) return;
            var dispatcher = host.Dispatcher;
            Task.Run(() =>
            {
                foreach (var slot in missing)
                {
                    var picture = ArtLoader.Decode(slot.CoverPath, CoverDecodeWidth);
                    if (picture == null) continue;
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        pictures[slot.CoverPath] = picture;
                        slot.Cover = picture;
                    }));
                }
            }).ContinueWith(t => ArtemisLog.Error("Random pick: covers failed", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }

        private PickFilters Load()
        {
            try
            {
                var file = FiltersFile;
                return PickFilters.Read(file != null && File.Exists(file) ? File.ReadAllText(file) : "");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ArtemisLog.Error("Random pick: the filters could not be read", e);
                return new PickFilters();
            }
        }

        private void Save()
        {
            try
            {
                var file = FiltersFile;
                if (file != null) File.WriteAllText(file, filters.Write());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ArtemisLog.Error("Random pick: the filters could not be saved", e);
            }
        }
    }
}
