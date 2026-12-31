using System.Linq;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class NewsEventsTests
    {
        [Fact]
        public void AnEventGivesItsBannerAndCoverInTheClanFolder()
        {
            var json = "{\"events\":[{\"event_name\":\"Meet Kara\",\"jsondata\":\"{\\\"localized_title_image\\\":[\\\"a.png\\\",null,null,null,null,\\\"es.png\\\"],\\\"localized_capsule_image\\\":[\\\"c.png\\\"]}\","
                + "\"announcement_body\":{\"clanid\":\"123\",\"headline\":\"Meet Kara\",\"posttime\":1700000000,\"body\":\"Hi\"}}]}";

            var english = NewsFeed.ParseEvents(json, false).Single();
            var spanish = NewsFeed.ParseEvents(json, true).Single();

            Assert.EndsWith("/123/a.png", english.Banner);
            Assert.EndsWith("/123/es.png", spanish.Banner);
            Assert.EndsWith("/123/c.png", spanish.Capsule);
            Assert.Equal("Hi", english.Body);
        }
    }
}
