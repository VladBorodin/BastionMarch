using System;
using NUnit.Framework;

namespace BastionMarch.Presentation.EditModeTests
{
    [TestFixture]
    public sealed class GameBindingTests
    {
        private IDisposable _test;

        [SetUp]
        public void SetUp() => _test = GameInput.TestProfile();

        [TearDown]
        public void TearDown() => _test.Dispose();

        [Test]
        public void EveryDefaultIsUniqueInItsOwnContextsIncludingSecondarySlots()
        {
            foreach (var command in GameInput.Commands)
            {
                Assert.That(GameInput.Slots(command), Is.InRange(1, 2));
                for (int i = 0; i < GameInput.Slots(command); ++i)
                {
                    var token = GameInput.Token(command, i);
                    Assert.That(GameInput.Label(command, i), Is.Not.Empty);
                    var result = GameInput.Bind(command, token, out var other, i);
                    Assert.That(result, Is.EqualTo(BindResult.Applied), $"{command} vs {other} on {token}");
                }
            }
        }

        [Test]
        public void LiftAndScoutShareVButAnotherHullCommandCannotStealIt()
        {
            Assert.That(GameInput.Token(GameCommand.Lift), Is.EqualTo("V"));
            Assert.That(GameInput.Token(GameCommand.TrackScout), Is.EqualTo("V"));
            int before = GameInput.Revision;
            Assert.That(GameInput.Bind(GameCommand.LivingLayer, "V", out var conflict), Is.EqualTo(BindResult.Conflict));
            Assert.That(conflict, Is.EqualTo(GameCommand.Lift));
            Assert.That(GameInput.Revision, Is.EqualTo(before));
            Assert.That(GameInput.Token(GameCommand.LivingLayer), Is.EqualTo("Digit3"));
            Assert.That(GameInput.Bind(GameCommand.Lift, "T", out _), Is.EqualTo(BindResult.Applied));
            Assert.That(GameInput.Bind(GameCommand.TrackScout, "T", out _), Is.EqualTo(BindResult.Applied));
        }

        [Test]
        public void SecondarySlotsCannotDuplicateAnotherBindingIncludingTheirOwnPrimary()
        {
            Assert.That(GameInput.Bind(GameCommand.Pan, "MouseRight", out var same, 1),
                Is.EqualTo(BindResult.Conflict));
            Assert.That(same, Is.EqualTo(GameCommand.Pan));
            Assert.That(GameInput.Bind(GameCommand.Home, "MouseMiddle", out var other),
                Is.EqualTo(BindResult.Conflict));
            Assert.That(other, Is.EqualTo(GameCommand.Pan));
            Assert.That(GameInput.Bind(GameCommand.Undo, "Ctrl+Shift+Z", out var redo),
                Is.EqualTo(BindResult.Conflict));
            Assert.That(redo, Is.EqualTo(GameCommand.Redo));
            Assert.That(GameInput.DefaultPointer, Is.True);
        }

        [TestCase("LeftShift")]
        [TestCase("F10")]
        [TestCase("Escape")]
        [TestCase("WheelUp")]
        [TestCase("WheelDown")]
        [TestCase("Ctrl+MouseBack")]
        [TestCase("999")]
        [TestCase("V;Lift:0:T")]
        [TestCase("")]
        [TestCase(null)]
        public void InvalidAssignmentsCannotChangeAButtonGesture(string token)
        {
            Assert.That(GameInput.Bind(GameCommand.Select, token, out _), Is.EqualTo(BindResult.Invalid));
            Assert.That(GameInput.Token(GameCommand.Select), Is.EqualTo("MouseLeft"));
        }

        [Test]
        public void PermutedKeysAndPointerChangesSurviveReloadThenRestoreDefaultsTogether()
        {
            void Set(GameCommand command, string token, int slot = 0) =>
                Assert.That(GameInput.Bind(command, token, out _, slot), Is.EqualTo(BindResult.Applied));
            Set(GameCommand.Lift, "T");
            // HUD is shared with the artillery range, where V still tracks a scout.
            Assert.That(GameInput.Bind(GameCommand.ToggleHud, "V", out var conflict),
                Is.EqualTo(BindResult.Conflict));
            Assert.That(conflict, Is.EqualTo(GameCommand.TrackScout));
            Set(GameCommand.TrackScout, "T");
            Set(GameCommand.ToggleHud, "V");
            Set(GameCommand.Lift, "H");
            Set(GameCommand.Pan, "MouseForward", 1);
            Set(GameCommand.ZoomIn, "NumpadPlus");
            Assert.That(GameInput.DefaultPointer || GameInput.DefaultZoom, Is.False);
            GameInput.Reload();
            Assert.That(GameInput.Token(GameCommand.Lift), Is.EqualTo("H"));
            Assert.That(GameInput.Token(GameCommand.ToggleHud), Is.EqualTo("V"));
            Assert.That(GameInput.Token(GameCommand.TrackScout), Is.EqualTo("T"));
            Assert.That(GameInput.Token(GameCommand.Pan, 1), Is.EqualTo("MouseForward"));
            Assert.That(GameInput.Token(GameCommand.ZoomIn), Is.EqualTo("NumpadPlus"));
            Assert.That(GameInput.Token(GameCommand.Redo, 1), Is.EqualTo("Ctrl+Shift+Z"));
            GameInput.RestoreDefaults();
            GameInput.Reload();
            Assert.That(GameInput.Token(GameCommand.Lift), Is.EqualTo("V"));
            Assert.That(GameInput.Token(GameCommand.ToggleHud), Is.EqualTo("H"));
            Assert.That(GameInput.Token(GameCommand.TrackScout), Is.EqualTo("V"));
            Assert.That(GameInput.DefaultPointer && GameInput.DefaultZoom, Is.True);
        }

        [Test]
        public void TemporaryProfilesCannotChangeTheSurroundingProfile()
        {
            Assert.That(GameInput.Bind(GameCommand.Home, "T", out _), Is.EqualTo(BindResult.Applied));
            using (GameInput.TestProfile())
            {
                Assert.That(GameInput.Token(GameCommand.Home), Is.EqualTo("Home"));
                Assert.That(GameInput.Bind(GameCommand.Home, "U", out _), Is.EqualTo(BindResult.Applied));
                GameInput.Reload();
                Assert.That(GameInput.Token(GameCommand.Home), Is.EqualTo("U"));
            }
            Assert.That(GameInput.Token(GameCommand.Home), Is.EqualTo("T"));
            GameInput.Reload();
            Assert.That(GameInput.Token(GameCommand.Home), Is.EqualTo("T"));
        }
    }
}
