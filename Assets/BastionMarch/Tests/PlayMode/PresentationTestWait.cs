using System;
using System.Collections;
using BastionMarch.Presentation.Localization;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    internal static class PresentationTestWait
    {
        internal static IEnumerator Operation(string name, Func<bool> completed,
            Func<bool> succeeded, Func<string> describe, int maxFrames = 1800)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int frames = 0;
            while (!completed())
            {
                if (frames >= maxFrames || watch.Elapsed.TotalSeconds >= 30)
                    Assert.Fail($"{name} timed out after {frames} frames: {describe()}");
                frames++;
                yield return null;
            }

            Assert.That(succeeded(), Is.True, $"{name} failed: {describe()}");
        }

        internal static T FindUnique<T>() where T : Component
        {
            var matches = Object.FindObjectsByType<T>(FindObjectsSortMode.None);
            Assert.That(matches.Length, Is.LessThanOrEqualTo(1),
                $"Initialize prototype controllers: expected at most one {typeof(T).Name}, found {matches.Length}.");
            return matches.Length == 1 ? matches[0] : null;
        }

        internal static IEnumerator Localization()
        {
            return Operation("Initialize localization", () => BastionTexts.IsReady,
                () => !string.IsNullOrWhiteSpace(BastionTexts.CurrentLanguageCode),
                () => BastionTexts.IsReady ? $"ready=true, locale={BastionTexts.CurrentLanguageCode}" : "ready=false");
        }

        internal static string CaptureLanguage()
        {
            Assert.That(BastionTexts.IsReady, Is.True, "Capture original locale before initialization.");
            string original = BastionTexts.CurrentLanguageCode;
            Assert.That(original, Is.Not.Null.And.Not.Empty, "Original locale is missing.");
            return original;
        }

        internal static void RestoreLanguage(string original)
        {
            Assert.That(BastionTexts.TrySetLanguage(original), Is.True,
                $"Restore original locale {original} failed.");
            Assert.That(BastionTexts.CurrentLanguageCode, Is.EqualTo(original),
                "Restored locale does not match the original.");
        }
    }

    [TestFixture]
    public sealed class PresentationTestWaitTests
    {
        [Test]
        public void DelayedOperationWaitsUntilCompletion()
        {
            bool ready = false;
            var wait = PresentationTestWait.Operation("Delayed operation", () => ready,
                () => true, () => $"ready={ready}", maxFrames: 2);
            Assert.That(wait.MoveNext(), Is.True);
            Assert.That(wait.Current, Is.Null);
            ready = true;
            Assert.That(wait.MoveNext(), Is.False);
        }

        [Test]
        public void IncompleteOperationFailsWithNameAndState()
        {
            var wait = PresentationTestWait.Operation("Never ready", () => false,
                () => true, () => "state=pending", maxFrames: 2);
            Assert.That(wait.MoveNext(), Is.True);
            Assert.That(wait.MoveNext(), Is.True);
            var error = Assert.Throws<AssertionException>(() => wait.MoveNext());
            Assert.That(error.Message, Does.Contain("Never ready").And.Contain("state=pending"));
        }

        [Test]
        public void CompletedUnsuccessfulOperationFailsWithNameAndState()
        {
            var wait = PresentationTestWait.Operation("Failed load", () => true,
                () => false, () => "state=failed");
            var error = Assert.Throws<AssertionException>(() => wait.MoveNext());
            Assert.That(error.Message, Does.Contain("Failed load").And.Contain("state=failed"));
        }
    }
}
