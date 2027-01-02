using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Playnite.SDK.Models;

namespace Artemis.Core
{
    // The share of positive Steam reviews of a library game; 0 when Steam has none or can't be asked.
    public sealed class SteamReviews
    {
        private readonly SteamApps apps;
        private readonly StoreClient client;
        private readonly Dictionary<Guid, Task<int>> known = new Dictionary<Guid, Task<int>>();

        public SteamReviews(SteamApps apps, StoreClient client)
        {
            this.apps = apps;
            this.client = client;
        }

        public Task<int> For(Game game)
        {
            var id = game.Id;
            var plugin = game.PluginId;
            var gameId = game.GameId;
            var name = game.Name;
            lock (known)
            {
                if (known.TryGetValue(id, out var task) && !(task.IsCompleted && task.Result < 0)) return task;
                return known[id] = Task.Run(() => Ask(plugin, gameId, name));
            }
        }

        // One review of the game to read; null when it isn't on Steam, has none or Steam can't be asked.
        public async Task<ReviewNote> Note(Game game, bool spanish)
        {
            try
            {
                var app = await apps.Find(game.PluginId, game.GameId, game.Name).ConfigureAwait(false);
                return app <= 0 ? null : await ReviewNotes.Read(app, spanish).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                ArtemisLog.Info("Reviews: no text for " + game.Name + " (" + e.GetType().Name + ")");
                return null;
            }
        }

        // -1 asks again next time.
        private async Task<int> Ask(Guid plugin, string gameId, string name)
        {
            try
            {
                var app = await apps.Find(plugin, gameId, name).ConfigureAwait(false);
                if (app <= 0) return 0;
                var games = await client.Items(new[] { app }, "US", reviews: true).ConfigureAwait(false);
                return games == null ? -1 : games.FirstOrDefault()?.ReviewPercent ?? 0;
            }
            catch (Exception e)
            {
                ArtemisLog.Error("Reviews: " + name, e);
                return -1;
            }
        }
    }
}
