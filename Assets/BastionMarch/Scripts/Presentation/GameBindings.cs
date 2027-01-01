using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using static BastionMarch.Presentation.CommandScope;

namespace BastionMarch.Presentation
{
    // Names, not enum ordinals, are the persistent identifiers and localization keys.
    public enum GameCommand
    {
        ToggleHud, Home, NextLayer, Armor, Posts, LivingLayer, Living, Lift, Pause,
        Interrupt, Cancel, Select, Pan, ZoomIn, ZoomOut, Undo, Redo, Save, Delete,
        Park, Hatch, Reverse, Hold, Forward, Issue, Journal, TrackScout, Stations,
        Direct, Weapons, Effects, AimLeft, AimRight, Mode, Chassis, Replay, Step,
        Phase1, Phase2, Phase3, Phase4, Phase5, PageUp, PageDown, ResetView,
        Context, PanMiddle, CameraLeft, CameraRight, CameraUp, CameraDown, DamageAlarm
    }

    public enum BindResult { Waiting, Applied, Cancelled, Conflict, Invalid }

    [Flags]
    internal enum CommandScope
    {
        Operation = 1, Yard = 2, March = 4, Showcase = 8, Artillery = 16,
        Duel = 32, PrototypeScene = 64, Technical = 128
    }

    internal enum PointerButton { None, MouseLeft, MouseRight, MouseMiddle, MouseBack, MouseForward, WheelUp, WheelDown }

    internal readonly struct Shortcut
    {
        public readonly string Token;
        public readonly Key Key;
        public readonly PointerButton Pointer;
        public readonly bool Ctrl, Shift;
        public bool Wheel => Pointer is PointerButton.WheelUp or PointerButton.WheelDown;

        private Shortcut(string token, Key key, PointerButton pointer, bool ctrl, bool shift)
        {
            Token = token;
            Key = key;
            Pointer = pointer;
            Ctrl = ctrl;
            Shift = shift;
        }

        public static bool Modifier(Key key) => key >= Key.LeftShift && key <= Key.RightMeta;

        public static bool TryParse(string token, out Shortcut binding)
        {
            binding = default;
            if (string.IsNullOrEmpty(token)) return false;
            if (Enum.TryParse(token, out PointerButton pointer) && pointer != PointerButton.None &&
                Enum.IsDefined(typeof(PointerButton), pointer) && token == pointer.ToString())
            {
                binding = new Shortcut(token, Key.None, pointer, false, false);
                return true;
            }

            bool ctrl = token.StartsWith("Ctrl+", StringComparison.Ordinal);
            bool shift = token.StartsWith("Ctrl+Shift+", StringComparison.Ordinal);
            string name = token.Substring(shift ? 11 : ctrl ? 5 : 0);
            if (!Enum.TryParse(name, out Key key) || key == Key.None || Modifier(key) ||
                key == Key.F10 || !(key <= Key.OEM5 || key >= Key.F13 && key <= Key.F24) ||
                !Enum.IsDefined(typeof(Key), key) || name != key.ToString())
                return false;

            binding = new Shortcut(token, key, PointerButton.None, ctrl, shift);
            return true;
        }

        // Resolve on use. A disconnected mouse or a keyboard swapped during a scene
        // must never leave the profile pointing at a control from the previous device.
        public ButtonControl Button()
        {
            var mouse = Mouse.current;
            return Pointer switch
            {
                PointerButton.MouseLeft => mouse?.leftButton,
                PointerButton.MouseRight => mouse?.rightButton,
                PointerButton.MouseMiddle => mouse?.middleButton,
                PointerButton.MouseBack => mouse?.backButton,
                PointerButton.MouseForward => mouse?.forwardButton,
                PointerButton.None => Keyboard.current?[Key],
                _ => null
            };
        }
    }

