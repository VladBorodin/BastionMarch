using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // The older stands have a fixed bottom landing. They share the wall
        // geometry without inventing a second carrier, command or clock.
        internal static void LandingDoors(Transform parent, float x, float y, int decks, Material steel, bool powered)
        {
            var root = LongGunEffects.Node(parent, "Freight corridor");
            root.localPosition = new Vector3(x + Pitch * .5f, y, 0);
            var atDeck = LongGunEffects.Node(root, "Car position");
            var fault = LongGunEffects.Node(atDeck, "Out of service");
            var lamps = new Lights();
            BuildCorridor(root, atDeck, fault, decks, steel, lamps);
            lamps.SetPowered(powered);
            LongGunEffects.Visible(fault, !powered);
        }

        // This wall is behind the walking line. Only its floor flanges
        // project in front. None of the panels is a simulation bulkhead.
        private static void BuildCorridor(Transform root, Transform atDeck, Transform fault,
            int decks, Material steel, Lights lamps, Transform[] leaves = null)
        {
            var wall = new Press();
            var floor = new Press();
            for (int i = 0; i < decks; i++)
            {
                float y = i * Deck;
                wall.Box(-1.48f, y, 1.48f, y + Deck, -.61f, 0x273337);
                wall.Panel(-1.43f, y + .09f, 1.43f, y + 1.91f, -.39f, 0x57625e);
                Gate(wall, y, root, i, leaves, steel);
                FireDoor(wall, y, -1);
                FireDoor(wall, y, 1);
                // The keel and roof already carry their own sliding hatches.
                if (i > 0) Girder(floor, -Pitch * .5f, Pitch * .5f, y);
                floor.Box(-1.45f, y + .091f, 1.45f, y + .128f, .911f, Rim);
                floor.Box(-1.39f, y + .128f, 1.39f, y + .157f, .859f, Steel);
            }
            wall.Mount(root, "Landing gates and fire doors", steel, lamps);
            floor.Mount(root, "Corridor floors", steel);

            var ready = new Press();
            var alarm = new Press();
            for (int side = -1; side <= 1; side += 2)
            {
                float u = side * .523f;
                ready.Box(u - .098f, 1.666f, u + .098f, 1.743f, .157f, 0x72ffd6);
                alarm.Box(u - .098f, 1.666f, u + .098f, 1.743f, .17f, 0xff5322);
            }
            ready.Mount(atDeck, "At landing", steel);
            alarm.Mount(fault, "Fault lights", steel);
        }

        private static void Gate(Press m, float y, Transform root, int deck, Transform[] leaves, Material steel)
        {
            const float half = Pitch * CargoShaftProjection.GateWidth * .5f;
            m.Panel(-half - .063f, y + .105f, half + .063f, y + 1.897f, -.193f, 0x252928);
            m.Panel(-half, y + .11f, half, y + 1.717f, -.078f, 0x948771);
            m.Box(-.641f, y + .114f, .641f, y + 1.656f, -.061f, Ink);
            for (int side = -1; side <= 1; side += 2)
            {
                float u = side * .324f;
                var moving = leaves == null ? m : new Press();
                moving.Panel(u - .306f, y + .136f, u + .306f, y + 1.631f, .025f, 0x838579, .043f, .027f);
                moving.Panel(u - .247f, y + .229f, u + .247f, y + 1.566f, .049f, 0x424a48, .047f);
                moving.Box(u - .202f, y + .322f, u + .202f, y + 1.46f, .062f, 0x626e6b);
                // Reinforced vision slot and riveted crash beam.
                moving.Panel(u - .222f, y + 1.113f, u + .222f, y + 1.413f, .085f, Ink, .041f);
                moving.Box(u - .177f, y + 1.158f, u + .177f, y + 1.362f, .1f, 0x2d4648);
                moving.Box(u - .166f, y + 1.31f, u + .166f, y + 1.355f, .112f, 0x84a4a0);
                for (int j = -1; j <= 1; j++)
                {
                    float a = u + j * .097f;
                    moving.Box(a - .014f, y + 1.139f, a + .014f, y + 1.391f, .124f, Coal);
                }
                moving.Panel(u - .297f, y + .658f, u + .297f, y + .868f, .131f, 0x252c2c, .026f);
                for (int j = -1; j <= 1; j++)
                {
                    float a = u + j * .171f;
                    moving.Bar(P(a + side * .051f, y + .687f), P(a - side * .051f, y + .839f), .09f, .142f, Ochre);
                }
                moving.Studs(P(u - .198f, y + .201f), P(u + .198f, y + .201f), 3, .096f, .029f);
                moving.Panel(u - .239f, y + .348f, u + .239f, y + .435f, .132f, Bare, .023f);
                if (leaves != null)
                {
                    int index = deck * 2 + (side < 0 ? 0 : 1);
                    var slide = LongGunEffects.Node(root, "Landing gate leaf " + index);
                    leaves[index] = slide;
                    moving.Mount(slide, "Sliding door", steel);
                }
                float lamp = side * .523f;
                m.Panel(lamp - .142f, y + 1.636f, lamp + .142f, y + 1.765f, .076f, Bare);
                m.Box(lamp - .111f, y + 1.656f, lamp + .111f, y + 1.749f, .093f, Ink);
            }
            m.Panel(-.342f, y + 1.693f, .342f, y + 1.874f, .042f, Steel, .044f);
            m.Lamp(-.288f, y + 1.746f, .288f, y + 1.831f, .06f, Amber);
        }

        private static void FireDoor(Press m, float y, int side)
        {
            const float half = Pitch * CargoShaftProjection.FireWidth * .5f;
            float c = side * Pitch * CargoShaftProjection.FireAxis;
            m.Panel(c - half, y + .132f, c + half, y + 1.603f, -.121f, Ink, .076f);
            m.Panel(c - .237f, y + .157f, c + .237f, y + 1.56f, -.028f, 0x9b5232, .052f);
            m.Panel(c - .172f, y + .235f, c + .172f, y + 1.468f, .023f, 0x703f2e, .046f);
            m.Disk(c, y + 1.212f, .153f, .063f, Bare, 12, .02f, .04f);
            m.Disk(c, y + 1.212f, .109f, .078f, Ink);
            m.Box(c - .077f, y + 1.23f, c + .077f, y + 1.263f, .087f, 0xb0976d);
            for (int j = 0; j < 3; j++)
            {
                float h = y + .313f + j * .089f;
                m.Box(c - .132f, h, c + .132f, h + .048f, .054f, Ink);
                m.Box(c - .134f, h + .039f, c + .134f, h + .065f, .06f, Rust);
            }
            float latch = c - side * .159f;
            m.Disk(latch, y + .795f, .069f, .092f, Coal);
            m.Bar(P(latch, y + .795f), P(c + side * .067f, y + .795f), .043f, .116f, Chalk);
        }
    }
}
