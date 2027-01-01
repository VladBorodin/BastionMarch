using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>A side elevation in hull metres. The caller owns pose, optics,
    /// phase interpolation, aim and projectile paths. A remote model never
    /// allocates a cutaway or samples the opposing crew and compartment states.</summary>
    internal sealed partial class OperationModel : IDisposable
    {
        internal Transform Root { get; }
        private readonly OperationHull _hull;
        private readonly OpRoom _generator;
        private readonly bool _owner;
        private readonly Material _steel, _flat, _sprites;
        private readonly ShowcaseExterior.OperationSkin _skin;
        private readonly ShowcaseExterior.OperationBogie _bogie;
        private readonly ShowcaseExterior.OperationWeapons _arms;
        private readonly LongGunEffects _effects;
        private readonly HullMarks _marks;
        private Interior _rooms;
        private bool _powered = true, _radio = true, _turret = true, _gun = true;
        private bool _started, _canEmit;
        private float _time, _distance, _speed;

        internal OperationModel(Transform parent, OperationHull hull, bool owner, Material steel, Material flat,
            Material sprites)
        {
            _hull = hull;
            _owner = owner;
            if (owner) _generator = hull.Find(OpRole.Generator);
            _steel = new Material(steel) { hideFlags = HideFlags.DontSave, name = "Operation laminated steel" };
            _flat = flat;
            _sprites = sprites;
            Root = Node(parent, owner ? "Operation hull" : "Operation silhouette");
            _effects = new LongGunEffects(Node(Root, "Operation effects"), sprites, turbulent: true);
            _skin = new ShowcaseExterior.OperationSkin(Root, hull, owner, _steel, flat, _effects);
            _bogie = new ShowcaseExterior.OperationBogie(Root, hull, _steel, flat, sprites);
            _arms = new ShowcaseExterior.OperationWeapons(Root, hull, _steel, flat, _effects);
            _marks = new HullMarks(Root, hull, owner, flat, _effects, _arms, _skin, _bogie.Chassis);
            if (owner && hull.Shields.Count != 0) _fieldArt = new FieldArt(_effects, hull);
            var battery = new Vector4((float)hull.TurretPivot.X, (float)hull.Height, 0, 0);
            if (hull.Design?.Modern == true)
            {
                battery.x = -100;
                foreach (var post in hull.Posts)
                {
                    if (post.InBow || !post.Spec.Turret) continue;
                    battery.x = (float)post.Pivot.X;
                    battery.y = (float)(post.Pivot.Y - post.Spec.Elevation);
                    break;
                }
            }
            _steel.SetVector("_Battery", battery);
            SetLayers(Root, Root.gameObject.layer);
        }

        internal void Before() => _arms.Before();

        // Mechanical time and the visibility gate are independent. Changing
        // language or looking inside never turns the current hit into a new one.
        internal void Sample(float time, float distance, float turretDegrees, float gunDegrees, float turretAge,
            float gunAge, RangeWeapon direct, bool cutaway, bool effects, float progress = 1,
            bool observe = true, bool animateNew = true, float clearance = 2, float pitch = 0,
            OperationRoad road = null, bool domestic = false, int rotation = -1, bool testLift = false,
            bool shaftCutaway = false, float swing = 1, float? shotProgress = null)
        {
            if (_effects.Disposed || Root == null) return;
            cutaway &= _owner && (observe || _rooms != null);
            float dt = _started ? Mathf.Max(0, time - _time) : 0;
            float travel = _started ? distance - _distance : 0;
            if (dt > 0) _speed = travel / dt;
            _started = true;
            _canEmit = effects && observe && animateNew;
            _time = time;
            _distance = distance;
            Visible(_effects.Body, effects);

            if (observe)
            {
                if (_owner) _powered = _hull.Design != null ? _hull.Powered : _generator.Active && _hull.Fuel > 0;
                _turret = _hull.TurretHp > 0;
                _gun = _hull.GunHp > 0;
                _radio = _hull.MastUpright;
            }

            var inverse = Root.worldToLocalMatrix;
            _steel.SetVector("_Across", inverse.GetRow(0));
            _steel.SetVector("_Up", inverse.GetRow(1));
            _steel.SetVector("_Hull", new Vector4((float)_hull.Width, (float)_hull.Height,
                _skin.Relief ? 1 : 0, cutaway ? 0 : 1));
            _bogie.Sample(distance, travel, _speed, dt, _powered, effects, clearance, pitch, road);
            _skin.Sample(time, cutaway, _powered && road?.Boost != true, _radio, effects, observe);
            Doors(cutaway,clearance,progress);
            _arms.Sample(turretDegrees, gunDegrees, turretAge, gunAge, direct, _turret, _gun, effects);
            // The drive and hoists move throughout the phase. Each carriage
            // begins recoil only when the battery has finished traversing.
            _arms.SampleAuxiliary(shotProgress ?? progress, swing, observe, animateNew, effects,
                ref turretAge, ref gunAge, ref direct);
            if (observe)
            {
                _marks.Observe(time, animateNew && effects);
                if (_hull.DetailedMounts) _arms.ShowLosses(Root, _hull, _steel);
                ObserveHeat();
            }
            _marks.Sample(time, cutaway, effects);
            _fieldArt?.Sample(time, observe, _canEmit, effects);
            Atmosphere(time, !cutaway, effects, turretAge, gunAge, direct);
            if (_owner && _rooms == null && observe)
                _rooms = new Interior(Root, _hull, _steel, _flat, _sprites, _effects);
            _rooms?.Sample(time, dt, progress, cutaway, observe, effects, _powered && road?.Boost != true,
                cutaway && domestic, rotation, testLift, clearance, shaftCutaway, road);
        }

        internal int Resting => _rooms?.Resting ?? 0;
        internal string Habitat(int id) => _rooms?.Habitat(id);

        // A round passing through an existing opening may leave no new
        // mark. The caller supplies only confirmed, observed local contacts.
        internal void Contact(OpPoint point, OpPoint direction, RangeWeapon weapon, float time)
        {
            if (!_canEmit || _effects.Disposed || Root == null) return;
            _marks.Contact(Local(point), Local(direction).normalized, weapon, time);
        }

        private static void SetLayers(Transform root, int layer)
        {
            if (root.gameObject.layer != layer) root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++) SetLayers(root.GetChild(i), layer);
        }

        private static Vector2 Local(OpPoint p) => new((float)p.X, (float)p.Y);
        private static Quaternion Angle(float degrees) => Quaternion.AngleAxis(degrees, Vector3.forward);

        public void Dispose()
        {
            if (_effects.Disposed) return;
            _rooms?.Dispose();
            _fieldArt?.Dispose();
            _marks.Dispose();
            Release(Footprint);
            _bogie.Dispose();
            _effects.Dispose();
            Release(_steel);
            Release(_skin.Relief);
            if (Root == null) return;
            Visible(Root, false);
            foreach (var filter in Root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.name.StartsWith("Showcase ", StringComparison.Ordinal)) continue;
                filter.sharedMesh = null;
                Release(mesh);
            }
            Release(Root.gameObject);
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
