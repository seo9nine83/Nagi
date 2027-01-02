using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class ReviewNotesTests
    {
        [Fact]
        public void PicksTheFirstReviewWorthReadingAndCleansIt()
        {
            var longText = "[b]Great[/b]\\n" + new string('a', 90);
            var json = "{\"response\":{\"reviews\":["
                + "{\"author\":{\"steamid\":\"1\",\"playtime_at_review\":30},\"review\":\"ok\",\"voted_up\":true,\"timestamp_created\":1700000000},"
                + "{\"author\":{\"steamid\":\"2\",\"playtime_at_review\":600},\"review\":\"" + longText + "\",\"voted_up\":false,\"timestamp_created\":1700000000}]}}";

            var note = ReviewNotes.Pick(json, 440);

            Assert.Equal("2", note.SteamId);
            Assert.Equal(10, note.Hours);
            Assert.False(note.Positive);
            Assert.StartsWith("Great a", note.Text);
            Assert.Equal("https://steamcommunity.com/profiles/2/recommended/440/", note.Url);
        }

        [Fact]
        public void NothingToPick()
        {
            Assert.Null(ReviewNotes.Pick("{\"response\":{}}", 1));
            Assert.Null(ReviewNotes.Pick("not json", 1));
        }
    }
}
