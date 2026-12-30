using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Crew;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    // One representative per deployed brigade, at the same scale on every deck.
    internal sealed class ShowcaseCrew : IDisposable
    {
        private readonly Dictionary<BrigadeType,Sprite> _sprites = new();

        private readonly Sprite[] _preview = new Sprite[16];
        private Sprite _cover;

        internal Sprite Cover()
        {
            if (_cover) return _cover;
            var figure = new Figure();
            figure.Shelter();
            return _cover = figure.Create("Watch in cover");
        }

        internal Sprite Get(BrigadeType role)
        {
            if (_sprites.TryGetValue(role,out var found)) return found;
            var figure = new Figure();
            figure.Standing(role);
            var sprite = figure.Create("Showcase " + role);
            _sprites.Add(role,sprite);
            return sprite;
        }

        // This is a route marker. It has no crew identity or effect on the simulation.
        // Four poses span one running step of 0.37 units or one rung of 0.157 units.
        internal Sprite Preview(bool climbing, int frame)
        {
            frame &= 7;
            int index = climbing ? frame + 8 : frame;
            if (_preview[index] != null)
                return _preview[index];

            var figure = new Figure();
            if (climbing)
                figure.Ladder(frame);
            else
                figure.Run(frame);
            figure.Highlight();
            return _preview[index] = figure.Create((climbing ? "Route ladder " : "Route run ") + frame);
        }

        private sealed class Figure
        {
            private const int Width = 40, Height = 72;
            private const int Ink = 0x151b1c;
            private readonly Color32[] _pixels = new Color32[Width * Height];

            private void Bar(int x,int y,int width,int height,int color)
            {
                var shade = ShowcaseBatch.Paint(color);
                for (int j=y;j<y+height;j++)
                    for(int i=x;i<x+width;i++)
                        _pixels[(Height-1-j)*Width+i]=shade;
            }

            private void Stroke(int x,int y,int u,int v,int r,int color)
            {
                int n=Math.Max(1,Math.Max(Math.Abs(x-u),Math.Abs(y-v)));
                for (int j=0;j<=n;j++)
                    Bar(x+(u-x)*j/n-r,y+(v-y)*j/n-r,r*2+1,r*2+1,color);
            }

            internal void Shelter()
            {
                // One shin on the deck. Heel, forward knee and pack support
                // a lowered torso, with a forearm guarding the face.
                Stroke(18,54,23,65,4,Ink);
                Stroke(23,65,8,66,3,Ink);
                Stroke(19,54,29,53,4,Ink);
                Stroke(29,53,30,65,4,Ink);
                Stroke(19,54,24,64,2,0x64594b);
                Stroke(24,64,9,65,1,0x64594b);
                Stroke(18,54,29,52,2,0x8e855d);
                Stroke(29,52,30,65,2,0x655b46);
                Bar(27,65,10,5,Ink);
                Stroke(16,54,21,39,7,Ink);
                Stroke(16,53,21,38,5,0x87845b);
                Bar(6,34,8,18,Ink);
                Bar(7,36,5,13,0x8b693e);
                Bar(7,37,5,2,0xe6b574);
                Bar(20,27,13,13,Ink);
                Bar(27,32,5,5,0xd19361);
                Bar(18,25,15,7,Ink);
                Bar(20,26,12,4,0xd68038);
                Bar(18,30,17,2,0xffcb71);
                Stroke(18,41,28,47,3,Ink);
                Stroke(28,47,25,33,3,Ink);
                Stroke(18,41,28,47,2,0xb29059);
                Stroke(28,47,25,33,2,0x93916b);
                Bar(22,33,6,5,0x484742);
            }

            internal void Standing(BrigadeType role)
            {
                int coat = role switch
                {
                    BrigadeType.Engineer => 0xc4763f,
                    BrigadeType.Mechanic => 0x739391,
                    BrigadeType.Logistics => 0x968363,
                    _ => 0x7d865b
                };
                // Boots, trouser folds and knee guards.
                Stroke(17,38,12,64,4,Ink);
                Stroke(24,38,28,64,4,Ink);
                Stroke(17,40,13,59,2,0x444c43);
                Stroke(24,40,28,59,2,0x68705b);
                Bar(9,65,11,5,Ink);
                Bar(24,65,12,5,Ink);
                Bar(10,65,8,1,0x776551);
                Bar(25,65,8,1,0x9d8a64);
                Bar(12,48,5,4,0x8a744e);
                Bar(26,48,5,4,0xc0a471);
                // Jacket, tool belt and a pack with straps.
                Bar(12,17,16,24,Ink);
                Bar(14,18,12,18,coat);
                Bar(15,29,6,6,0x58604d);
                Bar(8,21,6,14,Ink);
                Bar(8,22,4,11,0x67513a);
                Bar(8,22,5,2,0xa88e61);
                Bar(12,36,16,4,0x392d24);
                Bar(22,36,4,3,0xd7b378);
                Stroke(16,21,20,35,3,Ink);
                Stroke(16,21,19,32,2,coat);
                Stroke(19,31,26,34,2,0x515547);
                Bar(24,32,5,4,0xcd9b6c);
                Bar(13,21,5,2,0xe6c188);
                Bar(13,25,6,2,0xd9af63);
                Bar(24,20,2,8,0xdab674);
                // Profile, brow guard, ear defenders, chin strap.
                Bar(16,7,12,11,Ink);
                Bar(22,10,6,6,0xe6ad7a);
                Bar(23,10,6,2,0x2b3b3e);
                Bar(25,10,3,1,0xc0ecdf);
                Bar(14,4,14,6,Ink);
                Bar(16,2,10,3,Ink);
                Bar(15,5,12,4,0xc78b42);
                Bar(17,3,8,2,0xf2c276);
                Bar(14,8,17,2,0xffcf77);
                Bar(16,9,5,6,0x363c37);
                Bar(17,10,3,3,0x969773);
            }

            // In screen pixels from the top left. The planted boot moves back
            // by 7–8 pixels per frame as the runner moves forward in the world.
            private static readonly (int heelX, int heelY, int kneeX, int kneeY)[] Boots =
            {
                (28, 63, 26, 52), (21, 63, 24, 53), (13, 63, 19, 53), (6, 60, 14, 50),
                (7, 54, 17, 50), (12, 49, 23, 49), (19, 53, 28, 46), (25, 58, 29, 47)
            };

            private static readonly (int elbowX, int elbowY, int handX, int handY)[] Sleeves =
            {
                (12, 30, 18, 38), (14, 31, 23, 38), (19, 33, 28, 35), (24, 33, 32, 29),
                (27, 30, 32, 24), (25, 31, 33, 27), (20, 33, 29, 34), (14, 31, 22, 38)
            };

            private void RunningLeg(int index, int hipY, bool near)
            {
                var p = Boots[index];
                int cloth = near ? 0x806344 : 0x4e493e;
                Stroke(18, hipY, p.kneeX, p.kneeY, 4, Ink);
                Stroke(p.kneeX, p.kneeY, p.heelX, p.heelY, 3, Ink);
                Stroke(18, hipY, p.kneeX, p.kneeY, 2, cloth);
                Stroke(p.kneeX, p.kneeY, p.heelX, p.heelY, 2, cloth);
                Bar(p.kneeX - 1, p.kneeY - 2, 5, 4, near ? 0xf3bd59 : 0xa57e4a);
                int lift = index is 3 or 4 or 5 ? 4 : 1;
                Stroke(p.heelX, p.heelY, p.heelX + 6, p.heelY + lift, 2, Ink);
                Bar(p.heelX, p.heelY - 1, 4, 2, 0x9f754d);
            }

            private void RunningArm(int index, int bob, bool near)
            {
                var p = Sleeves[index];
                int sleeve = near ? 0xe7a23c : 0x976138;
                Stroke(21, 23 + bob, p.elbowX, p.elbowY + bob, 3, Ink);
                Stroke(p.elbowX, p.elbowY + bob, p.handX, p.handY + bob, 3, Ink);
                Stroke(21, 23 + bob, p.elbowX, p.elbowY + bob, 2, sleeve);
                Stroke(p.elbowX, p.elbowY + bob, p.handX, p.handY + bob, 1, 0xa16b3c);
                Bar(p.handX - 2, p.handY + bob - 2, 5, 4, 0xf0be80);
            }

            internal void Run(int frame)
            {
                int opposite = (frame + 4) & 7;
                int bob = (frame & 3) switch { 1 => 3, 2 => 2, 3 => 0, _ => 1 };
                RunningLeg(opposite, 39 + bob, false);
                RunningArm(opposite, bob, false);
                RunningLeg(frame, 39 + bob, true);

                // Forward-leaning jacket, pack, visor and ear defenders.
                Stroke(21, 24 + bob, 18, 36 + bob, 7, Ink);
                Stroke(21, 23 + bob, 18, 34 + bob, 5, 0xb5752c);
                Bar(9, 20 + bob, 7, 14, Ink);
                Bar(10, 21 + bob, 4, 11, 0x8c6538);
                Bar(10, 23 + bob, 4, 2, 0xffdc83);
                Bar(12, 36 + bob, 14, 4, Ink);
                Bar(21, 36 + bob, 4, 3, 0xffdf8d);
                Bar(17, 9 + bob, 13, 11, Ink);
                Bar(24, 12 + bob, 6, 6, 0xeeb47b);
                Bar(24, 12 + bob, 7, 2, Ink);
                Bar(27, 12 + bob, 3, 1, 0xb9e8dc);
                Bar(17, 5 + bob, 13, 6, Ink);
                Bar(19, 4 + bob, 9, 2, Ink);
                Bar(18, 6 + bob, 11, 4, 0xf2ab3e);
                Bar(20, 5 + bob, 7, 2, 0xffedb5);
                Bar(16, 10 + bob, 16, 2, 0xffd765);
                Bar(18, 12 + bob, 5, 5, 0x353c3b);
                Bar(19, 13 + bob, 3, 3, 0x9e9770);
                RunningArm(frame, bob, true);
                Bar(19, 22 + bob, 5, 2, 0xffedb5);
            }

            internal void Ladder(int frame)
            {
                // A supporting hand and opposite boot stay on their rungs for
                // four poses while the other pair reaches down to a new rung.
                int sway = frame switch { 0 or 4 => 0, < 4 => -1, _ => 1 };
                for (int side = -1; side <= 1; side += 2)
                {
                    int phase = side == -1 ? frame : (frame + 4) & 7;
                    int step = Math.Abs(phase - 4);
                    int footY = 51 + (step * 25 + 4) / 8;
                    int handY = 6 + ((4 - step) * 25 + 4) / 8;
                    int footX = 20 + side * 6;
                    int handX = 20 + side * 12;
                    int kneeX = 20 + side * (13 - step);
                    int kneeY = 43 + 2 * step;
                    int elbowX = 20 + side * 13;
                    int elbowY = 16 + (4 - step) * 2;
                    Stroke(20 + side * 4 + sway, 38, kneeX, kneeY, 3, Ink);
                    Stroke(kneeX, kneeY, footX, footY, 3, Ink);
                    Stroke(20 + side * 4 + sway, 38, kneeX, kneeY, 2, 0x806344);
                    Stroke(kneeX, kneeY, footX, footY, 2, 0x67543e);
                    Bar(kneeX - 2, kneeY - 1, 5, 4, 0xde9948);
                    Bar(footX - 4, footY - 1, 9, 5, Ink);
                    Bar(footX - 3, footY + 1, 7, 2, 0xa18056);
                    Stroke(20 + side * 6 + sway, 23, elbowX, elbowY, 3, Ink);
                    Stroke(elbowX, elbowY, handX, handY, 3, Ink);
                    Stroke(20 + side * 6 + sway, 23, elbowX, elbowY, 2, 0xe3a040);
                    Stroke(elbowX, elbowY, handX, handY, 1, 0xa17045);
                    Bar(handX - 2, handY - 2, 5, 4, 0xffc583);
                }
                Bar(13 + sway, 5, 14, 13, Ink);
                Bar(15 + sway, 4, 10, 4, 0xffde87);
                Bar(13 + sway, 7, 14, 6, 0xd69537);
                Bar(11 + sway, 12, 18, 2, 0xffdc86);
                Bar(11 + sway, 17, 18, 25, Ink);
                Bar(12 + sway, 19, 16, 18, 0xe9a33b);
                Bar(13 + sway, 21, 14, 15, Ink);
                Bar(14 + sway, 22, 12, 12, 0x735637);
                Bar(14 + sway, 24, 12, 2, 0xffde87);
                Bar(18 + sway, 22, 4, 12, 0xa17a47);
                Bar(15 + sway, 38, 10, 2, 0xddad57);
            }

            internal void Highlight()
            {
                // A bright inner outline reads on dark walls. Its black edge
                // separates the marker from the lamps and brass shell casings.
                var original = (Color32[])_pixels.Clone();
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    if (original[i].a > 0) continue;
                    int nearest = 10;
                    for (int dy = Math.Max(0, y - 3); dy <= Math.Min(Height - 1, y + 3); dy++)
                    for (int dx = Math.Max(0, x - 3); dx <= Math.Min(Width - 1, x + 3); dx++)
                        if (original[dy * Width + dx].a > 0)
                            nearest = Math.Min(nearest, (dx - x) * (dx - x) + (dy - y) * (dy - y));
                    if (nearest <= 9)
                        _pixels[i] = ShowcaseBatch.Paint(nearest <= 4 ? 0xffdf75 : 0x101617);
                }
            }

            internal Sprite Create(string name)
            {
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, true)
                {
                    name = name, filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
                };
                texture.SetPixels32(_pixels);
                texture.Apply(true, true);
                var sprite = Sprite.Create(texture, new Rect(0, 0, Width, Height),
                    new Vector2(.5f, .5f), 80, 0, SpriteMeshType.FullRect);
                sprite.name = name;
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }
        }

        public void Dispose()
        {
            Release(_cover);
            _cover = null;
            foreach (var sprite in _sprites.Values)
                Release(sprite);
            _sprites.Clear();
            for (int i = 0; i < _preview.Length; i++)
            {
                Release(_preview[i]);
                _preview[i] = null;
            }
        }

        private static void Release(Sprite sprite)
        {
            if (sprite == null) return;
            var texture = sprite.texture;
            if (Application.isPlaying)
            {
                Object.Destroy(sprite);
                Object.Destroy(texture);
            }
            else
            {
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
