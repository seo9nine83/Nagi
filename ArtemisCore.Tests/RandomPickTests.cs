using Xunit;

namespace Artemis.Core.Tests
{
    public class RandomPickTests
    {
        [Fact]
        public void FiltersSurviveBeingWritten()
        {
            var read = PickFilters.Read(new PickFilters { Time = 1, Played = 0, OffSteam = true, Scope = "platformx" }.Write());
            Assert.Equal(1, read.Time);
            Assert.Equal(0, read.Played);
            Assert.False(read.Installed);
            Assert.True(read.OffSteam);
            Assert.Equal("platformx", read.Scope);
        }

        [Fact]
        public void LengthNeedsAKnownTime()
        {
            Assert.True(new PickFilters().Fits(false, true, 0, 0));
            Assert.False(new PickFilters { Time = 1 }.Fits(true, true, 0, 0));
            Assert.True(new PickFilters { Time = 1 }.Fits(true, true, 0, 9 * 3600));
            Assert.False(new PickFilters { Time = 2 }.Fits(true, true, 0, 19 * 3600));
            Assert.False(new PickFilters { Played = 1 }.Fits(true, true, 3600, 0));
        }
    }
}
