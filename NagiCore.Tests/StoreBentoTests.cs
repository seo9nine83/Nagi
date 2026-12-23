using System.Collections.Generic;
using Nagi.Core;
using Xunit;

namespace Nagi.Core.Tests
{
    public class StoreBentoTests
    {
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
