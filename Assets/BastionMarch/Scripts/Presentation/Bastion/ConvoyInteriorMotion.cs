using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseInterior
    {
        private enum Instrument { Differential, Ram, Armature, BearingDial, Cam, Blower, PressureDial }
        private static readonly int[] RamCentres = { 66, 174, 306, 414 };
        private static readonly (int x, int y) Axle = (88, 85), Ring = (240, 80),
            TurretCard = (46, 57), DirectorCam = (83, 78), Extractor = (181, 45), Pressure = (50, 55);
        private const int RamY = 84;
        private readonly List<(Transform part, Instrument type, Vector3 origin, int index)> _instruments = new();
        private double _instrumentTime;

        private void AddConvoyMotion(Transform parent, string id, Vector2 room, Material material, bool powered,
            DeckPanel panel = DeckPanel.None)
        {
            void MountPart(Instrument type, (int x, int y) pivot, int index = 0, float scale = 1)
            {
                string name = "Machinery " + type;
                var key = (name, 0, false, false);
                if (!_images.TryGetValue(key, out var cached))
                {
                    var art = new Art(RotorSize, RotorSize, false);
                    art.InstrumentFace(type, RotorCentre, RotorCentre);
                    const float u = (RotorCentre + .5f) / RotorSize;
                    CacheSprite(key, art, new Vector2(u, 1f - u));
                    cached = _images[key];
                }
                var figure = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                figure.transform.SetParent(parent, false);
                figure.sortingOrder = 2;
                figure.sharedMaterial = material;
                figure.sprite = cached.sprite;
                if (!powered) figure.color = new Color(.64f, .60f, .58f);
                Vector3 origin = new Vector3(room.x + (pivot.x + .5f) / Art.PixelsPerUnit,
                    room.y + (Art.DeckHeight - pivot.y - .5f) / Art.PixelsPerUnit, -.035f);
                figure.transform.localPosition = origin;
                figure.transform.localScale = Vector3.one * scale;
                SetInstrument(figure.transform, type, origin, index);
                if (powered) _instruments.Add((figure.transform, type, origin, index));
            }

            if (panel != DeckPanel.None)
            {
                // Pixel centres on the 240/480 x 160 equipment layout.
                // Keep the existing instrument clock, including during a
                // camera change. The new faces have much smaller bezels.
                switch (panel)
                {
                    case DeckPanel.Axle: MountPart(Instrument.Differential, (128, 99), scale: .58f); break;
                    case DeckPanel.Induction: MountPart(Instrument.Armature, (63, 85), scale: .57f); break;
                    case DeckPanel.Access: MountPart(Instrument.BearingDial, (201, 66), scale: .33f); break;
                    case DeckPanel.Relay: MountPart(Instrument.PressureDial, (205, 43), scale: .39f); break;
                    case DeckPanel.Bank: MountPart(Instrument.PressureDial, (215, 39), scale: .62f); break;
                    case DeckPanel.Cells: MountPart(Instrument.PressureDial, (195, 40), scale: .54f); break;
                    case DeckPanel.Pumps: MountPart(Instrument.PressureDial, (109, 46), scale: .53f); break;
                    case DeckPanel.Manifold: MountPart(Instrument.PressureDial, (357, 24), scale: .41f); break;
                    case DeckPanel.Tank: MountPart(Instrument.PressureDial, (82, 41), scale: .43f); break;
                    case DeckPanel.Cistern: MountPart(Instrument.PressureDial, (60, 37), scale: .65f); break;
                    case DeckPanel.Filters: MountPart(Instrument.PressureDial, (69, 67), scale: .42f); break;
                    case DeckPanel.Forge: MountPart(Instrument.Cam, (70, 111), scale: .33f); break;
                    case DeckPanel.Shop: MountPart(Instrument.Cam, (209, 109), scale: .42f); break;
                    case DeckPanel.Lathe: MountPart(Instrument.Cam, (104, 100), scale: .31f); break;
                }
                return;
            }

            switch (id)
            {
                case ModuleDefinitionIds.WheeledMachineRoom: MountPart(Instrument.Differential, Axle); break;
                case ModuleDefinitionIds.WalkingMachineRoom:
                    for (int i = 0; i < RamCentres.Length; i++)
                        MountPart(Instrument.Ram, (RamCentres[i], RamY), i);
                    break;
                case ModuleDefinitionIds.GravityMachineRoom: MountPart(Instrument.Armature, Ring); break;
                case ModuleDefinitionIds.CrewedTurretStation: MountPart(Instrument.BearingDial, TurretCard); break;
                case ConvoyEquipment.RelayId: MountPart(Instrument.Cam, DirectorCam); break;
                case ConvoyEquipment.BankId: MountPart(Instrument.Blower, Extractor); break;
                case ConvoyEquipment.PumpId: MountPart(Instrument.PressureDial, Pressure); break;
            }
        }

        private void TickInstruments(float seconds)
        {
            _instrumentTime += seconds;
            foreach (var item in _instruments)
                if (item.part != null)
                    SetInstrument(item.part, item.type, item.origin, item.index);
        }

        private void SetInstrument(Transform part, Instrument type, Vector3 origin, int index)
        {
            double t = _instrumentTime;
            if (type == Instrument.Ram)
            {
                // Pairs on opposite corners rise together. The polished rod
                // remains inside both collars even at maximum stroke.
                float sign = index is 0 or 3 ? 1f : -1f;
                origin.y += sign * (float)Math.Sin(t * 3.2) * 13f / Art.PixelsPerUnit;
                part.localPosition = origin;
                return;
            }
            // Local instrument motion, independent of world movement, targeting
            // and stored energy. The dials carry no numerical simulation data.
            double angle = type switch
            {
                Instrument.Differential => -84 * t,
                Instrument.Armature => 56 * t,
                Instrument.BearingDial => 46 * Math.Sin(.56 * t),
                Instrument.Cam => -35 * t,
                Instrument.Blower => -187 * t,
                _ => -18 + 7 * Math.Sin(t * 2.8) + 2 * Math.Sin(t * 7.3)
            };
            part.localRotation = Quaternion.Euler(0, 0, (float)(angle % 360));
        }

        private sealed partial class Art
        {
            internal void InstrumentFace(Instrument type, int x, int y)
            {
                switch (type)
                {
                    case Instrument.Ram:
                        Tube(x - 15, y - 10, 31, 21, 0xb36a37, true);
                        Plate(x - 18, y - 10, 37, 6, Nickel, 1);
                        Plate(x - 18, y + 5, 37, 6, Iron, 1);
                        Rect(x - 11, y - 3, 23, 7, Ink);
                        Chevrons(x - 11, y - 4, 2);
                        return;
                    case Instrument.BearingDial:
                    case Instrument.PressureDial:
                        int length = type == Instrument.BearingDial ? 19 : 14;
                        Line(x, y + 6, x, y - length, Ink, 4);
                        Line(x, y + 6, x, y - length, 0xca5731, 2);
                        Disc(x, y, 4, Ink);
                        Disc(x, y, 2, Brass);
                        return;
                    case Instrument.Blower:
                        for (int i = 0; i < 6; i++)
                        {
                            double a = i * Math.PI / 3;
                            int u = x + (int)(Math.Cos(a) * 15), v = y + (int)(Math.Sin(a) * 15);
                            Disc(u, v, 7, Enamel);
                            Line(x, y, u, v, Nickel, 6);
                            Line(x, y, u, v, 0x516563, 3);
                            Dot(u, v, Cream);
                        }
                        Bearing(x, y, 8);
                        return;
                    case Instrument.Cam:
                        Flywheel(x, y, 30, Brass, 5);
                        Disc(x + 12, y - 10, 7, Copper);
                        Bolt(x + 12, y - 10);
                        return;
                    case Instrument.Armature:
                        Flywheel(x, y, 33, 0x6a8e8d, 3);
                        for (int i = 0; i < 3; i++)
                        {
                            double a = i * 2 * Math.PI / 3;
                            int u = x + (int)(Math.Cos(a) * 20), v = y + (int)(Math.Sin(a) * 20);
                            Disc(u, v, 7, Ink);
                            Disc(u, v, 5, i == 0 ? Cream : Copper);
                            Disc(u, v, 3, 0x405555);
                        }
                        return;
                    case Instrument.Differential:
                        Flywheel(x, y, 29, 0xb4793f, 4);
                        for (int i = 0; i < 24; i++)
                        {
                            double a = i * Math.PI / 12;
                            int u = x + (int)(Math.Cos(a) * 32), v = y + (int)(Math.Sin(a) * 32);
                            Disc(u, v, 3, Iron);
                            Disc(u, v, 2, Nickel);
                        }
                        Disc(x + 19, y, 4, Cream);
                        Bolt(x + 19, y);
                        return;
                }
            }
        }
    }
}
