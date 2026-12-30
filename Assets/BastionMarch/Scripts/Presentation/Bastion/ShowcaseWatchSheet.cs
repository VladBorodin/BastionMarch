using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseWatch
    {
        private enum Pose { Sleep, Eat, Read, Wash, Dry, Fold, Unload, Wait, Walk, Carry }
        private const int Frames = 8, Size = 80;
        private readonly Sprite[] _frames = new Sprite[((int)Pose.Carry + 1) * Frames];
        private Texture2D _sheet;

        // One scene-owned atlas for both watches. No painting or texture uploads
        // during playback. All figures rest on row 71, including the sleepers.
        private void CreateSheet()
        {
            int width = Frames * Size, height = _frames.Length / Frames * Size;
            var pixels = new Color32[width * height];
            for (int i = 0; i < _frames.Length; i++)
                new Painter(pixels, i).Draw((Pose)(i / Frames), i % Frames);

            _sheet = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                name = "Resting watch", hideFlags = HideFlags.DontSave
            };
            _sheet.SetPixels32(pixels);
            _sheet.Apply(true, true);
            for (int i = 0; i < _frames.Length; i++)
            {
                var cell = new Rect(i % Frames * Size, i / Frames * Size, Size, Size);
                var sprite = Sprite.Create(_sheet, cell, new Vector2(.5f, (Size - 71f) / Size),
                    Ppu, 0, SpriteMeshType.FullRect, Vector4.zero, false);
                sprite.name = $"Watch {(Pose)(i / Frames)} {i % Frames}";
                sprite.hideFlags = HideFlags.DontSave;
                _frames[i] = sprite;
            }
        }

        private void ReleaseSheet()
        {
            static void Release(Object item)
            {
                if (item == null) return;
                if (Application.isPlaying) Object.Destroy(item);
                else Object.DestroyImmediate(item);
            }

            for (int i = 0; i < _frames.Length; i++)
            {
                Release(_frames[i]);
                _frames[i] = null;
            }
            Release(_sheet);
            _sheet = null;
        }

        // Local x is relative to the hips. Local y increases down from the top.
        private readonly struct Painter
        {
            private const int Ink = 0x151b1c, Skin = 0xe9b17c, Light = 0xffdb9c;
            private const int Stride = Frames * Size;
            private readonly Color32[] _pixels;
            private readonly int _origin;

            internal Painter(Color32[] pixels, int i)
            {
                _pixels = pixels;
                _origin = (i / Frames * Size + Size - 1) * Stride + i % Frames * Size + Size / 2;
            }

            private void Bar(int x, int y, int w, int h, int color)
            {
                var paint = ShowcaseBatch.Paint(color);
                for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    _pixels[_origin + x + i - (y + j) * Stride] = paint;
            }

            private void Line(int x, int y, int u, int v, int r, int color)
            {
                int n = Math.Max(1, Math.Max(Math.Abs(x - u), Math.Abs(y - v)));
                for (int i = 0; i <= n; i++)
                    Bar(x + (u - x) * i / n - r, y + (v - y) * i / n - r, 2 * r + 1, 2 * r + 1, color);
            }

            internal void Draw(Pose pose, int frame)
            {
                if (pose == Pose.Sleep)
                {
                    Sleep(frame);
                    return;
                }

                bool seated = pose is Pose.Eat or Pose.Read;
                bool walking = pose is Pose.Walk or Pose.Carry;
                int bob = seated ? 4 : walking ? (frame % 4 == 2 ? -1 : 0) : 0;
                int lean = pose switch
                {
                    Pose.Eat => 2 + frame / 3, Pose.Read => -1,
                    Pose.Wash or Pose.Fold => 4 + frame / 4,
                    Pose.Unload => 1 + Math.Min(frame, 7 - frame), _ => 1
                };
                int coat = pose switch { Pose.Eat => 0x9ca16d, Pose.Read => 0x72a39f, _ => 0xce8548 };
                Leg(false, (frame + 4) % Frames, seated, walking, bob);
                Leg(true, frame, seated, walking, bob);
                Jacket(lean, bob, coat);
                int nod = pose switch { Pose.Wait => frame / 3, Pose.Read => Math.Min(frame, 2), _ => 0 };
                Head(lean + 1, bob + nod);
                Hands(pose, frame, lean, bob, coat);
            }

            // The planted boot moves back by the five pixels travelled per pose.
            private static readonly (int heel, int lift, int knee)[] Steps =
            {
                (10, 0, 7), (5, 0, 5), (0, 0, 3), (-5, 0, 0),
                (-10, 0, -4), (-7, 4, 1), (-1, 6, 6), (6, 3, 8)
            };

            private void Leg(bool near, int frame, bool seated, bool moving, int bob)
            {
                var (heel, lift, knee) = Steps[frame];
                if (!moving)
                {
                    knee = seated ? (near ? 12 : 16) : near ? -3 : 4;
                    heel = seated ? (near ? 7 : 17) : near ? -6 : 5;
                    lift = 0;
                }
                int y = seated ? 45 : 53 - lift / 2;
                int color = near ? 0x737963 : 0x464e45;
                Line(0, 38 + bob, knee, y, 4, Ink);
                Line(knee, y, heel, 65 - lift, 3, Ink);
                Line(0, 38 + bob, knee, y, 3, color);
                Line(knee, y, heel, 64 - lift, 2, color);
                Bar(knee - 2, y - 2, 5, 2, near ? 0xb69b69 : 0x706957);
                Bar(heel - 3, 63 - lift, 7, 7, Ink);
                Bar(heel - 3, 67 - lift, 11, 4, Ink);
                Bar(heel - 2, 65 - lift, 5, 2, 0x594a39);
                Bar(heel, 68 - lift, 6, 1, 0xbe905f);
            }

            private void Jacket(int x, int y, int coat)
            {
                Line(x, 24 + y, 0, 35 + y, 7, Ink);
                Line(x, 24 + y, 0, 34 + y, 6, coat);
                Bar(3, 26 + y, 3, 9, 0x735e49);
                Bar(-6, 36 + y, 13, 4, 0x3e3027);
                Bar(3, 36 + y, 4, 3, 0xdcb676);
                Bar(x - 5, 18 + y, 9, 2, Light);
            }

            private void Head(int x, int y)
            {
                // Soft forage cap instead of the protective helmet worn at a post.
                Bar(x - 6, 6 + y, 12, 12, Ink);
                Bar(x - 3, 10 + y, 9, 7, Skin);
                Bar(x + 5, 12 + y, 3, 3, Skin);
                Bar(x + 3, 11 + y, 2, 2, Ink);
                Bar(x - 4, 9 + y, 4, 5, 0x50342b);
                Bar(x - 3, 12 + y, 2, 3, 0xb87d5b);
                Bar(x - 7, 4 + y, 13, 6, Ink);
                Bar(x - 6, 3 + y, 10, 2, Ink);
                Bar(x - 6, 5 + y, 11, 3, 0x7d8263);
                Bar(x - 5, 4 + y, 8, 1, 0xd3c58e);
                Bar(x + 1, 8 + y, 8, 2, 0xb49b65);
                Bar(x + 3, 5 + y, 2, 2, Light);
            }

            private void Arm(int x, int y, int coat, int elbow, int elbowY, int hand, int height)
            {
                Line(x - 3, 23 + y, elbow, elbowY, 4, Ink);
                Line(elbow, elbowY, hand, height, 3, Ink);
                Line(x - 3, 23 + y, elbow, elbowY, 3, coat);
                Line(elbow, elbowY, hand, height, 2, 0x936643);
                Bar(x - 5, 22 + y, 5, 2, Light);
                Bar(x - 5, 26 + y, 5, 1, 0xffbd62);
                Bar(hand - 2, height - 2, 5, 4, Skin);
                Bar(hand, height - 2, 3, 1, Light);
            }

            private void Hands(Pose pose, int f, int x, int y, int coat)
            {
                switch (pose)
                {
                    case Pose.Eat:
                        // Reach into the bowl painted on the table, then take a bite.
                        Line(31 - 3 * f, 27 - f, 17 - f, 24 + f / 2, 2, 0x383531);
                        Line(31 - 3 * f, 27 - f, 17 - f, 24 + f / 2, 1, 0xdfe2bd);
                        Bar(29 - 3 * f, 26 - f, 5, 3, 0xeee7c2);
                        Arm(x, y, coat, 5, 37, 17 - f, 25 + f / 2);
                        return;
                    case Pose.Read:
                        // A bound manual, with a single lighter leaf turning over.
                        Bar(10, 25, 16, 11, Ink);
                        Bar(11, 26, 14, 8, 0xe1cf9f);
                        Bar(17, 26, 2, 10, 0x81624b);
                        for (int line = 27; line < 33; line += 2)
                        {
                            Bar(12, line, 4, 1, 0x977762);
                            Bar(20, line, 4, 1, 0x977762);
                        }
                        if (f >= 3) Line(18, 32, 24 - (f - 3) * 3, 22, 1, 0xffefc6);
                        Bar(9, 33, 18, 4, 0x955238);
                        Arm(x, y, coat, 1, 38, 13 + f, 35);
                        return;
                    case Pose.Wash:
                        Line(21, 24, 21, 32, 0, 0x9cdad9);
                        Bar(21, 30, 6, 3, Skin);
                        Arm(x, y, coat, 7, 33, 17 + f, 28 + f / 3);
                        Bar(19 + f, 27, 3, 2, 0xd2fff1);
                        Bar(17 + f, 31, 2, 2, 0x9ddfd9);
                        return;
                    case Pose.Dry:
                        Line(23, 18, 19 + f / 2, 24, 4, 0xc3b38e);
                        Bar(16 + f / 2, 23, 8, 8, 0xe9e5bf);
                        Bar(16 + f / 2, 28, 8, 2, 0x648c83);
                        Arm(x, y, coat, 8, 29, 19 + f / 2, 20 + f);
                        return;
                    case Pose.Fold:
                        Parcel(24 - f, 27 - f / 3);
                        Arm(x, y, coat, 7, 33, 23 - f, 27 - f / 3);
                        return;
                    case Pose.Unload:
                        if (f < 5) Parcel(13 + f, 27 + f);
                        Arm(x, y, coat, 4, 35, 14 + f, 29 + f / 2);
                        return;
                    case Pose.Carry:
                        Parcel(14, 27 + y);
                        Arm(x, y, coat, 0, 35 + y, 13, 31 + y);
                        return;
                    case Pose.Walk:
                        int swing = Math.Abs(f - 4) * 4 - 8;
                        Arm(x, y, coat, -swing / 2, 33 + y, 3 - swing, 42 + y - Math.Abs(swing) / 2);
                        return;
                    default:
                        Arm(x, y, coat, -4, 34, 3 + f / 3, 41);
                        return;
                }
            }

            private void Parcel(int x, int y)
            {
                Bar(x - 8, y - 4, 17, 9, Ink);
                Bar(x - 7, y, 15, 4, 0x7f9f95);
                Bar(x - 6, y - 3, 13, 3, 0xe4d6aa);
                Bar(x + 2, y - 3, 2, 7, 0xb57740);
            }

            private void Sleep(int f)
            {
                int rise = f / 3;
                // Head on the pillow, hand against cheek, knees under the blanket.
                Bar(17, 58, 14, 12, Ink);
                Bar(28, 60, 5, 9, 0x4d392f);
                Bar(17, 59, 10, 8, Skin);
                Bar(21, 60, 1, 4, Ink);
                Bar(18, 57, 3, 3, Light);
                Bar(12, 64, 13, 5, 0xba7957);
                Bar(18, 64, 8, 3, Light);
                Line(-29, 66, -13, 61, 4, Ink);
                Line(-12, 62, 12, 58 - rise, 6, Ink);
                Bar(-28, 62, 45, 9, Ink);
                Line(-28, 66, -14, 61, 3, 0x6a9287);
                Line(-12, 63, 12, 59 - rise, 5, 0x6a9287);
                Bar(-28, 64, 44, 6, 0x54716a);
                Line(10, 54 - rise, 15, 68, 1, 0xe8c384);
                Line(-10, 60, -15, 68, 1, 0x405551);
                Line(2, 58 - rise, -3, 69, 1, 0x405551);
                Bar(-27, 68, 42, 2, 0x334944);
            }
        }
    }
}
