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
            private readonly Party[] _parties;
            private readonly Person[] _crew;
            private Transform _inside;
            private int _tick = -1;
            private float _advance;
            private bool _stores;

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
                for (int i = 0; i < _bays.Length; i++) _bays[i] = new Bay(hull.Rooms[i]);
                _doors = new Door[hull.Walls.Count];
                for (int i = 0; i < _doors.Length; i++) _doors[i] = new Door(hull.Walls[i]);
                _living = new OperationWatch(hull);
                _parties = new Party[hull.Crew.Teams.Count];
                _crew = new Person[hull.Crew.People.Count];
                for (int i = 0; i < _parties.Length; i++)
                {
                    var team = hull.Crew.Teams[i];
                    _parties[i] = new Party(team);
                    for (int j = 0; j < team.People.Count; j++)
                    {
                        var member = team.People[j];
                        _crew[member.Id - 1] = new Person(member, _parties[i]);
                    }
                }
            }

            internal void Sample(float time, float dt, float progress, bool cut,
                bool observe, bool effects, bool powered, bool domestic, int rotation)
            {
                if (observe)
                {
                    _stores = _hull.Shells > 0;
                    foreach (var bay in _bays) bay.Observe();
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
                if (cut && !domestic && _inside == null) Open();
                foreach (var bay in _bays) bay.Fumes(this, time, cut, effects);
                if (_inside == null) return;
                if (powered) _kit.Tick(dt);
                if (!Visible(_inside, cut && !domestic)) return;
                foreach (var bay in _bays) bay.Illuminate(this, time, powered, effects);
                foreach (var door in _doors) door.Sample(this);
                foreach (var machine in _machines) machine.Sample(this, powered, _stores);
                foreach (var person in _crew) person.Pose(this, time, _advance);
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
                    switch (room.Role)
                    {
                        case OpRole.Hull:
                            if (room.Width == 1 && room.Y == plant.Y && room.Max.X == plant.Min.X)
                                _machines.Add(new Fitting(this, bay, null, 1, 0, 1));
                            continue;
                        case OpRole.Shaft:
                        case OpRole.Hangar: continue;
                    }
                    int at = 0;
                    while (at < room.Width)
                    {
                        var (id, native) = Asset(room, at);
                        int cells = Math.Min(native, room.Width - at);
                        _machines.Add(new Fitting(this, bay, id, native, at, cells));
                        at += cells;
                    }
                }
                SetLayers(_inside, _inside.gameObject.layer);
            }

            // Large rooms have a single gun well or loading platform, with
            // control racks and feed machinery occupying the other stations.
            private (string id, int cells) Asset(OpRoom room, int at)
            {
                switch (room.Role)
                {
                    case OpRole.Command: return (FirstMarchCatalog.HeadquartersId, 2);
                    case OpRole.Helm: return (FirstMarchCatalog.HelmId, 2);
                    case OpRole.Radio: return (FirstMarchCatalog.RadioId, 1);
                    case OpRole.Engine: return (FirstMarchCatalog.DriveId(_hull.Chassis), room.Width);
                    case OpRole.Generator: return (FirstMarchCatalog.GeneratorId, 2);
                    case OpRole.Fuel: return (FirstMarchCatalog.FuelId, 2);
                    case OpRole.Magazine: return (ModuleDefinitionIds.StandardAmmoStorage, 2);
                    case OpRole.Hospital: return (FirstMarchCatalog.HospitalId, 2);
                    case OpRole.Pump: return (ConvoyEquipment.PumpId, 1);
                    case OpRole.Vent: return (FirstMarchCatalog.VentId, 2);
                    case OpRole.Workshop: return (ModuleDefinitionIds.StandardRepairBay, 2);
                    case OpRole.Battery: return (ConvoyEquipment.BankId, 1);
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
                private readonly int _native;
                private readonly SpriteRenderer _art;
                private readonly Transform _running;
                private Transform _idle;
                private int _key = -1;

                internal Fitting(Interior view, Bay bay, string id, int native, int at, int cells)
                {
                    _room = bay;
                    _id = id;
                    _native = native;
                    var group = Node(view._inside, "Operation " + bay.Room.Role);
                    group.localPosition = Local(bay.Room.Min) + Vector2.right * (3 * at);
                    group.localScale = new Vector3(cells / (float)native, 1, 1);
                    var plate = Node(group, "Station");
                    plate.localPosition = new Vector3(1.5f * native, 1, .02f);
                    _art = plate.gameObject.AddComponent<SpriteRenderer>();
                    _art.sharedMaterial = view._sprites;
                    _art.sortingOrder = 1;
                    _running = Node(group, "Live");
                    if (id != null) view._kit.AddMarchMotion(_running, id, Vector2.zero, view._sprites, true);
                }

                internal void Sample(Interior view, bool powered, bool stores)
                {
                    bool live = powered && _room.Live;
                    int key = _room.Condition + (live ? 1000 : 0) + (stores ? 2000 : 0);
                    if (key == _key) return;
                    _key = key;
                    _art.sprite = _id switch
                    {
                        null => view._kit.IsolationPanel(live),
                        ModuleDefinitionIds.StandardAmmoStorage => view._kit.Get(_id, _native, live, stores),
                        _ => view._kit.MarchEquipment(_id, _native, live)
                    };
                    _art.color = Color.Lerp(new Color(.37f, .29f, .23f), Color.white, _room.Condition * .01f);
                    if (_running.childCount == 0) return;
                    Visible(_running, live);
                    if (!live && !_idle)
                    {
                        _idle = Node(_running.parent, "Isolated");
                        view._kit.AddMarchMotion(_idle, _id, Vector2.zero, view._sprites, false);
                        SetLayers(_idle, _idle.gameObject.layer);
                    }
                    if (_idle) Visible(_idle, !live);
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
