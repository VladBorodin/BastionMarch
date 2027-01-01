using System.Linq;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using Random = System.Random;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class FirstMarchLandscape
    {
        private readonly Material _sky, _road;
        private readonly Transform _far, _middle;
        private Transform _secondSurvey;
        private Vector4 _shadows;
        private float _clearance;

        internal FirstMarchLandscape(Transform parent, FirstMarchRoad road, Material sky, Material bed, Material flat)
        {
            _sky = sky;
            _road = bed;
            _far = ShowcaseLandscape.Build(parent, sky, flat, true);
            _middle = District(parent, flat);
            BuildRoad(parent, road, bed);
            if (road.Route == ConvoyRoute.Rift) Cutting(parent, road, flat);
            Roadside(parent, road, flat);
        }

        internal void Refit(FirstMarchBattery battery)
        {
            var drives = battery.Drives;
            float Shadow(int x) => drives.Any(m => m.Position.X == x) ? 1f : 0f;
            _clearance = (float)ConvoyMobility.Clearance(battery.Chassis);
            _shadows = new Vector4(0, Shadow(2), Shadow(8), Shadow(11) + Shadow(12));
        }

        internal void Move(float x, float deck)
        {
            float rise = deck - _clearance;
            _far.position = new Vector3(x * .951f, 1.24f + rise * .81f);
            _middle.position = new Vector3(x * .668f, rise * .72f);
            _sky.SetVector("_Observer", new Vector4(x * .99f, rise * .9f + 2.4f, 0, 0));
            _shadows.x = x;
            _road.SetVector("_Vehicle", _shadows);
        }

        // The operation reuses the same 576 m of surveyed ground. Project
        // distant landmarks from the continuous route coordinate, so that
        // rebasing the road never teleports the skyline. The apparent angle
        // to the works is bounded by the painted width of the backdrop.
        internal void OperationView(float anchor, float distance, float rise, bool march)
        {
            float works = 132 * Mathf.Atan(distance / (march ? 400 : 2200));
            float horizon = march ? .148f * works : 13 + .367f * works;
            float sky = .03f * works + (march ? 0 : 1.3f);
            _middle.position = new Vector3(anchor - works, rise * .72f);
            _far.position = new Vector3(anchor - horizon, 1.24f + rise * .81f);
            _sky.SetVector("_Observer", new Vector4(anchor - sky, rise * .9f + 2.4f, 0, 0));
        }

        // The operation has two copies of the survey. At low magnification
        // with the camera panned astern, the near boundary can be visible.
        // Rebase the unused copy, including its signs and foreground rocks.
        internal void Cover(Camera camera)
        {
            if (!_secondSurvey) return;
            float radius = camera.orthographicSize * camera.aspect;
            float centre = camera.transform.position.x;
            float next = centre - radius < -96 && centre + radius <= 480 ? -576 : 576;
            if (_secondSurvey.localPosition.x != next) _secondSurvey.localPosition = Vector3.right * next;
        }

        private static void BuildRoad(Transform parent, FirstMarchRoad road, Material material)
        {
            const int count = (FirstMarchRoad.End + 192) * FirstMarchRoad.SamplesPerUnit;
            var vertices = new Vector3[2 * (count + 1)];
            var uv = new Vector2[vertices.Length];
            var indices = new int[count * 6];
            for (int i = 0; i <= count; i++)
            {
                float x = i / (float)FirstMarchRoad.SamplesPerUnit - 96;
                float y = (float)road.Ground((decimal)x);
                int a = 2 * i;
                vertices[a] = new Vector3(x, y - 100, 8);
                vertices[a + 1] = new Vector3(x, y + 2.05f, 8);
                uv[a] = new Vector2(x, -100);
                uv[a + 1] = new Vector2(x, 2.05f);
                if (i == count) break;
                indices[i*6] = a; indices[i*6 + 1] = a+1; indices[i*6 + 2] = a+2;
                indices[i*6 + 3] = a+2; indices[i*6 + 4] = a+1; indices[i*6 + 5] = a+3;
            }
            var go = new GameObject("Survey", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = new Mesh
            {
                name = "Showcase service road", vertices = vertices, uv = uv, triangles = indices
            };
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // Defunct ore conveyors and headframes on the far side of the cutting.
        private static Transform District(Transform parent, Material material)
        {
            var b = new ShowcaseBatch();
            var rng = new Random(722);
            const int dusk = 0x9b8b6e, rust = 0xab8961, iron = 0x8c8167;
            b.Rect(-96,-20,420,21,23,0xaa9575);
            for (int i = -2; i < 13; i++)
            {
                float x = i*22 + rng.Next(4,10), y = rng.Next(6,12);
                float left = x-10, right = x+10;
                b.Rect(left, -5, 11, 8, 22, dusk);
                b.Rect(left+.2f, 3, 5, .45f, 21, dusk);
                for (int k = 0; k < 18; k++)
                    b.Rect(left+.23f+.58f*k, 2.1f, .4f, .56f, 21, k%5==1 ? 0xcaa971 : 0x767361);
                for (int k = 0; k < 5; k++)
                {
                    float u = left+k*2;
                    b.Line(u, .3f, u, 3+(y-3)*k*.2f, .16f, 19, iron);
                    b.Line(u, 1, u+2, 3+(y-3)*k*.2f, .06f, 18, iron);
                }
                b.Line(left,3,x,y,.39f,18,iron);
                b.Line(left,3.54f,x,y+.54f,.055f,18,dusk);
                for (int j = 0; j < 20; j++)
                {
                    float a = left + .5f*j, h = 3 + (y-3)*j*.05f;
                    b.Line(a,h,a,h+.54f,.035f,18,dusk);
                }
                b.Line(x-2,-1,x,y,.44f,19,iron);
                b.Line(x+2,-1,x,y,.44f,19,iron);
                b.Rect(x-1.6f,y-.54f,3,1,18,rust);
                b.Rect(x-1.8f,y+.46f,3.4f,.12f,17,iron);
                for (int j = 0; j < 3; j++)
                {
                    float a = x+3+j*2.7f, h = rng.Next(4,9);
                    b.Rect(a,-4,2.52f,h+4,20,dusk);
                    b.Triangle(a,h,a+1.26f,h+.7f,a+2.52f,h,20,iron);
                    b.Rect(a,h-.56f,2.52f,.18f,19,rust);
                    b.Line(a+.28f,h,a+.28f,0,.088f,19,iron);
                }
                b.Line(x,y-.8f,right,2,.22f,17,iron);
                if (i%2==0) continue;
                b.Line(x+.86f,y,x+2,y+2,.16f,17,iron);
                b.Line(x+2,y+2,x+10,y+.6f,.055f,16,dusk);
                b.Line(x-2,y,x+10,y+.6f,.24f,16,iron);
                b.Line(x+9,y+.54f,x+9,y-1.83f,.055f,16,iron);
                b.Rect(x+8.8f,y-2.1f,.4f,.32f,16,rust);
            }
            return b.Finish(parent, "The old conveyors", material).transform;
        }

        private static void Roadside(Transform parent, FirstMarchRoad road, Material flat)
        {
            var b = new ShowcaseBatch();
            var random = new Random(8176);
            float Height(float x) => (float)road.Ground((decimal)x);
            const int dark = 0x49493e, ochre = 0xe9a343;
            for (int i = -6; i <= 31; i++)
            {
                float x = i*16, y = Height(x);
                b.Plate(x-.1f,y+.92f,.2f,2.42f,5,dark);
                b.Plate(x-.39f,y+2.49f,.78f,.98f,4.89f,0x353b38);
                for (int k = 0; k < 2; k++)
                {
                    b.Line(x-.27f,y+2.64f+.37f*k,x,y+2.83f+.37f*k,.106f,4.8f,ochre);
                    b.Line(x,y+2.83f+.37f*k,x+.27f,y+2.64f+.37f*k,.106f,4.8f,ochre);
                }
                b.Rect(x-.16f,y+3.47f,.32f,.11f,4.79f,i%4==0 ? 0xff7c36 : 0xffde9c);
                b.Plate(x-.37f,y+1.02f,.74f,.42f,4.78f,0x766e5a);
                for (int j = 0; j < 22; j++)
                {
                    float u = x+j*.74f, h = Height(u)+1.55f;
                    b.Disc(u,h,.04f*random.Next(3,14),.036f*random.Next(1,6),6,0x84775f,6);
                }
            }
            // Near shoulder. Interrupted cable trays, clipped joints and gravel
            // keep the parallax readable even at low speed.
            for (int i = -20; i < 100; i++)
            {
                float x = 5*i, y = Height(x)-4.65f;
                if (i%7 == 0) continue;
                if (road.Route == ConvoyRoute.Rift && x + 5 > (float)ConvoyMobility.GapStart &&
                    x < (float)(ConvoyMobility.GapStart + ConvoyMobility.GapWidth)) continue;
                float y2 = Height(x+5)-4.65f;
                b.Line(x,y,x+4.96f,y2,.41f,-6,0x343632);
                b.Line(x,y+.12f,x+4.96f,y2+.12f,.09f,-6.1f,0x877254);
                b.Plate(x-.15f,y-.34f,.3f,.62f,-6.2f,dark);
                b.Disc(x,y+.09f,.055f,.055f,-6.3f,ochre);
            }
            for (int j = 0; j < 3900; j++)
            {
                float x = random.Next(-900,4750)*.1f;
                float y = Height(x)-random.Next(13,88)*.1f;
                float width = .035f*random.Next(3,16);
                b.Triangle(x,y,x+width*.73f,y+width*.29f,x+width,y,-5,j%3==0 ? 0x776553 : 0x4d483e);
            }
            b.Finish(parent,"Haul route",flat);
        }
    }
}