    /// <summary>Single source of defaults and conflict domains for all playable scenes.</summary>
    internal sealed class GameBindings
    {
        private readonly struct Definition
        {
            public readonly CommandScope Scope;
            public readonly Shortcut[] Keys;

            public Definition(CommandScope scope, params string[] tokens)
            {
                Scope = scope;
                Keys = new Shortcut[tokens.Length];
                for (int i = 0; i < Keys.Length; ++i)
                    if (!Shortcut.TryParse(tokens[i], out Keys[i]))
                        throw new ArgumentException(tokens[i]);
            }
        }

        private const CommandScope Hull = Operation | Yard | March;
        private const CommandScope PanViews = Hull | Showcase | Technical | Duel | Artillery;
        private const CommandScope ZoomViews = PanViews | PrototypeScene;

        internal static CommandScope Scope(GameCommand command)=>Defaults[command].Scope;

        private static readonly Dictionary<GameCommand, Definition> Defaults = new()
        {
            [GameCommand.ToggleHud] = new(Operation | March | Showcase | Artillery | Duel, "H"),
            [GameCommand.Home] = new(Hull | Showcase | Duel | Artillery, "Home"),
            [GameCommand.NextLayer] = new(Hull | Showcase | Artillery | Duel, "Tab"),
            [GameCommand.Armor] = new(Hull | Artillery, "Digit1"),
            [GameCommand.Posts] = new(Hull | Artillery, "Digit2"),
            [GameCommand.LivingLayer] = new(Hull, "Digit3"),
            [GameCommand.Living] = new(Hull | Showcase, "B"),
            [GameCommand.Lift] = new(Hull | Showcase | PrototypeScene, "V"),
            [GameCommand.Pause] = new(Operation | March | Showcase | Artillery | Duel, "Space"),
            [GameCommand.Interrupt] = new(Operation | Artillery | Duel, "I"),
            [GameCommand.Cancel] = new(Operation | Yard | Showcase | Artillery | Technical | PrototypeScene, "Escape"),
            [GameCommand.Select] = new(ZoomViews, "MouseLeft"),
            [GameCommand.Pan] = new(PanViews, "MouseRight", "MouseMiddle"),
            [GameCommand.ZoomIn] = new(ZoomViews, "WheelUp"),
            [GameCommand.ZoomOut] = new(ZoomViews, "WheelDown"),
            [GameCommand.Undo] = new(Yard, "Ctrl+Z"),
            [GameCommand.Redo] = new(Yard, "Ctrl+Y", "Ctrl+Shift+Z"),
            [GameCommand.Save] = new(Yard, "Ctrl+S"),
            [GameCommand.Delete] = new(Yard, "Delete"),
            [GameCommand.Park] = new(Operation | March, "P"),
            [GameCommand.Hatch] = new(Operation | March, "G"),
            [GameCommand.Reverse] = new(March | Artillery, "A"),
            [GameCommand.Hold] = new(March | Artillery, "S"),
            [GameCommand.Forward] = new(March | Artillery, "D"),
            [GameCommand.Issue] = new(Operation | Artillery | Duel, "Enter"),
            [GameCommand.Journal] = new(Artillery | Showcase, "J"),
            [GameCommand.TrackScout] = new(Artillery, "V"),
            [GameCommand.Stations] = new(Artillery, "B"),
            [GameCommand.Direct] = new(Artillery, "K"),
            [GameCommand.Weapons] = new(Artillery, "W"),
            [GameCommand.Effects] = new(Operation | Artillery, "F"),
            [GameCommand.AimLeft] = new(Artillery, "LeftArrow"),
            [GameCommand.AimRight] = new(Artillery, "RightArrow"),
            [GameCommand.Mode] = new(March, "F"),
            [GameCommand.Chassis] = new(March, "Q"),
            [GameCommand.Replay] = new(March, "R"),
            [GameCommand.Step] = new(March, "Period"),
            [GameCommand.Phase1] = new(Showcase, "Digit1"),
            [GameCommand.Phase2] = new(Showcase, "Digit2"),
            [GameCommand.Phase3] = new(Showcase, "Digit3"),
            [GameCommand.Phase4] = new(Showcase, "Digit4"),
            [GameCommand.Phase5] = new(Showcase, "Digit5"),
            [GameCommand.PageUp] = new(Technical, "PageUp"),
            [GameCommand.PageDown] = new(Technical, "PageDown"),
            [GameCommand.ResetView] = new(Technical | PrototypeScene, "F"),
            [GameCommand.Context] = new(PrototypeScene, "MouseRight"),
            [GameCommand.PanMiddle] = new(PrototypeScene, "MouseMiddle"),
            [GameCommand.CameraLeft] = new(Operation | Yard | PrototypeScene, "A", "LeftArrow"),
            [GameCommand.CameraRight] = new(Operation | Yard | PrototypeScene, "D", "RightArrow"),
            [GameCommand.CameraUp] = new(Operation | Yard | PrototypeScene, "W", "UpArrow"),
            [GameCommand.CameraDown] = new(Operation | Yard | PrototypeScene, "S", "DownArrow"),
            [GameCommand.DamageAlarm] = new(Operation, "R")
        };

