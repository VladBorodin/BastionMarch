using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical floor-level internal door markers, without module or armor
    /// colliders. A cyan lintel and retracted leaf indicate open; other states
    /// draw a closed leaf, including destroyed (not authorized as a breach).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionCompartmentDoorView : MonoBehaviour
    {
        private TechnicalBoundaryLines<(Guid DoorId, int Part)> _lines;
        private readonly Dictionary<Guid, CompartmentDoorPresentationState> _doors = new();

        public int RenderedDoorCount => _doors.Count;
        public bool TryGetDoorPart(Guid doorId, int part, out LineRenderer line)
        {
            line = null;
            return _lines != null && _lines.TryGet((doorId, part), out line);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            _doors.Clear();
            foreach (var door in state.CompartmentDoors)
                _doors.Add(door.DoorId, door);

            _lines ??= new TechnicalBoundaryLines<(Guid DoorId, int Part)>(
                transform, 0.055f, 16, Color.white, "Runtime Compartment Door Material",
                key => $"CompartmentDoor_{key.DoorId:N}_{key.Part}", Project, capVertices: 0);
            _lines.Render(_doors.Keys.SelectMany(id => new[] { (id, 0), (id, 1), (id, 2) }).ToArray(), layout);
            foreach (var door in _doors.Values)
            {
                Color color = door.IsOpen ? new Color(0.35f, 0.83f, 0.91f) :
                    door.State == ModulePassageState.Closed ? new Color(0.96f, 0.69f, 0.28f) :
                    new Color(0.95f, 0.36f, 0.30f);
                for (int part = 0; part < 3; part++)
                    if (TryGetDoorPart(door.DoorId, part, out var line))
                        line.startColor = line.endColor = color;
            }
        }

        // 0: lintel, 1: jamb reference, 2: leaf (retracted when open).
        private void Project((Guid DoorId, int Part) key, BastionGridLayout layout,
            out Vector3 start, out Vector3 end)
        {
            var door = _doors[key.DoorId];
            layout.GetBoundaryIntervalLocal(door.Boundary, 0m,
                CompartmentDoorPresentationState.ApertureEnd, out var floor, out var top);
            float width = Mathf.Min(layout.CellWidth, layout.DeckHeight) * 0.12f;
            float stub = layout.DeckHeight * 0.13f;
            if (key.Part == 0)
            {
                start = top - Vector3.right * width;
                end = top + Vector3.right * width;
            }
            else if (key.Part == 1)
            {
                start = top - Vector3.right * width;
                end = start - Vector3.up * stub;
            }
            else if (door.IsOpen)
            {
                start = top + Vector3.right * width;
                end = start - Vector3.up * stub;
            }
            else
            {
                start = floor;
                end = top;
            }
        }

        public void Clear()
        {
            _doors.Clear();
            _lines?.Clear();
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
