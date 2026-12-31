using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private Consignment[] _deliveries;
            private int _lastTrip = -1;

            private void ObserveDelivery()
            {
                if (_hull.Design == null || _lastTrip == _hull.Tick) return;
                _lastTrip = _hull.Tick;
                _deliveries ??= new Consignment[_hull.Posts.Count];
                for (int i = 0; i < _deliveries.Length; i++)
                {
                    var post = _hull.Posts[i];
                    if (!post.Delivery.Available && _deliveries[i] == null) continue;
                    (_deliveries[i] ??= new Consignment()).Read(post);
                }
            }

            private void DisplayDelivery()
            {
                if (_deliveries == null) return;
                for (int i = 0; i < _deliveries.Length; i++)
                    _deliveries[i]?.Display(this, i);
            }

            // Only project a trip actually accepted by the phase resolver.
            // A crate represents a batch. It cannot consume ammunition, select
            // another depot or advance while a player inspects the cutaway.
            private sealed class Consignment
            {
                private OpFeedRoute _route;
                private bool _heavy;
                private SpriteRenderer _rack;

                internal void Read(OpMount post)
                {
                    _route = post.Delivery;
                    _heavy = post.Artillery;
                }

                internal void Display(Interior view, int post)
                {
                    if (!_route.Available || _route.Progress <= 0 || _route.Path.Count < 2)
                    {
                        if (_rack) _rack.enabled = false;
                        return;
                    }
                    if (!_rack)
                    {
                        _rack = Node(view._inside, "Ammunition transfer " + post)
                            .gameObject.AddComponent<SpriteRenderer>();
                        _rack.sharedMaterial = view._sprites;
                        _rack.sortingOrder = 4;
                    }
                    _rack.enabled = true;
                    _rack.sprite = view._kit.Crate(_heavy, _route.Automatic);
                    float step = (_route.Progress - 1 + view._advance) / (_route.Phases - 1);
                    Vector2 at = Locate(view, step);
                    _rack.transform.localPosition = new Vector3(at.x, at.y + (_route.Automatic ? .371f : -.483f), -.484f);
                }

                private Vector2 Locate(Interior view, float t)
                {
                    var path = _route.Path;
                    var rooms = view._hull.Rooms;
                    float length = 0;
                    for (int i = 1; i < path.Count; i++)
                    {
                        var difference = rooms[path[i]].Center - rooms[path[i - 1]].Center;
                        length += Mathf.Abs((float)difference.X) + Mathf.Abs((float)difference.Y);
                    }
                    float d = length * Mathf.Clamp01(t);
                    var a = Local(rooms[path[0]].Center);
                    for (int i = 1; i < path.Count; i++)
                    {
                        var b = Local(rooms[path[i]].Center);
                        // Overlapping runs on neighbouring decks share one
                        // hatch. Cross at its axis, never through a wall.
                        if (a.y != b.y)
                        {
                            var lower = rooms[path[i - 1]];
                            var upper = rooms[path[i]];
                            float left = Mathf.Max((float)lower.Min.X, (float)upper.Min.X);
                            float right = Mathf.Min((float)lower.Max.X, (float)upper.Max.X);
                            float hatch = (left + right) * .5f;
                            float walk = Mathf.Abs(a.x - hatch);
                            if (d <= walk) return new Vector2(Mathf.MoveTowards(a.x, hatch, d), a.y);
                            d -= walk;
                            if (d <= 2) return new Vector2(hatch, Mathf.MoveTowards(a.y, b.y, d));
                            d -= 2;
                            a = new Vector2(hatch, b.y);
                        }
                        float run = Mathf.Abs(b.x - a.x);
                        if (d <= run) return new Vector2(Mathf.MoveTowards(a.x, b.x, d), a.y);
                        d -= run;
                        a = b;
                    }
                    return a;
                }
            }
        }
    }

    internal sealed partial class ShowcaseInterior
    {
        internal Sprite Crate(bool shells, bool automated)
        {
            var key = ("yard.transfer", 1, shells, automated);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(70, 56, true);
            art.Payload(shells, automated);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            internal void Payload(bool shells, bool automated)
            {
                int colour = shells ? 0xb47c34 : 0x7d8960;
                Plate(3, 10, 64, 34, Ink, 4);
                Plate(5, 12, 60, 30, colour, 3);
                Rect(7, 13, 56, 3, Cream);
                Rect(5, 22, 60, 2, Iron);
                for (int i = 0; i < 2; i++)
                {
                    int x = 11 + 42 * i;
                    Plate(x, 9, 6, 36, Nickel, 1);
                    Bolt(x + 2, 28);
                    Disc(x + 2, automated ? 6 : 47, 5, Ink);
                    Disc(x + 2, automated ? 6 : 47, 3, Nickel);
                    Disc(x + 2, automated ? 6 : 47, 1, Iron);
                }
                Chevrons(24, 28, 2);
                if (automated) Lamp(29, 13, 12, Mint);
            }
        }
    }
}
