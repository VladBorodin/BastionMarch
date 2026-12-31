using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // An amber guide follows a snapshot of an assessed path. Its local clock just
    // controls playback speed. Only the simulation defines the phase boundaries.
    internal sealed class ShowcaseWalk
    {
        private readonly struct Leg
        {
            internal readonly Vector2 From, To;
            internal readonly float Start, End, Distance;
            internal readonly int Phase;
            internal bool Vertical => From.y != To.y;

            internal Leg(Vector2 from, Vector2 to, float start, float distance, int phase)
            {
                From = from;
                To = to;
                Start = start;
                Distance = distance;
                Phase = phase;
                End = start + Vector2.Distance(from, to) / (from.y == to.y ? 1.75f : .72f);
            }
        }

        private readonly List<Leg> _legs = new();
        private readonly List<float> _stops = new();
        private readonly Transform _marker;
        private readonly SpriteRenderer _figure;
        private readonly ShowcaseCrew _art;
        private readonly ShowcaseRooms.ShaftDisplay _shaft;
        private float _elapsed;
        internal int Phase { get; private set; }
        internal bool Running { get; private set; }
        internal bool Complete => _elapsed >= _stops[^1];

        internal ShowcaseWalk(Transform overlay, ShowcaseScenario state, ShowcaseCrew art,
            Material flat, Material sprites, ShowcaseRooms.ShaftDisplay shaft)
        {
            _art = art;
            _shaft = shaft;
            var cells = state.CrewRoute;
            Vector2 previous = ShowcaseGuides.Point(state, cells[0], false);
            float across = 0, down = 0, time = 0;
            void Append(Vector2 next)
            {
                if (previous == next) return;
                var leg = new Leg(previous, next, time, previous.y == next.y ? across : down, _stops.Count + 1);
                _legs.Add(leg);
                time = leg.End;
                across += Mathf.Abs(next.x - previous.x);
                down += Mathf.Abs(next.y - previous.y);
                previous = next;
            }

            for (int i = 1; i < cells.Count; i++)
            {
                var point = ShowcaseGuides.Point(state, cells[i], false);
                // Descend on the ladder axis, then cross to the breech at floor level.
                if (previous.y != point.y) Append(new Vector2(previous.x, point.y));
                Append(point);
                if (i == state.PhaseEnds[_stops.Count]) _stops.Add(time);
            }

            var arrow = new ShowcaseBatch();
            arrow.Triangle(-.24f,.86f, .24f,.86f, 0,.55f, -.06f,0x191f1e);
            arrow.Triangle(-.162f,.81f, .162f,.81f, 0,.606f, -.07f,0xffcf6d);
            var marker = arrow.Finish(overlay, "Crew route preview", flat);
            _marker = marker.transform;
            _figure = new GameObject("Crew silhouette", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            _figure.transform.SetParent(_marker, false);
            _figure.sharedMaterial = sprites;
            _figure.sortingOrder = 5;
        }

        internal void Toggle()
        {
            if (Complete) _elapsed = 0;
            Running = !Running;
            Draw();
        }

        internal void Seek(int phase)
        {
            Running = false;
            _elapsed = _stops[Mathf.Clamp(phase, 1, _stops.Count) - 1];
            Draw();
        }

        // Notify the HUD only at transitions. A pause and a phase jump cost no game time.
        internal bool Advance(float seconds)
        {
            if (!Running || seconds <= 0) return false;
            int last = Phase;
            _elapsed = Mathf.Min(_elapsed + seconds, _stops[^1]);
            if (Complete) Running = false;
            Draw();
            return last != Phase || !Running;
        }

        internal void Draw()
        {
            int index = 0;
            while (index + 1 < _legs.Count && _legs[index].End < _elapsed) index++;
            var leg = _legs[index];
            Phase = leg.Phase;
            var p = Vector2.Lerp(leg.From, leg.To, Mathf.InverseLerp(leg.Start, leg.End, _elapsed));
            _marker.localPosition = new Vector3(p.x, p.y + .095f, -3.48f);
            float distance = leg.Distance + Vector2.Distance(leg.From, p);
            int frame = Mathf.FloorToInt(distance * 4f / (leg.Vertical ? .157f : .37f));
            _figure.sprite = _art.Preview(leg.Vertical, frame & 7);
            _shaft.Project(_figure, p.x, leg.Vertical);
        }
    }
}
