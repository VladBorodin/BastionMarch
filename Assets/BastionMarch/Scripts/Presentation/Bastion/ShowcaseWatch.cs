using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // A view of one resting shift in the visible row. No simulated agents or orders.
    internal sealed partial class ShowcaseWatch : IDisposable
    {
        private const int MaxVisible = 9;
        private const int Ppu = 80;
        private readonly List<Actor> _actors = new(MaxVisible);
        private double _elapsed;

        private readonly struct Actor
        {
            internal readonly SpriteRenderer Figure;
            internal readonly HabitationKind Kind;
            internal readonly Vector3 Origin;
            internal readonly bool Opposite;
            internal readonly float Offset, Pace;

            internal Actor(SpriteRenderer figure, HabitationKind kind, int x, int deck, int width, int watch, int slot,
                Vector2Int? anchor)
            {
                Figure = figure;
                Kind = kind;
                Opposite = anchor.HasValue && kind == HabitationKind.Galley && (slot & 1) != 0;
                int seed = x * 4 + deck * 23 + watch * 13 + slot * 5;
                Offset = 2f + seed;
                Pace = .94f + (seed % 11) * .013f;
                // Top left artwork coordinates. Feet stand on y=147. A sleeping
                // silhouette instead sits on a mattress at y=64 or y=108.
                int column = 0, surface = 147;
                if (anchor.HasValue)
                {
                    column = anchor.Value.x;
                    surface = anchor.Value.y;
                }
                else if (Kind == HabitationKind.Bunks)
                {
                    int bed = (slot + x + deck + watch) % (width == 2 ? 8 : 2);
                    column = 82 + 96 * (bed / 2);
                    surface = 64 + 44 * (bed % 2);
                }
                Origin = new Vector3(x * 3f + (float)column / Ppu, deck * 2f + 2f - (float)surface / Ppu, -.41f);
            }
        }

        private static int VisibleBeds(HabitationRoom room) => room.Width == 2 ? 8 : 2;

        internal void Build(Transform parent, IReadOnlyList<HabitationRoom> rooms, int resting,
            int watchIndex, Material sprites, bool powered)
        {
            Clear();
            int limit = Math.Min(MaxVisible, resting);
            if (limit <= 0) return;
            // One person at each usable station, then spread the sleepers across
            // intact bunk rooms before adding a second person to the same room.
            for (int slot = -1; slot < 8 && _actors.Count < limit; slot++)
            {
                foreach (var room in rooms)
                {
                    if (_actors.Count >= limit) break;
                    if (room.Damaged) continue;
                    bool bunks = room.Kind == HabitationKind.Bunks;
                    if (bunks ? slot < 0 || slot >= VisibleBeds(room) : slot != -1) continue;
                    string label = $"Resting {watchIndex}.{_actors.Count} {room.Kind}";
                    var figure = new GameObject(label, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                    figure.transform.SetParent(parent, false);
                    figure.sharedMaterial = sprites;
                    figure.sortingOrder = 4;
                    var dye = watchIndex == 0 ? Color.white : new Color(.78f, .94f, 1f);
                    figure.color = powered ? dye : dye * new Color(.79f, .72f, .68f);
                    Seat(figure, room, watchIndex, Math.Max(0, slot));
                }
            }
            Tick(0);
        }

        internal void Clear() => _actors.Clear(); // The layout owns the GameObjects.

        // A larger ship supplies its own visible roster and walking aisles,
        // while using the same furniture anchors and motion as machine 17.
        internal void Seat(SpriteRenderer figure, HabitationRoom room, int watchIndex, int slot)
            => Seat(figure, room.Kind, room.Position.X, room.Position.Deck, room.Width, watchIndex, slot);

        internal void Seat(SpriteRenderer figure, HabitationKind kind, int x, int deck, int width, int watchIndex, int slot,
            Vector2Int? anchor = null)
        {
            if (_sheet == null) CreateSheet();
            _actors.Add(new Actor(figure, kind, x, deck, width, watchIndex, slot, anchor));
        }

        internal Sprite AisleFrame(bool moving, bool linen, float distance, float time)
        {
            if (_sheet == null) CreateSheet();
            var pose = moving ? (linen ? Pose.Carry : Pose.Walk) : (linen ? Pose.Fold : Pose.Wait);
            int frame = moving ? Mathf.RoundToInt(distance / 5f) % Frames : Rock(time, linen ? 2f : 3.7f);
            return _frames[(int)pose * Frames + frame];
        }

        internal void Tick(float seconds)
        {
            if (seconds > 0) _elapsed += seconds;
            foreach (var actor in _actors)
            {
                if (actor.Figure == null) continue;
                float t = (float)(_elapsed * actor.Pace + actor.Offset);
                var (pose, frame, x, left) = Sample(actor.Kind, t);
                actor.Figure.flipX = actor.Opposite ^ left;
                actor.Figure.transform.localPosition = actor.Origin + Vector3.right * (x / Ppu);
                actor.Figure.sprite = _frames[(int)pose * Frames + frame];
            }
        }

        private static int Rock(float t, float period) =>
            Mathf.RoundToInt(7 * Mathf.PingPong(2f * t / period, 1f));

        private static (Pose pose, int frame, float x, bool left) Sample(HabitationKind kind, float t)
        {
            switch (kind)
            {
                case HabitationKind.Bunks:
                    return (Pose.Sleep, Rock(t, 4.7f), 0, false);
                case HabitationKind.Galley:
                    // Three spoonfuls, with longer pauses between them.
                    float bite = t % 18;
                    if (bite >= 9) bite -= 9;
                    else if (bite >= 4) bite -= 4;
                    return (Pose.Eat, Rock(Mathf.Min(bite, 2.8f), 2.8f), 153, false);
                case HabitationKind.Lounge:
                    // Follow the lines, then turn the page.
                    float page = t % 16;
                    int frame = page < 14.5f ? Rock(page, 4.8f) / 3 : 3 + (int)((page - 14.5f) * 3);
                    return (Pose.Read, frame, 78, false);
            }

            // In the washroom, move from basin to towel. In the laundry, take
            // linen out of the drum and carry it to the folding counter.
            bool laundry = kind == HabitationKind.Utility;
            int first = laundry ? 59 : 94;
            int second = laundry ? 133 : 157;
            // Alternate quick and slow rounds, without resetting the pace of
            // the other stations or consulting a random number generator.
            int shortRound = laundry ? 24 : 28;
            float time = t % (shortRound * 2 + 7);
            bool slow = time >= shortRound;
            if (slow) time -= shortRound;
            int returnAt = shortRound - 4 + (slow ? 7 : 0);
            if (time < 8)
            {
                if (!laundry) return (Pose.Wash, Rock(time, .8f), first, true);
                if (time < 6) return (Pose.Wait, Rock(time, 3.7f), first, true);
                return (Pose.Unload, 7 - (int)((time - 6) * 4), first, true);
            }
            if (time < 10)
                return Walk(first, second, time - 8, laundry);
            if (time < (slow ? 20 : 16))
                return (laundry ? Pose.Fold : Pose.Dry, Rock(time, laundry ? 2f : 1.5f), second, false);
            if (time < returnAt)
                return (Pose.Wait, Rock(time, 3.7f), second, false);
            float back = time - returnAt;
            if (back < 2)
                return Walk(second, first, back, false);
            return (Pose.Wait, Rock(back, 3.7f), first, true);
        }

        private static (Pose, int, float, bool) Walk(int from, int to, float seconds, bool carrying)
        {
            float x = Mathf.Lerp(from, to, seconds * .5f);
            int frame = Mathf.RoundToInt(Mathf.Abs(x - from) / 5f) % Frames;
            return (carrying ? Pose.Carry : Pose.Walk, frame, x, to < from);
        }

        public void Dispose()
        {
            Clear();
            ReleaseSheet();
        }
    }
}
