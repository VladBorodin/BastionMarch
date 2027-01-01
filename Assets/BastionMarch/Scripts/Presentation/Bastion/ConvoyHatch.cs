using System;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // One manually operated lower exit. The controller owns the parking
    // interlock and the travel fraction. Re-sampling never advances the lift.
    internal sealed class ConvoyHatch
    {
        internal const float StandAxis = 22.5f; // cell 7 on the original stand
        internal const float FlatDeckHeight = .418f;
        private readonly float Axis;
        internal Transform Root { get; }
        private const float Hinge = -.816f, Run = 1.114f, Shoe = .092f;
        private const float Jack = .637f;
        private const int Stages = 3;
        private readonly Transform[] _links = new Transform[Stages * 2];
        private readonly Transform _left, _right, _deck, _bridge, _foot, _heel, _jack, _cable, _pulley;
        private readonly Transform _upper, _lower, _innerPost, _outerPost, _rail;
        private readonly GameObject _clear;
        private readonly ShowcaseExterior.Lights _lights = new();

        internal static float Advance(float extension, bool requested, float dt) =>
            Mathf.MoveTowards(extension, requested ? 1 : 0, dt / 1.44f);

        // The pad, bridge and outermost toe share a single clearance survey.
        internal static float Opening(float axis, Func<float, float> localHeight)
        {
            float free = float.MaxValue;
            const float stride = 1f / FirstMarchRoad.SamplesPerUnit;
            for (float x = axis - 2.25f; x <= axis + 1.5f; x += stride)
                free = Mathf.Min(free, -localHeight(x));
            return free;
        }

        internal static float LimitStroke(float stroke, float opening) =>
            Mathf.Max(0, Mathf.Min(stroke, opening - (float)MarchSuspension.HatchClearance - .02f));

        internal ConvoyHatch(Transform body, Material steel, Material flat, float axis = StandAxis)
        {
            Axis = axis;
            var root = Root = LongGunEffects.Node(body, "Convoy hatch");
            root.localPosition = new Vector3(Axis, 0, 0);
            var art = new ShowcaseExterior.HatchCastings(root, steel, flat, _lights);
            _left = art.Shutter(-1);
            _right = art.Shutter(1);
            _clear = art.ClearSignal();
            for (int i = 0; i < _links.Length; i++)
                _links[i] = art.Link(i);
            _deck = art.Landing();
            _cable = art.Hoist();
            _pulley = art.Pulley();
            _jack = art.Screw();
            _heel = art.Pad("Hatch heel");
            _bridge = art.Bridge();
            _upper = art.Step("Hatch upper step");
            _lower = art.Step("Hatch lower step");
            _foot = art.Pad("Hatch foot");
            _innerPost = art.Post();
            _outerPost = art.Post();
            _rail = art.Handrail();
            Sample(0, null, true);
        }

        internal void Sample(float opened, Func<float, float> groundLocalY, bool powered)
        {
            float gate = Ease(opened, 0, .21f);
            _left.localPosition = new Vector3(-.642f * gate, 0, 0);
            _right.localPosition = new Vector3(.642f * gate, 0, 0);
            _lights.SetPowered(powered);
            bool ready = powered && opened >= 1;
            if (_clear.activeSelf != ready) _clear.SetActive(ready);

            // The bridge first slides level out of its cassette. Its outer
            // bearing follows a circular arc until the swivelling shoe lands.
            float lower = Ease(opened, .15f, .71f);
            float slide = Ease(opened, .58f, .81f);
            float swing = Ease(opened, .81f, .97f);
            float raise = Ease(opened, .81f, 1);
            float floor = -.121f, heel = 0, heelAngle = 0, toeAngle = 0, angle = 0;
            if (lower > 0)
            {
                heel = Bearing(groundLocalY, Jack, out heelAngle);
                // Leave room for the floor's underside over a local crest.
                float crest = heel;
                for (int i = 0; i <= 12; i++)
                    crest = Mathf.Max(crest, groundLocalY(Axis - 1.98f + .24f * i));
                float park = Mathf.Max(crest + .247f, groundLocalY(Axis + Hinge - Run) + FlatDeckHeight);
                floor = Mathf.Lerp(floor, park, lower);
                if (swing > 0)
                {
                    float a = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        float x = Hinge - Run * Mathf.Cos(a);
                        float y = Bearing(groundLocalY, x, out toeAngle);
                        a = Mathf.Asin(Mathf.Clamp((floor - y - 2 * Shoe) / Run, 0, .8f));
                    }
                    angle = swing * a;
                }
            }

            _deck.localPosition = new Vector3(0, floor, 0);
            Scissors(floor - .077f);
            // A reeved cable on the forward jamb keeps the exit side open.
            float travel = -.121f - floor;
            _cable.localPosition = new Vector3(.868f, floor - .092f, 0);
            _cable.localScale = new Vector3(1, travel + .047f, 1);
            _pulley.localPosition = new Vector3(.868f, floor - .092f, 0);
            _pulley.localRotation = Turn(travel / .088f);
            float pad = Mathf.Lerp(floor - .192f, heel, Ease(opened, .71f, .89f));
            _heel.localPosition = new Vector3(Jack, pad, 0);
            _heel.localRotation = Turn(heelAngle);
            _jack.localPosition = new Vector3(Jack, pad + Shoe, 0);
            _jack.localScale = new Vector3(1, floor - pad - Shoe, 1);

            var start = new Vector2(Mathf.Lerp(.33f, Hinge, slide), floor - Shoe);
            var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var end = start - Run * along;
            _bridge.localPosition = start;
            _bridge.localRotation = Turn(angle);
            _foot.localPosition = end - Vector2.up * Shoe;
            _foot.localRotation = Turn(toeAngle * swing);
            // Parallel tie bars keep the tread faces level as the bridge turns.
            _upper.localPosition = start - .344f * along;
            _lower.localPosition = start - .745f * along;
            // Both uprights fold to the right, underneath the lip of the tray.
            float hand = raise * Mathf.PI * .5f;
            _innerPost.localPosition = start;
            _outerPost.localPosition = end;
            _innerPost.localRotation = _outerPost.localRotation = Turn(hand);
            _rail.localPosition = start + .508f * new Vector2(Mathf.Cos(hand), Mathf.Sin(hand));
            _rail.localRotation = Turn(angle);
        }

        private void Scissors(float bottom)
        {
            const float top = -.168f;
            float drop = (top - bottom) / Stages;
            // Each pair pivots at its midpoint. The end rollers move in
            // horizontal slots, so the steel links keep their actual length.
            float tilt = Mathf.Asin(Mathf.Clamp(drop / 1.55f, 0, 1));
            for (int i = 0; i < Stages; i++)
            {
                var joint = new Vector3(0, top - (i + .5f) * drop, 0);
                _links[2 * i].localPosition = _links[2 * i + 1].localPosition = joint;
                _links[2 * i].localRotation = Turn(tilt);
                _links[2 * i + 1].localRotation = Turn(-tilt);
            }
        }

        // Fit a short bearing pad to the local terrain. The centre sample
        // prevents a convex stone from protruding through the sole.
        private float Bearing(Func<float, float> ground, float x, out float angle)
        {
            float left = ground(Axis + x - .172f), right = ground(Axis + x + .172f);
            angle = Mathf.Atan2(right - left, .344f);
            return Mathf.Max((left + right) * .5f, ground(Axis + x)) + .002f;
        }

        private static Quaternion Turn(float radians) =>
            Quaternion.AngleAxis(radians * Mathf.Rad2Deg, Vector3.forward);

        private static float Ease(float value, float start, float stop) =>
            Mathf.SmoothStep(0, 1, (value - start) / (stop - start));
    }
}
