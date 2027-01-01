using System;
using System.IO;
using System.Windows.Media;
using Xunit;

namespace Artemis.Core.Tests
{
    public class CollectionIconTests
    {
        private static string Folder()
        {
            for (var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); dir != null; dir = dir.Parent)
            {
                var icons = Path.Combine(dir.FullName, "theme", "Images", "CollectionIcons");
                if (Directory.Exists(icons)) return icons;
            }

            throw new DirectoryNotFoundException("No collection icons above the test output.");
        }

        [Fact]
        public void EveryIconDraws()
        {
            var files = Directory.GetFiles(Folder(), "*.svg");
            Assert.Equal(93, files.Length);
            foreach (var file in files) Assert.NotNull(SvgIcon.Load(File.ReadAllText(file), Colors.White));
        }

        [Theory]
        [InlineData("Resident Evil Collection", "residentevil")]
        [InlineData("Colecci\u00f3n Pok\u00e9mon", "pokemon")]
        [InlineData("Assassin's Creed", "assassinscreed")]
        [InlineData("Nintendo Super Nintendo Entertainment System", "snes")]
        [InlineData("Sony PlayStation", "psx")]
        [InlineData("Sony PlayStation 2", "ps2")]
        [InlineData("Microsoft Xbox 360", "xbox360")]
        [InlineData("Nintendo Wii U", "wiiu")]
        [InlineData("PC (Windows)", "PC Games (Windows)")]
        [InlineData("Steam", "steam")]
        [InlineData("Epic Games", "epicgames")]
        [InlineData("Adventure & RPG", "adventurerpg")]
        [InlineData("Souls Collection", "soulscollection")]
        [InlineData("Final Fantasy", "finalfantasy")]
        [InlineData("Final Fantasy VII", "collections")]
        [InlineData("Resident Evil Village", "collections")]
        [InlineData("Xbox Series", "xboxseries")]
        [InlineData("Microsoft Xbox Series", "xboxseries")]
        [InlineData("Marvel vs. Capcom", "Marvel vs. Capcom Collection")]
        [InlineData("Nintendo Game Boy", "gb")]
        [InlineData("Nintendo Game Boy Color", "Nintendo Gameboy Color")]
        [InlineData("Sega Mega Drive", "Sega Mega Drive")]
        [InlineData("Sega 32X", "Sega Genesis 32X")]
        [InlineData("SNK Neo Geo AES", "neogeo")]
        [InlineData("Marvel Collection", "marvel")]
        [InlineData("Devil May Cry", "dmc")]
        [InlineData("Beat 'em Up", "beatemup")]
        [InlineData("Shoot 'em Up", "shootemup")]
        [InlineData("Run 'n Gun", "runngun")]
        [InlineData("Platformer", "platform")]
        [InlineData("Metroidvania", "metroidvania")]
        [InlineData("Algo sin icono", "collections")]
        public void NamesFindTheirIcon(string name, string key) =>
            Assert.Equal(key, new CollectionIcons(Folder()).Find(name).Key);

        [Fact]
        public void AUsersPngReplacesAnIcon()
        {
            var own = Path.Combine(Path.GetTempPath(), "ArtemisIconTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(own);
            File.WriteAllBytes(Path.Combine(own, "steam.png"), Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhWpx1wAAAABJRU5ErkJggg=="));
            var icons = new CollectionIcons(Folder(), own);
            Assert.IsType<System.Windows.Media.Imaging.BitmapImage>(icons.Find("Steam").Image);
            Assert.IsType<DrawingImage>(icons.Find("Age of Empires").Image);
            File.Copy(Path.Combine(own, "steam.png"), Path.Combine(own, "ps2.png"));
            File.Copy(Path.Combine(own, "steam.png"), Path.Combine(own, "Resident Evil.png"));
            File.Copy(Path.Combine(own, "steam.png"), Path.Combine(own, "Mi Saga Rara.png"));
            icons = new CollectionIcons(Folder(), own);
            foreach (var name in new[] { "Sony PlayStation 2", "Resident Evil Collection", "Mi saga rara" })
                Assert.True(icons.Find(name).IsArt, name);
            Assert.False(icons.Find("Age of Empires").IsArt);
            Directory.Delete(own, true);
        }

        [Fact]
        public void EveryThemePictureIsReadAsArt()
        {
            var icons = new CollectionIcons(Folder());
            var files = Directory.GetFiles(Folder(), "*.png");
            Assert.Equal(236, files.Length);
            foreach (var file in files) Assert.True(icons.Find(Path.GetFileNameWithoutExtension(file)).IsArt, file);
        }

        [Fact]
        public void YourOwnPicturesComeBackAfterAThemeUpdateAndStayDeletedWhenDeleted()
        {
            var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var mine = Path.Combine(root, "MyIcons");
            var copy = Path.Combine(root, "data");
            var picture = Path.Combine(mine, "Zelda.png");
            CollectionIcons.Keep(mine, copy);
            File.WriteAllText(picture, "a");
            CollectionIcons.Keep(mine, copy);

            // An update leaves a new, empty folder.
            File.SetAttributes(Path.Combine(mine, ".kept"), FileAttributes.Normal);
            Directory.Delete(mine, true);
            CollectionIcons.Keep(mine, copy);
            Assert.True(File.Exists(picture));

            File.Delete(picture);
            CollectionIcons.Keep(mine, copy);
            CollectionIcons.Keep(mine, copy);
            Assert.False(File.Exists(picture));
            Assert.Empty(Directory.GetFiles(copy));
        }

        [Fact]
        public void ArcFlagsAreReadOneByOne() =>
            Assert.Equal("a 7 7 0 0 1 0 14", SvgIcon.PathData("a7 7 0 010 14"));
    }
}
