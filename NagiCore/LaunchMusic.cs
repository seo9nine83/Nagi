using System;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    // UniPlaySong stays quiet everywhere in the theme; a game's song plays only while its launch screen is up.
    internal sealed class LaunchMusic : IDisposable
    {
        private readonly UniPlaySong songs;
        private readonly Func<Guid, bool> launching;
        private readonly DispatcherTimer watch;
        private Guid? playing;
        private bool enabled;
        private int? musicVolume;

        internal LaunchMusic(UniPlaySong songs, Func<Guid, bool> launching, Dispatcher dispatcher)
        {
            this.songs = songs;
            this.launching = launching;
            watch = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
            watch.Tick += (s, e) => Check();
            songs.Silence();
        }

        public static LaunchMusic Connect(IPlayniteAPI api, Func<Guid, bool> launching, Dispatcher dispatcher)
        {
            var songs = UniPlaySong.Connect(api);
            return songs == null ? null : new LaunchMusic(songs, launching, dispatcher);
        }

        public void Apply(NagiSettings settings)
        {
            var allowed = settings.GameMusic && settings.GameMusicVolume > 0;
            if (allowed != enabled || settings.GameMusicVolume != musicVolume)
            {
                enabled = allowed;
                musicVolume = settings.GameMusicVolume;
                songs.Apply(allowed, settings.GameMusicVolume);
            }

            if (!enabled) Silence();
            watch.Start();
        }

        // The launch screen is up for this game. Asked again when the game reports started, in case the song was stopped.
        public void Play(Game game)
        {
            if (!enabled || game == null || !launching(game.Id) || (playing == game.Id && songs.Loaded)) return;
            playing = game.Id;
            songs.Play(game);
        }

        public void Silence()
        {
            if (playing != null)
                NagiLog.Info(songs.Loaded ? "Music: launch song stopped" : "Music: UniPlaySong loaded no song for this game");
            playing = null;
            songs.Silence();
        }

        // Stops the song once the launch screen is gone; otherwise keeps the add-on from starting one of its own.
        internal void Check()
        {
            if (playing is Guid game && launching(game)) return;
            Silence();
        }

        public void Dispose()
        {
            watch.Stop();
            songs.Dispose();
        }
    }
}