        private readonly Dictionary<GameCommand, Shortcut[]> _keys = new();
        public Shortcut[] this[GameCommand command] => _keys[command];

        public GameBindings()
        {
            foreach (var pair in Defaults)
                _keys.Add(pair.Key, (Shortcut[])pair.Value.Keys.Clone());
        }

        public bool Unchanged(GameCommand command)
        {
            for (int i = 0; i < _keys[command].Length; ++i)
                if (_keys[command][i].Token != Defaults[command].Keys[i].Token) return false;
            return true;
        }

        public BindResult Set(GameCommand command, int slot, string token, out GameCommand conflict)
        {
            conflict = default;
            if (!Valid(command, slot, token, out var shortcut)) return BindResult.Invalid;
            if (Conflicts(command, slot, shortcut, out conflict)) return BindResult.Conflict;
            _keys[command][slot] = shortcut;
            return BindResult.Applied;
        }

        private bool Valid(GameCommand command, int slot, string token, out Shortcut shortcut)
        {
            if (!Shortcut.TryParse(token, out shortcut) ||
                !_keys.TryGetValue(command, out var keys) || slot < 0 || slot >= keys.Length)
                return false;
            if (shortcut.Key == Key.Escape && command != GameCommand.Cancel) return false;
            return !shortcut.Wheel || command is GameCommand.ZoomIn or GameCommand.ZoomOut;
        }

        private bool Conflicts(GameCommand command, int slot, Shortcut value, out GameCommand conflict)
        {
            foreach (var pair in _keys)
            {
                if ((Defaults[pair.Key].Scope & Defaults[command].Scope) == 0) continue;
                for (int i = 0; i < pair.Value.Length; ++i)
                {
                    if (pair.Key == command && i == slot) continue;
                    if (pair.Value[i].Token != value.Token) continue;
                    conflict = pair.Key;
                    return true;
                }
            }
            conflict = default;
            return false;
        }

        // Persist only overrides. New commands inherit their defaults on the next launch.
        public string Save()
        {
            var lines = new List<string>();
            foreach (var pair in _keys)
                for (int i = 0; i < pair.Value.Length; ++i)
                    if (pair.Value[i].Token != Defaults[pair.Key].Keys[i].Token)
                        lines.Add($"{pair.Key}:{i}:{pair.Value[i].Token}");
            return string.Join(";", lines);
        }

        public static GameBindings Load(string overrides)
        {
            var profile = new GameBindings();
            if (string.IsNullOrEmpty(overrides)) return profile;
            foreach (string row in overrides.Split(';'))
            {
                string[] fields = row.Split(':');
                if (fields.Length != 3 || !Enum.TryParse(fields[0], out GameCommand command) ||
                    command.ToString() != fields[0] || !int.TryParse(fields[1], out int slot) ||
                    !profile.Valid(command, slot, fields[2], out var shortcut)) return new GameBindings();
                profile[command][slot] = shortcut;
            }
            // Validate after applying the entire profile so swaps survive a restart.
            foreach (var pair in profile._keys)
                for (int i = 0; i < pair.Value.Length; ++i)
                    if (profile.Conflicts(pair.Key, i, pair.Value[i], out _)) return new GameBindings();
            return profile;
        }
    }
}
