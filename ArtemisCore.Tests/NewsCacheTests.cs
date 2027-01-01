using System;
using System.Collections.Generic;
using System.IO;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class NewsCacheTests
    {
        [Fact]
        public void KeptNewsComesBackOnlyForItsAccount()
        {
            var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var date = new DateTime(2026, 5, 4, 13, 30, 0, DateTimeKind.Local);
                var cache = new NewsCache(folder);
                cache.Keep("1", new List<NewsPost> { new NewsPost { AppId = 10, Title = "Update", Url = "u", Date = date } });

                var kept = Assert.Single(cache.Read("1"));
                Assert.Equal("Update", kept.Title);
                Assert.Equal(date, kept.Date);
                Assert.Empty(cache.Read("2"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
