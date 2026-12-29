using System;
using Nagi.Core;
using Xunit;

namespace Nagi.Core.Tests
{
    public class LibraryGridTests
    {
        [Theory]
        [InlineData(200)]
        [InlineData(300)]
        public void TheRingSurroundsTheCoverAtItsGap(double height)
        {
            var ring = LibraryGrid.RingRect(200, height);
            var half = LibraryGrid.RingThickness / 2;

            // The path is laid out RingGap outside the cover, so the cover's left edge is at RingGap.
            Assert.Equal(0, ring.Left - half, 3);
            Assert.Equal(200 + 2 * LibraryGrid.RingGap, ring.Width + 2 * half, 3);
            Assert.Equal(height + 2 * LibraryGrid.RingGap, ring.Height + 2 * half, 3);
        }
    }
}
