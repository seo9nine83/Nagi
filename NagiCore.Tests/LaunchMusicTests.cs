using System;
using Playnite.SDK.Models;
using Xunit;

namespace Nagi.Core.Tests
{
    public class LaunchMusicTests
    {
        [Fact]
        public void TheSongPlaysOnlyWhileTheLaunchScreenWaits()
        {
            var plugin = new MusicAddon();
            var waiting = true;
            using (var songs = UniPlaySong.Connect(plugin))
            using (var music = new LaunchMusic(songs, id => waiting, System.Windows.Threading.Dispatcher.CurrentDispatcher))
            {
                music.Apply(new NagiSettings());
                Assert.False(plugin.Player.IsLoaded);
                Assert.False(plugin.Settings.PauseOnGameStart);

                music.Play(new Game("Game with a song"));
                Assert.True(plugin.Player.IsLoaded);
                music.Check();
                Assert.True(plugin.Player.IsLoaded);

                waiting = false;
                music.Check();
                Assert.False(plugin.Player.IsLoaded);
                music.Play(new Game("Another game"));
                Assert.False(plugin.Player.IsLoaded);
            }
        }

        [Fact]
        public void ThePauseAtGameStartComesBackWhenTheThemeLetsGo()
        {
            var plugin = new MusicAddon();
            UniPlaySong.Connect(plugin).Dispose();
            Assert.True(plugin.Settings.PauseOnGameStart);
        }

        [Theory]
        [InlineData(false, 50)]
        [InlineData(true, 0)]
        public void TheSwitchOrZeroVolumeKeepsTheLaunchScreenSilent(bool enabled, int volume)
        {
            var plugin = new MusicAddon();
            using (var songs = UniPlaySong.Connect(plugin))
            using (var music = new LaunchMusic(songs, id => true, System.Windows.Threading.Dispatcher.CurrentDispatcher))
            {
                music.Apply(new NagiSettings { GameMusic = enabled, GameMusicVolume = volume });
                music.Play(new Game("Game with a song"));
                Assert.False(plugin.Player.IsLoaded);
            }
        }

        [Fact]
        public void ProfilePreferencesSetThePlaybackVolumeAndRestoreAddonValuesOnExit()
        {
            var plugin = new MusicAddon();
            using (var songs = UniPlaySong.Connect(plugin))
            {
                Assert.NotNull(songs);
                songs.Apply(false, 35);
                Assert.False(plugin.Settings.EnableMusic);
                Assert.Equal(35, plugin.Settings.MusicVolume);
                Assert.Equal(0.35, plugin.Player.Volume);

                songs.Apply(true, 75);
                songs.Play(new Game("Game with a song"));
                Assert.True(plugin.Settings.EnableMusic);
                Assert.Equal(75, plugin.Player.PreviewVolume);
                Assert.Equal(0.75, plugin.Player.Volume);
            }

            Assert.True(plugin.Settings.EnableMusic);
            Assert.Equal(65, plugin.Settings.MusicVolume);
            Assert.Equal(0.65, plugin.Player.Volume);
        }

        private sealed class MusicAddon
        {
            public MusicSettings Settings { get; } = new MusicSettings();
            public MusicPlayer Player { get; } = new MusicPlayer();
            public MusicPlayer GetPlaybackService() => Player;
            public object GetCoordinator() => new object();
        }

        private enum MusicMode { Never, Fullscreen, Always }

        private sealed class MusicSettings
        {
            public bool EnableMusic { get; set; } = true;
            public int MusicVolume { get; set; } = 65;
            public MusicMode MusicState { get; set; } = MusicMode.Always;
            public bool ThemeOverlayActive { get; set; }
            public bool EnableDefaultMusic { get; set; }
            public bool RadioModeEnabled { get; set; }
            public bool PlayOnlyOnGameSelect { get; set; }
            public bool PauseOnGameStart { get; set; } = true;
        }

        private sealed class MusicPlayer
        {
            public bool IsLoaded { get; private set; }
            public double Volume { get; private set; }
            public int PreviewVolume { get; private set; }

            public void SetVolume(double volume) => Volume = volume;
            public void Stop() => IsLoaded = false;

            public void PlayGameMusic(Game game, MusicSettings settings, bool force)
            {
                IsLoaded = game != null;
                if (IsLoaded) PreviewVolume = settings.MusicVolume;
            }
        }
    }
}
