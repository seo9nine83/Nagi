using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Artemis.Core
{
    // One player's review of a game, as the Hub shows it.
    public sealed class ReviewNote
    {
        public int AppId { get; set; }
        public string SteamId { get; set; }
        public string Text { get; set; }
        public bool Positive { get; set; }
        public int Hours { get; set; }
        public DateTime Written { get; set; }
        public string Author { get; set; }
        public string Avatar { get; set; }
        public string Url => "https://steamcommunity.com/profiles/" + SteamId + "/recommended/" + AppId + "/";
    }

    // Steam's public reviews, without a key; they carry no names, which each author's public profile does.
    public static class ReviewNotes
    {
        private static readonly Lazy<HttpClient> Web = new Lazy<HttpClient>(() =>
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Artemis");
            return http;
        });

        // The most helpful review of the game with something to read: a positive one before any other, and in Spanish
        // first when asked; null when there is none.
        public static async Task<ReviewNote> Read(int app, bool spanish)
        {
            var languages = spanish ? new[] { "[\"spanish\",\"latam\"]", "[\"english\"]" } : new[] { "[\"english\"]" };
            ReviewNote found = null;
            foreach (var language in languages)
            {
                var input = "{\"appid\":" + app + ",\"filter\":0,\"day_range\":0,\"purchase_type\":1,\"num_per_page\":8,\"languages\":" + language + "}";
                var json = await Web.Value.GetStringAsync(SteamWeb.Api + "IUserReviewsService/GetAppReviews/v1/?input_json=" + Uri.EscapeDataString(input)).ConfigureAwait(false);
                var note = Pick(json, app);
                if (note != null && (found == null || note.Positive)) found = note;
                if (found?.Positive == true) break;
            }

            if (found == null) return null;
            try
            {
                var profile = await Web.Value.GetStringAsync("https://steamcommunity.com/profiles/" + found.SteamId + "/?xml=1").ConfigureAwait(false);
                found.Author = Tag(profile, "steamID");
                found.Avatar = Tag(profile, "avatarMedium");
            }
            catch (Exception error)
            {
                ArtemisLog.Info($"Reviews: no profile for an author ({error.GetType().Name})");
            }

            return found;
        }

        public static ReviewNote Pick(string json, int app)
        {
            var root = SteamWeb.Parse(json);
            var reviews = (SteamWeb.At(root, "response", "reviews") ?? SteamWeb.At(root, "reviews")) as IEnumerable;
            var notes = (reviews?.Cast<object>() ?? Enumerable.Empty<object>()).Select(r => new ReviewNote
            {
                AppId = app,
                SteamId = Convert.ToString(SteamWeb.At(r, "author", "steamid")),
                Text = Clean(SteamWeb.At(r, "review") as string),
                Positive = SteamWeb.At(r, "voted_up") is bool up && up,
                Hours = (int)(SteamWeb.Number(SteamWeb.At(r, "author", "playtime_at_review")) / 60),
                Written = DateTimeOffset.FromUnixTimeSeconds(SteamWeb.Number(SteamWeb.At(r, "timestamp_created"))).LocalDateTime
            }).Where(n => !string.IsNullOrEmpty(n.SteamId) && n.Text.Length > 0).ToList();
            return notes.OrderByDescending(n => n.Positive).ThenByDescending(n => n.Text.Length >= 80).FirstOrDefault();
        }

        // Without Steam's markup and on one run of text.
        internal static string Clean(string text) =>
            Regex.Replace(Regex.Replace(text ?? "", @"\[/?[a-zA-Z0-9*]+(=[^\]]*)?\]", " "), @"\s+", " ").Trim();

        private static string Tag(string xml, string name)
        {
            var match = Regex.Match(xml ?? "", "<" + name + @">\s*(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?\s*</" + name + ">", RegexOptions.Singleline);
            return match.Success && match.Groups[1].Value.Length > 0 ? match.Groups[1].Value : null;
        }
    }
}
