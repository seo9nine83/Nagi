using System;
using System.Collections.ObjectModel;
using System.Linq;
using Playnite.SDK.Models;
using Xunit;

namespace Artemis.Core.Tests
{
    public class OnlineTrailerTests
    {
        private static string Result(string id, string title, string length = "12:30") =>
            "\"videoRenderer\":{\"videoId\":\"" + id + "\",\"title\":{\"runs\":[{\"text\":\"" + title + "\"}]},\"lengthText\":{\"simpleText\":\"" + length + "\"}},";

        [Fact]
        public void GameplayLeavesOutSequelsReviewsAndShortVideos()
        {
            var html = Result("aaaaaaaaaaa", "Art of Fighting 2 gameplay") + Result("bbbbbbbbbbb", "Art of Fighting review")
                + Result("ccccccccccc", "Art of Fighting gameplay", "0:45") + Result("ddddddddddd", "Art of Fighting Neo Geo")
                + Result("eeeeeeeeeee", "Art of Fighting (Neo Geo) Longplay", "1:02:03") + Result("fffffffffff", "Art of Fighting trailer");

            Assert.Equal(new[] { "eeeeeeeeeee", "ddddddddddd" }, OnlineTrailers.Pick(html, "Art of Fighting (USA)", true));
        }

        [Fact]
        public void TheGamesOwnYouTubeLinkIsItsVideo()
        {
            var game = new Game("Anything") { Links = new ObservableCollection<Link> { new Link("Wiki", "https://example.com"), new Link("Video", "https://youtu.be/abcdefghijk") } };
            using (var client = new StoreClientProbe())
                Assert.Equal("youtube:abcdefghijk", client.Trailers.Cached(game).Url);
        }

        private sealed class StoreClientProbe : IDisposable
        {
            public OnlineTrailers Trailers { get; } = new OnlineTrailers(null, null, System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            public void Dispose() { }
        }
    }
}
