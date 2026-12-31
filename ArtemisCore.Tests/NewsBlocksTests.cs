using System.Linq;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class NewsBlocksTests
    {
        [Fact]
        public void ATableKeepsItsRowsCellsAndPictures()
        {
            var blocks = NewsFeed.Blocks("Intro[table][tr][th]Name[/th][th]Look[/th][/tr][tr][td]Axe[/td][td][img src=\"{STEAM_CLAN_IMAGE}/1/a.png\"][/img][/td][/tr][/table]Outro");

            Assert.Equal(3, blocks.Count);
            Assert.Equal("Intro", blocks[0].Text);
            Assert.Equal(2, blocks[1].Rows.Count);
            Assert.True(blocks[1].Rows[0].Cells[0].Head);
            Assert.Equal("Axe", blocks[1].Rows[1].Cells[0].Blocks.Single().Text);
            Assert.EndsWith("/1/a.png", NewsFeed.PicturesOf(blocks).Single().Image);
            Assert.Equal("Outro", blocks[2].Text);
        }
    }
}
