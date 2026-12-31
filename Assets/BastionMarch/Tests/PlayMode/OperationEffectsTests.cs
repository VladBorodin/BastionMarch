#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed partial class OperationSurfaceTests
    {
        private void Focus(Transform root, float x, float y, float halfHeight)
        {
            var c = View.ViewCamera;
            var at = root.TransformPoint(x, y, 0);
            c.transform.position = new Vector3(at.x, at.y, c.transform.position.z);
            c.orthographicSize = halfHeight;
        }

        private IEnumerator Frame(string path, string name, Transform root, float x, float y, float radius)
        {
            var canvas = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            var c = View.ViewCamera;
            var previous = c.transform.position;
            float size = c.orthographicSize;
            float speed = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                foreach (var v in canvas) v.enabled = false;
                Focus(root, x, y, radius);
                var eye = c.transform.position;
                yield return ShowcaseRecording.Frame(c, path, name, 1600, 900);
                Assert.That(c.orthographicSize, Is.EqualTo(radius).Within(.001f), name);
                Assert.That(Vector3.Distance(eye, c.transform.position), Is.LessThan(.001f), name);
            }
            finally
            {
                Time.timeScale = speed;
                c.transform.position = previous;
                c.orthographicSize = size;
                foreach (var v in canvas) if (v) v.enabled = true;
            }
        }

        private void LayGun()
        {
            Press("station0");
            Press("elevation");
            Press("elevation");
            Canvas.ForceUpdateCanvases();
            var line = View.GetComponentsInChildren<RectTransform>().Single(x => x.name == "Fire line");
            View.PointAt(RectTransformUtility.WorldToScreenPoint(View.ViewCamera,
                line.TransformPoint(Rect.NormalizedToPoint(line.rect, new Vector2(.37f, .8f)))));
        }

        private OpScar Breach()
        {
            var h = View.Hull;
            var target = new OpPose(h, 1700, true);
            var point = target.World(new OpPoint(h.Width - 2, 1.65));
            var gun = OperationHull.Front(OpFrame.Gravity);
            var source = new OpPose(gun, 1500, false, point.Y - gun.Bow.Pivot.Y);
            var path = OperationBallistics.Aim(source, point, RangeWeapon.Laser, field: true, station: gun.Bow);
            Assert.That(path.Valid, Is.True, path.Error);
            for (int i = 0; i < 12; i++)
            {
                var hit = OperationBallistics.Trace(path, 0, target, true);
                OperationBallistics.Apply(h, hit, path.Weapon);
                var site = h.Scars.LastOrDefault(s => s.External && s.Open && s.RoomId >= 0);
                if (site == null) continue;
                h.Damage(h.Rooms[site.RoomId], 0, fire: 5);
                return site;
            }
            Assert.Fail("Test beam did not penetrate the bow");
            return null;
        }

        [UnityTest]
        public IEnumerator DischargeLightsBarrelThenLeavesDetachedGasAndColdPrint()
        {
            string path = Evidence("Battery");
            float oldRate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("front");
                Press("ai");
                Press("depart");
                Burn(0);
                var point = Wound.transform.localPosition;
                var pivot = View.Hull.TurretPivot;
                float px = (float)pivot.X, py = (float)pivot.Y;
                yield return Frame(path, "01-heat", Body, point.x, point.y, 1.32f);
                Press("arrive");
                Press("weapons");
                Press("v1");
                LayGun();
                Press("execute");
                var steel = Body.Find("Operation side armour/Operation pressure shell").GetComponent<Renderer>().sharedMaterial;
                var relief = steel.GetTexture("_Relief") as Texture2D;
                Assert.That(relief && !relief.isReadable, Is.True);
                for (int i = 0; i < 180 && steel.GetVector("_Discharge").w <= .1f; i++)
                    View.AdvancePlayback(.04);
                var flash = steel.GetVector("_Discharge");
                Assert.That(flash.w, Is.GreaterThan(.1f));
                var shot = Body.Find("Operation effects/Operation muzzle drift");
                Assert.That(shot.gameObject.activeInHierarchy, Is.True);
                yield return Frame(path, "02-fire", Body, px + 3.65f, py + 4.68f, 7.59f);
                View.AdvancePlayback(.61);
                Assert.That(steel.GetVector("_Discharge").w, Is.Zero);
                Assert.That(shot.GetComponentsInChildren<SpriteRenderer>().Any(r => r.enabled), Is.True);
                yield return Frame(path, "03-gas", Body, px + 3.65f, py + 4.68f, 7.59f);
                View.AdvancePlayback(10);
                Assert.That(shot.gameObject.activeSelf, Is.False);
                var scar = Wound.transform.localPosition;
                yield return Frame(path, "04-cold", Body, scar.x, scar.y, 1.32f);
                Assert.That(steel.GetTexture("_Relief"), Is.SameAs(relief));
                Assert.That(View.Hull.Scars[0].Heat, Is.Zero);
                Press("recce");
                var patrol = View.GetComponentsInChildren<Transform>().Single(v => v.name == "Long gun scout");
                var parts = patrol.GetComponentsInChildren<SpriteRenderer>().Where(r => r.name == "Operation scout print").ToArray();
                Assert.That(parts.Length, Is.EqualTo(View.Order.Kit == EngineerMission.BridgeLayer ? 8 : 7));
                Assert.That(parts.Select(p => p.sprite.texture).Distinct().Count(), Is.EqualTo(1));
                yield return Frame(path, "05-recon", patrol, 0, 1.3f, 2.26f);
            }
            finally { Time.timeScale = oldRate; }
        }

        [UnityTest]
        public IEnumerator OnlyOpenPlateVentsFireAndScreenEffectsNeverChangeDamage()
        {
            var path = Evidence("Breach");
            float oldRate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("front");
                Press("ai");
                Press("depart");
                Press("arrive");
                var site = Breach();
                View.AdvancePlayback(.4);
                int count = View.Hull.Scars.Count;
                var vent = Body.Find("Operation effects/Operation vent 0");
                Assert.That(vent.GetComponentsInChildren<SpriteRenderer>().Any(r => r.name == "Long gun Flame" && r.enabled), Is.True);
                yield return Frame(path, "01-breach", Body, (float)site.Point.X - 1.21f, (float)site.Point.Y + .72f, 3.1f);
                Press("frontViewfx");
                Assert.That(vent.gameObject.activeInHierarchy, Is.False);
                Press("frontViewfx");
                Assert.That(vent.gameObject.activeInHierarchy, Is.True);
                Press("frontView1");
                Assert.That(vent.gameObject.activeInHierarchy, Is.False);
                Assert.That(View.Hull.Scars.Count, Is.EqualTo(count));
                Assert.That(site.Open, Is.True);
                Assert.That(View.Hull.Rooms[site.RoomId].Fire, Is.EqualTo(5));
            }
            finally { Time.timeScale = oldRate; }
        }

        [UnityTest]
        public IEnumerator DestroyedPostLeavesOnlyItsBrokenSeatOnTheDeck()
        {
            Press("front");
            Press("ai");
            Press("depart");
            for (int i = 0; i < 16 && View.Hull.Roof.Hp > 0; i++) Burn(0);
            Assert.That(View.Hull.Roof.Hp, Is.Zero);
            Assert.That(Body.Find("Operation turret").gameObject.activeSelf, Is.False);
            Assert.That(Body.Find("Operation wreck 0/Twisted seat").gameObject.activeInHierarchy, Is.True);
            Assert.That(Body.Find("Operation station 4").gameObject.activeInHierarchy, Is.True);
            Assert.That(Wound.enabled, Is.False);
            var p = View.Hull.TurretPivot;
            yield return Frame(Evidence("Remnant"), "01-out", Body, (float)p.X + 2.45f, (float)p.Y - .3f, 4.25f);
            Press("arrive");
            Assert.That(Body.Find("Operation turret").gameObject.activeSelf, Is.False);
            Assert.That(Body.Find("Operation wreck 0").gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator CarrierAndSappersShareAnArticulatedSpriteSheet()
        {
            Press("front");
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("recce");
            for (int i = 0; i < 4 && View.Order.Kit != EngineerMission.Carrier; i++) Press("unit");
            Assert.That(View.Order.Kit, Is.EqualTo(EngineerMission.Carrier));
            Press("execute");
            View.AdvancePlayback(.63);
            var team = View.GetComponentsInChildren<Transform>().Single(x => x.name == "Engineer detachment");
            var figures = team.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.That(figures.Length, Is.EqualTo(6 + 3 * 11));
            Assert.That(figures.Select(p => p.sprite.texture).Distinct().Count(), Is.EqualTo(1));
            Assert.That(team.GetComponentsInChildren<MeshRenderer>(true), Is.Empty);
            var wheel = team.GetComponentsInChildren<Transform>().Single(v => v.name == "Armoured hub 0");
            var before = wheel.localRotation;
            View.AdvancePlayback(.14);
            Assert.That(Quaternion.Angle(before, wheel.localRotation), Is.GreaterThan(.1f));
            yield return Frame(Evidence("Carrier"), "01-carrier", team, 0, 1, 2.3f);
        }

        // Opt-in footage, produced from the same view as the regular tests.
        // No movie codecs, test-only controls or damage presets in the player.
        [UnityTest]
        public IEnumerator MarchBatteryAndDamageTour()
        {
            string path = Evidence("ArmourFilm");
            var canvas = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            float speed = Time.timeScale;
            void Hud(bool visible)
            {
                foreach (var c in canvas) if (c) c.enabled = visible;
            }
            try
            {
                Time.timeScale = 0;
                Press("front");
                Press("ai");
                Press("depart");
                var hull = Body;
                float px = (float)View.Hull.TurretPivot.X, py = (float)View.Hull.TurretPivot.Y;
                float cx = (float)View.Hull.Width * .5f;
                Vector3 lip = default;
                OpScar site = null;
                Transform vehicle = null;
                void Tick(int f)
                {
                    float t = f / 30f;
                    float Ramp(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
                    switch (f)
                    {
                        case 180: Hud(true); Press("drive1"); Hud(false); break;
                        case 300: Hud(true); Press("drive0"); Burn(0); lip = Wound.transform.localPosition; Hud(false); break;
                        case 366:
                            Hud(true); Press("arrive"); Press("weapons"); Press("v1"); LayGun(); Press("execute");
                            hull = Body; Hud(false); break;
                        case 522:
                            Hud(true); View.AdvancePlayback(10); Press("recce"); Hud(false);
                            vehicle = View.GetComponentsInChildren<Transform>().Single(r => r.name == "Long gun scout");
                            break;
                        case 582: Hud(true); Press("vehicle"); site = Breach(); Hud(false); break;
                        case 642:
                            Hud(true); Press("frontView1");
                            View.Hull.Damage(View.Hull.Find(OpRole.Generator), 0, fire: 4);
                            Hud(false); break;
                    }
                    View.AdvancePlayback(1d / (30 * View.Speed));
                    if (f < 180)
                    {
                        float u = Ramp(1.43f, 5.37f);
                        Focus(hull, Mathf.Lerp(cx - 2, px + 2.9f, u), Mathf.Lerp(4, py + 1.4f, u),
                            Mathf.Lerp(cx * .72f, 5.73f, u));
                    }
                    else if (f < 300)
                        Focus(hull, 10.1f + 5.05f * Ramp(6, 10), 1.04f, 3.74f - 1.51f * Ramp(6, 10));
                    else if (f < 366)
                        Focus(hull, lip.x, lip.y, 1.48f + 1.28f * Ramp(10.24f, 12.2f));
                    else if (f < 522)
                        Focus(hull, px + 3.63f, py + 4.68f, 7.59f);
                    else if (f < 582) Focus(vehicle, 0, 1.29f, 2.39f);
                    else if (f < 642)
                        Focus(hull, (float)site.Point.X - 1.31f, (float)site.Point.Y + .54f, 2.86f);
                    else Focus(hull, 15 - 2.1f * Ramp(21.4f, 24), 1, 2.13f + Ramp(21.4f, 24) * 1.55f);
                }
                if (System.Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_STEEL") == "1")
                    yield return ShowcaseRecording.Record(View.ViewCamera, System.IO.Path.Combine(path, "Grom.mp4"), 24,
                        () => Hud(false), Tick);
                else
                {
                    Hud(false);
                    for (int i = 0; i < 720; i++)
                    {
                        Tick(i);
                        if (i % 90 == 0) yield return null;
                    }
                }
                Assert.That(View.Hull.Roof.Fired, Is.Positive);
                Assert.That(View.Cutaway && site.Open && vehicle, Is.True);
            }
            finally
            {
                Hud(true);
                Time.timeScale = speed;
            }
        }

    }
}
#endif
