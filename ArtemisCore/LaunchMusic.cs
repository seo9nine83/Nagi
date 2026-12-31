using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    internal interface ISongPlayer
    {
        void Play(string path, double volume);
        void Stop();
    }

    // Plays one file once, or fades it out if asked first. The add-on's own player is not used: it pauses itself while a game starts
    // or Playnite is out of focus, which is when the launch screen is up.
    internal sealed class SongPlayer : ISongPlayer
    {
        private static readonly TimeSpan FadeStep = TimeSpan.FromMilliseconds(40);
        private const int FadeSteps = 10;
        private readonly Dispatcher dispatcher;
        private MediaPlayer player;
        private DispatcherTimer fade;

        public SongPlayer(Dispatcher dispatcher) => this.dispatcher = dispatcher;

        public void Play(string path, double volume)
        {
            Close();
            var song = new MediaPlayer { Volume = volume };
            song.MediaFailed += (s, e) => ArtemisLog.Info("Music: Windows could not play " + Path.GetFileName(path) + ": " + e.ErrorException?.Message);
            song.Open(new Uri(path));
            song.Play();
            player = song;
        }

        public void Stop()
        {
            if (player == null || fade != null) return;
            var step = player.Volume / FadeSteps;
            var left = FadeSteps;
            fade = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = FadeStep };
            fade.Tick += (s, e) =>
            {
                if (--left > 0 && player != null) player.Volume = Math.Max(0, player.Volume - step);
                else Close();
            };
            fade.Start();
        }

        private void Close()
        {
            fade?.Stop();
            fade = null;
            player?.Stop();
            player?.Close();
            player = null;
        }
    }

    // UniPlaySong stays quiet everywhere in the theme; a game's song plays only while its launch screen is up.
    internal sealed class LaunchMusic : IDisposable
    {
        private readonly UniPlaySong songs;
        private readonly ISongPlayer player;
        private readonly Func<Guid, bool> launching;
        private readonly DispatcherTimer watch;
        private Guid? playing;

        // A song is on for the game being launched.
        public bool Sounding { get; private set; }
        private bool enabled;
        private int volume;
        private int? appliedVolume;

        internal LaunchMusic(UniPlaySong songs, ISongPlayer player, Func<Guid, bool> launching, Dispatcher dispatcher)
        {
            this.songs = songs;
            this.player = player;
            this.launching = launching;
            watch = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
            watch.Tick += (s, e) => Check();
            songs.Silence();
        }

        public static LaunchMusic Connect(IPlayniteAPI api, Func<Guid, bool> launching, Dispatcher dispatcher)
        {
            var songs = UniPlaySong.Connect(api);
            return songs == null ? null : new LaunchMusic(songs, new SongPlayer(dispatcher), launching, dispatcher);
        }

        public void Apply(ArtemisSettings settings)
        {
            var allowed = settings.GameMusic && settings.GameMusicVolume > 0;
            volume = settings.GameMusicVolume;
            if (allowed != enabled || volume != appliedVolume)
            {
                enabled = allowed;
                appliedVolume = volume;
                songs.Apply(allowed, volume);
            }

            if (!enabled) Silence();
            watch.Start();
        }

        // The launch screen is up for this game.
        public void Play(Game game)
        {
            if (!enabled || game == null || playing == game.Id || !launching(game.Id)) return;
            playing = game.Id;
            var path = songs.SongFor(game);
            if (path == null)
            {
                ArtemisLog.Info("Music: UniPlaySong has no song for " + game.Name);
                return;
            }

            ArtemisLog.Info($"Music: launch song for {game.Name}: {Path.GetFileName(path)}");
            Sounding = true;
            player.Play(path, volume / 100.0);
        }

        public void Silence()
        {
            playing = null;
            Sounding = false;
            player.Stop();
            songs.Silence();
        }

        // Stops the song once the launch screen is gone; otherwise keeps the add-on from starting one of its own.
        internal void Check()
        {
            if (playing is Guid game && launching(game))
                return;
            Silence();
        }

        public void Dispose()
        {
            watch.Stop();
            player.Stop();
            songs.Dispose();
        }
    }
}
