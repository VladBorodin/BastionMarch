using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Crew;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ConvoyWatch
    {
        private enum Task { Notes, Telephone, Wheel, Gauge, Spanner, Glasses }
        private const int Size = 64, Frames = 8;
        private readonly Sprite[] _poses = new Sprite[((int)Task.Glasses + 1) * Frames];
        private readonly List<Tool> _tools = new();
        private Texture2D _sheet;
        private double _stationTime;

        private readonly struct Tool
        {
            private readonly SpriteRenderer _view;
            private readonly Task _task;
            private readonly float _start, _pace;
            private readonly Sprite[] _poses;

            internal Tool(SpriteRenderer view, Member member, Sprite[] poses, int seat)
            {
                _view = view;
                _poses = poses;
                _task = (member.Type, seat) switch
                {
                    (BrigadeType.Signal, 0) or (BrigadeType.Officer, 1) => Task.Telephone,
                    (BrigadeType.Driver, 0) => Task.Wheel,
                    (BrigadeType.Gunner, 0) or (BrigadeType.Driver, 2) => Task.Glasses,
                    (BrigadeType.Mechanic or BrigadeType.Engineer, 0) => Task.Gauge,
                    (BrigadeType.Mechanic or BrigadeType.Engineer, 1) => Task.Spanner,
                    _ => Task.Notes
                };
                _start = member.Number * 2.93f;
                _pace = .92f + (member.Number % 7) * .031f;
            }

            internal void Draw(float time)
            {
                if (_view == null) return;
                float t = time * _pace + _start;
                // Lift, hold, lower. The helm needs more frequent corrections
                // than a call to the radio operator or an optical observation.
                float travel = _task switch
                {
                    Task.Wheel => Mathf.PingPong(t / 2.8f, 1),
                    Task.Notes => Mathf.PingPong(t / 1.6f, 1),
                    Task.Gauge => Mathf.Clamp01(2 * Mathf.PingPong(t / 3.5f, 1) - .5f),
                    Task.Spanner => Mathf.PingPong(Mathf.Min(t % 11f, 6f), 1),
                    _ => Mathf.Clamp01(6 * Mathf.PingPong(t / 8.5f, 1) - 3)
                };
                _view.sprite = _poses[(int)_task * Frames + Mathf.RoundToInt((Frames - 1) * travel)];
            }
        }

        private void Equip(SpriteRenderer figure, Member member, Material sprites, int seat)
        {
            if (_sheet == null) CreateTools();
            var view = Figure(figure.transform, "Station tools", sprites);
            view.sortingOrder = 5;
            view.flipX = figure.flipX;
            view.color = figure.color;
            var tool = new Tool(view, member, _poses, seat);
            tool.Draw((float)_stationTime);
            _tools.Add(tool);
        }

        private void CreateTools()
        {
            int width = Frames * Size, height = _poses.Length / Frames * Size;
            var pixels = new Color32[width * height];
            for (int i = 0; i < _poses.Length; i++)
                DrawTool(pixels, i);
            _sheet = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "Watch instruments", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            _sheet.SetPixels32(pixels);
            _sheet.Apply(true, true);
            for (int i = 0; i < _poses.Length; i++)
            {
                var cell = new Rect(i % Frames * Size, i / Frames * Size, Size, Size);
                var sprite = Sprite.Create(_sheet, cell, new Vector2(.5f, .5f),
                    80, 0, SpriteMeshType.FullRect, Vector4.zero, false);
                sprite.name = $"Duty {(Task)(i / Frames)} {i % Frames}";
                sprite.hideFlags = HideFlags.DontSave;
                _poses[i] = sprite;
            }
        }

        // Separate moving forearms and tools over the helmeted ShowcaseCrew.
        // Coordinates in pixels from the same waist pivot, positive Y down.
        private static void DrawTool(Color32[] pixels, int index)
        {
            const int ink = 0x151b1c, iron = 0x717e72, brass = 0xecad58, paper = 0xebd4a3;
            const int stride = Frames * Size;
            int center = (index / Frames * Size + Size / 2 - 1) * stride + index % Frames * Size + Size / 2;
            int f = index % Frames;
            void Bar(int x, int y, int w, int h, int color)
            {
                var paint = ShowcaseBatch.Paint(color);
                for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    pixels[center + x + i - (y + j) * stride] = paint;
            }
            void Stroke(int x, int y, int u, int v, int width, int color)
            {
                int n = Math.Max(1, Math.Max(Math.Abs(x - u), Math.Abs(y - v)));
                for (int i = 0; i <= n; i++)
                    Bar(x + (u - x) * i / n, y + (v - y) * i / n, width, width, color);
            }
            void Hand(int x, int y)
            {
                Bar(3, -5, 6, 6, ink);
                Stroke(-2, -5, x - 2, y - 2, 6, ink);
                Stroke(-1, -4, x - 1, y - 1, 4, 0x69634d);
                Bar(x - 2, y - 2, 5, 4, 0xd69558);
                Bar(x - 1, y - 2, 4, 2, 0xf3cb8b);
            }

            switch ((Task)(index / Frames))
            {
                case Task.Notes:
                    Bar(7, -18, 18, 21, ink);
                    Bar(8, -17, 16, 19, 0x95623e);
                    Bar(9, -16, 14, 16, paper);
                    Bar(13, -19, 7, 4, ink);
                    Bar(14, -18, 5, 2, iron);
                    for (int row = -13; row < 0; row += 3)
                        Bar(11, row, row % 2 == 0 ? 9 : 6, 1, 0x786447);
                    Stroke(11 + f, -9, 8 + f, -3, 2, ink);
                    Hand(8 + f, -4);
                    break;
                case Task.Telephone:
                    int ear = -9 - f * 2;
                    Stroke(6, 5, 16, 10, 2, ink);
                    Stroke(16, 10, 14, ear + 9, 2, ink);
                    Bar(9, ear - 4, 7, 17, ink);
                    Bar(11, ear - 2, 3, 13, 0x4e7365);
                    Bar(6, ear - 3, 7, 6, ink);
                    Bar(7, ear - 2, 5, 3, iron);
                    Bar(8, ear + 9, 7, 5, ink);
                    Bar(9, ear + 9, 5, 2, 0xa39d79);
                    Hand(11, ear + 5);
                    break;
                case Task.Glasses:
                    int eye = -4 - 3 * f;
                    Bar(8, eye - 4, 17, 9, ink);
                    Bar(10, eye - 3, 13, 6, 0x495854);
                    Bar(19, eye - 5, 7, 11, ink);
                    Bar(20, eye - 4, 5, 9, iron);
                    Bar(24, eye - 3, 2, 6, 0x9fe5dc);
                    Bar(13, eye - 3, 2, 6, brass);
                    Hand(12, eye + 6);
                    break;
                case Task.Gauge:
                    // Portable brass pressure gauge with a swinging needle.
                    Bar(8, -17, 14, 14, ink);
                    Bar(7, -15, 16, 10, ink);
                    Bar(9, -16, 12, 12, 0xae7845);
                    Bar(10, -15, 10, 10, paper);
                    for (int u = 11; u <= 18; u += 3) Bar(u, -15, 1, 2, iron);
                    Stroke(14, -9, 11 + f, -13 + Math.Abs(3 - f) / 2, 2, 0x943929);
                    Bar(12, -4, 5, 5, ink);
                    Bar(13, -4, 3, 4, brass);
                    Hand(12, -2);
                    break;
                case Task.Spanner:
                    int grip = 8 + f;
                    Stroke(17, -17, grip - 2, -4, 4, ink);
                    Stroke(18, -16, grip - 1, -3, 2, 0xb5b49b);
                    Bar(15, -20, 9, 7, ink);
                    Bar(16, -20, 7, 6, iron);
                    Bar(18, -20, 3, 4, ink);
                    Bar(16, -20, 2, 2, paper);
                    Hand(grip, -3);
                    break;
                case Task.Wheel:
                    // Follow the left edge of the painted wheel, radius 34.
                    int dy = 8 + f * 2;
                    int dx = (int)Math.Round(Math.Sqrt(34 * 34 - dy * dy));
                    Hand(45 - dx, dy - 25);
                    break;
            }
        }

        private void ReleaseTools()
        {
            static void Release(Object item)
            {
                if (item == null) return;
                if (Application.isPlaying) Object.Destroy(item);
                else Object.DestroyImmediate(item);
            }
            for (int i = 0; i < _poses.Length; i++)
            {
                Release(_poses[i]);
                _poses[i] = null;
            }
            Release(_sheet);
            _sheet = null;
        }
    }
}
