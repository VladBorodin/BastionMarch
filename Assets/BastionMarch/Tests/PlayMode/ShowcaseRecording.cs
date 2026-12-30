#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    // Optional evidence from the running scene. The regular regression suite
    // has no video codec dependency and only saves the still frames.
    internal static class ShowcaseRecording
    {
        private const int Width = 1920, Height = 1080, Fps = 30;

        internal static IEnumerator Capture(BastionShowcase view, string directory, bool living = false)
        {
            var path = Path.Combine(directory, living ? "Bastion-17-Living.mp4" : "Bastion-17.mp4");
            var camera = view.ViewCamera;
            return Record(camera, path, living ? 42 : 44, () =>
            {
                view.ResetDrill();
                if (view.HudVisible) view.ToggleControls();
            }, frame =>
            {
                if (living) LivingTour(view, frame);
                else Direct(view, frame);
            });
        }

        internal static IEnumerator March(BastionMarchDemo view, string directory)
        {
            return Record(view.ViewCamera, Path.Combine(directory, "First-March-24.mp4"), 51, () =>
            {
                view.ResetRange();
                if (view.HudVisible) view.ToggleHud();
            }, frame =>
            {
                float t = (float)frame / Fps;
                var home = new Vector2(25.3f, 2.26f);
                var wheels = new Vector2(42,-1);
                var helm = new Vector2(30,4.85f);
                void Travel(float start, float end, Vector2 a, Vector2 b, float from, float to)
                {
                    if (t < start || t > end) return;
                    float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));
                    view.SetCamera(Vector2.Lerp(a, b, u), Mathf.Lerp(from, to, u));
                }
                if (frame == Fps) view.Issue(MarchOrder.Forward);
                Travel(1.6f, 4, home, wheels, 1, 4);
                Travel(9, 12, wheels, home, 4, 1);
                if (frame == 17*Fps) view.SetView(MarchView.Posts);
                Travel(17.5f, 20, home, helm, 1, 4.1f);
                Travel(23, 25, helm, home, 4.1f, 1);
                if (frame == 26*Fps) view.SetView(MarchView.Living);
                if (frame == 29*Fps) view.SetView(MarchView.Exterior);
                if (frame == 32*Fps) view.ToggleHud();
                if (frame == 34*Fps)
                {
                    view.SetView(MarchView.Posts);
                    Assert.That(view.DamageOrPrioritize(), Is.True);
                }
                Travel(34, 36, home, helm, 1, 3.6f);
                Travel(38, 40, helm, home, 3.6f, 1);
                if (frame == 41*Fps)
                {
                    Assert.That(view.Scenario.Crew.SlowOnly, Is.True);
                    view.SetView(MarchView.Exterior);
                    view.Issue(MarchOrder.Reverse);
                }
                if (frame == 43*Fps) view.ToggleHud();
                Travel(43, 45, home, wheels, 1, 3.5f);
                Travel(47, 49, wheels, home, 3.5f, 1);
            });
        }

        internal static IEnumerator Record(Camera camera, string path, int duration,
            System.Action initialize, System.Action<int> direct)
        {
            var oldTarget = camera.targetTexture;
            float oldStep = Time.captureDeltaTime;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var buffer = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var video = new VideoTrackAttributes
            {
                width = Width, height = Height, frameRate = new MediaRational(Fps),
                bitRateMode = VideoBitrateMode.High, includeAlpha = false
            };
            try
            {
                camera.targetTexture = target;
                Time.captureFramerate = Fps;
                BastionTexts.TrySetLanguage("ru");
                initialize();
                yield return null;
                yield return null;
                using var encoder = new MediaEncoder(path, video);
                for (int frame = 0; frame < duration * Fps; frame++)
                {
                    direct(frame);
                    yield return null;
                    var previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = target;
                        buffer.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                        Assert.That(encoder.AddFrame(buffer), Is.True, "Encoding frame " + frame);
                    }
                    finally { RenderTexture.active = previous; }
                }
            }
            finally
            {
                camera.targetTexture = oldTarget;
                Time.captureDeltaTime = oldStep;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(buffer);
            }
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024));
            Debug.Log("Showcase recording: " + path);
        }

        internal static IEnumerator Frame(Camera camera, string output, string label,int w=1920,int h=1080)
        {
            var old=camera.targetTexture;
            var target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);
            var read=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                yield return null;
                Canvas.ForceUpdateCanvases();
                yield return null;
                var prev=RenderTexture.active;
                try
                {
                    RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                    read.Apply(false,false);
                }
                finally { RenderTexture.active=prev; }
                File.WriteAllBytes(Path.Combine(output,label+".png"),read.EncodeToPNG());
                int min=255,max=0,pink=0;
                for(int y=0;y<h;y+=17)
                for(int x=0;x<w;x+=17)
                {
                    Color32 c=read.GetPixel(x,y);
                    if(c.r>230 && c.b>220 && c.g<30) pink++;
                    min=Math.Min(min,(int)c.g);
                    max=Math.Max(max,(int)c.g);
                }
                Assert.That(max-min,Is.GreaterThan(65),label+" is blank");
                Assert.That(pink,Is.LessThan(3),label+" shader fallback");
            }
            finally
            {
                camera.targetTexture=old;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(read);
            }
        }

        private static void LivingTour(BastionShowcase view, int frame)
        {
            float t = (float)frame / Fps;
            var home = new Vector2(19.05f, 2.1f);
            var mess = new Vector2(3.13f, .97f);
            var dorm = new Vector2(10.47f, 3.92f);
            var lounge = new Vector2(22.5f, 1f);
            void Travel(float start, float end, Vector2 a, Vector2 b, float from, float to)
            {
                if (t < start || t > end) return;
                float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));
                view.SetCamera(Vector2.Lerp(a, b, u), Mathf.Lerp(from, to, u));
            }
            if (frame == Fps) view.SetView(true);
            if (frame == 2 * Fps) view.ShowLiving();
            Travel(2.6f, 5, home, mess, 1, 5.6f);
            Travel(9, 12, mess, dorm, 5.6f, 4.1f);
            if (frame == 14 * Fps) view.ChangeWatch();
            Travel(16, 19, dorm, lounge, 4.1f, 5.6f);
            Travel(21, 23, lounge, home, 5.6f, 1);
            if (frame == 23 * Fps) view.ToggleControls();
            if (frame == 24 * Fps) Assert.That(view.RefitQuarters(), Is.True);
            if (frame == 26 * Fps) Assert.That(view.RefitQuarters(), Is.True);
            if (frame == 27 * Fps) view.ToggleAlarm();
            if (frame == 28 * Fps) view.SetView(false);
            if (frame == 29 * Fps)
            {
                Assert.That(view.HitLiving(), Is.True);
                view.ToggleJournal();
            }
            if (frame == 32 * Fps)
            {
                view.ToggleJournal();
                view.ShowLiving();
            }
            Travel(32, 34, home, mess, 1, 5.5f);
            if (frame == 36 * Fps) Assert.That(view.RepairLiving(), Is.True);
            if (frame == 37 * Fps)
            {
                view.SelectLiving(null);
                view.ToggleAlarm();
                view.ToggleControls();
            }
            Travel(39, 41, mess, home, 5.5f, 1);
        }

        private static void Direct(BastionShowcase view, int frame)
        {
            float t = (float)frame / Fps;
            float Ease(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
            var home = new Vector2(19.05f, 2.1f);
            var gun = new Vector2(32f, 1.58f);
            var start = new Vector2(15.6f, 2.68f);
            if (t <= 4f)
            {
                float u = Ease(0, 3.6f);
                view.SetCamera(Vector2.Lerp(new Vector2(16.6f, 2.55f), home, u), Mathf.Lerp(1.48f, 1, u));
            }
            if (frame == 5 * Fps) view.SetView(true);
            if (t >= 6f && t < 10f)
            {
                float u = Ease(6, 9.5f);
                view.SetCamera(Vector2.Lerp(home, start, u), Mathf.Lerp(1, 2.72f, u));
            }
            if (frame == 10 * Fps) { view.ToggleControls(); view.ShowRoute(ShowcaseRoute.Crew); }
            if (t >= 10f && t <= 12f)
            {
                float u = Ease(10, 11.6f);
                view.SetCamera(Vector2.Lerp(start, home, u), Mathf.Lerp(2.72f, 1, u));
            }
            if (frame == 12 * Fps) view.ToggleLadder();
            if (frame == 14 * Fps) { view.ToggleDoor(); view.TogglePreview(); }
            if (t >= 14f && t <= 31f)
            {
                float follow = Ease(14, 16.3f);
                float close = Ease(21, 24);
                float x = Mathf.Clamp(14 + (t - 14) * 1.75f, start.x, 31.7f);
                float y = Mathf.Lerp(start.y, gun.y, Ease(24, 27));
                view.SetCamera(Vector2.Lerp(home, new Vector2(x, y), follow), 1 + 1.72f*follow + .4f*close);
            }
            if (frame == 30 * Fps) Assert.That(view.PreviewComplete, Is.True);
            if (frame == 31 * Fps) view.ShowRoute(ShowcaseRoute.Feed);
            if (frame == 33 * Fps) Assert.That(view.DeliverPackage(), Is.True);
            if (frame == 35 * Fps) view.ShowRoute(ShowcaseRoute.None);
            if (t >= 35 && t < 40)
                view.SetCamera(Vector2.Lerp(new Vector2(31.7f, gun.y), new Vector2(27.5f, 2.4f),
                    Ease(35, 36)), 3.12f);
            if (frame == 36 * Fps) view.ToggleGenerator();
            if (frame == 38 * Fps) view.ToggleGenerator();
            if (frame == 39 * Fps) view.ToggleControls();
            if (t >= 40)
            {
                float u = Ease(40, 42);
                view.SetCamera(Vector2.Lerp(new Vector2(27.5f, 2.4f), home, u), Mathf.Lerp(3.12f, 1, u));
            }
            if (frame == 42 * Fps) view.SetView(false);
        }
    }
}
#endif
