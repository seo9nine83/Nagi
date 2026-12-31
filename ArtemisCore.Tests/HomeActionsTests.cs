using System;
using System.Linq;
using System.Reflection;
using Artemis.Core;
using Playnite.SDK.Models;
using Xunit;

namespace Artemis.Core.Tests
{
    public class HomeActionsTests
    {
        [Theory]
        [InlineData(false, true, "Play")]
        [InlineData(false, false, "Install")]
        [InlineData(true, true, "Resume")]
        [InlineData(true, false, "Resume")]
        public void TheMainActionFollowsTheGamesState(bool running, bool installed, string expected)
        {
            Assert.Equal(expected, HomeActions.MainLabel(running, installed));
        }

        [Theory]
        [InlineData(PadButton.A, ArtemisAction.Confirm, InputKind.Press, HomeAction.Details)]
        [InlineData(PadButton.A, ArtemisAction.Confirm, InputKind.Repeat, null)]
        [InlineData(PadButton.A, ArtemisAction.Confirm, InputKind.Release, null)]
        [InlineData(PadButton.X, ArtemisAction.GameMenu, InputKind.Press, HomeAction.Details)]
        [InlineData(PadButton.X, ArtemisAction.GameMenu, InputKind.Repeat, null)]
        [InlineData(PadButton.X, ArtemisAction.GameMenu, InputKind.Release, null)]
        [InlineData(PadButton.Y, ArtemisAction.Search, InputKind.Press, HomeAction.GameMenu)]
        [InlineData(PadButton.Y, ArtemisAction.Search, InputKind.Repeat, null)]
        [InlineData(PadButton.Y, ArtemisAction.Search, InputKind.Release, null)]
        public void ShelfActionsOnlyRunOnPress(PadButton button, ArtemisAction action, InputKind kind, HomeAction? expected)
        {
            Assert.Equal(expected, HomeActions.ForShelfInput(new ArtemisInput(button, action, kind, InputSource.Controller)));
        }

        [Fact]
        public void ASecondPressIsNeededToActivateTheMainActionAgain()
        {
            var activations = 0;
            var tracker = new ButtonTracker(input =>
            {
                if (HomeActions.ForShelfInput(input) == HomeAction.Details) activations++;
                return true;
            });

            tracker.Down(PadButton.A, InputSource.Controller, 0);
            tracker.Tick(1000);
            tracker.Down(PadButton.A, InputSource.Controller, 1100);
            tracker.Up(PadButton.A, InputSource.Controller, 1200);
            Assert.Equal(1, activations);

            tracker.Down(PadButton.A, InputSource.Controller, 1300);
            Assert.Equal(2, activations);
        }

        [Fact]
        public void TheSheetFromTheShelfKeepsTheSameCoverSelected()
        {
            const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            var home = new HomeScreen(null, null, null, null, null, null, null);
            var model = (HomeModel)typeof(HomeScreen).GetField("model", privateInstance).GetValue(home);
            var selected = new HomeGame(new Game { Id = Guid.NewGuid() }, _ => null);
            model.Games.Add(selected);
            model.Selected = selected;
            var requested = Guid.Empty;
            home.SheetRequested += id => requested = id;

            Assert.True(home.Handle(new ArtemisInput(PadButton.X, ArtemisAction.GameMenu, InputKind.Press, InputSource.Controller)));

            Assert.Equal(selected.Game.Id, requested);
            Assert.Same(selected, model.Selected);
            Assert.False(home.OnActions);
        }

        [Fact]
        public void TheActionsOfferSelectAndBack()
        {
            Assert.Equal(new[] { "A Select", "B Back" }, HintSets.For(HintPlace.HomeActions, ButtonStyle.Xbox).Select(h => h.Key + " " + h.Label));
        }
    }
}
