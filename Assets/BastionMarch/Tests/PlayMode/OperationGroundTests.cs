#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationGroundTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Part(string name) =>
            View.GetComponentsInChildren<Transform>().Single(node => node.name == name);
        private Camera Camera => View.ViewCamera;
        private Transform Hull => Part("Operation hull");
        private float Width => (float)View.Hull.Width;
        private void Step(double phases) => View.AdvancePlayback(phases * View.PhaseDuration / View.Speed);

        private IEnumerator Photograph(string folder, string id, Vector2 centre, float radius)
        {
            var camera = Camera;
            Vector3 position = camera.transform.position;
            float size = camera.orthographicSize;
            var hud = View.GetComponentsInChildren<Canvas>().Where(c => c.enabled).ToArray();
            try
            {
                foreach (var panel in hud) panel.enabled = false;
                camera.transform.position = new Vector3(centre.x, centre.y, position.z);
                camera.orthographicSize = radius;
                yield return ShowcaseRecording.Frame(camera, folder, id, 1600, 900);
            }
            finally
            {
                camera.transform.position = position;
                camera.orthographicSize = size;
                foreach (var panel in hud) if (panel) panel.enabled = true;
            }
        }

        private MeshFilter[] Surveys()
        {
            var strips = View.GetComponentsInChildren<MeshFilter>().Where(f => f.name == "Survey")
                .OrderBy(f => f.transform.position.x).ToArray();
            Assert.AreEqual(2, strips.Length);
            var a = strips[0].GetComponent<MeshRenderer>();
            var b = strips[1].GetComponent<MeshRenderer>();
            Assert.That(a.bounds.max.x, Is.EqualTo(b.bounds.min.x).Within(.002f));
            Assert.That(a.sharedMaterial.GetTexture("_Footprint"), Is.SameAs(b.sharedMaterial.GetTexture("_Footprint")));
            Assert.AreEqual(a.sharedMaterial.GetVector("_HullAxis"), b.sharedMaterial.GetVector("_HullAxis"));
            Assert.AreEqual(a.sharedMaterial.GetVector("_SurveyFrame"), b.sharedMaterial.GetVector("_SurveyFrame"));
            Assert.AreEqual(Width, a.sharedMaterial.GetVector("_SurveyFrame").y);
            return strips;
        }

        // Inspect the actual image below the tread. The old seam at the
        // edge of a strip could lose an entire half of the contact shadow.
        private static void CheckSeam(string path)
        {
            var frame = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(frame.LoadImage(File.ReadAllBytes(Path.Combine(path, "02-contact.png"))));
                float Sample(int start)
                {
                    float total = 0;
                    for (int x = start; x < start + 16; x++)
                    for (int y = 445; y < 455; y++)
                        total += ((Color32)frame.GetPixel(x, y)).g;
                    return total / 160;
                }
                float left = Sample(784), right = Sample(800);
                Assert.That(left, Is.LessThan(64), "Unshaded ground to the left of the join");
                Assert.That(right, Is.LessThan(64), "Unshaded ground to the right of the join");
                Assert.That(Mathf.Abs(left - right), Is.LessThan(18), "Hard edge across a continuous belt");
            }
            finally { Object.Destroy(frame); }
        }

        [UnityTest]
        public IEnumerator PassengerAndVehicleUseDifferentRealExits()
        {
            float rate=Time.timeScale;
            try
            {
                Time.timeScale=0;
                var path=Evidence("LandingDetail");
                Press("commissionStock");
                Press("ai");
                Press("depart");
                Press("arrive");
                Press("clock");
                while(View.Order.Phases>1) Press("shorter");
                Press("vehicle");
                Press("v1");
                foreach(var kit in new[]{EngineerMission.Carrier,EngineerMission.Foot})
                {
                    bool foot=kit==EngineerMission.Foot;
                    Press("recce");
                    for(int i=0;i<4 && View.Order.Kit!=kit;i++) Press("unit");
                    Assert.AreEqual(kit,View.Order.Kit);
                    Press("searchArea");
                    Press("vehicle");
                    for(int i=0;i<4 && !View.Hull.Landing.Open;i++)
                    {
                        Press("execute");
                        float sample=!foot && View.Hull.Landing.Open ? .28f : .5f;
                        Step(sample);
                        var ramp=View.Hull.Landing;
                        if(ramp.Stage is OpLandingStage.Opening or OpLandingStage.Open)
                        {
                            var bay=View.Hull.Rooms[ramp.Room];
                            Assert.AreEqual(foot ? OpRole.Shaft : OpRole.Hangar,bay.Role);
                            Vector2 exit=Hull.TransformPoint((float)bay.Center.X,0,0);
                            string name=foot ? "03-keel" : "01-bay";
                            if(ramp.Open)
                            {
                                name=foot ? "04-team" : "02-carrier";
                                var feet=Part("Long gun scout");
                                if(foot) Assert.That(feet.position.y,Is.Zero.Within(.01f));
                                else
                                {
                                    var platform=Part("Garage transfer deck");
                                    Assert.That(feet.position.x,Is.EqualTo(platform.position.x).Within(.01f));
                                    Assert.That(feet.position.y,Is.EqualTo(platform.position.y).Within(.01f));
                                }
                            }
                            yield return Photograph(path,name,exit,3.8f);
                        }
                        Step(1.01-sample);
                    }
                    Assert.AreEqual(kit,View.Run.Battle.Intel.Mission);
                    Assert.IsTrue(View.Hull.Landing.Open);
                    if(foot) break;
                    Press("recce");
                    Press("bringBack");
                    for(int j=0;j<14 && (View.Hull.PatrolTeam!=0 ||
                        View.Hull.Landing.Stage!=OpLandingStage.Parked);j++)
                    {
                        Press("execute");
                        Step(1.02);
                    }
                    Assert.AreEqual(0,View.Hull.PatrolTeam);
                    Assert.AreEqual(2,View.Hull.PatrolReady);
                }
            }
            finally { Time.timeScale=rate; }
        }

        [UnityTest]
        public IEnumerator AllFiveTrainsCastOntoBothSurveyMeshesAndAcrossTheWrap()
        {
            string path = Evidence("OperationGround");
            float rate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("commissionStock");
                Press("depart");
                var body = Hull;
                var trains = body.GetComponentsInChildren<Transform>().Where(r =>
                    r.name.StartsWith("Operation track ", System.StringComparison.Ordinal)).ToArray();
                Assert.AreEqual(5, trains.Length);
                var strips = Surveys();
                var road = strips[0].GetComponent<MeshRenderer>().sharedMaterial;
                var mask = (Texture2D)road.GetTexture("_Footprint");
                Assert.IsNotNull(mask);
                foreach (var track in trains)
                {
                    var wheels = track.GetComponentsInChildren<Transform>().Where(node =>
                        node.name.StartsWith("March wheel ", System.StringComparison.Ordinal)).ToArray();
                    Assert.That(wheels.Length, Is.GreaterThanOrEqualTo(2));
                    foreach (var wheel in wheels)
                    {
                        float x = body.InverseTransformPoint(wheel.position).x;
                        Assert.That(mask.GetPixelBilinear(x / Width, .5f).r, Is.GreaterThan(.85f), track.name);
                    }
                }
                double pace = View.Hull.TravelSpeed(View.Run.Route.Terrain) / 3.6;
                float edge = strips[0].GetComponent<MeshRenderer>().bounds.max.x;
                var roller = trains[2].Find("March track 2/March wheel 1");
                float ahead = body.InverseTransformPoint(roller.position).x - Width * .5f;
                View.AdvancePlayback((edge - ahead - 68) / (pace * View.Speed));
                Assert.That(roller.position.x, Is.EqualTo(edge).Within(.015f));
                Assert.That(road.GetVector("_HullAxis").x, Is.EqualTo(edge - ahead).Within(.015f));
                Assert.That(strips[1].transform.TransformPoint(strips[1].sharedMesh.vertices[1]).x,
                    Is.EqualTo(edge).Within(.001f));
                yield return Photograph(path, "01-overlap", new Vector2(edge - ahead, 6), Width * .315f);
                yield return Photograph(path, "02-contact", new Vector2(edge, -.12f), 3);
                CheckSeam(path);
                float RoadX() => road.GetVector("_SurveyFrame").x + body.TransformPoint(Width * .5f, 0, 0).x;
                View.AdvancePlayback((575.7 / pace - View.Transit) / View.Speed);
                float before = RoadX();
                Assert.That(before, Is.EqualTo(643.7f).Within(.015f));
                View.AdvancePlayback(.6 / (pace * View.Speed));
                Assert.That(RoadX() - before, Is.EqualTo(.6f).Within(.015f));
                Assert.That(road.GetVector("_SurveyFrame").x, Is.EqualTo(576));
                Assert.That(road.GetTexture("_Footprint"), Is.SameAs(mask));
                Surveys();

                // Low magnification at the very left of a wide display can
                // expose ground outside the first mesh after a camera wrap.
                Canvas.ForceUpdateCanvases();
                View.Navigate(new Vector2(Screen.width * .5f, Screen.height * .5f), -4,
                    Vector2.right * Camera.pixelWidth);
                Assert.That(View.Magnification, Is.EqualTo(.8f).Within(.001f));
                try
                {
                    Camera.aspect = 32f / 9;
                    View.AdvancePlayback(.01);
                    var leftStrip = Surveys()[0].GetComponent<MeshRenderer>();
                    float limit = Camera.transform.position.x - Camera.aspect * Camera.orthographicSize;
                    Assert.That(limit, Is.LessThan(-96));
                    Assert.That(leftStrip.bounds.min.x, Is.LessThan(limit));
                    Assert.That(leftStrip.bounds.max.x, Is.EqualTo(-96).Within(.002f));
                }
                finally { Camera.ResetAspect(); }
            }
            finally { Time.timeScale = rate; }
        }

        [UnityTest]
        public IEnumerator ReversingTheCameraOverAMovingCarrierKeepsTheSameRoadAndParallax()
        {
            float rate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("commissionStock");
                Press("ai");
                Press("depart");
                Press("arrive");
                Press("recce");
                for (int i = 0; i < 4 && View.Order.Kit != EngineerMission.Carrier; i++) Press("unit");
                Assert.AreEqual(EngineerMission.Carrier, View.Order.Kit);
                Press("searchArea");
                Press("execute");
                Step(5.2);
                Assert.IsTrue(View.OnPatrol);
                var material = Surveys()[0].GetComponent<MeshRenderer>().sharedMaterial;
                var marker = Part("Engineer detachment");
                var works = Part("The old conveyors");
                var skyline = Part("Overcast");
                var sign = View.GetComponentsInChildren<MeshFilter>().First(f => f.name == "Haul route");
                var fixedPoint = sign.transform.TransformPoint(sign.sharedMesh.vertices[0]);
                float fixedX = fixedPoint.x + material.GetVector("_SurveyFrame").x;
                Canvas.ForceUpdateCanvases();
                Vector2 pointer = Camera.WorldToScreenPoint(marker.position);
                View.Navigate(pointer, 2, Vector2.zero);
                Assert.That(View.Magnification, Is.GreaterThan(1));
                float x = Camera.transform.position.x;
                float far = skyline.position.x, mid = works.position.x;
                Step(.35);
                float advance = Camera.transform.position.x - x;
                Assert.That(advance, Is.GreaterThan(.1f));
                float pixels = advance * Camera.pixelHeight / (2 * Camera.orthographicSize);
                View.Navigate(pointer, 0, Vector2.right * pixels);
                Assert.That(Camera.transform.position.x, Is.EqualTo(x).Within(.005f));
                Assert.That(works.position.x, Is.EqualTo(mid).Within(.005f));
                Assert.That(skyline.position.x, Is.EqualTo(far).Within(.005f));
                Assert.That(sign.transform.TransformPoint(sign.sharedMesh.vertices[0]).x +
                    material.GetVector("_SurveyFrame").x, Is.EqualTo(fixedX).Within(.005f));
                yield return ShowcaseRecording.Frame(Camera, Evidence("CarrierGround"), "01-pan", 1600, 900);
            }
            finally { Time.timeScale = rate; }
        }

        [UnityTest]
        public IEnumerator UpperCoronaClearsTheRoofButContactRemainsAtTheInterceptLine()
        {
            float rate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("commissionStock");
                Press("ai");
                Press("depart");
                Press("arrive");
                if (!View.Effects) Press("frontViewfx");
                Press("v1");
                Press("recce");
                Press("noTask");
                Press("vehicle");
                var field = View.Hull.Shields.Single();
                for (int i = 0; i < 5 && !field.Active; i++)
                {
                    Press("execute");
                    Step(View.Order.Phases);
                }
                Assert.IsTrue(field.Active);
                var body = Hull;
                var lines = body.GetComponentsInChildren<SpriteRenderer>().Where(s =>
                    s.enabled && s.sprite && s.sprite.texture.name == "Operation shield edge").ToArray();
                float Height(SpriteRenderer r) => body.InverseTransformPoint(r.transform.position).y;
                var corona = lines.OrderByDescending(Height).First();
                Assert.That(Height(corona) - field.End.Y, Is.EqualTo(.58).Within(.002));
                Assert.That(corona.color.a, Is.GreaterThan(.19f));
                Assert.IsTrue(lines.Any(r => Mathf.Abs(Height(r) - (float)field.End.Y) < .002f));
                int charge = field.Charge;
                yield return Photograph(Evidence("OperationCorona"), "01-roof",
                    body.TransformPoint(Width * .5f, (float)field.End.Y - 1, 0), 11);
                Press("frontViewfx");
                Assert.IsTrue(lines.All(r => !r.enabled));
                Assert.AreEqual(charge, field.Charge);
            }
            finally { Time.timeScale = rate; }
        }
    }
}
#endif
