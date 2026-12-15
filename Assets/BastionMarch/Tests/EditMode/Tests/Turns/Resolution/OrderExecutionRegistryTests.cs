using System;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests
    .Turns.Resolution
{
    [TestFixture]
    public sealed class OrderExecutionRegistryTests
    {
        [Test]
        public void NewRegistryStartsEmpty()
        {
            var registry =
                new OrderExecutionRegistry();

            Assert.That(
                registry.Count,
                Is.EqualTo(0));
        }

        [Test]
        public void AddedStateCanBeRetrieved()
        {
            var registry =
                new OrderExecutionRegistry();

            OrderExecutionState state =
                CreateState();

            registry.Add(
                state);

            bool found =
                registry.TryGet(
                    state.OrderId,
                    out OrderExecutionState actual);

            Assert.That(
                found,
                Is.True);

            Assert.That(
                actual,
                Is.SameAs(state));

            Assert.That(
                registry.Count,
                Is.EqualTo(1));
        }

        [Test]
        public void UnknownOrderIsNotFound()
        {
            var registry =
                new OrderExecutionRegistry();

            bool found =
                registry.TryGet(
                    Guid.NewGuid(),
                    out OrderExecutionState state);

            Assert.That(
                found,
                Is.False);

            Assert.That(
                state,
                Is.Null);
        }

        [Test]
        public void RegistryRejectsDuplicateOrderId()
        {
            Guid orderId =
                Guid.NewGuid();

            var registry =
                new OrderExecutionRegistry();

            registry.Add(
                CreateState(
                    orderId));

            Assert.Throws<
                InvalidOperationException>(
                () =>
                    registry.Add(
                        CreateState(
                            orderId)));

            Assert.That(
                registry.Count,
                Is.EqualTo(1));
        }

        [Test]
        public void RegistryRejectsNullState()
        {
            var registry =
                new OrderExecutionRegistry();

            Assert.Throws<
                ArgumentNullException>(
                () =>
                    registry.Add(
                        null));
        }

        [Test]
        public void RegistryMayKeepTerminalState()
        {
            var registry =
                new OrderExecutionRegistry();

            OrderExecutionState state =
                CreateState(
                    requiredPhases: 1);

            state.ApplyProgressTick();

            registry.Add(
                state);

            Assert.That(
                registry.TryGet(
                    state.OrderId,
                    out OrderExecutionState actual),
                Is.True);

            Assert.That(
                actual.IsCompleted,
                Is.True);
        }

        [TestCase(128)]
        [TestCase(4096)]
        public void ExecutionRegistryCopyBaselineWithOneActiveOrder(int historyCount)
        {
            const int iterations = 64;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            // Exercise the same owned-registry copy/publication path as a session,
            // without measuring unrelated world actions or widening the runtime API.
            var authority = new object();
            var registryType = typeof(OrderExecutionRegistry);
            var constructor = registryType.GetConstructor(flags, null, new[] { typeof(object) }, null);
            var registry = (OrderExecutionRegistry)constructor.Invoke(new[] { authority });
            var copy = (Func<OrderExecutionRegistry>)Delegate.CreateDelegate(typeof(Func<OrderExecutionRegistry>),
                registry, registryType.GetMethod("CreateCopy", flags));
            var replace = (Action<OrderExecutionRegistry, object>)Delegate.CreateDelegate(
                typeof(Action<OrderExecutionRegistry, object>), registry, registryType.GetMethod("ReplaceFrom", flags));

            var seed = new OrderExecutionRegistry();
            var terminal = new OrderExecutionState[historyCount];
            for (int i = 0; i < terminal.Length; i++)
            {
                terminal[i] = CreateState(requiredPhases: 1);
                terminal[i].ApplyProgressTick();
                seed.Add(terminal[i]);
            }
            var initialActive = CreateState(requiredPhases: iterations);
            seed.Add(initialActive);
            replace(seed, authority);
            Assert.Throws<InvalidOperationException>(() => initialActive.ApplyProgressTick());

            // Warm up the same operation and deliberately discard a staged tick.
            var discarded = copy();
            Assert.That(discarded.TryGet(initialActive.OrderId, out var discardedState), Is.True);
            discardedState.ApplyProgressTick();
            Assert.That(registry.TryGet(initialActive.OrderId, out var published), Is.True);
            Assert.That(published, Is.SameAs(initialActive));
            Assert.That(published.CompletedPhases, Is.Zero);

            var retained = new OrderExecutionState[iterations + 1];
            retained[0] = published;
            var watch = new System.Diagnostics.Stopwatch();
            long copyTicks = 0;
            long publishTicks = 0;
            for (int i = 0; i < iterations; i++)
            {
                watch.Restart();
                var prepared = copy();
                watch.Stop();
                copyTicks += watch.ElapsedTicks;
                Assert.That(prepared.TryGet(initialActive.OrderId, out var next), Is.True);
                Assert.That(prepared.TryGet(initialActive.OrderId, out var again), Is.True);
                Assert.That(again, Is.SameAs(next));
                next.ApplyProgressTick();
                Assert.That(retained[i].CompletedPhases, Is.EqualTo(i));
                watch.Restart();
                replace(prepared, authority);
                watch.Stop();
                publishTicks += watch.ElapsedTicks;
                Assert.That(registry.TryGet(initialActive.OrderId, out retained[i + 1]), Is.True);
                Assert.That(retained[i + 1].CompletedPhases, Is.EqualTo(i + 1));
            }

            Assert.That(registry.Count, Is.EqualTo(historyCount + 1));
            for (int i = 0; i < retained.Length; i++)
            {
                Assert.That(retained[i].CompletedPhases, Is.EqualTo(i));
                Assert.That(retained[i].IsCompleted, Is.EqualTo(i == iterations));
                var previous = retained[i];
                Assert.Throws<InvalidOperationException>(() => previous.ApplyProgressTick());
            }
            int reusedTerminal = 0;
            foreach (var original in terminal)
            {
                Assert.That(registry.TryGet(original.OrderId, out var current), Is.True);
                Assert.That(original.IsCompleted && current.IsCompleted, Is.True);
                Assert.That(current.CompletedPhases, Is.EqualTo(1));
                if (ReferenceEquals(original, current))
                    reusedTerminal++;
            }
            double msPerTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            TestContext.WriteLine($"R22.10.8 history={historyCount} active=1 iterations={iterations} " +
                $"copyMs={copyTicks * msPerTick:F3} publishMs={publishTicks * msPerTick:F3} " +
                $"reusedTerminal={reusedTerminal}");
        }

        private static OrderExecutionState
            CreateState(
                Guid? orderId = null,
                int requiredPhases = 2)
        {
            return OrderExecutionState.Start(
                new TestOrder(
                    orderId ??
                        Guid.NewGuid(),
                    requiredPhases));
        }

        private sealed class TestOrder :
            TurnOrder
        {
            public TestOrder(
                Guid orderId,
                int requiredPhases)
                : base(
                    orderId,
                    requiredPhases)
            {
            }
        }
    }
}