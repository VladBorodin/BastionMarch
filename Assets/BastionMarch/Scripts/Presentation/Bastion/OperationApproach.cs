using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    // Geometry is positioned in strip metres, then rebased as a single unit
    // when the landscape wraps. A smoke screen stays at its launch point.
    internal sealed partial class OperationApproach : IDisposable
    {
        private readonly Transform _lane, _bank, _cloud;
        private readonly LongGunScout _own, _other;
        private readonly QuarryCrossing _crossing;
        private readonly LongGunEffects _effects;
        private readonly SpriteRenderer[] _smoke;
        private RangeIntelView _before;
        private bool _fromEast;
        private Transform _tray;
        private void Tray(OpPose hull,float lift)
        {
            var ramp=hull.Hull.Landing;
            bool needed=lift>0 && ramp.Room>=0 && hull.Hull.Rooms[ramp.Room].Role==OpRole.Hangar;
            if(!needed)
            {
                if(_tray!=null) Visible(_tray,false);
                return;
            }
            if(_tray==null)
            {
                var bed=new ShowcaseBatch();
                bed.Plate(-3.06f,-.176f,6.12f,.171f,-3.48f,0x353934);
                bed.Rect(-3.04f,-.041f,6.08f,.041f,-3.53f,0xa5a692);
                for(int j=0;j<20;j++)
                {
                    float x=-2.98f+.303f*j;
                    bed.Line(x,-.151f,x+.071f,-.064f,.079f,-3.54f,0xcc933e);
                }
                _tray=bed.Finish(_lane,"Garage transfer deck",_flat).transform;
            }
            Visible(_tray,true);
            _tray.localPosition=new Vector3((float)hull.World(hull.Hull.Rooms[ramp.Room].Center).X,lift,0);
        }


        internal OperationApproach(Transform root, Material steel, Material flat, Material sprites)
        {
            _lane = Node(root, "Operation field");
            _steel=steel;
            _flat=flat;
            _sprites=sprites;
            _own = new LongGunScout(_lane, steel, flat, sprites, false, printed: true);
            _other = new LongGunScout(_lane, steel, flat, sprites, true, printed: true);
            _bank = Node(_lane, "Crossing approaches");
            var quays = Node(_bank, "Bridge origin");
            quays.localPosition = new Vector3(OpField.GapWest - (float)RangeIntel.GapWest, 0, 0);
            _crossing = new QuarryCrossing(quays, steel, flat, sprites);
            foreach (var wall in OpField.Cover)
                Parapet(wall, flat);
            _cloud = Node(_lane, "Smoke screen");
            _effects = new LongGunEffects(_cloud, sprites, turbulent: true);
            _smoke = _effects.Pool(_cloud, 70, Mask.Smoke, 11);
        }

        internal void Reset()
        {
            if (!_lane.gameObject.activeSelf && _before == null) return;
            _before = null;
            _fromEast = false;
            _own.Sample(null, 0, false);
            _other.Sample(null, 0, false);
            Visible(_lane, false);
        }

        internal void Before(RangeIntelView previous) => _before = previous;

        internal void Sample(OperationEngagement battle, float phase, float time, float origin,
            float focus, bool effects, RangeIntelView bulletin, float? own, float? other, BastionOperation game)
        {
            Visible(_lane, true);
            _lane.localPosition = new Vector3(origin, 0);
            var view = battle.Intel;
            FieldDetail(game,focus,time,own,other);
            const float viewport = 180;
            _own.Mission(view.Mission, view.Dismounted, view.BuildWork > 0 && !view.BridgeKnown);
            _other.Mission(bulletin.EnemyMission ?? EngineerMission.Scout, bulletin.EnemyDismounted,
                bulletin.BridgeWork > 0 && !bulletin.BridgeKnown && bulletin.EnemyPatrolX == OpField.GapEast + 3);
            float lift=own.HasValue ? game.PatrolLift(out _) : 0;
            Tray(battle.WestPose,lift);
            _own.Sample(own.HasValue && Mathf.Abs(own.Value - focus) < viewport ? own : null,
                time, view.Patrol == ScoutStatus.Returning, lift);
            _other.Sample(other.HasValue && Mathf.Abs(other.Value - focus) < viewport ? other : null,
                time, false);
            if (!view.BridgeKnown)
            {
                if (view.BuildWork > 0) _fromEast = false;
                else if (view.BridgeWork > 0 && view.EnemyPatrolX == OpField.GapEast + 3) _fromEast = true;
            }
            if (Visible(_bank, Mathf.Abs(focus - OpField.Length / 2f) < viewport + 26))
            {
                float current = view.BridgeWork;
                float work = _before == null ? current : Mathf.Lerp(_before.BridgeWork, current, phase);
                var mission = _fromEast ? view.EnemyMission : view.Mission;
                _crossing.Sample(work / RangeIntel.BridgePhases, _fromEast, time,
                    mission is EngineerMission.Foot or EngineerMission.Carrier);
            }
            bool lit = effects && view.SmokeLeft > 0 && view.SmokeX.HasValue &&
                Mathf.Abs((float)view.SmokeX.Value - focus) < viewport + (float)OpField.SmokeRadius;
            if (!Visible(_cloud, lit)) return;
            _cloud.localPosition = new Vector3((float)view.SmokeX.Value, 0, -2);
            float age = OpField.SmokePhases - view.SmokeLeft + phase;
            float density = Mathf.SmoothStep(0, 1, age * 2) *
                Mathf.SmoothStep(.15f, 1, (OpField.SmokePhases - age) * .75f);
            for (int i = 0; i < _smoke.Length; i++)
            {
                float r = Mathf.Repeat(time * (.073f + .003f * (i % 7)) + .618f * i, 1);
                float y = .4f + 13.5f * r;
                float x = (2 * Mathf.Repeat(.437f * i, 1) - 1) * (float)OpField.SmokeRadius +
                    r * 2.4f * Mathf.Cos(i * 2.13f + time * .3f);
                float a = Mathf.Sin(r * Mathf.PI) * density;
                float grey = .39f + .21f * r + .02f * (i % 6);
                Draw(_smoke[i], new Vector2(x, y), i * 19 + 53 * r, 13 + 19 * r, 8 + 14 * r,
                    new Color(grey, grey + .02f, grey, .56f * a));
            }
        }

        private void Parapet(OpObstacle wall, Material material)
        {
            var b = new ShowcaseBatch();
            float w = (float)wall.Width, h = (float)wall.Height;
            b.Rect(0, -.26f, w, h + .26f, 2.9f, 0x3c3935);
            b.Rect(.07f, .05f, w - .14f, h - .18f, 2.8f, 0x746e60);
            b.Rect(.02f, h - .27f, w - .04f, .24f, 2.7f, 0x9d8e74);
            for (int i = 0; i < 5; i++)
            {
                float y = .25f + i * .58f;
                b.Rect(.08f, y, w - .16f, .055f, 2.67f, 0x443c32);
                b.Rect(.08f, y + .066f, w - .16f, .027f, 2.66f, 0x8b806e);
            }
            for (int i = 0; i < 3; i++)
            {
                float x = .22f + i * (w - .66f) * .5f;
                b.Rect(x, -.12f, .22f, h + .12f, 2.63f, 0x373a35);
                b.Rect(x, 0, .05f, h - .06f, 2.61f, 0x9c835f);
                for (int k = 0; k < 4; k++)
                    b.Disc(x + .1f, .6f + .8f * k, .046f, .046f, 2.59f, 0xc3aa86, 7);
            }
            b.Rect(.54f, h - .92f, w - 1.08f, .46f, 2.58f, 0x272d2c);
            for (int i = 0; i < 6; i++)
                b.Line(.54f + .47f * i, h - .88f, .86f + .47f * i, h - .49f, .16f, 2.56f, 0xd79942);
            b.Finish(_bank, "Firing parapet", material).transform.localPosition = new Vector3((float)wall.Left, 0);
        }

        public void Dispose()
        {
            _own.Dispose();
            _other.Dispose();
            _crossing.Dispose();
            _effects.Dispose();
            _bursts?.Dispose();
        }
    }
}
