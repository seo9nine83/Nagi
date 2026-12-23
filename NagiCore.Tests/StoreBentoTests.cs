using System;
using System.Collections.Generic;
using Nagi.Core;
using Xunit;

namespace Nagi.Core.Tests
{
    public class StoreBentoTests
    {
        [Fact]
        public void TheShelvesFollowWhatIsPlayed()
        {
            var seeds = new[] { new StoreSeed { AppId = 1, Seconds = 36000 } };
            var tags = new Dictionary<int, IReadOnlyList<int>> { { 1, new[] { 122, 19, 9 } } };
            Assert.Equal(new[] { 122, 19, 9 }, StoreShelves.Profile(seeds, tags, DateTime.Now));
            Assert.Equal(new[] { 5, 7 }, StoreShelves.AppLinks("/apps/5/a.jpg /apps/7/b.jpg /apps/5/c.jpg"));
            Assert.Equal(new DateTime(2026, 12, 28), StoreShelves.ShopDay(new DateTime(2026, 12, 26)));
        }

        [Fact]
        public void TheFocusWalksTheCards()
        {
            Assert.Equal(StoreBentoGrid.Tabs, StoreBentoGrid.Move(0, 0, 10, NagiAction.MoveUp));
            Assert.Equal(1, StoreBentoGrid.Move(0, 0, 10, NagiAction.MoveRight));
            Assert.Equal(3, StoreBentoGrid.Move(0, 0, 10, NagiAction.MoveDown));
            Assert.Equal(2, StoreBentoGrid.Move(1, 0, 10, NagiAction.MoveDown));
            Assert.Equal(5, StoreBentoGrid.Move(2, 0, 10, NagiAction.MoveDown));
            Assert.Equal(2, StoreBentoGrid.Move(5, 0, 10, NagiAction.MoveUp));
            Assert.Equal(1, StoreBentoGrid.First(0, 6, 10));
            Assert.Equal(new[] { 1, 3, 2 }, StoreBentoGrid.Interleave(new IReadOnlyList<int>[] { new[] { 1, 2 }, new[] { 3 } }));
        }
    }
}
