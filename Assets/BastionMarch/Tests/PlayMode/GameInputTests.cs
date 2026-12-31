#if UNITY_EDITOR
using System;
using System.Collections;
using BastionMarch.Presentation.Localization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class GameInputTests
    {
        private IDisposable _test;
        private Keyboard _keyboard, _oldKeyboard;
        private Mouse _mouse, _oldMouse;

        [SetUp]
        public void SetUp()
        {
            _test = new SceneInputProfile();
            _oldKeyboard = Keyboard.current;
            _oldMouse = Mouse.current;
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
        }

        [TearDown]
        public void TearDown()
        {
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            _oldKeyboard?.MakeCurrent();
            _oldMouse?.MakeCurrent();
            _test.Dispose();
        }

        private void Keys(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
        private void Pointer(MouseState state = default) => InputSystem.QueueStateEvent(_mouse, state);

        [UnityTest]
        public IEnumerator BindingCaptureDoesNotAlsoIssueTheActionOrLeaveAHeldKeyOnClose()
        {
            GameInput.SetMenuOpen(true);
            GameInput.BeginCapture(GameCommand.CameraLeft);
            Assert.That(GameInput.PollCapture(out _), Is.EqualTo(BindResult.Waiting));
            Keys(Key.T);
            yield return null;
            Assert.That(GameInput.PollCapture(out _), Is.EqualTo(BindResult.Applied));
            Assert.That(GameInput.Held(GameCommand.CameraLeft), Is.False);
            GameInput.SetMenuOpen(false);
            Assert.That(GameInput.Blocked, Is.True);
            yield return null;
            Assert.That(GameInput.Blocked, Is.False);
            Assert.That(GameInput.Held(GameCommand.CameraLeft), Is.False);
            Keys();
            yield return null;
            Assert.That(GameInput.Released(GameCommand.CameraLeft), Is.False);
            Keys(Key.T);
            yield return null;
            Assert.That(GameInput.Pressed(GameCommand.CameraLeft), Is.True);
            Assert.That(GameInput.Held(GameCommand.CameraLeft), Is.True);
            Keys(Key.A);
            yield return null;
            Assert.That(GameInput.Held(GameCommand.CameraLeft), Is.False);
            Assert.That(GameInput.Released(GameCommand.CameraLeft), Is.True);
            Assert.That(GameInput.Pressed(GameCommand.Reverse), Is.True);
        }

        [UnityTest]
        public IEnumerator CaptureReportsTheConflictingCommandAndEscapeCancelsWithoutSaving()
        {
            GameInput.SetMenuOpen(true);
            GameInput.BeginCapture(GameCommand.Home);
            Keys(Key.Space);
            yield return null;
            Assert.That(GameInput.PollCapture(out var conflict), Is.EqualTo(BindResult.Conflict));
            Assert.That(conflict, Is.EqualTo(GameCommand.Pause));
            Assert.That(GameInput.Pressed(GameCommand.Pause), Is.False);
            GameInput.BeginCapture(GameCommand.Home);
            Keys(Key.Escape);
            yield return null;
            Assert.That(GameInput.PollCapture(out _), Is.EqualTo(BindResult.Cancelled));
            Assert.That(GameInput.Capturing, Is.False);
            Assert.That(GameInput.MenuOpen, Is.True);
            Assert.That(GameInput.Token(GameCommand.Home), Is.EqualTo("Home"));
        }

        [UnityTest]
        public IEnumerator ControlChordsDoNotPanTheCameraOrTriggerUndoAlongsideRedo()
        {
            Keys(Key.LeftCtrl, Key.S);
            yield return null;
            Assert.That(GameInput.Pressed(GameCommand.Save), Is.True);
            Assert.That(GameInput.Held(GameCommand.CameraDown), Is.False);
            Keys(Key.S);
            yield return null;
            Assert.That(GameInput.Held(GameCommand.CameraDown), Is.False);
            Keys(Key.RightCtrl, Key.Z);
            yield return null;
            Assert.That(GameInput.Pressed(GameCommand.Undo), Is.True);
            Assert.That(GameInput.Pressed(GameCommand.Redo), Is.False);
            Keys();
            yield return null;
            Keys(Key.LeftCtrl, Key.LeftShift, Key.Z);
            yield return null;
            Assert.That(GameInput.Pressed(GameCommand.Undo), Is.False);
            Assert.That(GameInput.Pressed(GameCommand.Redo), Is.True);
        }

        [UnityTest]
        public IEnumerator MouseRebindKeepsPressDragAndReleaseAndDigitalZoomReplacesTheWheel()
        {
            GameInput.SetMenuOpen(true);
            GameInput.BeginCapture(GameCommand.Select);
            Pointer(new MouseState().WithButton(MouseButton.Back));
            yield return null;
            Assert.That(GameInput.PollCapture(out _), Is.EqualTo(BindResult.Applied));
            GameInput.SetMenuOpen(false);
            Pointer();
            yield return null;
            Assert.That(GameInput.Released(GameCommand.Select), Is.False);
            Pointer(new MouseState().WithButton(MouseButton.Back));
            yield return null;
            Assert.That(GameInput.Pressed(GameCommand.Select), Is.True);
            yield return null;
            Assert.That(GameInput.Held(GameCommand.Select), Is.True);
            Pointer(new MouseState { scroll = Vector2.up * 120 });
            yield return null;
            Assert.That(GameInput.Released(GameCommand.Select), Is.True);
            Assert.That(GameInput.Scroll, Is.GreaterThan(0));
            Assert.That(GameInput.Bind(GameCommand.ZoomIn, "NumpadPlus", out _), Is.EqualTo(BindResult.Applied));
            Assert.That(GameInput.Scroll, Is.Zero);
            Keys(Key.NumpadPlus);
            yield return null;
            Assert.That(GameInput.Scroll, Is.EqualTo(1));
            Pointer(new MouseState { scroll = Vector2.down * 120 });
            yield return null;
            Assert.That(GameInput.Scroll, Is.LessThan(0));
        }

        [UnityTest]
        public IEnumerator TranslatedLabelsFollowTheSameProfileInBothLanguages()
        {
            yield return PresentationTestWait.Localization();
            string language = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    foreach (var command in GameInput.Commands)
                    {
                        string key = GameInput.NameKey(command);
                        Assert.That(BastionTexts.Ui(key), Is.Not.Empty.And.Not.EqualTo(key).And.Not.Contain("No translation"), key);
                        Assert.That(GameInput.Label(command), Is.Not.Empty.And.Not.Contain("No translation"), key);
                    }
                    Assert.That(GameInput.Label(GameCommand.Select), Is.EqualTo(code == "ru" ? "ЛКМ" : "LMB"));
                    Assert.That(GameInput.Label(GameCommand.Pause), Is.EqualTo(code == "ru" ? "Пробел" : "Space"));
                    Assert.That(GameInput.Bind(GameCommand.Select, "MouseBack", out _), Is.EqualTo(BindResult.Applied));
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimDragArea),
                        Does.Contain(code == "ru" ? "Мышь 4" : "Mouse 4"));
                    GameInput.RestoreDefaults();
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(language);
            }
        }
    }
}
#endif
