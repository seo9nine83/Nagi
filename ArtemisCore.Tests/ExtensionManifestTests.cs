using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Artemis.Core.Tests
{
    public class ExtensionManifestTests
    {
        private static string ManifestValue(string file, string key)
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file);
            var line = File.ReadAllLines(path).Single(l => l.StartsWith(key + ":"));
            return line.Substring(key.Length + 1).Trim();
        }

        [Fact]
        public void ManifestIdEndsWithPluginId()
        {
            Assert.Equal("ArtemisCore_" + ArtemisCorePlugin.PluginId, ManifestValue("extension.yaml", "Id"));
        }

        [Fact]
        public void ManifestNamesArtemisCoreByMcflurryQc()
        {
            Assert.Equal("Artemis Core", ManifestValue("extension.yaml", "Name"));
            Assert.Equal("McflurryQc", ManifestValue("extension.yaml", "Author"));
        }

        [Fact]
        public void ActivationUsesTheThemeId()
        {
            Assert.Equal(ArtemisActivation.ThemeId, ManifestValue("theme.yaml", "Id"));
            Assert.Equal("McflurryQc", ManifestValue("theme.yaml", "Author"));
        }
    }
}
