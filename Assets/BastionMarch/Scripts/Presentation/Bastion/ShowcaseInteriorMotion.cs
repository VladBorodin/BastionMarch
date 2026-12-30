using System.Collections.Generic;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private const int RotorSize = 128;
        private const int RotorCentre = 63;
        private const float WheelDegreesPerSecond = -58f;
        private const float FanDegreesPerSecond = -164f;
        private readonly List<(Transform part, bool fan)> _moving = new(2);
        private float _wheelDegrees;
        private float _fanDegrees;

        // The layout owns the GameObjects. Forget its transforms but keep both
        // angles so opening a door or losing power never resets the machinery.
        internal void BeginLayout()
        {
            _moving.Clear();
            _instruments.Clear();
        }

        internal void AddMotion(Transform parent, string definitionId, Vector2 lowerLeft,
            Material sprites, bool powered)
        {
            bool fan = definitionId == ModuleDefinitionIds.StandardVentilation;
            if (!fan && definitionId != ModuleDefinitionIds.StandardGeneratorRoom)
                return;

            int x = fan ? Art.FanX : Art.WheelX;
            int y = fan ? Art.FanY : Art.WheelY;
            var centre = lowerLeft + new Vector2(x + .5f, Art.DeckHeight - y - .5f) / Art.PixelsPerUnit;
            Color tint = powered ? Color.white : new Color(.73f, .70f, .68f);
            var wheel = Mount(parent, centre, sprites, tint, fan, false);
            Mount(parent, centre, sprites, tint, fan, true);
            wheel.localRotation = Quaternion.Euler(0, 0, fan ? _fanDegrees : _wheelDegrees);
            if (powered)
                _moving.Add((wheel, fan));
        }

        // Presentation time only. Texture generation and component lookup are
        // confined to layout creation, never part of a frame update.
        internal void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f) return;
            if (_instruments.Count > 0) TickInstruments(deltaSeconds);
            if (_moving.Count == 0) return;
            _wheelDegrees = Mathf.Repeat(_wheelDegrees + WheelDegreesPerSecond * deltaSeconds, 360f);
            _fanDegrees = Mathf.Repeat(_fanDegrees + FanDegreesPerSecond * deltaSeconds, 360f);
            var wheelRotation = Quaternion.Euler(0, 0, _wheelDegrees);
            var fanRotation = Quaternion.Euler(0, 0, _fanDegrees);
            foreach (var rotor in _moving)
                if (rotor.part != null)
                    rotor.part.localRotation = rotor.fan ? fanRotation : wheelRotation;
        }

        private Transform Mount(Transform parent, Vector2 centre, Material material, Color tint, bool fan, bool guard)
        {
            string label = fan
                ? guard ? "Ventilation guard" : "Ventilation fan"
                : guard ? "Generator guard" : "Generator flywheel";
            var sprite = LayerSprite(label, fan, guard);
            var node = new GameObject(label);
            var part = node.transform;
            part.SetParent(parent, false);
            part.localPosition = new Vector3(centre.x, centre.y, guard ? -.09f : -.035f);
            var view = node.AddComponent<SpriteRenderer>();
            view.sprite = sprite;
            view.sharedMaterial = material;
            view.color = tint;
            view.sortingOrder = guard ? 3 : 2;
            return part;
        }

        private Sprite LayerSprite(string label, bool fan, bool guard)
        {
            // Width zero is reserved for individual moving parts. One texture
            // per part serves both power states, with the tint on the renderer.
            var key = (label, 0, false, false);
            if (_images.TryGetValue(key, out var cached))
                return cached.sprite;

            var art = new Art(RotorSize, RotorSize, false);
            if (fan && guard) art.FanGuard(RotorCentre, RotorCentre);
            else if (fan) art.FanRotor(RotorCentre, RotorCentre);
            else if (guard) art.WheelGuard(RotorCentre, RotorCentre);
            else art.WheelRotor(RotorCentre, RotorCentre);

            // Match the exact pixel centre used for the stationary bearings.
            const float pivotX = (RotorCentre + .5f) / RotorSize;
            return CacheSprite(key, art, new Vector2(pivotX, 1f - pivotX));
        }
    }
}
