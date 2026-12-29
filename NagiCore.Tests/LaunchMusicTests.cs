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
            var player = new TestPlayer();
            var waiting = true;
            using (var songs = UniPlaySong.Connect(plugin))
            using (var music = new LaunchMusic(songs, player, id => waiting, System.Windows.Threading.Dispatcher.CurrentDispatcher))
            {
                music.Apply(new NagiSettings { GameMusicVolume = 40 });

                music.Play(new Game("Game with a song"));
                Assert.Equal(@"C:\Songs\theme.mp3", player.Path);
                Assert.Equal(0.4, player.Volume);
                music.Check();
                Assert.NotNull(player.Path);

                waiting = false;
                music.Check();
                Assert.Null(player.Path);
                music.Play(new Game("Another game"));
                Assert.Null(player.Path);
            }
        }

        [Fact]
        public void AGameWithoutASongStaysSilent()
        {
            var plugin = new MusicAddon();
            plugin.Files.Songs.Clear();
            var player = new TestPlayer();
            using (var songs = UniPlaySong.Connect(plugin))
            using (var music = new LaunchMusic(songs, player, id => true, System.Windows.Threading.Dispatcher.CurrentDispatcher))
            {
                music.Apply(new NagiSettings());
                music.Play(new Game("Game without a song"));
                Assert.Null(player.Path);
            }
        }

        [Theory]
        [InlineData(false, 50)]
        [InlineData(true, 0)]
        public void TheSwitchOrZeroVolumeKeepsTheLaunchScreenSilent(bool enabled, int volume)
        {
            var player = new TestPlayer();
            using (var songs = UniPlaySong.Connect(new MusicAddon()))
            using (var music = new LaunchMusic(songs, player, id => true, System.Windows.Threading.Dispatcher.CurrentDispatcher))
            {
                music.Apply(new NagiSettings { GameMusic = enabled, GameMusicVolume = volume });
                music.Play(new Game("Game with a song"));
                Assert.Null(player.Path);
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
                                Assert.True(plugin.Settings.EnableMusic);
                Assert.Equal(0.75, plugin.Player.Volume);
            }

            Assert.True(plugin.Settings.EnableMusic);
            Assert.Equal(65, plugin.Settings.MusicVolume);
            Assert.Equal(0.65, plugin.Player.Volume);
        }

        private sealed class TestPlayer : ISongPlayer
        {
            public string Path { get; private set; }
            public double Volume { get; private set; }

            public void Play(string path, double volume)
            {
                Path = path;
                Volume = volume;
            }

            public void Stop() => Path = null;
        }

        private sealed class SongFiles
        {
            public System.Collections.Generic.List<string> Songs { get; } = new System.Collections.Generic.List<string> { @"C:\Songs\theme.mp3" };
            public string GetPrimarySong(Game game) => null;
            public System.Collections.Generic.List<string> GetAvailableSongs(Game game) => Songs;
        }

        private sealed class MusicAddon
        {
            public SongFiles Files { get; } = new SongFiles();
            public SongFiles GetFileService() => Files;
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
