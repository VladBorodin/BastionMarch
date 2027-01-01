using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private sealed partial class Bay
            {
                // In metres from the left jamb. These marks describe where
                // the equipment is accessible, not crew orders or capacity.
                // A taller installation has a different work surface upstairs.
                private (float first, float second) Bench(bool wide) => Room.Role switch
                {
                    OpRole.Fuel => !wide ? (.59f, 1.49f) : Upper ? (.75f, 4.12f) : (1.24f, 3.84f),
                    OpRole.Generator => !wide ? (.51f, 2.16f) : Upper ? (1.35f, 4.65f) : (2.24f, 5.08f),
                    OpRole.Vent => wide ? (.94f, 5.29f) : (.63f, 2.64f),
                    OpRole.Pump => wide ? (1.46f, 4.82f) : (.8f, 2.12f),
                    OpRole.Battery => wide ? (1.25f, 4.9f) : (.64f, 2.34f),
                    OpRole.Workshop => !wide ? (1.12f, 2.36f) : Upper ? (1.06f, 4.05f) : (2.15f, 4.68f),
                    OpRole.Hospital => !wide ? (.63f, 2.31f) : Upper ? (1.8f, 4.21f) : (1.06f, 4.96f),
                    OpRole.Engine => wide ? (1.29f, 5.02f) : (.5f, 2.28f),
                    OpRole.Helm => wide ? (1.16f, 4.88f) : (.75f, 2.04f),
                    OpRole.Command => wide ? (2.18f, 4.34f) : (.89f, 2.14f),
                    OpRole.Radio => wide ? (1.91f, 4.03f) : (.69f, 2.37f),
                    OpRole.Scanner => (2.13f, 4.51f),
                    OpRole.Radar => (.71f, 2.41f),
                    OpRole.Assault => !wide ? (.68f, 2.34f) : Upper ? (1.41f, 5.1f) : (1.01f, 4.01f),
                    OpRole.Engineers => !wide ? (1.21f, 2.41f) : Upper ? (1.32f, 4.22f) : (2.22f, 4.17f),
                    OpRole.Scouts => !wide ? (.68f, 2.14f) : Upper ? (1.81f, 4.99f) : (1.18f, 4.51f),
                    OpRole.Turret => wide ? (2.15f, 3.85f) : (.61f, 2.41f),
                    OpRole.Magazine => !wide ? (.52f, 2.26f) : Upper ? (1.47f, 4.72f) : (1.16f, 3.52f),
                    OpRole.Hangar => wide ? (.84f, 5.06f) : (.51f, 2.47f),
                    OpRole.Shield or OpRole.Feed => (.59f, 2.38f),
                    _ => wide ? (1.52f, 4.48f) : (.67f, 2.33f)
                };

                internal float Station(int index)
                {
                    int n = Occupants;
                    float width = Room.Width * 3;
                    var (first, last) = Bench(Room.Width > 1);
                    if (Room.Width > 2) last += width - 6;
                    if (n <= 1) return first;
                    // Large teams occupy the full length, leaving the central
                    // pennant and the hoist controls free between pairs.
                    if (n > 2)
                    {
                        first = Mathf.Min(.39f, first);
                        last = width - first;
                        if (n == 6 && Room.Width == 2 &&
                            Room.Role is OpRole.Assault or OpRole.Engineers or OpRole.Scouts)
                        {
                            float gap = Upper ? .94f : .89f;
                            return index < 3 ? first + gap * index : last - gap * (5 - index);
                        }
                    }
                    return Mathf.Clamp(Mathf.Lerp(first, last, (float)index / (n - 1)), .33f, width - .33f);
                }
            }
        }
    }
}
