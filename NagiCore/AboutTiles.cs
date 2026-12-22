using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;
using Playnite.SDK.Models;

namespace Nagi.Core
{
    // One small card inside About: an icon, what it is and its value.
    public sealed class AboutTile
    {
        public Geometry Icon { get; set; }
        public string Label { get; set; }
        public string Value { get; set; }
        public Brush Tint { get; set; }

        private static Brush Solid(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        public static IList<AboutTile> For(Game game, int? steamPercent, bool spanish, Func<string, Geometry> icon, StoreDetails store = null)
        {
            var tiles = new List<AboutTile>();
            Action<string, string, string, string> add = (key, label, value, color) =>
            {
                if (!string.IsNullOrEmpty(value)) tiles.Add(new AboutTile { Icon = icon(key), Label = label, Value = value, Tint = Solid(color) });
            };
            add("NagiIconGamepad", spanish ? "Plataforma" : "Platform", game.Platforms?.FirstOrDefault()?.Name ?? (store == null ? null : "PC (Windows)"), "#EC6FB1");
            add("NagiIconUsers", spanish ? "Desarrollador" : "Developer", game.Developers?.FirstOrDefault()?.Name ?? store?.Developer, "#2EC4B6");
            var date = game.ReleaseDate;
            add("NagiIconCalendar", spanish ? "Lanzamiento" : "Release", date == null ? store?.Released
                : date.Value.Month != null && date.Value.Day != null
                    ? new DateTime(date.Value.Year, date.Value.Month.Value, date.Value.Day.Value).ToString("d MMM yyyy", CultureInfo.CurrentUICulture)
                    : date.Value.Year.ToString(CultureInfo.InvariantCulture), "#E9C34A");
            if (steamPercent != null) add("NagiIconThumb", spanish ? "Rese\u00f1as de Steam" : "Steam reviews", steamPercent + "%", "#5CC878");
            else if (game.CommunityScore != null) add("NagiIconThumb", spanish ? "Comunidad" : "Community", game.CommunityScore + "%", "#5CC878");
            add("NagiIconStar", "Metacritic", (game.CriticScore ?? store?.Metacritic)?.ToString(), "#F26D6D");

            // Without one of the scores, the game's own features fill the row.
            var features = game.Features?.Select(f => f.Name) ?? Enumerable.Empty<string>();
            var spare = new Queue<string>(new[] { "#A6CE5A", "#56C2F5", "#B9A4FF", "#D9A06B", "#9FB4C7" });
            foreach (var feature in features.OrderByDescending(f => f.IndexOf("player", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (tiles.Count >= 5) break;
                add("NagiIconInfo", spanish ? "Caracter\u00edstica" : "Feature", feature, spare.Dequeue());
            }

            return tiles.Take(5).ToList();
        }
    }

    // The share of positive reviews, asked of the Steam store once per game and session.
    public static class SteamReviews
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly Dictionary<int, int> Known = new Dictionary<int, int>();

        public static async Task<int?> Percent(int appId)
        {
            lock (Known)
                if (Known.TryGetValue(appId, out var kept)) return kept;
            try
            {
                var json = await Http.GetStringAsync("https://store.steampowered.com/appreviews/" + appId.ToString(CultureInfo.InvariantCulture)
                    + "?json=1&language=all&purchase_type=all&num_per_page=0").ConfigureAwait(false);
                var percent = Parse(json);
                if (percent != null)
                    lock (Known)
                        Known[appId] = percent.Value;
                return percent;
            }
            catch (Exception error)
            {
                NagiLog.Info("Steam reviews: request failed: " + error.GetBaseException().Message);
                return null;
            }
        }

        public static int? Parse(string json)
        {
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null || !(root.TryGetValue("query_summary", out var s) && s is Dictionary<string, object> summary)) return null;
            if (!summary.TryGetValue("total_reviews", out var total) || !summary.TryGetValue("total_positive", out var positive)) return null;
            var count = Convert.ToInt64(total);
            return count <= 0 ? (int?)null : (int)Math.Round(100.0 * Convert.ToInt64(positive) / count);
        }
    }
}
