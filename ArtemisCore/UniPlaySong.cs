using System;
using System.Linq;
using System.Reflection;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    internal sealed class UniPlaySong : IDisposable
    {
        private static readonly Guid Id = new Guid("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
        private readonly object settings;
        private readonly object player;
        private readonly object coordinator;
        private readonly object files;
        private readonly MethodInfo play;
        private readonly MethodInfo stop;
        private readonly MethodInfo setVolume;
        private readonly MethodInfo cancelSettle;
        private readonly PropertyInfo loaded;
        private readonly PropertyInfo overlay;
        private readonly PropertyInfo musicState;
        private readonly PropertyInfo enableMusic;
        private readonly PropertyInfo musicVolume;
        private readonly object originalMusicState;
        private readonly bool originalEnableMusic;
        private readonly int originalMusicVolume;
        private readonly object fullscreen;
        private readonly PropertyInfo[] disabledOptions;
        private bool silenced;
        private bool failed;

        private UniPlaySong(object plugin)
        {
            var type = plugin.GetType();
            settings = type.GetProperty("Settings")?.GetValue(plugin);
            player = type.GetMethod("GetPlaybackService")?.Invoke(plugin, null);
            coordinator = type.GetMethod("GetCoordinator")?.Invoke(plugin, null);
            files = type.GetMethod("GetFileService", Type.EmptyTypes)?.Invoke(plugin, null);
            if (files == null) ArtemisLog.Info("Music: this UniPlaySong version does not list its songs");
            if (settings == null || player == null || coordinator == null) throw new InvalidOperationException("Playback API unavailable");

            var settingsType = settings.GetType();
            var playerType = player.GetType();
            play = playerType.GetMethod("PlayGameMusic", new[] { typeof(Game), settingsType, typeof(bool) });
            stop = playerType.GetMethod("Stop", Type.EmptyTypes);
            setVolume = playerType.GetMethod("SetVolume", new[] { typeof(double) });
            loaded = playerType.GetProperty("IsLoaded");
            cancelSettle = coordinator.GetType().GetMethod("CancelHoverSettle", new[] { typeof(string) });
            overlay = settingsType.GetProperty("ThemeOverlayActive");
            musicState = settingsType.GetProperty("MusicState");
            enableMusic = settingsType.GetProperty("EnableMusic");
            musicVolume = settingsType.GetProperty("MusicVolume");
            var options = new[] { "EnableDefaultMusic", "RadioModeEnabled", "PlayOnlyOnGameSelect" }
                .Select(name => settingsType.GetProperty(name)).ToArray();
            if (play == null || stop == null || setVolume == null || loaded == null || overlay?.CanWrite != true
                || musicState?.CanWrite != true || enableMusic?.CanWrite != true || musicVolume?.CanWrite != true
                || options.Any(option => option?.CanWrite != true)) throw new InvalidOperationException("Hover music API unavailable");

            fullscreen = Enum.Parse(musicState.PropertyType, "Fullscreen");
            originalMusicState = musicState.GetValue(settings);
            originalEnableMusic = (bool)enableMusic.GetValue(settings);
            originalMusicVolume = (int)musicVolume.GetValue(settings);
            disabledOptions = options.Where(option => (bool)option.GetValue(settings)).ToArray();
        }

        public static UniPlaySong Connect(IPlayniteAPI api) =>
            Connect(api.Addons.Plugins.FirstOrDefault(addon => addon.Id == Id));

        internal static UniPlaySong Connect(object plugin)
        {
            if (plugin == null) return null;
            UniPlaySong songs = null;
            try
            {
                songs = new UniPlaySong(plugin);
                songs.StopPlayback();
                foreach (var option in songs.disabledOptions)
                    option.SetValue(songs.settings, false);
                if (!Equals(songs.originalMusicState, songs.fullscreen) && songs.originalMusicState.ToString() != "Always")
                    songs.musicState.SetValue(songs.settings, songs.fullscreen);
                songs.StopPlayback();
                ArtemisLog.Info("Music: UniPlaySong connected");
                return songs;
            }
            catch (Exception e)
            {
                songs?.Dispose();
                ArtemisLog.Info("Music: could not connect to UniPlaySong: " + e.GetBaseException().Message);
                return null;
            }
        }

        // The file UniPlaySong holds for a game: its chosen main song, else the first one. Null when it has none.
        public string SongFor(Game game)
        {
            string path = null;
            Invoke(() =>
            {
                if (files == null) return;
                var type = files.GetType();
                path = type.GetMethod("GetPrimarySong", new[] { typeof(Game) })?.Invoke(files, new object[] { game }) as string;
                if (!string.IsNullOrEmpty(path)) return;
                var all = type.GetMethod("GetAvailableSongs", new[] { typeof(Game) })?.Invoke(files, new object[] { game }) as System.Collections.Generic.List<string>;
                path = all?.FirstOrDefault();
            });
            return string.IsNullOrEmpty(path) ? null : path;
        }

        public void Silence() => Invoke(StopPlayback);

        public void Apply(bool enabled, int volume) => Invoke(() => ApplyPlaybackOptions(enabled, volume));

        private void ApplyPlaybackOptions(bool enabled, int volume)
        {
            if ((int)musicVolume.GetValue(settings) != volume) musicVolume.SetValue(settings, volume);
            setVolume.Invoke(player, new object[] { volume / 100.0 });
            if ((bool)enableMusic.GetValue(settings) != enabled) enableMusic.SetValue(settings, enabled);
        }

        private void StopPlayback()
        {
            if (silenced && !(bool)loaded.GetValue(player)) return;
            overlay.SetValue(settings, true);
            cancelSettle?.Invoke(coordinator, new object[] { "Artemis outside the launch screen" });
            play.Invoke(player, new[] { null, settings, (object)false });
            stop.Invoke(player, null);
            silenced = true;
        }

        public void Dispose()
        {
            try
            {
                StopPlayback();
                musicState.SetValue(settings, originalMusicState);
                ApplyPlaybackOptions(originalEnableMusic, originalMusicVolume);
                foreach (var option in disabledOptions)
                    option.SetValue(settings, true);
                stop.Invoke(player, null);
            }
            catch (Exception e) { ArtemisLog.Info("Music: UniPlaySong cleanup failed: " + e.GetBaseException().Message); }
        }

        private void Invoke(Action action)
        {
            if (failed) return;
            try { action(); }
            catch (Exception e)
            {
                failed = true;
                ArtemisLog.Info("Music: UniPlaySong playback failed: " + e.GetBaseException().Message);
            }
        }
    }
}
