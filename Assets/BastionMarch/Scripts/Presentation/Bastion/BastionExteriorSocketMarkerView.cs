using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Direction glyphs for actual named exterior sockets. The additional
    /// crossbar denotes reservation, not an installed weapon or an open hole.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionExteriorSocketMarkerView : MonoBehaviour
    {
        private const int Stem = 0;
        private const int HeadA = 1;
        private const int HeadB = 2;
        private const int Reservation = 3;

        private TechnicalBoundaryLines<(Guid ModuleId, string SocketKey, BastionHullFace Face, int Piece)> _lines;
        private readonly Dictionary<(Guid ModuleId, string SocketKey), (float Offset, float SlotWidth)> _slots = new();

        public int RenderedSocketCount => _slots.Count;
        public int RenderedReservedSocketCount { get; private set; }

        public bool TryGetStemRenderer(Guid moduleId, string socketKey, BastionHullFace face, out LineRenderer line)
        {
            line = null;
            return _lines != null && _lines.TryGet((moduleId, socketKey, face, Stem), out line);
        }

        public bool TryGetReservationRenderer(Guid moduleId, string socketKey, BastionHullFace face, out LineRenderer line)
        {
            line = null;
            return _lines != null && _lines.TryGet((moduleId, socketKey, face, Reservation), out line);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));
            if (state.ExteriorSocketCount == 0)
            {
                Clear();
                return;
            }

            _lines ??= new TechnicalBoundaryLines<(Guid ModuleId, string SocketKey, BastionHullFace Face, int Piece)>(
                transform, 0.065f, 14, new Color(0.85f, 0.65f, 1f), "Runtime Exterior Socket Markers",
                key => $"Socket_{key.ModuleId:N}_{key.SocketKey}_{key.Face.Direction}_{key.Piece}", Project, capVertices: 0);

            _slots.Clear();
            RenderedReservedSocketCount = 0;
            var pieces = new List<(Guid ModuleId, string SocketKey, BastionHullFace Face, int Piece)>();
            foreach (var group in state.ExteriorSockets.GroupBy(socket => socket.Face))
            {
                // A face has no precise per-socket visual anchor. Separate
                // named glyphs deterministically within that same face.
                var sockets = group.OrderBy(socket => socket.SocketKey, StringComparer.Ordinal)
                    .ThenBy(socket => socket.ModuleId).ToArray();
                for (int i = 0; i < sockets.Length; i++)
                {
                    var socket = sockets[i];
                    _slots.Add((socket.ModuleId, socket.SocketKey),
                        ((i + 1f) / (sockets.Length + 1f), 1f / (sockets.Length + 1f)));
                    pieces.Add((socket.ModuleId, socket.SocketKey, socket.Face, Stem));
                    pieces.Add((socket.ModuleId, socket.SocketKey, socket.Face, HeadA));
                    pieces.Add((socket.ModuleId, socket.SocketKey, socket.Face, HeadB));
                    if (socket.IsReserved)
                    {
                        pieces.Add((socket.ModuleId, socket.SocketKey, socket.Face, Reservation));
                        RenderedReservedSocketCount++;
                    }
                }
            }

            _lines.Render(pieces, layout);
        }

        private void Project((Guid ModuleId, string SocketKey, BastionHullFace Face, int Piece) key,
            BastionGridLayout layout, out Vector3 start, out Vector3 end)
        {
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(key.Face), out var a, out var b);
            var slot = _slots[(key.ModuleId, key.SocketKey)];
            Vector3 center = Vector3.Lerp(a, b, slot.Offset);
            Vector3 tangent = (b - a).normalized;
            Vector3 normal = key.Face.Direction switch
            {
                GridDirection.Left => Vector3.left,
                GridDirection.Right => Vector3.right,
                GridDirection.Down => Vector3.down,
                GridDirection.Up => Vector3.up,
                _ => throw new ArgumentOutOfRangeException(nameof(key))
            };

            float scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            float halfBar = Mathf.Min(scale * 0.10f, (b - a).magnitude * slot.SlotWidth * 0.35f);
            Vector3 tip = center + normal * (scale * 0.26f);
            switch (key.Piece)
            {
                case Stem:
                    start = center;
                    end = tip;
                    break;
                case HeadA:
                    start = tip;
                    end = tip - normal * (scale * 0.09f) + tangent * halfBar;
                    break;
                case HeadB:
                    start = tip;
                    end = tip - normal * (scale * 0.09f) - tangent * halfBar;
                    break;
                case Reservation:
                    Vector3 middle = center + normal * (scale * 0.10f);
                    start = middle - tangent * halfBar;
                    end = middle + tangent * halfBar;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(key));
            }
        }

        public void Clear()
        {
            _lines?.Clear();
            _slots.Clear();
            RenderedReservedSocketCount = 0;
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
