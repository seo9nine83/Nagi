using System.Linq;
using System.Windows.Input;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class RoutedKeyGuardTests
    {
        [Fact]
        public void KeyThatOpensSearchDoesNotType()
        {
            var guard = new RoutedKeyGuard();
            guard.Seen(Key.F, true);
            guard.Routed(Key.F);
            Assert.True(guard.SwallowsText);
            guard.Seen(Key.F, false);
            Assert.False(guard.SwallowsText);
        }

        [Fact]
        public void RepeatOfTheSameKeyKeepsSwallowing()
        {
            var guard = new RoutedKeyGuard();
            guard.Routed(Key.F);
            guard.Seen(Key.F, true);
            Assert.True(guard.SwallowsText);
        }

        [Fact]
        public void AnotherKeyTypesAgain()
        {
            var guard = new RoutedKeyGuard();
            guard.Routed(Key.F);
            guard.Seen(Key.A, true);
            Assert.False(guard.SwallowsText);
        }

        [Fact]
        public void ReleasingAnotherKeyKeepsSwallowing()
        {
            var guard = new RoutedKeyGuard();
            guard.Routed(Key.F);
            guard.Seen(Key.A, false);
            Assert.True(guard.SwallowsText);
        }
    }

    public class PlayniteWindowHintTests
    {
        [Theory]
        [InlineData("GameMenuWindow", false, HintPlace.GameMenu)]
        [InlineData("TextInputWindow", false, HintPlace.Keyboard)]
        [InlineData("SingleItemSelectionWindow", false, HintPlace.GameMenuList)]
        [InlineData("GameClientsWindow", true, HintPlace.GameMenuList)]
        [InlineData("GameClientsWindow", false, HintPlace.None)]
        [InlineData("MainMenuWindow", true, HintPlace.None)]
        public void WindowsGetTheirHints(string window, bool fromGameMenu, HintPlace expected)
            => Assert.Equal(expected, NativeFullscreenDialogs.ModalPlace(window, fromGameMenu));

        [Fact]
        public void GameMenuReadsSelectAndClose()
            => Assert.Equal(new[] { "ArtemisCoreTextSelect", "ArtemisCoreTextClose" }, HintSets.For(HintPlace.GameMenu, ButtonStyle.Xbox).Select(hint => hint.LabelKey));

        [Fact]
        public void FollowUpListReadsSelectAndBack()
            => Assert.Equal(new[] { "ArtemisCoreTextSelect", "ArtemisCoreTextBack" }, HintSets.For(HintPlace.GameMenuList, ButtonStyle.Xbox).Select(hint => hint.LabelKey));

        [Fact]
        public void KeyboardReadsSelectAndCancel()
            => Assert.Equal(new[] { "ArtemisCoreTextSelect", "ArtemisCoreTextCancel" }, HintSets.For(HintPlace.Keyboard, ButtonStyle.Xbox).Select(hint => hint.LabelKey));
    }
}
