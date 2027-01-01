using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        // Remember the last *disclosed* state even when looking at the armour.
        // The first cutaway must not read the end of a phase still in flight.
        private sealed partial class Interior : IDisposable
        {
            private readonly OperationHull _hull;
            private readonly Transform _parent;
            private readonly Material _steel, _flat, _sprites;
            private readonly LongGunEffects _fx;
            private readonly ShowcaseInterior _kit = new();
            private readonly ShowcaseCrew _wardrobe = new();
            private readonly List<Fitting> _machines = new();
            private readonly Bay[] _bays;
            private readonly Door[] _doors;
            private readonly ShowcaseExterior.FreightHoist[] _hoists;
            private bool _shaftCutaway;
            private readonly Party[] _parties;
            private readonly Person[] _crew;
            private Transform _inside;
            private int _tick = -1;
            private float _advance;

            internal Interior(Transform parent, OperationHull hull, Material steel, Material flat,
                Material sprites, LongGunEffects fx)
            {
                _parent = parent;
                _hull = hull;
                _steel = steel;
                _flat = flat;
                _sprites = sprites;
                _fx = fx;
                _bays = new Bay[hull.Rooms.Count];
                for (int i = 0; i < _bays.Length; i++) _bays[i] = new Bay(hull.Rooms[i], hull);
                _doors = new Door[hull.Walls.Count];
                for (int i = 0; i < _doors.Length; i++) _doors[i] = new Door(hull.Walls[i]);
                _living = new OperationWatch(hull);
                _hoists = new ShowcaseExterior.FreightHoist[hull.Lifts.Count];
                for (int i = 0; i < _hoists.Length; i++)
                    _hoists[i] = new ShowcaseExterior.FreightHoist(parent, hull, hull.Lifts[i], steel, sprites, _kit);
                _parties = new Party[hull.Crew.Teams.Count];
                _crew = new Person[hull.Crew.People.Count];
                for (int i = 0; i < _parties.Length; i++)
                {
                    var team = hull.Crew.Teams[i];
                    _parties[i] = new Party(team);
                    for (int j = 0; j < team.People.Count; j++)
                    {
                        var member = team.People[j];
                        // A refit can share the last tick of the old hull.
                        // Its fallen stay in the unit's service record, but
                        // have no physical station on this hull.
                        if (!member.Alive && member.Room < 0) continue;
                        _crew[member.Id - 1] = new Person(member, _parties[i]);
                    }
                }
            }

            internal void Sample(float time, float dt, float progress, bool cut,
                bool observe, bool effects, bool powered, bool domestic, int rotation, bool testLift, float clearance,
                bool shaftCutaway, OperationRoad road)
            {
                if (observe)
                {
                    foreach (var bay in _bays) bay.Observe(_hull);
                    ObserveDelivery();
                    foreach (var door in _doors) door.Observe();
                    bool change = _living.Schedule(rotation);
                    if (_tick != _hull.Tick || change)
                    {
                        SnapshotRoster();
                        _advance = 0;
                        _tick = _hull.Tick;
                    }
                    // Aiming the next salvo starts another clock at zero.
                    // Do not play the preceding stretcher trip backwards.
                    _advance = Mathf.Max(_advance, progress);
                }

                _living.Display(_parent, _kit, _steel, _sprites, dt, domestic, powered);
                _shaftCutaway = shaftCutaway;
                foreach (var hoist in _hoists)
                {
                    hoist.Ramp(road, _flat, powered, clearance, progress);
                    hoist.Sample(time, cut, observe, _advance, testLift, clearance, shaftCutaway, powered);
                }
                if (cut && !domestic && _inside == null) Open();
                foreach (var bay in _bays) bay.Fumes(this, time, cut, effects);
                if (_inside == null) return;
                if (powered) _kit.Tick(dt);
                if (!Visible(_inside, cut && !domestic)) return;
                _kit.Expose(time, effects);
                foreach (var bay in _bays) bay.Illuminate(this, time, powered, effects);
                foreach (var door in _doors) door.Sample(this);
                foreach (var machine in _machines) machine.Sample(this, powered);
                DisplayDelivery();
                foreach (var person in _crew) person?.Pose(this, time, _advance);
                foreach (var party in _parties) party.Work(this, time, effects);
            }

            private void Open()
            {
                _inside = Node(_parent, "Operation cutaway");
                ShowcaseRooms.OperationShell(_inside, _hull, _steel);
                var plant = _hull.Find(OpRole.Generator);
                foreach (var bay in _bays)
                {
                    var room = bay.Room;
                    var mount = _hull.Design?.Modern == true ? OpWeapons.For(room.Key, _hull.Design.BowWeapon) : null;
                    if (mount?.Height > 1 && room.Instance >= 0)
                    {
                        string component = (_hull.Rooms[room.Instance].Y - room.Y) switch
                        {
                            0 => ShowcaseInterior.SiloHead,
                            1 => ShowcaseInterior.SiloBody,
                            _ => ShowcaseInterior.SiloTail
                        };
                        for (int cell = 0; cell < room.Width; cell++)
                            _machines.Add(new Fitting(this, bay, component, cell, 1));
                        continue;
                    }
                    if (mount?.Turret == true || mount == null && _hull.Design != null && room.Role == OpRole.Turret)
                    {
                        Turret(bay, mount?.Key == 't');
                        continue;
                    }
                    switch (room.Role)
                    {
                        case OpRole.Hull:
                            bool cutout = plant != null && room.Y == plant.Y && room.Max.X == plant.Min.X ||
                                _hull.Design != null && AdjacentSwitchgear(room);
                            FillPassage(bay, cutout);
                            continue;
                        case OpRole.Shaft: continue;
                        case OpRole.Hangar:
                            FitBank(bay, ShowcaseInterior.ShutterId, room.Width);
                            if (!_hull.Tactical) continue;
                            break;
                    }
                    int at = 0;
                    while (at < room.Width)
                    {
                        var (id, native) = mount == null ? Asset(room, at) : BatteryAsset(mount, at, room.Width);
                        int cells = Math.Min(native, room.Width - at);
                        _machines.Add(new Fitting(this, bay, id, at, cells));
                        at += cells;
                    }
                }
                SetLayers(_inside, _inside.gameObject.layer);
            }

            private void FillPassage(Bay bay, bool cutout)
            {
                int count = bay.Room.Width - (cutout ? 1 : 0);
                if (cutout) _machines.Add(new Fitting(this, bay, null, count, 1));
                FitBank(bay, FirstMarchCatalog.AccessId, count);
            }

            private void FitBank(Bay bay, string id, int count)
            {
                for (int i = 0; i < count; i += 2)
                    _machines.Add(new Fitting(this, bay, id, i, Math.Min(2, count - i)));
            }

            private void Turret(Bay bay, bool siege)
            {
                // Place the access well below the trunnion, even on a grid
                // boundary. A siege turret reserves three adjacent feed rooms.
                float flank = (bay.Room.Width - 1) * .5f;
                if (siege)
                {
                    _machines.Add(new Fitting(this, bay, ConvoyEquipment.RelayId, 0, .5f));
                    _machines.Add(new Fitting(this, bay, ShowcaseInterior.HoistId, flank - 2, 1));
                    _machines.Add(new Fitting(this, bay, ShowcaseInterior.HoistId, flank - 1, 1));
                    _machines.Add(new Fitting(this, bay, ShowcaseInterior.HoistId, flank + 1, 1));
                    _machines.Add(new Fitting(this, bay, FirstMarchCatalog.AutomationId, flank + 2, 1));
                    _machines.Add(new Fitting(this, bay, ConvoyEquipment.RelayId, flank + 3, .5f));
                }
                else if (flank > 0)
                {
                    _machines.Add(new Fitting(this, bay, ConvoyEquipment.RelayId, 0, flank));
                    _machines.Add(new Fitting(this, bay, ConvoyEquipment.RelayId, flank + 1, flank));
                }
                _machines.Add(new Fitting(this, bay, ModuleDefinitionIds.CrewedTurretStation, flank, 1));
            }

            private static (string id, int cells) BatteryAsset(OpWeaponSpec mount, int at, int width)
            {
                if (mount.Bow && at == width - 1)
                    return (mount.Energy ? ModuleDefinitionIds.BeamWeaponPlatform :
                        ModuleDefinitionIds.ProjectileWeaponPlatform, 1);
                if (at > 0 && at % 2 == 0) return (FirstMarchCatalog.AutomationId, 1);
                return (mount.Energy ? ConvoyEquipment.BankId : ShowcaseInterior.HoistId, 1);
            }

            private bool AdjacentSwitchgear(OpRoom room)
            {
                foreach (var adjacent in _hull.Rooms)
                    if (adjacent.Role == OpRole.Generator && adjacent.Y == room.Y && adjacent.Min.X == room.Max.X)
                        return true;
                return false;
            }

            // Large rooms have a single gun well or loading platform, with
            // control racks and feed machinery occupying the other stations.
            private (string id, int cells) Asset(OpRoom room, int at)
            {
                switch (room.Role)
                {
                    case OpRole.Command: return (FirstMarchCatalog.HeadquartersId, 2);
                    case OpRole.Helm: return (FirstMarchCatalog.HelmId, 2);
                    case OpRole.Radio: return (FirstMarchCatalog.RadioId, 2);
                    case OpRole.Engine: return (FirstMarchCatalog.DriveId(_hull.Chassis), 2);
                    case OpRole.Generator: return (FirstMarchCatalog.GeneratorId, 2);
                    case OpRole.Fuel: return (FirstMarchCatalog.FuelId, 2);
                    case OpRole.Magazine: return _hull.Design == null
                        ? (ModuleDefinitionIds.StandardAmmoStorage, 2) : (ShowcaseInterior.LockerId, 2);
                    case OpRole.Hospital: return (FirstMarchCatalog.HospitalId, 2);
                    case OpRole.Pump: return (ConvoyEquipment.PumpId, 2);
                    case OpRole.Suppression: return (ShowcaseInterior.FoamId, 1);
                    case OpRole.Vent: return (FirstMarchCatalog.VentId, 2);
                    case OpRole.Workshop: return (ModuleDefinitionIds.StandardRepairBay, 2);
                    case OpRole.Battery: return (ConvoyEquipment.BankId, 2);
                    case OpRole.Feed: return (ShowcaseInterior.HoistId, 1);
                    case OpRole.Shield: return (ShowcaseInterior.ShieldId, 1);
                    case OpRole.Assault: return (ShowcaseInterior.ArmouryId, 2);
                    case OpRole.Engineers: return (ShowcaseInterior.ForgeId, 2);
                    case OpRole.Scouts: return (ShowcaseInterior.ScoutId, 2);
                    case OpRole.Hangar: return (ShowcaseInterior.MotorId, 1);
                    case OpRole.Scanner: return (at % 2 == 0 ? ShowcaseInterior.CollectorId : ShowcaseInterior.ResolverId, 1);
                    case OpRole.Radar when _hull.Tactical: return (ShowcaseInterior.RadarId, 1);
                    case OpRole.Gun when _hull.Design != null && room.Id == _hull.Bow.RoomId &&
                        !_hull.Bow.Light && at == room.Width - 1: return (ModuleDefinitionIds.BeamWeaponPlatform, 1);
                    case OpRole.Gun: return at == room.Width - 1
                        ? (ModuleDefinitionIds.ProjectileWeaponPlatform, 1) : (FirstMarchCatalog.AutomationId, 1);
                    case OpRole.Turret: return at == room.Width / 2
                        ? (ModuleDefinitionIds.CrewedTurretStation, 1) : (ConvoyEquipment.RelayId, 1);
                    case OpRole.Quarters: return (ModuleDefinitionIds.StandardCrewQuarters, 2);
                    case OpRole.Radar: return (ConvoyEquipment.RelayId, 1);
                    default: return (FirstMarchCatalog.AccessId, 1);
                }
            }

            private sealed class Fitting
            {
                private readonly Bay _room;
                private readonly string _id;
                private readonly float _span;
                private readonly DeckPanel _panel;
                private readonly int _slot;
                private readonly SpriteRenderer _art;
                private readonly Transform _running;
                private int _key = -1;

                internal Fitting(Interior view, Bay bay, string id, float at, float cells)
                {
                    _room = bay;
                    _id = id;
                    _span = cells;
                    _slot = (int)at;
                    var group = Node(view._inside, id == FirstMarchCatalog.AccessId ? "Operation passage" :
                        "Operation " + bay.Room.Role);
                    group.localPosition = Local(bay.Room.Min) + Vector2.right * (3 * at);
                    var plate = Node(group, "Station");
                    bool background = id == ShowcaseInterior.ShutterId;
                    plate.localPosition = new Vector3(1.5f * cells, 1, background ? .064f : .02f);
                    _art = plate.gameObject.AddComponent<SpriteRenderer>();
                    _art.sharedMaterial = view._sprites;
                    _art.sortingOrder = background ? 0 : 1;
                    _running = Node(group, "Live");
                    bool alternate = bay.Upper || at >= 2 || id == FirstMarchCatalog.AccessId &&
                        ((bay.Room.X + bay.Room.Y) & 1) != 0;
                    _panel = ShowcaseInterior.PanelFor(id, cells, alternate);
                    if (_panel != DeckPanel.None)
                        view._kit.MovingPanel(_running, view._steel, view._sprites, _panel, cells, id);
                }

                internal void Sample(Interior view, bool powered)
                {
                    bool live = powered && _room.Live;
                    bool stores = _room.Stocked || _room.Missiles > _slot;
                    if (_id == ShowcaseInterior.MotorId)
                    {
                        _art.enabled = _room.Parked(_slot);
                        if (!_art.enabled) return;
                        stores = _room.InRepair(_slot);
                    }
                    int key = _room.Condition + (live ? 1000 : 0) + (stores ? 2000 : 0) +
                        4000 * _room.Foam + 32000 * _room.Incandescence;
                    if (key == _key) return;
                    _key = key;
                    if (_panel != DeckPanel.None)
                    {
                        view._kit.DisplayPanel(_art, _panel, _span, _id ?? "operation.isolator",
                            live, stores, _room.Condition, _room.Incandescence, _room.Room.Id);
                        Visible(_running, live);
                        return;
                    }
                    _art.sprite = _id == ShowcaseInterior.FoamId
                        ? view._kit.FoamStation(_room.Foam, live)
                        : view._kit.SpecialBay(_id, live, stores);
                    _art.color = Color.Lerp(new Color(.37f, .29f, .23f), Color.white, _room.Condition * .01f);
                }
            }

            public void Dispose()
            {
                _living.Dispose();
                _kit.Dispose();
                _wardrobe.Dispose();
            }

            private readonly OperationWatch _living;
            internal int Resting => _living.Resting;
            internal string Habitat(int id) => _living.Habitat(id);
        }
    }
}
