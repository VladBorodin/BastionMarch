using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Removable shell and independent rolling gear of the march demonstrator.</summary>
    internal sealed partial class FirstMarchExterior : IDisposable
    {
        private readonly GameObject _armour;
        private readonly ShowcaseExterior.Lights _lights;
        private readonly List<ShowcaseExterior.MarchTrack> _tracks = new();
        private readonly ShowcaseExterior.ConvoyGear _gear;
        private readonly Transform[] _fans = new Transform[2];
        private readonly Exhaust _exhaust;
        private float _fanAngle;

        internal int TrackCount => _tracks.Count;
        internal int RoadWheelCount { get; }
        internal int LinkCount { get; }
        internal int AxleCount => _gear.AxleCount;
        internal int FootCount => _gear.FootCount;
        internal int EmitterCount => _gear.EmitterCount;
        internal float Distance { get; private set; }

        internal FirstMarchExterior(Transform body, FirstMarchBattery battery, Material steel, Material flat,
            Material sprites, bool artillery = false)
        {
            _armour = new GameObject("March armour");
            _armour.transform.SetParent(body, false);
            _lights = ShowcaseExterior.MarchHull(body, _armour.transform, battery, steel, flat, _fans, artillery);

            _gear = new ShowcaseExterior.ConvoyGear(body, steel, flat, sprites);
            // Restoring an engine can change insertion order. Label stations aft to fore.
            foreach (var part in battery.Hull.ExteriorAttachments
                         .Where(a => a.Kind.IsRunningGear())
                         .OrderBy(a => a.ContactBounds[0].MinX))
            {
                _gear.Add(part, battery.Chassis);
                if (part.Kind != BastionExteriorAttachmentKind.TrackedRunningGear) continue;
                var track = new ShowcaseExterior.MarchTrack(body, _tracks.Count, part.ContactBounds[0], steel);
                _tracks.Add(track);
                RoadWheelCount += track.WheelCount;
                LinkCount += track.LinkCount;
            }
            _exhaust = new Exhaust(body, _armour.transform, sprites, battery.Generator != null);
        }

        internal void SetCutaway(bool open) => _armour.SetActive(!open);

        internal void Sample(float distance, Func<float, float> groundLocalY, bool powered, float speed,
            float dt = 0, float fieldBoost = 0, bool exclusive = false)
        {
            _lights.SetPowered(powered && !exclusive);
            foreach (var track in _tracks)
                track.Sample(distance, groundLocalY);
            _gear.Sample(distance, distance - Distance, groundLocalY, powered, speed, dt, fieldBoost);
            if (powered && dt > 0 && _fans[0] != null)
            {
                _fanAngle = Mathf.Repeat(_fanAngle + dt * (48 + Mathf.Abs(speed) * 9), 360);
                _fans[0].localRotation = Quaternion.AngleAxis(_fanAngle, Vector3.forward);
                _fans[1].localRotation = Quaternion.AngleAxis(-_fanAngle, Vector3.forward);
            }
            _exhaust.Sample(distance - Distance, powered, speed, dt, powered && !exclusive);
            Distance = distance;
        }

        // Mesh and GameObject lifetimes belong to the controller's body root.
        public void Dispose()
        {
            _gear.Dispose();
            _exhaust.Dispose();
        }
    }

    internal static partial class ShowcaseExterior
    {
        internal static Lights MarchHull(Transform body, Transform cover, FirstMarchBattery battery,
            Material steel, Material flat, Transform[] fans, bool artillery = false)
        {
            var skin = new Press();
            var fittings = new Press();
            var markings = new Press();
            var lights = new Lights();
            var hull = battery.Hull;
            Skin(skin, hull.HullMask);
            Perimeter(skin, fittings, BastionArmorContour.Build(hull));
            MarchAft(skin, cover, battery, steel, fans);
            MarchBow(skin, markings, battery);
            MarchRoof(fittings, battery, artillery);

            if (battery.Gun != null)
            {
                foreach (var mount in battery.Gun.WeaponMounts)
                {
                    var link = BastionWeaponExteriorConnectionQuery.Assess(hull, battery.Gun.Id, mount.MountKey);
                    if (link.Status != BastionWeaponExteriorConnectionStatus.Connected ||
                        link.Socket.Direction != GridDirection.Right || link.Socket.LaunchAnchor == null)
                        continue;
                    var origin = link.Socket.LaunchAnchor;
                    float root = (battery.Gun.Position.X + link.Socket.LocalCell.X + 1) * Pitch;
                    float outlet = (battery.Gun.Position.X + (float)origin.X) * Pitch;
                    float axis = (battery.Gun.Position.Deck + (float)origin.Deck) * Deck;
                    Mantlet(skin, root, axis, false);
                    Barrel(fittings, root, outlet, axis);
                }
            }

            skin.Mount(cover, "March side plates", steel, lights);
            markings.Mount(cover, "March foundry stencils", flat);
            fittings.Mount(body, "March fittings", steel, lights);
            return lights;
        }
    }
}
