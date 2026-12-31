using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Artemis.Core.Tests
{
    public class ThemeDefaultsTests
    {
        // Without Artemis Core nothing publishes these, and an unresolved Visibility is Visible: Artemis's layers would cover
        // Playnite's library.
        [Fact]
        public void EveryVisibilityTheViewsUseHasADefaultInConstants()
        {
            var folder = AppDomain.CurrentDomain.BaseDirectory;
            var constants = File.ReadAllText(Path.Combine(folder, "Constants.xaml"));
            var used = Directory.GetFiles(Path.Combine(folder, "Views"), "*.xaml")
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\{DynamicResource (Artemis\w*Visibility)\}").Cast<Match>())
                .Select(m => m.Groups[1].Value).Distinct().ToList();

            Assert.NotEmpty(used);
            Assert.DoesNotContain(used, key => !constants.Contains("x:Key=\"" + key + "\""));
        }
    }
}
