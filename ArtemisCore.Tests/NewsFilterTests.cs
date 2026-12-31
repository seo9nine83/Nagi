using System;
using System.Linq;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class NewsFilterTests
    {
        [Fact]
        public void VideosStayWhereTheNoteHasThem()
        {
            var blocks = NewsFeed.Blocks("Before[previewyoutube=\"abc-123;full\"][/previewyoutube]Between[video mp4=\"{STEAM_CLAN_IMAGE}/1/v.mp4\" poster=\"{STEAM_CLAN_IMAGE}/1/p.png\"][/video]After");

            Assert.Equal(5, blocks.Count);
            Assert.Equal("youtube:abc-123", blocks[1].Video);
            Assert.EndsWith("/1/v.mp4", blocks[3].Video);
            Assert.EndsWith("/1/p.png", blocks[3].Image);
            Assert.Equal("After", blocks[4].Text);
        }

        [Fact]
        public void OnlyGamesPlayedAnHourAndLatelyAreActive()
        {
            var json = "{\"response\":{\"games\":[{\"appid\":1,\"playtime_forever\":120,\"rtime_last_played\":9999999},"
                + "{\"appid\":2,\"playtime_forever\":10,\"rtime_last_played\":9999999},{\"appid\":3,\"playtime_forever\":500,\"rtime_last_played\":1}]}}";

            Assert.Equal(new[] { 1 }, NewsFeed.ActiveGames(json, 10000000).ToArray());
        }

        [Fact]
        public void NoGameTakesMoreThanItsShare()
        {
            var posts = Enumerable.Range(0, 6).Select(i => new NewsPost { AppId = i < 5 ? 1 : 2, Date = new DateTime(2026, 1, 1).AddDays(i) });

            var kept = NewsFeed.Balance(posts, 3, 100);

            Assert.Equal(4, kept.Count);
            Assert.Equal(2, kept[0].AppId);
        }
    }
}
