using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Localization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BastionMarch.Presentation
{
    /// <summary>
    /// Input System adapter shared across scenes. Commands describe intent, never game state.
    /// The caller still owns its camera, modal editor, hit regions and simulation commands.
    /// </summary>
    public static class GameInput
    {
        private const string ProfileKey = "BastionMarch.Controls.v1";
        private static readonly TechnicalBattleInputGate Gate = new();
        private static readonly HashSet<ButtonControl> UntilRelease = new();
        private static readonly HashSet<Key> ControlChord = new();
        private static GameBindings _profile;
        private static string _testKey;
        internal static bool InTestProfile => _testKey != null;
        private static string Storage => _testKey ?? (Application.isBatchMode ? null : ProfileKey);
        private static GameBindings Profile => _profile ??= Load();
        private static int _closedFrame = -1;
        private static int _captureFrame, _slot;
        private static GameCommand _target;

        public static IReadOnlyList<GameCommand> Commands { get; } =
            Array.AsReadOnly((GameCommand[])Enum.GetValues(typeof(GameCommand)));
        public static bool MenuOpen { get; private set; }
        public static bool Capturing { get; private set; }
        public static int Revision { get; private set; }
        public static bool MenuPressed => Keyboard.current?.f10Key.wasPressedThisFrame == true;
        public static bool CancelPressed => Keyboard.current?.escapeKey.wasPressedThisFrame == true;
        public static bool Blocked => MenuOpen || Capturing || Time.frameCount == _closedFrame || MenuPressed;
        public static bool DefaultPointer => Profile.Unchanged(GameCommand.Select) && Profile.Unchanged(GameCommand.Pan);
        public static bool DefaultZoom => Profile.Unchanged(GameCommand.ZoomIn) && Profile.Unchanged(GameCommand.ZoomOut);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            _profile = null;
            _testKey = null;
            _closedFrame = -1;
            UntilRelease.Clear();
            ControlChord.Clear();
            MenuOpen = Capturing = false;
            Revision++;
        }

        public static void SetMenuOpen(bool open)
        {
            if (MenuOpen == open) return;
            MenuOpen = open;
            CancelCapture();
            UntilRelease.Clear();
            if (open) return;

            // Do not leak the closing click, Escape, or a button held during the menu
            // into a new drag or camera movement. Unrelated controls stay available.
            _closedFrame = Time.frameCount;
            foreach (var command in Commands)
                foreach (var binding in Profile[command])
                {
                    var button = binding.Button();
                    if (button != null && button.isPressed) UntilRelease.Add(button);
                }
        }

        public static string NameKey(GameCommand command) => "input." + command;
        public static int Slots(GameCommand command) => Profile[command].Length;
        public static string Token(GameCommand command, int slot = 0) => Profile[command][slot].Token;

        public static string Label(GameCommand command) => Slots(command) == 1
            ? Label(command, 0) : Label(command, 0) + "/" + Label(command, 1);

        public static string Label(GameCommand command, int slot)
        {
            var key = Profile[command][slot];
            if (key.Pointer != PointerButton.None)
                return Localized(key.Token);
            string caption = key.Key switch
            {
                Key.Escape => "Esc",
                Key.Space => Localized("Space"),
                Key.Period => ".",
                Key.LeftArrow => "←", Key.RightArrow => "→", Key.UpArrow => "↑", Key.DownArrow => "↓",
                Key.PageUp => "PgUp", Key.PageDown => "PgDn",
                Key.Delete => "Del",
                Key.Digit0 => "0",
                >= Key.Digit1 and <= Key.Digit9 => key.Key.ToString().Substring(5),
                _ => key.Key.ToString()
            };
            return (key.Shift ? "Ctrl+Shift+" : key.Ctrl ? "Ctrl+" : "") + caption;
        }

        private static string Localized(string token) =>
            Application.isPlaying && BastionTexts.IsReady ? BastionTexts.Ui("input." + token) : token;

        private enum Signal { Press, Hold, Release }

        public static bool Pressed(GameCommand command) => Read(command, Signal.Press);
        public static bool Held(GameCommand command) => Read(command, Signal.Hold);
        public static bool Released(GameCommand command) => Read(command, Signal.Release);

        private static bool Read(GameCommand command, Signal signal)
        {
            if (Blocked) return false;
            foreach (var key in Profile[command])
            {
                if (key.Wheel)
                {
                    if (signal != Signal.Release && Wheel(key) > 0) return true;
                    continue;
                }

                var button = key.Button();
                if (button == null) continue;
                if (UntilRelease.Contains(button))
                {
                    if (!button.wasPressedThisFrame) continue;
                    UntilRelease.Remove(button);
                }
                bool hit = signal switch
                {
                    Signal.Press => button.wasPressedThisFrame,
                    Signal.Release => button.wasReleasedThisFrame,
                    _ => button.isPressed
                };
                if (!hit) continue;
                if (key.Pointer == PointerButton.None)
                {
                    var kb = Keyboard.current;
                    // Releasing Ctrl just before S must not turn Save into a
                    // one-frame camera movement. Only a fresh S starts a pan.
                    if (button.wasPressedThisFrame)
                    {
                        if (kb.ctrlKey.isPressed) ControlChord.Add(key.Key);
                        else ControlChord.Remove(key.Key);
                    }
                    if (!key.Ctrl && ControlChord.Contains(key.Key)) continue;
                    if (kb.ctrlKey.isPressed != key.Ctrl || key.Ctrl && kb.shiftKey.isPressed != key.Shift ||
                        Gate.HasUiKeyboardCapture) continue;
                }
                else if (!SceneRoutesPointer(command) && Gate.BlocksWorldInput(Mouse.current.position.ReadValue()))
                    continue;
                return true;
            }
            return false;
        }

        // These commands are deliberately also used on UI surfaces (sights, grid, map).
        // Each scene must distinguish those regions from its own toolbar buttons.
        private static bool SceneRoutesPointer(GameCommand command) => command is
            GameCommand.Select or GameCommand.Context or GameCommand.Pan or GameCommand.PanMiddle or
            GameCommand.ZoomIn or GameCommand.ZoomOut;

        private static float Wheel(Shortcut key)
        {
            float delta = Mouse.current?.scroll.ReadValue().y ?? 0;
            return Mathf.Max(0, key.Pointer == PointerButton.WheelUp ? delta : -delta);
        }

        // Preserve the original hardware delta. The camera already normalizes
        // wheel step sizes. A digital zoom button contributes one step per press.
        public static float Scroll => Blocked ? 0 : Delta(GameCommand.ZoomIn) - Delta(GameCommand.ZoomOut);

        private static float Delta(GameCommand command)
        {
            var key = Profile[command][0];
            return key.Wheel ? Wheel(key) : Pressed(command) ? 1 : 0;
        }

        public static void BeginCapture(GameCommand command, int slot = 0)
        {
            if (slot < 0 || slot >= Slots(command)) throw new ArgumentOutOfRangeException(nameof(slot));
            _target = command;
            _slot = slot;
            _captureFrame = Time.frameCount;
            Capturing = true;
        }

        public static void CancelCapture() => Capturing = false;

        public static BindResult PollCapture(out GameCommand conflict)
        {
            conflict = default;
            if (!Capturing) return BindResult.Cancelled;
            if (Time.frameCount == _captureFrame) return BindResult.Waiting;
            if (CancelPressed || MenuPressed)
            {
                CancelCapture();
                return BindResult.Cancelled;
            }
            string token = CaptureButton();
            if (token == null) return BindResult.Waiting;
            CancelCapture();
            return Bind(_target, token, out conflict, _slot);
        }

        private static string CaptureButton()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                foreach (var button in kb.allKeys)
                {
                    if (Shortcut.Modifier(button.keyCode) || !button.wasPressedThisFrame) continue;
                    if (kb.altKey.isPressed || kb.shiftKey.isPressed && !kb.ctrlKey.isPressed) return "";
                    string prefix = kb.ctrlKey.isPressed ? kb.shiftKey.isPressed ? "Ctrl+Shift+" : "Ctrl+" : "";
                    return prefix + button.keyCode;
                }
            }

            var mouse = Mouse.current;
            if (mouse == null) return null;
            if (mouse.leftButton.wasPressedThisFrame) return nameof(PointerButton.MouseLeft);
            if (mouse.rightButton.wasPressedThisFrame) return nameof(PointerButton.MouseRight);
            if (mouse.middleButton.wasPressedThisFrame) return nameof(PointerButton.MouseMiddle);
            if (mouse.backButton.wasPressedThisFrame) return nameof(PointerButton.MouseBack);
            if (mouse.forwardButton.wasPressedThisFrame) return nameof(PointerButton.MouseForward);
            float scroll = mouse.scroll.ReadValue().y;
            return scroll == 0 ? null : scroll > 0 ? nameof(PointerButton.WheelUp) : nameof(PointerButton.WheelDown);
        }

        public static BindResult Bind(GameCommand command, string token, out GameCommand conflict, int slot = 0)
        {
            bool same = slot >= 0 && Enum.IsDefined(typeof(GameCommand), command) &&
                slot < Slots(command) && Token(command, slot) == token;
            var result = Profile.Set(command, slot, token, out conflict);
            if (result == BindResult.Applied && !same) Save();
            return result;
        }

        public static void RestoreDefaults()
        {
            CancelCapture();
            _profile = new GameBindings();
            Save();
        }

        private static void Save()
        {
            Revision++;
            if (Storage == null) return;
            PlayerPrefs.SetString(Storage, Profile.Save());
            PlayerPrefs.Save();
        }

        private static GameBindings Load() =>
            Storage == null ? new GameBindings() : GameBindings.Load(PlayerPrefs.GetString(Storage, ""));

        public static void Reload()
        {
            CancelCapture();
            _profile = Load();
            Revision++;
        }

#if UNITY_EDITOR
        // Each test can exercise actual persistence, without reading or overwriting
        // the player's profile (including an interactive Editor test run).
        public static IDisposable TestProfile() => new IsolatedProfile();

        private sealed class IsolatedProfile : IDisposable
        {
            private readonly GameBindings _original = _profile;
            private readonly string _originalKey = _testKey;
            private readonly string _key = ProfileKey + ".Test." + Guid.NewGuid().ToString("N");

            public IsolatedProfile()
            {
                _testKey = _key;
                Reload();
            }

            public void Dispose()
            {
                PlayerPrefs.DeleteKey(_key);
                PlayerPrefs.Save();
                ResetSession();
                _testKey = _originalKey;
                _profile = _original;
            }
        }
#endif
    }
}
