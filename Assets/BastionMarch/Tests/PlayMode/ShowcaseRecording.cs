#if UNITY_EDITOR
using System.Collections;
using System.IO;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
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

        internal static IEnumerator Capture(BastionShowcase view, string directory)
        {
            var path = Path.Combine(directory, "Bastion-17.mp4");
            var camera = view.ViewCamera;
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
                view.ResetDrill();
                if (view.HudVisible) view.ToggleControls();
                yield return null;
                yield return null;
                using var encoder = new MediaEncoder(path, video);
                for (int frame = 0; frame < 44 * Fps; frame++)
                {
                    Direct(view, frame);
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
