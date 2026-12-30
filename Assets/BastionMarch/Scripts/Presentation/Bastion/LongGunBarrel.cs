using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class LongCarriage
        {
            // Elevating cradle. The rack, guides and recuperator housing stay
            // on the trunnions while the tube and breech travel inside.
            private static Press Saddle()
            {
                var m = new Press();
                m.Panel(-.479f, -.746f, 3.393f, -.286f, 1.94f, MarchPine, .099f, .046f, .728f);
                m.Box(.488f, -.531f, 3.228f, -.433f, 2.013f, Ink);
                m.Box(.483f, -.458f, 3.216f, -.416f, 2.061f, Rim);
                m.Studs(P(.776f, -.643f), P(2.42f, -.643f), 8, 2.082f, .052f);
                m.Disk(2.946f, -.683f, .242f, 2.223f, Bare, 20, .04f, .357f);
                m.Disk(2.946f, -.683f, .178f, 2.251f, Coal, 16);
                m.Stud(2.946f, -.683f, 2.273f, .098f);

                m.Tube(-.253f, 2.582f, .59f, 1.49f, .225f, Steel);
                m.Tube(.384f, .583f, .59f, 1.49f, .246f, Bare);
                m.Tube(2.297f, 2.557f, .59f, 1.49f, .26f, CastBronze);
                m.Box(.699f, .657f, 2.164f, .704f, 1.757f, Rim);
                m.Pipe(1.784f, Bare, .043f, P(-.113f, .376f), P(-.113f, .883f),
                    P(1.883f, .883f), P(2.018f, .778f));
                m.Panel(.873f, -.547f, 1.272f, .814f, 1.833f, MarchPine, .074f);
                m.Stud(1.078f, .662f, 1.868f, .072f);
                m.Stud(1.078f, -.275f, 1.868f, .072f);
                m.Panel(1.352f, -.244f, 2.683f, .298f, 1.821f, Coal, .081f);
                Chevrons(m, 1.494f, -.124f, 5, .316f, 1.85f);

                // 50 teeth for a full turn of the sector. Only the working
                // arc is present. It drives a fixed ten-tooth pinion.
                for (int i = 0; i < 13; i++)
                {
                    float a = (-177.6f + i * 7.2f) * Mathf.Deg2Rad;
                    var r = Polar(a);
                    var next = Polar(a + 7.2f * Mathf.Deg2Rad);
                    m.Plate(1.721f, Bare, .244f, .012f,
                        r * 1.193f, r * 1.447f, next * 1.447f, next * 1.193f);
                    m.Bar(r * 1.422f, r * 1.527f, .089f, 1.757f, Steel, .013f);
                    m.Disk(r.x * 1.31f, r.y * 1.31f, .04f, 1.748f, Ink, 8);
                    if (i % 3 == 0) m.Bar(r * .34f, r * 1.251f, .167f, 1.628f, Steel, .027f);
                }
                return m;
            }

            private static Press Barrel()
            {
                var m = new Press();
                // Interrupted breech, sliding wedge and protected opening lever.
                m.Tube(-1.179f, 4.738f, 0, 1.078f, .509f, Coal);
                m.Plate(2.571f, MarchPine, .795f, .068f,
                    P(-1.49f, -.377f), P(-1.49f, .376f), P(-1.202f, .603f),
                    P(-.192f, .603f), P(.162f, .273f), P(.162f, -.491f), P(-1.17f, -.573f));
                m.Panel(-1.423f, -.377f, -.319f, .402f, 2.592f, Steel, .119f);
                m.Panel(-1.274f, -.239f, -.523f, .258f, 2.612f, Shade, .102f);
                m.Box(-1.123f, -.175f, -.717f, .157f, 2.639f, Ink);
                m.Box(-1.088f, -.124f, -.757f, -.034f, 2.647f, CastBronze);
                m.Stud(-1.326f, .216f, 2.61f, .047f);
                m.Stud(-1.326f, -.226f, 2.61f, .047f);
                m.Bar(P(-.598f, .155f), P(-1.171f, .491f), .082f, 2.661f, Bare, .013f);
                m.Disk(-.599f, .145f, .094f, 2.676f, Rust, 12);
                m.Panel(-1.39f, .393f, -.959f, .561f, 2.674f, CastBronze, .063f);
                m.Tube(2.754f, 4.571f, 0, 1.08f, .541f, MarchKhaki);
                for (int i = 0; i < 5; i++)
                {
                    float x = 2.87f + i * .218f;
                    m.Tube(x, x + .109f, 0, 1.08f, .565f, i == 4 ? CastBronze : Steel);
                }

                // Chrome piston and cross-head tied to the moving tube.
                m.Tube(1.831f, 4.416f, .587f, 1.446f, .116f, Bare);
                m.Box(1.887f, .599f, 4.393f, .637f, 1.578f, Chalk);
                m.Panel(4.041f, -.429f, 4.491f, .763f, 1.691f, Olive, .123f);
                m.Disk(4.273f, .528f, .134f, 1.724f, Shade, 10);
                m.Stud(4.273f, .528f, 1.737f, .066f);
                m.Stud(4.241f, -.229f, 1.751f, .057f);

                m.Tube(4.47f, 8.964f, 0, 1.08f, .32f, Steel);
                m.Tube(4.47f, 5.63f, 0, 1.08f, .414f, MarchPine);
                m.Tube(5.43f, 5.737f, 0, 1.08f, .432f, Bare);
                m.Tube(5.531f, 5.61f, 0, 1.08f, .442f, Shade);
                m.Box(5.826f, .151f, 8.734f, .193f, 1.405f, Rim);
                m.Box(5.783f, -.221f, 8.837f, -.176f, 1.405f, Shade);
                m.Tube(7.167f, 7.724f, 0, 1.08f, .377f, Moss);
                m.Tube(7.256f, 7.456f, 0, 1.08f, .39f, Chalk);
                m.Tube(7.559f, 7.644f, 0, 1.08f, .39f, Ochre);

                // Four ports in the muzzle brake. The outer lip terminates
                // precisely at the launch point used by the range.
                m.Tube(8.63f, 8.979f, 0, 1.08f, .398f, CastBronze);
                m.Tube(8.865f, LongGun.Length, 0, 1.08f, .486f, Steel);
                m.Tube(9.033f, 9.131f, 0, 1.08f, .517f, Bare);
                m.Tube(10.24f, 10.403f, 0, 1.08f, .511f, Bare);
                m.Tube(10.415f, LongGun.Length, 0, 1.08f, .49f, Shade);
                for (int i = 0; i < 4; i++)
                {
                    float x = 9.171f + i * .278f;
                    m.Plate(1.572f, Ink, .194f, .026f, P(x, -.307f), P(x + .08f, .351f),
                        P(x + .251f, .351f), P(x + .17f, -.307f));
                    m.Bar(P(x + .166f, -.282f), P(x + .234f, .283f), .023f, 1.615f, Bare);
                }
                m.Box(10.431f, -.172f, LongGun.Length, .172f, 1.609f, Ink);
                return m;
            }
        }
    }
}
