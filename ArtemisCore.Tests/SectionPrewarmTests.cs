using Xunit;

namespace Artemis.Core.Tests
{
    public class SectionPrewarmTests
    {
        [Fact]
        public void EachSectionIsTakenOnceInStartupOrder()
        {
            var prewarm = new SectionPrewarm(TopBar.VisibleOrder(new ArtemisSettings()));
            foreach (var screen in new[] { ArtemisScreen.Hub, ArtemisScreen.Collections, ArtemisScreen.Friends, ArtemisScreen.Trophies, ArtemisScreen.News, ArtemisScreen.Store, ArtemisScreen.Activity })
                Assert.Equal(screen, prewarm.TakeNext());
            Assert.False(prewarm.HasNext);
            Assert.Null(prewarm.TakeNext());
        }

        [Fact]
        public void OnlyVisibleOptionalSectionsAreQueued()
        {
            var order = TopBar.VisibleOrder(new ArtemisSettings { ShowFriendsSection = false, ShowStoreSection = false });
            var prewarm = new SectionPrewarm(order);

            Assert.Equal(ArtemisScreen.Hub, prewarm.TakeNext());
            Assert.Equal(ArtemisScreen.Collections, prewarm.TakeNext());
            Assert.Equal(ArtemisScreen.Trophies, prewarm.TakeNext());
            Assert.Equal(ArtemisScreen.News, prewarm.TakeNext());
            Assert.Equal(ArtemisScreen.Activity, prewarm.TakeNext());
            Assert.Null(prewarm.TakeNext());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(3)]
        public void SwitchStopsQueuedAndFutureIdleWork(int started)
        {
            var prewarm = new SectionPrewarm(TopBar.VisibleOrder(new ArtemisSettings()));
            for (var i = 0; i < started; i++) prewarm.TakeNext();
            prewarm.Stop();
            Assert.False(prewarm.HasNext);
            Assert.Null(prewarm.TakeNext());
        }
    }
}
