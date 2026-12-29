using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BastionPresentationStateTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        private ModuleInstance InstallTestShield(Bastion bastion, GridPosition origin,
            bool supportsGlobal, GridPosition? emitterOffset, string key = "test.presentation.shield")
        {
            var sample = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(key, key + ".name", sample.Category, sample.Type,
                new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0, new CrewRequirement(0, 0, 0),
                new IModuleFeatureDefinition[]
                {
                    new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100L, 40L, 1L, 3L, 1L),
                        supportsGlobal, emitterOffset, 2, 10L)
                });
            var installed = bastion.TryInstallModule(definition, origin);
            Assert.That(installed.IsSuccess, Is.True);
            return installed.Module;
        }

        [Test]
        public void CapturesUnconfiguredInstalledShieldsAndDistinguishesMissingProjection()
        {
            var bastion = new Bastion("shield-installation", 4, 4);
            var empty = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(empty.HasShieldSnapshot, Is.True);
            Assert.That(empty.Shields, Is.Empty);

            var global = InstallTestShield(bastion, new GridPosition(3, 0), true, null, "global.shield");
            var local = InstallTestShield(bastion, new GridPosition(1, 2), false, new GridPosition(0, 0), "local.shield");
            var ordinary = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0)).Module;
            var live = local.Shield;

            var state = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(state.HasShieldSnapshot, Is.True);
            Assert.That(state.ShieldCount, Is.EqualTo(2));
            CollectionAssert.AreEqual(new[] { global.Id, local.Id }, state.Shields.Select(shield => shield.ModuleId));
            Assert.That(state.TryGetModule(local.Id, out var module), Is.True);
            Assert.That(module.HasShield, Is.True);
            Assert.That(state.TryGetModule(ordinary.Id, out var plain), Is.True);
            Assert.That(plain.HasShield, Is.False);
            Assert.That(state.TryGetShield(ordinary.Id, out _), Is.False);
            Assert.That(state.TryGetShield(local.Id, out var captured), Is.True);
            Assert.That(captured.BastionId, Is.EqualTo(bastion.Id));
            Assert.That(captured.LocalEmitterCell, Is.EqualTo(new GridPosition(1, 2)));
            Assert.That(captured.SupportsLocal, Is.True);
            Assert.That(captured.SupportsGlobal, Is.False);
            Assert.That(captured.Stage, Is.EqualTo(ShieldSetupStage.Unconfigured));
            Assert.That(captured.Mode, Is.EqualTo(ShieldCoverageMode.Unconfigured));
            Assert.That(captured.Direction, Is.Null);
            Assert.That(captured.MaximumCharge, Is.EqualTo(100L));
            Assert.That(captured.CurrentCharge, Is.Zero);
            Assert.That(captured.ActivationCharge, Is.EqualTo(10L));
            Assert.That(captured.IsDepleted, Is.True);
            Assert.That(captured.IsFieldActiveIfPowered, Is.False);
            Assert.That(captured.IsFieldActive, Is.False);
            Assert.That(captured.GeometryStatus, Is.EqualTo(BattleShieldGeometryStatus.Unconfigured));
            Assert.That(captured.Boundaries, Is.Empty);
            Assert.That(local.Shield, Is.SameAs(live));
            Assert.That(state.TryGetShield(global.Id, out var globalState), Is.True);
            Assert.That(globalState.SupportsGlobal, Is.True);
            Assert.That(globalState.SupportsLocal, Is.False);
            Assert.That(globalState.LocalEmitterCell, Is.Null);

            var legacy = new BastionPresentationState(state.BastionId, state.Name, state.Width, state.DeckCount,
                state.Modules, state.Passages, state.Brigades);
            Assert.That(legacy.HasShieldSnapshot, Is.False);
            Assert.That(legacy.Shields, Is.Empty);
            Assert.That(legacy.TryGetModule(local.Id, out var knownModule), Is.True);
            Assert.That(knownModule.HasShield, Is.True);

            Assert.That(bastion.TryRemoveModule(local.Id, out _), Is.True);
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.ShieldCount, Is.EqualTo(1));
            Assert.That(after.TryGetShield(local.Id, out _), Is.False);
            Assert.That(state.ShieldCount, Is.EqualTo(2));
        }

        [TestCase(GridDirection.Up)]
        [TestCase(GridDirection.Left)]
        public void CapturesDomainLocalAndGlobalEdgesWithoutInventingActiveFields(GridDirection direction)
        {
            var bastion = new Bastion("shield-geometry", 4, 4);
            var local = InstallTestShield(bastion, new GridPosition(1, 2), false, new GridPosition(0, 0), "local.shield");
            var global = InstallTestShield(bastion, new GridPosition(3, 0), true, null, "global.shield");
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryRequestShieldConfiguration(local.Id, ShieldCoverageMode.Local, direction), Is.True);
            Assert.That(session.TryRequestShieldConfiguration(global.Id, ShieldCoverageMode.Global, null), Is.True);
            var original = local.Shield;
            var state = BastionPresentationStateFactory.Capture(bastion);

            Assert.That(state.TryGetShield(local.Id, out var localState), Is.True);
            Assert.That(localState.GeometryStatus, Is.EqualTo(BattleShieldGeometryStatus.Captured));
            Assert.That(localState.Stage, Is.EqualTo(ShieldSetupStage.SettingUp));
            Assert.That(localState.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(localState.SetupActionPhases, Is.EqualTo(2));
            Assert.That(localState.Mode, Is.EqualTo(ShieldCoverageMode.Local));
            Assert.That(localState.Direction, Is.EqualTo(direction));
            Assert.That(localState.IsFieldActive, Is.False);
            Assert.That(localState.Boundaries.Count, Is.EqualTo(1));
            if (direction == GridDirection.Up)
                AssertShieldBoundary(localState.Boundaries.Single(), 0m, 4.5m, 3m, 4.5m);
            else
                AssertShieldBoundary(localState.Boundaries.Single(), -0.5m, 1m, -0.5m, 4m);

            Assert.That(state.TryGetShield(global.Id, out var globalState), Is.True);
            Assert.That(globalState.GeometryStatus, Is.EqualTo(BattleShieldGeometryStatus.Captured));
            Assert.That(globalState.Direction, Is.Null);
            Assert.That(globalState.Mode, Is.EqualTo(ShieldCoverageMode.Global));
            Assert.That(globalState.CurrentCharge, Is.Zero);
            Assert.That(globalState.Boundaries.Count, Is.EqualTo(4));
            AssertShieldBoundary(globalState.Boundaries[0], -0.5m, -0.5m, 4.5m, -0.5m);
            AssertShieldBoundary(globalState.Boundaries[1], 4.5m, -0.5m, 4.5m, 4.5m);
            AssertShieldBoundary(globalState.Boundaries[2], 4.5m, 4.5m, -0.5m, 4.5m);
            AssertShieldBoundary(globalState.Boundaries[3], -0.5m, 4.5m, -0.5m, -0.5m);
            Assert.That(local.Shield, Is.SameAs(original));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<ShieldBoundaryPresentationState>)globalState.Boundaries)[0] = default);

            // Compare against a non-identity, mirrored battle pose: the captured
            // cell endpoints map back to the exact authoritative battle edges.
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(100m, 20m),
                new BattleGeometry(40m, 24m, BattleFacing.Left));
            var transform = new BattleBastionGeometryTransform(participant);
            foreach (var shield in state.Shields)
            {
                var domain = BattleShieldGeometryQuery.Capture(participant, shield.ModuleId);
                Assert.That(shield.Boundaries.Count, Is.EqualTo(domain.Boundaries.Count));
                for (int i = 0; i < shield.Boundaries.Count; i++)
                {
                    var edge = shield.Boundaries[i];
                    Assert.That(transform.ToBattlePoint(edge.StartX, edge.StartDeck), Is.EqualTo(domain.Boundaries[i].Start));
                    Assert.That(transform.ToBattlePoint(edge.EndX, edge.EndDeck), Is.EqualTo(domain.Boundaries[i].End));
                }
            }
        }

        [Test]
        public void ShieldSnapshotCopiesSetupChargeAndReconfigurationWithoutClaimingPhasePower()
        {
            var bastion = new Bastion("shield-progress", 4, 4);
            var module = InstallTestShield(bastion, new GridPosition(1, 2), true, new GridPosition(0, 0));
            var sample = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var generatorDefinition = new ModuleDefinition("shield.test.generator", "shield.test.generator.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 0, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new PowerGenerationFeatureDefinition(101, 0) });
            var generator = bastion.TryInstallModule(generatorDefinition, new GridPosition(0, 0));
            Assert.That(generator.IsSuccess, Is.True);
            generator.Module.SetPowerMode(ModulePowerMode.Active);
            module.SetPowerMode(ModulePowerMode.Active);

            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog(), 4);
            Assert.That(session.TryRequestShieldConfiguration(module.Id, ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            ShieldPresentationState Capture() => BastionPresentationStateFactory.Capture(bastion).Shields.Single();
            var settingUp = Capture();
            Assert.That(settingUp.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            session.ResolveCurrentPhase();
            Assert.That(Capture().SetupPhasesRemaining, Is.EqualTo(1));
            session.ResolveCurrentPhase();
            var charging = Capture();
            Assert.That(charging.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(charging.CurrentCharge, Is.Zero);
            Assert.That(charging.IsFieldActive, Is.False);

            session.ResolveCurrentPhase();
            var ready = Capture();
            Assert.That(ready.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            Assert.That(ready.CurrentCharge, Is.EqualTo(40L));
            Assert.That(ready.IsFieldActiveIfPowered, Is.True);
            Assert.That(ready.IsFieldActive, Is.Null);
            session.ResolveCurrentPhase();
            var charged = Capture();
            Assert.That(charged.CurrentCharge, Is.EqualTo(80L));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.TryRequestShieldConfiguration(module.Id, ShieldCoverageMode.Global, null), Is.True);
            var reconfigured = Capture();
            Assert.That(reconfigured.CurrentCharge, Is.EqualTo(55L));
            Assert.That(reconfigured.Stage, Is.EqualTo(ShieldSetupStage.SettingUp));
            Assert.That(reconfigured.IsFieldActiveIfPowered, Is.False);
            Assert.That(reconfigured.IsFieldActive, Is.False);
            Assert.That(reconfigured.Boundaries.Count, Is.EqualTo(4));

            Assert.That(settingUp.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(charging.CurrentCharge, Is.Zero);
            Assert.That(ready.CurrentCharge, Is.EqualTo(40L));
            Assert.That(charged.Mode, Is.EqualTo(ShieldCoverageMode.Local));
            Assert.That(charged.CurrentCharge, Is.EqualTo(80L));
            Assert.That(charged.Boundaries.Count, Is.EqualTo(1));
        }

        [Test]
        public void CompleteShieldProjectionRejectsMissingForeignDuplicateAndNullRows()
        {
            var bastion = new Bastion("shield-validation", 4, 4);
            var module = InstallTestShield(bastion, new GridPosition(1, 2), true, new GridPosition(0, 0));
            var source = BastionPresentationStateFactory.Capture(bastion);
            var row = source.Shields.Single();
            BastionPresentationState Snapshot(IEnumerable<ShieldPresentationState> shields,
                IEnumerable<ModulePresentationState> modules = null) =>
                new BastionPresentationState(source.BastionId, source.Name, source.Width, source.DeckCount,
                    modules ?? source.Modules, source.Passages, source.Brigades, shields: shields);

            var supplied = new[] { row };
            var complete = Snapshot(supplied);
            supplied[0] = null;
            Assert.That(complete.HasShieldSnapshot, Is.True);
            Assert.That(complete.TryGetShield(module.Id, out var copy), Is.True);
            Assert.That(copy, Is.SameAs(row));
            Assert.Throws<NotSupportedException>(() => ((IList<ShieldPresentationState>)complete.Shields)[0] = null);

            var foreignBastion = new Bastion("foreign", 4, 4);
            InstallTestShield(foreignBastion, new GridPosition(1, 2), true, new GridPosition(0, 0));
            var foreign = BastionPresentationStateFactory.Capture(foreignBastion).Shields.Single();
            Assert.Throws<ArgumentException>(() => Snapshot(Array.Empty<ShieldPresentationState>()));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row, row }));
            Assert.Throws<ArgumentException>(() => Snapshot(new ShieldPresentationState[] { null }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { foreign }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row }, Array.Empty<ModulePresentationState>()));
            Assert.That(Snapshot(null).HasShieldSnapshot, Is.False);
        }

        private static void AssertShieldBoundary(ShieldBoundaryPresentationState boundary,
            decimal startX, decimal startDeck, decimal endX, decimal endDeck)
        {
            Assert.That(boundary.StartX, Is.EqualTo(startX));
            Assert.That(boundary.StartDeck, Is.EqualTo(startDeck));
            Assert.That(boundary.EndX, Is.EqualTo(endX));
            Assert.That(boundary.EndDeck, Is.EqualTo(endDeck));
        }

        [Test]
        public void CapturesPartitionLayersAndHistoricalReinforcementOnlyOnExistingBoundaries()
        {
            var bastion = new Bastion("partition-protection", 2, 2);
            var boundary = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var other = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1));
            var armor = new ArmorLayerDefinition("partition", 100L, 30L, 20L, 5);
            var reinforcement = new ArmorLayerDefinition("reinforcement", 50L, 20L, 10L, 2);

            Assert.That(bastion.TryInstallPartitionReinforcement(boundary, reinforcement), Is.True);
            var unconfigured = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(unconfigured.HasPartitionProtectionSnapshot, Is.True);
            CollectionAssert.AreEqual(unconfigured.PartitionBoundaries,
                unconfigured.PartitionProtection.Select(item => item.Boundary));
            Assert.That(unconfigured.TryGetPartitionProtection(boundary, out var missingBase), Is.True);
            Assert.That(missingBase.BastionId, Is.EqualTo(bastion.Id));
            Assert.That(missingBase.BaseLayer, Is.Null);
            Assert.That(missingBase.Reinforcement.DefinitionId, Is.EqualTo("reinforcement"));
            Assert.That(missingBase.Reinforcement.IsIntact, Is.True);
            Assert.That(missingBase.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.BaseLayerNotConfigured));
            Assert.That(missingBase.HasPassage, Is.False);
            Assert.That(missingBase.DeclaredIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(missingBase.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));

            Assert.That(bastion.TryConfigurePartitionArmor(armor), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(boundary, BattleInteriorIsolationState.Isolated), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(boundary, 100L, out _), Is.True);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(boundary, 20L, out _), Is.True);
            var damaged = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(damaged.TryGetPartitionProtection(boundary, out var layered), Is.True);
            Assert.That(layered.BaseLayer.IsDestroyed, Is.True);
            Assert.That(layered.Reinforcement.CurrentIntegrity, Is.EqualTo(30L));
            Assert.That(layered.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Damaged));
            Assert.That(layered.IsBreached, Is.False);
            Assert.That(layered.DeclaredIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(layered.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(damaged.TryGetPartitionProtection(other, out var intact), Is.True);
            Assert.That(intact.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(intact.Reinforcement, Is.Null);
            Assert.That(intact.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));

            var installed = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.LargeMachineRoom),
                new GridPosition(0, 0));
            Assert.That(installed.IsSuccess, Is.True);
            var hidden = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(hidden.HasPartitionProtectionSnapshot, Is.True);
            Assert.That(hidden.PartitionProtection, Is.Empty);
            Assert.That(hidden.TryGetPartitionProtection(boundary, out _), Is.False);
            Assert.That(bastion.TryRemoveModule(installed.Module.Id, out _), Is.True);

            var restored = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(restored.TryGetPartitionProtection(boundary, out var historical), Is.True);
            Assert.That(historical.BaseLayer.IsDestroyed, Is.True);
            Assert.That(historical.Reinforcement.CurrentIntegrity, Is.EqualTo(30L));
            Assert.That(historical.DeclaredIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));

            Assert.That(bastion.TryApplyPartitionReinforcementDamage(boundary, 30L, out _), Is.True);
            var breachedSnapshot = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(breachedSnapshot.TryGetPartitionProtection(boundary, out var breached), Is.True);
            Assert.That(breached.IsBreached, Is.True);
            Assert.That(breached.Reinforcement.IsDestroyed, Is.True);
            Assert.That(breached.HasPassage, Is.False);
            Assert.That(breached.DeclaredIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(breached.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            Assert.That(layered.Reinforcement.CurrentIntegrity, Is.EqualTo(30L));
            Assert.That(layered.IsBreached, Is.False);
            Assert.That(missingBase.Reinforcement.IsIntact, Is.True);
            Assert.That(missingBase.BaseLayer, Is.Null);
        }

        [TestCase(ModulePassageType.Door, 0, 55)]
        [TestCase(ModulePassageType.Hatch, 20, 75)]
        public void CapturesPassageCoverAndIsolationSeparatelyFromPartitionArmor(ModulePassageType type,
            int startPercent, int endPercent)
        {
            var bastion = new Bastion("partition-cover", 2, 2);
            var firstCell = new GridPosition(0, 0);
            var secondCell = type == ModulePassageType.Door
                ? new GridPosition(1, 0) : new GridPosition(0, 1);
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var first = bastion.TryInstallModule(definition, firstCell).Module;
            var second = bastion.TryInstallModule(definition, secondCell).Module;
            var boundary = new GridBoundarySegment(firstCell, secondCell);
            var installed = bastion.TryInstallPassage(first.Id, second.Id, boundary,
                type, ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            var passage = installed.Passage;
            Assert.That(bastion.TryConfigurePartitionArmor(new ArmorLayerDefinition("partition", 100L, 0L, 0L, 0)), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(boundary, BattleInteriorIsolationState.Isolated), Is.True);
            passage.SetState(ModulePassageState.Closed);

            var legacy = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(legacy.TryGetPartitionProtection(boundary, out var unknown), Is.True);
            Assert.That(unknown.HasPassage, Is.True);
            Assert.That(unknown.PassageId, Is.EqualTo(passage.Id));
            Assert.That(unknown.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(legacy.Passages.Single().HasConfiguredCover, Is.False);
            Assert.That(legacy.Passages.Single().Cover, Is.Null);

            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, startPercent / 100m, endPercent / 100m,
                new ArmorLayerDefinition("cover", 80L, 0L, 0L, 0)), Is.True);
            var closed = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(closed.TryGetPartitionProtection(boundary, out var isolated), Is.True);
            Assert.That(isolated.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(isolated.DeclaredIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(isolated.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(closed.TryGetPassage(isolated.PassageId.Value, out var originalCover), Is.True);
            Assert.That(originalCover.HasConfiguredCover, Is.True);
            Assert.That(originalCover.Cover.DefinitionId, Is.EqualTo("cover"));
            Assert.That(originalCover.Cover.MaximumIntegrity, Is.EqualTo(80L));
            Assert.That(originalCover.Cover.IsIntact, Is.True);
            passage.SetState(ModulePassageState.Locked);
            var locked = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(locked.TryGetPartitionProtection(boundary, out var lockedProtection), Is.True);
            Assert.That(lockedProtection.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Isolated));

            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 20L, out _), Is.True);
            var damaged = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(damaged.TryGetPartitionProtection(boundary, out var damagedProtection), Is.True);
            Assert.That(damagedProtection.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(damagedProtection.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(damaged.Passages.Single().Cover.CurrentIntegrity, Is.EqualTo(60L));

            passage.SetState(ModulePassageState.Open);
            var opened = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(opened.TryGetPartitionProtection(boundary, out var openedProtection), Is.True);
            Assert.That(openedProtection.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            Assert.That(opened.Passages.Single().Cover.CurrentIntegrity, Is.EqualTo(60L));

            passage.SetState(ModulePassageState.Closed);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 60L, out _), Is.True);
            var destroyed = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(destroyed.TryGetPartitionProtection(boundary, out var lost), Is.True);
            Assert.That(lost.IsBreached, Is.False);
            Assert.That(lost.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(lost.EffectiveIsolation, Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            Assert.That(destroyed.Passages.Single().State, Is.EqualTo(ModulePassageState.Destroyed));
            Assert.That(destroyed.Passages.Single().Cover.IsDestroyed, Is.True);
            Assert.That(originalCover.Cover.IsIntact, Is.True);
            Assert.That(originalCover.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(legacy.Passages.Single().Cover, Is.Null);
        }

        [Test]
        public void PartitionProtectionSnapshotRequiresCompleteConsistentReadOnlyData()
        {
            var bastion = new Bastion("partition-validation", 2, 1);
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var first = bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            var second = bastion.TryInstallModule(definition, new GridPosition(1, 0)).Module;
            var boundary = new GridBoundarySegment(first.Position, second.Position);
            var installed = bastion.TryInstallPassage(first.Id, second.Id, boundary, ModulePassageType.Door,
                ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            Assert.That(bastion.TryConfigurePassageProtection(installed.Passage.Id, 0m, 0.55m,
                new ArmorLayerDefinition("cover", 80L, 0L, 0L, 0)), Is.True);

            var source = BastionPresentationStateFactory.Capture(bastion);
            var row = source.PartitionProtection.Single();
            var passage = source.Passages.Single();
            BastionPresentationState Snapshot(IEnumerable<PartitionProtectionPresentationState> protection,
                IEnumerable<PassagePresentationState> passages = null) =>
                new BastionPresentationState(source.BastionId, source.Name, source.Width, source.DeckCount,
                    source.Modules, passages ?? source.Passages, source.Brigades,
                    partitionBoundaries: source.PartitionBoundaries, partitionProtection: protection);

            var topologyOnly = Snapshot(null);
            Assert.That(topologyOnly.HasPartitionProtectionSnapshot, Is.False);
            Assert.That(topologyOnly.PartitionProtection, Is.Empty);
            Assert.That(topologyOnly.TryGetPartitionProtection(boundary, out _), Is.False);
            var supplied = new[] { row };
            var complete = Snapshot(supplied);
            supplied[0] = null;
            Assert.That(complete.HasPartitionProtectionSnapshot, Is.True);
            Assert.That(complete.PartitionProtection.Single(), Is.SameAs(row));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<PartitionProtectionPresentationState>)complete.PartitionProtection)[0] = null);

            var foreign = BastionPresentationStateFactory.Capture(new Bastion("foreign", 2, 1))
                .PartitionProtection.Single();
            Assert.Throws<ArgumentException>(() => Snapshot(Array.Empty<PartitionProtectionPresentationState>()));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row, row }));
            Assert.Throws<ArgumentException>(() => Snapshot(new PartitionProtectionPresentationState[] { null }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { foreign }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row }, Array.Empty<PassagePresentationState>()));

            var differentPassage = new PassagePresentationState(Guid.NewGuid(), first.Id, second.Id, boundary,
                passage.Type, passage.TraversalMode, passage.State);
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row }, new[] { differentPassage }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { row }, new[] { passage, differentPassage }));
            Assert.Throws<ArgumentException>(() => new PassagePresentationState(passage.PassageId, first.Id, second.Id,
                boundary, passage.Type, passage.TraversalMode, passage.State, cover: passage.Cover));
            Assert.Throws<ArgumentException>(() => new PassagePresentationState(passage.PassageId, first.Id, second.Id,
                boundary, passage.Type, passage.TraversalMode, ModulePassageState.Destroyed,
                passage.StartOffset, passage.EndOffset, passage.Cover));
        }

        [Test]
        public void CapturesArmorLayersBreachesAndEmergencySealsWithoutChangingHullTopology()
        {
            var bastion = new Bastion("armor-snapshot", 2, 1);
            var layered = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var sealedFace = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            var untouched = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
            var armor = new ArmorLayerDefinition("base", 100L, 30L, 20L, 5);
            var plate = new ArmorLayerDefinition("plate", 50L, 20L, 10L, 2);

            // Installing an additional plate without configuring base armor is
            // allowed by Simulation and must not fabricate a base layer.
            Assert.That(bastion.TryInstallAdditionalArmorPlate(layered, plate), Is.True);
            var unconfigured = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(unconfigured.HasHullProtectionSnapshot, Is.True);
            CollectionAssert.AreEqual(unconfigured.HullFaces, unconfigured.HullFaceProtection.Select(item => item.Face));
            Assert.That(unconfigured.TryGetHullFaceProtection(layered, out var missingBase), Is.True);
            Assert.That(missingBase.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.BaseLayerNotConfigured));
            Assert.That(missingBase.BaseLayer, Is.Null);
            Assert.That(missingBase.AdditionalLayer.DefinitionId, Is.EqualTo("plate"));
            Assert.That(missingBase.AdditionalLayer.IsIntact, Is.True);
            Assert.That(missingBase.EmergencySeal, Is.Null);
            Assert.That(unconfigured.ExteriorOpeningCount, Is.Zero);

            Assert.That(bastion.TryConfigureBaseArmor(armor), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(layered, 100L, out _), Is.True);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(layered, 20L, out _), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(sealedFace, 100L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(sealedFace, 40L, out _), Is.True);
            Assert.That(bastion.TryApplyEmergencySealDamage(sealedFace, 15L, out _), Is.True);

            var captured = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(unconfigured.HullFaces, captured.HullFaces);
            Assert.That(captured.TryGetHullFaceProtection(layered, out var damaged), Is.True);
            Assert.That(damaged.BastionId, Is.EqualTo(bastion.Id));
            Assert.That(damaged.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Damaged));
            Assert.That(damaged.BaseLayer.DefinitionId, Is.EqualTo("base"));
            Assert.That(damaged.BaseLayer.MaximumIntegrity, Is.EqualTo(100L));
            Assert.That(damaged.BaseLayer.IsDestroyed, Is.True);
            Assert.That(damaged.AdditionalLayer.CurrentIntegrity, Is.EqualTo(30L));
            Assert.That(damaged.IsBreached, Is.False);
            Assert.That(captured.TryGetHullFaceProtection(sealedFace, out var repaired), Is.True);
            Assert.That(repaired.IsBreached, Is.True);
            Assert.That(repaired.IsEmergencySealed, Is.True);
            Assert.That(repaired.EmergencySeal.MaximumIntegrity, Is.EqualTo(40L));
            Assert.That(repaired.EmergencySeal.CurrentIntegrity, Is.EqualTo(25L));
            Assert.That(captured.TryGetHullFaceProtection(untouched, out var intact), Is.True);
            Assert.That(intact.ArmorStatus, Is.EqualTo(BastionArmorBreachStatus.Intact));
            Assert.That(intact.BaseLayer.IsIntact, Is.True);
            Assert.That(intact.AdditionalLayer, Is.Null);
            Assert.That(intact.EmergencySeal, Is.Null);

            Assert.That(bastion.TryApplyAdditionalArmorDamage(layered, 30L, out _), Is.True);
            Assert.That(bastion.TryApplyEmergencySealDamage(sealedFace, 25L, out _), Is.True);
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.TryGetHullFaceProtection(layered, out var breached), Is.True);
            Assert.That(breached.IsBreached, Is.True);
            Assert.That(breached.AdditionalLayer.IsDestroyed, Is.True);
            Assert.That(breached.IsEmergencySealed, Is.False);
            Assert.That(after.TryGetHullFaceProtection(sealedFace, out var failedRepair), Is.True);
            Assert.That(failedRepair.IsBreached, Is.True);
            Assert.That(failedRepair.IsEmergencySealed, Is.False);
            Assert.That(failedRepair.EmergencySeal.IsDestroyed, Is.True);
            Assert.That(damaged.AdditionalLayer.CurrentIntegrity, Is.EqualTo(30L));
            Assert.That(repaired.EmergencySeal.CurrentIntegrity, Is.EqualTo(25L));
            Assert.That(repaired.IsEmergencySealed, Is.True);
            Assert.That(missingBase.BaseLayer, Is.Null);
            CollectionAssert.AreEqual(captured.HullFaces, after.HullFaces);
            CollectionAssert.AreEqual(captured.PartitionBoundaries, after.PartitionBoundaries);
        }

        [Test]
        public void CapturesDeclaredExteriorIntervalsAndCoverStatesIndependentlyOfArmorBreach()
        {
            var bastion = new Bastion("opening-snapshot", 1, 1);
            var cell = new GridPosition(0, 0);
            var face = new BastionHullFace(cell, GridDirection.Up);
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, new IModuleFeatureDefinition[]
                {
                    new ExteriorSocketFeatureDefinition("hatch", ExteriorSocketFunction.InfantryHatch, cell, GridDirection.Up)
                });
            var installed = bastion.TryInstallModule(definition, cell);
            Assert.That(installed.IsSuccess, Is.True);
            var id = installed.Module.Id;
            var binding = new BastionExteriorSocketBinding(id, "hatch", face);
            var legacy = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.WeaponPort, 0m, 0.15m);
            var uncovered = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.2m, 0.35m);
            var closed = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.4m, 0.55m, binding);
            var open = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.GarageGate, 0.6m, 0.75m);
            var destroyed = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.8m, 1m);
            var ordered = new[] { legacy, uncovered, closed, open, destroyed };
            foreach (var opening in ordered.Reverse())
                Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);

            var armor = new ArmorLayerDefinition("base", 100L, 30L, 20L, 5);
            var cover = new ArmorLayerDefinition("cover", 100L, 20L, 10L, 2);
            Assert.That(bastion.TryConfigureBaseArmor(armor), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(uncovered.Id, null, true), Is.True);
            foreach (var opening in new[] { closed, open, destroyed })
                Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id, cover, false), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(closed.Id, 40L, out _), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(open.Id, 20L, out _), Is.True);
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(open.Id, true), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(destroyed.Id, 100L, out _), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 100L, out _), Is.True);
            Assert.That(bastion.TryInstallEmergencySeal(face, 30L, out _), Is.False);

            var captured = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(captured.TryGetHullFaceProtection(face, out var stack), Is.True);
            Assert.That(stack.IsBreached, Is.True);
            Assert.That(stack.IsEmergencySealed, Is.False);
            Assert.That(captured.ExteriorOpeningCount, Is.EqualTo(5));
            CollectionAssert.AreEqual(ordered.Select(item => item.Id), stack.Openings.Select(item => item.OpeningId));
            CollectionAssert.AreEqual(stack.Openings, captured.ExteriorOpenings);
            foreach (var item in ordered)
            {
                Assert.That(captured.TryGetExteriorOpening(item.Id, out var projection), Is.True);
                Assert.That(projection.Face, Is.EqualTo(face));
                Assert.That(projection.Type, Is.EqualTo(item.Type));
                Assert.That(projection.StartOffset, Is.EqualTo(item.StartOffset));
                Assert.That(projection.EndOffset, Is.EqualTo(item.EndOffset));
            }

            var states = stack.Openings;
            Assert.That(states[0].IsProtectionConfigured, Is.False);
            Assert.That(states[0].ProtectionStatus, Is.Null);
            Assert.That(states[0].Cover, Is.Null);
            Assert.That(states[1].IsProtectionConfigured, Is.True);
            Assert.That(states[1].ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Uncovered));
            Assert.That(states[1].Cover, Is.Null);
            Assert.That(states[2].ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            Assert.That(states[2].Cover.DefinitionId, Is.EqualTo("cover"));
            Assert.That(states[2].Cover.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(states[2].HasSocketBinding, Is.True);
            Assert.That(states[2].SocketModuleId, Is.EqualTo(id));
            Assert.That(states[2].SocketKey, Is.EqualTo("hatch"));
            Assert.That(captured.TryGetExteriorSocket(id, "hatch", out var socket), Is.True);
            Assert.That(socket.IsReserved, Is.True);
            Assert.That(states[3].ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Open));
            Assert.That(states[3].Cover.CurrentIntegrity, Is.EqualTo(80L));
            Assert.That(states[4].ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Destroyed));
            Assert.That(states[4].Cover.IsDestroyed, Is.True);
            Assert.Throws<NotSupportedException>(() => ((IList<ExteriorOpeningPresentationState>)states).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<ExteriorOpeningPresentationState>)captured.ExteriorOpenings).Clear());

            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(closed.Id, true), Is.True);
            Assert.That(bastion.TryRemoveExteriorOpening(uncovered.Id, out _), Is.True);
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.ExteriorOpeningCount, Is.EqualTo(4));
            Assert.That(after.TryGetExteriorOpening(uncovered.Id, out _), Is.False);
            Assert.That(after.TryGetExteriorOpening(closed.Id, out var moved), Is.True);
            Assert.That(moved.ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Open));
            Assert.That(moved.Cover.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(states[2].ProtectionStatus, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            Assert.That(captured.ExteriorOpeningCount, Is.EqualTo(5));
            CollectionAssert.AreEqual(captured.HullFaces, after.HullFaces);
        }

        [Test]
        public void HullProtectionSnapshotIsCompleteReadOnlyAndRejectsForeignFaces()
        {
            var mask = new BastionHullMask(2, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1)
            });
            var bastion = new Bastion("masked", 2, 2, hullMask: mask);
            var source = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(source.HasHullProtectionSnapshot, Is.True);
            CollectionAssert.AreEqual(mask.EnumerateExteriorFaces(), source.HullFaceProtection.Select(item => item.Face));
            Assert.That(source.HullFaceProtection.All(item => item.ArmorStatus == BastionArmorBreachStatus.BaseLayerNotConfigured), Is.True);

            BastionPresentationState Build(IEnumerable<HullFaceProtectionPresentationState> items) =>
                new BastionPresentationState(source.BastionId, source.Name, source.Width, source.DeckCount, source.Modules,
                    source.Passages, source.Brigades, source.HullFaces, source.PartitionBoundaries,
                    source.ExteriorAttachments, source.ExteriorSockets, items);

            var topologyOnly = Build(null);
            Assert.That(topologyOnly.HasHullProtectionSnapshot, Is.False);
            Assert.That(topologyOnly.HullFaceProtection, Is.Empty);
            Assert.That(topologyOnly.TryGetHullFaceProtection(source.HullFaces[0], out _), Is.False);
            var input = source.HullFaceProtection.ToList();
            var copy = Build(input);
            input.Clear();
            Assert.That(copy.HullFaceProtection.Count, Is.EqualTo(source.HullFaces.Count));
            Assert.Throws<NotSupportedException>(() => ((IList<HullFaceProtectionPresentationState>)copy.HullFaceProtection).Clear());
            Assert.Throws<ArgumentException>(() => Build(source.HullFaceProtection.Skip(1)));
            Assert.Throws<ArgumentException>(() => Build(source.HullFaceProtection.Concat(new[] { source.HullFaceProtection[0] })));
            Assert.Throws<ArgumentException>(() => Build(new HullFaceProtectionPresentationState[] { null }));
            var foreign = BastionPresentationStateFactory.Capture(new Bastion("foreign", 2, 2, hullMask: mask));
            Assert.Throws<ArgumentException>(() => Build(foreign.HullFaceProtection));
        }

        [Test]
        public void CapturesOnlyExteriorNamedSocketsAndActualReservations()
        {
            var bastion = new Bastion("sockets", 2, 2);
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var local = new GridPosition(0, 0);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, new IModuleFeatureDefinition[]
                {
                    new ExteriorSocketFeatureDefinition("mount", ExteriorSocketFunction.WeaponMount, local, GridDirection.Up),
                    new ExteriorSocketFeatureDefinition("unreserved", ExteriorSocketFunction.WeaponMount, local, GridDirection.Up),
                    new ExteriorSocketFeatureDefinition("hatch", ExteriorSocketFunction.InfantryHatch, local, GridDirection.Right),
                    new ExteriorSocketFeatureDefinition("internal", ExteriorSocketFunction.WeaponMount, local, GridDirection.Left)
                });
            var cell = new GridPosition(1, 1);
            var placed = bastion.TryInstallModule(definition, cell);
            Assert.That(placed.IsSuccess, Is.True);
            var id = placed.Module.Id;
            var roof = new BastionHullFace(cell, GridDirection.Up);
            var side = new BastionHullFace(cell, GridDirection.Right);

            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { roof },
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>(),
                Array.Empty<BastionAttachmentLocalBounds>(), new BastionExteriorSocketBinding(id, "mount", roof));
            var opening = new BastionExteriorOpening(Guid.NewGuid(), side, BastionExteriorOpeningType.Hatch, 0.1m, 0.4m,
                new BastionExteriorSocketBinding(id, "hatch", side));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(), new[] { roof })), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);

            var captured = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(new[] { "hatch", "mount", "unreserved" },
                captured.ExteriorSockets.Select(socket => socket.SocketKey));
            Assert.That(captured.ExteriorSocketCount, Is.EqualTo(3));
            Assert.That(captured.TryGetExteriorSocket(id, "internal", out _), Is.False);
            Assert.That(captured.TryGetExteriorSocket(id, "mount", out var mount), Is.True);
            Assert.That(mount.Face, Is.EqualTo(roof));
            Assert.That(mount.Function, Is.EqualTo(ExteriorSocketFunction.WeaponMount));
            Assert.That(mount.IsReserved, Is.True);
            Assert.That(captured.TryGetExteriorSocket(id, "unreserved", out var unreserved), Is.True);
            Assert.That(unreserved.Face, Is.EqualTo(roof));
            Assert.That(unreserved.IsReserved, Is.False);
            Assert.That(captured.TryGetExteriorSocket(id, "hatch", out var hatch), Is.True);
            Assert.That(hatch.Face, Is.EqualTo(side));
            Assert.That(hatch.Function, Is.EqualTo(ExteriorSocketFunction.InfantryHatch));
            Assert.That(hatch.IsReserved, Is.True);
            Assert.Throws<NotSupportedException>(() =>
                ((IList<ExteriorSocketPresentationState>)captured.ExteriorSockets).Clear());

            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.ExteriorSocketCount, Is.EqualTo(3));
            Assert.That(after.ExteriorSockets.All(socket => !socket.IsReserved), Is.True);
            Assert.That(mount.IsReserved, Is.True);
            Assert.That(hatch.IsReserved, Is.True);
            Assert.That(bastion.TryRemoveModule(id, out _), Is.True);
            Assert.That(BastionPresentationStateFactory.Capture(bastion).ExteriorSocketCount, Is.Zero);
        }

        [Test]
        public void ExteriorSocketSnapshotRejectsInconsistentKeysAndGeometry()
        {
            var bastion = new Bastion("sockets", 2, 1);
            var installed = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0));
            Assert.That(installed.IsSuccess, Is.True);
            var state = BastionPresentationStateFactory.Capture(bastion);
            var id = installed.Module.Id;
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var socket = new ExteriorSocketPresentationState(id, "test", ExteriorSocketFunction.WeaponMount, face, false);
            var copySource = new List<ExteriorSocketPresentationState> { socket };
            BastionPresentationState Build(IEnumerable<ExteriorSocketPresentationState> items) =>
                new BastionPresentationState(state.BastionId, state.Name, state.Width, state.DeckCount, state.Modules,
                    state.Passages, state.Brigades, state.HullFaces, state.PartitionBoundaries,
                    state.ExteriorAttachments, items);

            var copy = Build(copySource);
            copySource.Clear();
            Assert.That(copy.ExteriorSocketCount, Is.EqualTo(1));
            Assert.That(copy.TryGetExteriorSocket(id, "test", out var found), Is.True);
            Assert.That(found, Is.SameAs(socket));
            Assert.Throws<ArgumentException>(() => Build(new[] { socket, socket }));
            Assert.Throws<ArgumentException>(() => Build(new ExteriorSocketPresentationState[] { null }));
            Assert.Throws<ArgumentException>(() => Build(new[] { new ExteriorSocketPresentationState(Guid.NewGuid(),
                "test", ExteriorSocketFunction.WeaponMount, face, false) }));
            Assert.Throws<ArgumentException>(() => Build(new[] { new ExteriorSocketPresentationState(id,
                "test", ExteriorSocketFunction.WeaponMount,
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Up), false) }));
            Assert.Throws<ArgumentException>(() => Build(new[] { new ExteriorSocketPresentationState(id,
                "test", ExteriorSocketFunction.WeaponMount,
                new BastionHullFace(new GridPosition(0, 0), GridDirection.Right), false) }));
        }

        [Test]
        public void CapturesExteriorAttachmentsWithoutInferringGeometryOrChangingTopology()
        {
            var bastion = new Bastion("exterior", 2, 1);
            var baseline = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(baseline.ExteriorAttachmentCount, Is.Zero);

            var firstFace = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var secondFace = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            var contact = new BastionAttachmentLocalBounds(-0.25m, 1m, 1.4m, 2.5m);
            var obstruction = new BastionAttachmentLocalBounds(0.1m, 1m, 0.6m, 1.6m);
            var zone = new BastionAttachmentLocalBounds(0.2m, 1m, 0.8m, 1.2m);
            var explicitGeometry = new BastionExteriorAttachment(Guid.NewGuid(), new[] { firstFace },
                new[] { contact }, new[] { obstruction }, new[] { zone });
            var mountOnly = new BastionExteriorAttachment(Guid.NewGuid(), new[] { secondFace });
            Assert.That(bastion.TryInstallExteriorAttachment(explicitGeometry), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(mountOnly), Is.True);

            var captured = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(captured.ExteriorAttachmentCount, Is.EqualTo(2));
            CollectionAssert.AreEqual(new[] { explicitGeometry.Id, mountOnly.Id }.OrderBy(id => id),
                captured.ExteriorAttachments.Select(item => item.AttachmentId));
            CollectionAssert.AreEqual(baseline.HullFaces, captured.HullFaces);
            CollectionAssert.AreEqual(baseline.PartitionBoundaries, captured.PartitionBoundaries);
            Assert.That(captured.ModuleCount, Is.Zero);

            Assert.That(captured.TryGetExteriorAttachment(explicitGeometry.Id, out var item), Is.True);
            CollectionAssert.AreEqual(new[] { firstFace }, item.MountingFaces);
            CollectionAssert.AreEqual(new[] { contact }, item.ContactBounds);
            CollectionAssert.AreEqual(new[] { obstruction }, item.FireObstructionBounds);
            CollectionAssert.AreEqual(new[] { zone }, item.MountingZones);
            Assert.That(item.HasSocketBinding, Is.False);
            Assert.That(item.SocketModuleId, Is.Null);
            Assert.That(item.SocketKey, Is.Null);
            Assert.That(item.SocketFace, Is.Null);

            Assert.That(captured.TryGetExteriorAttachment(mountOnly.Id, out var legacy), Is.True);
            CollectionAssert.AreEqual(new[] { secondFace }, legacy.MountingFaces);
            Assert.That(legacy.ContactBounds, Is.Empty);
            Assert.That(legacy.FireObstructionBounds, Is.Empty);
            Assert.That(legacy.MountingZones, Is.Empty);

            Assert.That(bastion.TryRemoveExteriorAttachment(explicitGeometry.Id, out _), Is.True);
            var after = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(after.ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.That(after.TryGetExteriorAttachment(explicitGeometry.Id, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(captured.TryGetExteriorAttachment(explicitGeometry.Id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(item));
            CollectionAssert.AreEqual(new[] { contact }, retained.ContactBounds);
            Assert.Throws<NotSupportedException>(() =>
                ((IList<ExteriorAttachmentPresentationState>)captured.ExteriorAttachments).Clear());
            Assert.That(baseline.ExteriorAttachmentCount, Is.Zero);
        }

        [TestCase(ModuleDefinitionIds.TrackedMachineRoom, BastionExteriorAttachmentKind.TrackedRunningGear)]
        [TestCase(ModuleDefinitionIds.WheeledMachineRoom, BastionExteriorAttachmentKind.WheeledRunningGear)]
        [TestCase(ModuleDefinitionIds.WalkingMachineRoom, BastionExteriorAttachmentKind.WalkingRunningGear)]
        [TestCase(ModuleDefinitionIds.GravityMachineRoom, BastionExteriorAttachmentKind.GravityRunningGear)]
        public void CapturesGameRunningGearWithoutAddingADeck(string id, BastionExteriorAttachmentKind kind)
        {
            var definition = GameModuleDefinitions.CreateCatalog().GetRequired(id);
            var hull = new Bastion("Drive", 2, 1);
            var drive = hull.TryInstallModule(definition, default);
            Assert.That(drive.IsSuccess, Is.True);
            var socket = definition.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            var faces = new[]
            {
                new BastionHullFace(default, GridDirection.Down),
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Down)
            };
            var geometry = new[] { new BastionAttachmentLocalBounds(0m, -0.5m, 2m, 0m) };
            var binding = new BastionExteriorSocketBinding(drive.Module.Id, socket.SocketKey, faces[0]);
            var gear = new BastionExteriorAttachment(Guid.NewGuid(), faces, geometry,
                Array.Empty<BastionAttachmentLocalBounds>(), geometry, binding, kind);
            Assert.That(hull.TryInstallExteriorAttachment(gear), Is.True);
            var captured = BastionPresentationStateFactory.Capture(hull);
            var item = captured.ExteriorAttachments.Single();
            Assert.That(item.Kind, Is.EqualTo(kind));
            Assert.That(item.RequiredSocketFunction, Is.EqualTo(ExteriorSocketFunction.RunningGearMount));
            Assert.That(item.SocketModuleId, Is.EqualTo(drive.Module.Id));
            Assert.That(item.MountingFaces, Is.EqualTo(faces));
            Assert.That(item.ContactBounds, Is.EqualTo(geometry));
            Assert.That(captured.DeckCount, Is.EqualTo(1));
            Assert.That(hull.TryRemoveExteriorAttachment(gear.Id, out _), Is.True);
            Assert.That(captured.ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.That(BastionPresentationStateFactory.Capture(hull).ExteriorAttachmentCount, Is.Zero);
        }

        [Test]
        public void CapturesNamedExteriorSocketBindingAsValues()
        {
            var bastion = new Bastion("socket", 1, 1);
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var socket = new ExteriorSocketFeatureDefinition("test.mount", ExteriorSocketFunction.WeaponMount,
                new GridPosition(0, 0), GridDirection.Up);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement,
                new IModuleFeatureDefinition[] { socket });
            var installed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(installed.IsSuccess, Is.True);

            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face },
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>(),
                Array.Empty<BastionAttachmentLocalBounds>(),
                new BastionExteriorSocketBinding(installed.Module.Id, "test.mount", face));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            var captured = BastionPresentationStateFactory.Capture(bastion);
            var item = captured.ExteriorAttachments.Single();
            Assert.That(item.AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(item.HasSocketBinding, Is.True);
            Assert.That(item.SocketModuleId, Is.EqualTo(installed.Module.Id));
            Assert.That(item.SocketKey, Is.EqualTo("test.mount"));
            Assert.That(item.SocketFace, Is.EqualTo(face));
            Assert.That(item.ContactBounds, Is.Empty);
            Assert.That(item.FireObstructionBounds, Is.Empty);
            Assert.That(item.MountingZones, Is.Empty);
        }

        [Test]
        public void ExteriorAttachmentPresentationCopiesAndValidatesInputCollections()
        {
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var anotherFace = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
            var bounds = new BastionAttachmentLocalBounds(-1m, 0m, 1m, 2m);
            var faces = new List<BastionHullFace> { face };
            var contacts = new List<BastionAttachmentLocalBounds> { bounds };
            var blockers = new List<BastionAttachmentLocalBounds> { bounds };
            var zones = new List<BastionAttachmentLocalBounds> { bounds };
            var item = new ExteriorAttachmentPresentationState(Guid.NewGuid(), faces, contacts, blockers, zones);
            faces.Clear();
            contacts.Clear();
            blockers.Clear();
            zones.Clear();
            CollectionAssert.AreEqual(new[] { face }, item.MountingFaces);
            CollectionAssert.AreEqual(new[] { bounds }, item.ContactBounds);
            CollectionAssert.AreEqual(new[] { bounds }, item.FireObstructionBounds);
            CollectionAssert.AreEqual(new[] { bounds }, item.MountingZones);
            Assert.Throws<NotSupportedException>(() => ((IList<BastionHullFace>)item.MountingFaces).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)item.ContactBounds).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)item.FireObstructionBounds).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)item.MountingZones).Clear());

            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            Assert.Throws<ArgumentException>(() => new ExteriorAttachmentPresentationState(Guid.Empty,
                new[] { face }, empty, empty, empty));
            Assert.Throws<ArgumentException>(() => new ExteriorAttachmentPresentationState(Guid.NewGuid(),
                new[] { face, face }, empty, empty, empty));
            Assert.Throws<ArgumentException>(() => new ExteriorAttachmentPresentationState(Guid.NewGuid(),
                new[] { face }, new[] { default(BastionAttachmentLocalBounds) }, empty, empty));
            Assert.Throws<ArgumentException>(() => new ExteriorAttachmentPresentationState(Guid.NewGuid(),
                new[] { face }, empty, empty, empty, socketKey: "incomplete"));
            Assert.Throws<ArgumentException>(() => new ExteriorAttachmentPresentationState(Guid.NewGuid(),
                new[] { face }, empty, empty, empty, Guid.NewGuid(), "detached", anotherFace));
        }

        [Test]
        public void SnapshotRejectsDetachedExteriorMountsAndDuplicateIdentities()
        {
            var baseline = BastionPresentationStateFactory.Capture(new Bastion("exterior", 2, 1));
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var internalFace = new BastionHullFace(new GridPosition(0, 0), GridDirection.Right);
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var valid = new ExteriorAttachmentPresentationState(Guid.NewGuid(), new[] { face }, empty, empty, empty);
            var detached = new ExteriorAttachmentPresentationState(Guid.NewGuid(), new[] { internalFace }, empty, empty, empty);
            var absentModule = new ExteriorAttachmentPresentationState(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                Guid.NewGuid(), "mount", face);

            BastionPresentationState Snapshot(params ExteriorAttachmentPresentationState[] attachments) =>
                new BastionPresentationState(baseline.BastionId, baseline.Name, baseline.Width, baseline.DeckCount,
                    baseline.Modules, baseline.Passages, baseline.Brigades, baseline.HullFaces, baseline.PartitionBoundaries,
                    attachments);

            Assert.That(Snapshot(valid).ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.Throws<ArgumentException>(() => Snapshot(valid, valid));
            Assert.Throws<ArgumentException>(() => Snapshot(detached));
            Assert.Throws<ArgumentException>(() => Snapshot(absentModule));
            Assert.Throws<ArgumentException>(() => Snapshot(valid, null));
        }

        [TestCase(ModulePassageType.Door, 0, 75)]
        [TestCase(ModulePassageType.Hatch, 20, 45)]
        public void CapturesConfiguredOpeningOffsetsWithoutChangingEarlierSnapshot(
            ModulePassageType type, int startPercent, int endPercent)
        {
            var bastion = new Bastion("opening-test", 2, 2);
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var firstCell = new GridPosition(0, 0);
            var secondCell = type == ModulePassageType.Door
                ? new GridPosition(1, 0) : new GridPosition(0, 1);
            var first = bastion.TryInstallModule(definition, firstCell).Module;
            var second = bastion.TryInstallModule(definition, secondCell).Module;
            // Deliberately reverse traversal source/target: offsets remain canonical.
            var installed = bastion.TryInstallPassage(second.Id, first.Id,
                new GridBoundarySegment(secondCell, firstCell), type, ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            var passage = installed.Passage;
            var legacy = BastionPresentationStateFactory.Capture(bastion).Passages.Single();
            Assert.That(legacy.HasConfiguredOpening, Is.False);
            Assert.That(legacy.StartOffset, Is.Null);
            Assert.That(legacy.EndOffset, Is.Null);

            decimal start = startPercent / 100m;
            decimal end = endPercent / 100m;
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, start, end,
                new ArmorLayerDefinition("test-cover", 100, 0, 0, 0)), Is.True);
            var configured = BastionPresentationStateFactory.Capture(bastion).Passages.Single();
            Assert.That(configured.PassageId, Is.EqualTo(legacy.PassageId));
            Assert.That(configured.HasConfiguredOpening, Is.True);
            Assert.That(configured.StartOffset, Is.EqualTo(start));
            Assert.That(configured.EndOffset, Is.EqualTo(end));
            Assert.That(legacy.HasConfiguredOpening, Is.False);
            Assert.That(legacy.EndOffset, Is.Null);

            passage.SetState(ModulePassageState.Closed);
            var closed = BastionPresentationStateFactory.Capture(bastion).Passages.Single();
            Assert.That(closed.StartOffset, Is.EqualTo(start));
            Assert.That(closed.EndOffset, Is.EqualTo(end));
            Assert.That(closed.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(configured.State, Is.EqualTo(ModulePassageState.Open));
        }

        [Test]
        public void InvalidConfiguredOpeningIntervalsAreRejectedBySnapshot()
        {
            var wall = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var floor = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1));
            PassagePresentationState Snapshot(ModulePassageType type, GridBoundarySegment boundary,
                decimal? start, decimal? end) =>
                new PassagePresentationState(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                    boundary, type, ModulePassageTraversalMode.Bidirectional, ModulePassageState.Open, start, end);

            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, wall, 0m, null));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, wall, null, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, wall, 0.1m, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, wall, 0m, 0m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, wall, 0m, 1.1m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Hatch, floor, -0.1m, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Hatch, floor, 0.8m, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Door, floor, 0m, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Hatch, wall, 0.2m, 0.7m));
            Assert.Throws<ArgumentException>(() => Snapshot(ModulePassageType.Ladder, floor, 0.2m, 0.7m));
        }

        [Test]
        public void CapturesPartitionsWithoutSeamsInsideMulticellModule()
        {
            var bastion = new Bastion("partition-test", 3, 2);
            var before = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(before.PartitionBoundaries.Count, Is.EqualTo(7));
            var installed = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.LargeMachineRoom),
                new GridPosition(0, 0));
            Assert.That(installed.IsSuccess, Is.True);

            var after = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(BastionPartitionTopology.Capture(bastion), after.PartitionBoundaries);
            CollectionAssert.AreEqual(new[]
            {
                new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(2, 0)),
                new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(2, 1)),
                new GridBoundarySegment(new GridPosition(1, 1), new GridPosition(2, 1))
            }, after.PartitionBoundaries);
            Assert.That(before.PartitionBoundaries.Count, Is.EqualTo(7));
            CollectionAssert.AreEqual(before.HullFaces, after.HullFaces);
            Assert.That(bastion.TryRemoveModule(installed.Module.Id, out _), Is.True);
            CollectionAssert.AreEqual(before.PartitionBoundaries,
                BastionPresentationStateFactory.Capture(bastion).PartitionBoundaries);
            Assert.That(after.PartitionBoundaries.Count, Is.EqualTo(3));
        }

        [Test]
        public void PartitionsDoNotExtendIntoHullVoid()
        {
            var mask = new BastionHullMask(2, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1)
            });
            var state = BastionPresentationStateFactory.Capture(new Bastion("cut", 2, 2, mask));
            CollectionAssert.AreEqual(new[]
            {
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0)),
                new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1))
            }, state.PartitionBoundaries);
            Assert.That(state.PartitionBoundaries.All(edge =>
                mask.Contains(edge.CellA) && mask.Contains(edge.CellB)), Is.True);
        }

        [Test]
        public void PassageStateDoesNotRemoveConstructivePartition()
        {
            var bastion = new Bastion("door-partition", 2, 1);
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var source = bastion.TryInstallModule(definition, new GridPosition(0, 0)).Module;
            var target = bastion.TryInstallModule(definition, new GridPosition(1, 0)).Module;
            var passage = AddDoor(bastion, source, target);
            var open = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(open.PartitionBoundaries.Count, Is.EqualTo(1));
            Assert.That(open.PartitionBoundaries.Contains(passage.Boundary), Is.True);
            Assert.That(open.Passages.Single().State, Is.EqualTo(ModulePassageState.Open));

            passage.SetState(ModulePassageState.Closed);
            var closed = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(open.PartitionBoundaries, closed.PartitionBoundaries);
            Assert.That(closed.Passages.Single().State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(open.Passages.Single().State, Is.EqualTo(ModulePassageState.Open));
        }

        [Test]
        public void PartitionSnapshotCopiesKeysAndRejectsDuplicateMalformedOrOutsideBoundaries()
        {
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var other = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(0, 1));
            var edges = new[] { edge };
            var modules = Array.Empty<ModulePresentationState>();
            var passages = Array.Empty<PassagePresentationState>();
            var brigades = Array.Empty<BrigadePresentationState>();
            BastionPresentationState Capture(GridBoundarySegment[] partitions) =>
                new BastionPresentationState(Guid.NewGuid(), "test", 2, 2, modules, passages, brigades,
                    partitionBoundaries: partitions);

            var state = Capture(edges);
            edges[0] = other;
            Assert.That(state.PartitionBoundaries[0], Is.EqualTo(edge));
            Assert.Throws<ArgumentException>(() => Capture(new[] { edge, edge }));
            Assert.Throws<ArgumentException>(() => Capture(new[] { default(GridBoundarySegment) }));
            var outside = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(2, 0));
            Assert.Throws<ArgumentException>(() => Capture(new[] { outside }));
            Assert.That(new BastionPresentationState(Guid.NewGuid(), "legacy", 2, 2, modules)
                .PartitionBoundaries, Is.Empty);
        }

        [Test]
        public void CapturesHullMaskFacesIndependentlyOfModuleOccupancy()
        {
            var mask = new BastionHullMask(2, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1)
            });
            var bastion = new Bastion("hull-test", 2, 2, mask);
            var empty = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(empty.Modules, Is.Empty);
            Assert.That(empty.HullFaces.Count, Is.EqualTo(8));
            CollectionAssert.AreEqual(mask.EnumerateExteriorFaces().ToArray(), empty.HullFaces);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(0, 1), GridDirection.Right)), Is.True);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(1, 0), GridDirection.Up)), Is.True);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(0, 0), GridDirection.Right)), Is.False);

            var module = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0)).Module;
            Assert.That(module, Is.Not.Null);
            var occupied = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(empty.HullFaces, occupied.HullFaces);
            Assert.That(bastion.TryRemoveModule(module.Id, out _), Is.True);
            CollectionAssert.AreEqual(empty.HullFaces, BastionPresentationStateFactory.Capture(bastion).HullFaces);
            Assert.That(empty.Modules, Is.Empty);
        }

        [Test]
        public void CapturesEnclosedVoidBoundaryWithoutInventingInteriorFaces()
        {
            var cells = from deck in Enumerable.Range(0, 3)
                        from x in Enumerable.Range(0, 3)
                        where x != 1 || deck != 1
                        select new GridPosition(x, deck);
            var mask = new BastionHullMask(3, 3, cells);
            var state = BastionPresentationStateFactory.Capture(new Bastion("void", 3, 3, mask));
            Assert.That(state.HullFaces.Count, Is.EqualTo(16));
            CollectionAssert.AreEquivalent(new[]
            {
                new BastionHullFace(new GridPosition(0, 1), GridDirection.Right),
                new BastionHullFace(new GridPosition(2, 1), GridDirection.Left),
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Up),
                new BastionHullFace(new GridPosition(1, 2), GridDirection.Down)
            }, state.HullFaces.Where(face => face.AdjacentCell == new GridPosition(1, 1)).ToArray());
        }

        [Test]
        public void HullSnapshotCopiesSuppliedFacesAndRejectsDuplicateOrOutOfBoundsKeys()
        {
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
            var faces = new[] { face };
            var modules = Array.Empty<ModulePresentationState>();
            var passages = Array.Empty<PassagePresentationState>();
            var brigades = Array.Empty<BrigadePresentationState>();
            var state = new BastionPresentationState(Guid.NewGuid(), "test", 2, 2,
                modules, passages, brigades, faces);
            faces[0] = new BastionHullFace(new GridPosition(1, 1), GridDirection.Up);
            Assert.That(state.HullFaces[0], Is.EqualTo(face));

            Assert.Throws<ArgumentException>(() => new BastionPresentationState(Guid.NewGuid(),
                "test", 2, 2, modules, passages, brigades, new[] { face, face }));
            var outside = new BastionHullFace(new GridPosition(2, 0), GridDirection.Right);
            Assert.Throws<ArgumentException>(() => new BastionPresentationState(Guid.NewGuid(),
                "test", 2, 2, modules, passages, brigades, new[] { outside }));
        }

        [Test]
        public void SnapshotWithoutHullDataDoesNotInventRectangle()
        {
            var state = new BastionPresentationState(Guid.NewGuid(), "test", 2, 2,
                Array.Empty<ModulePresentationState>());
            Assert.That(state.HullFaces, Is.Empty);
        }

        [Test]
        public void CapturesBastionAndModuleState()
        {
            var bastion =
                new Bastion(
                    name: "snapshot-test",
                    width: 6,
                    deckCount: 3);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardGeneratorRoom),
                        new GridPosition(1, 0))
                    .Module;

            module.SetPowerMode(
                ModulePowerMode.Active);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.BastionId,
                Is.EqualTo(bastion.Id));

            Assert.That(
                state.Name,
                Is.EqualTo(bastion.Name));

            Assert.That(
                state.Width,
                Is.EqualTo(6));

            Assert.That(
                state.DeckCount,
                Is.EqualTo(3));

            Assert.That(
                state.ModuleCount,
                Is.EqualTo(1));

            ModulePresentationState moduleState =
                state.Modules[0];

            Assert.That(
                moduleState.ModuleId,
                Is.EqualTo(module.Id));

            Assert.That(
                moduleState.DefinitionId,
                Is.EqualTo(
                    module.Definition.Id));

            Assert.That(
                moduleState.Position,
                Is.EqualTo(
                    module.Position));

            Assert.That(
                moduleState.CurrentDurability,
                Is.EqualTo(
                    module.CurrentDurability));

            Assert.That(
                moduleState.RequestedPowerMode,
                Is.EqualTo(
                    ModulePowerMode.Active));
        }

        [Test]
        public void CapturedStateDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-snapshot-test",
                    width: 6,
                    deckCount: 3);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .SmallMachineRoom),
                        new GridPosition(0, 0))
                    .Module;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            ModulePresentationState captured =
                state.Modules[0];

            int capturedDurability =
                captured.CurrentDurability;

            ModulePowerMode capturedPowerMode =
                captured.RequestedPowerMode;

            module.ApplyDamage(
                module.Definition.MaxDurability);

            module.SetPowerMode(
                ModulePowerMode.Offline);

            Assert.That(
                captured.CurrentDurability,
                Is.EqualTo(
                    capturedDurability));

            Assert.That(
                captured.RequestedPowerMode,
                Is.EqualTo(
                    capturedPowerMode));

            Assert.That(
                module.TechnicalState,
                Is.EqualTo(
                    ModuleTechnicalState.Destroyed));

            Assert.That(
                module.RequestedPowerMode,
                Is.EqualTo(
                    ModulePowerMode.Offline));
        }

        [Test]
        public void ModulesAreCapturedInDeterministicGridOrder()
        {
            var bastion =
                new Bastion(
                    name: "ordering-test",
                    width: 6,
                    deckCount: 3);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance upperRight =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(3, 1))
                    .Module;

            ModuleInstance lower =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            ModuleInstance upperLeft =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 1))
                    .Module;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    lower.Id,
                    upperLeft.Id,
                    upperRight.Id
                },
                state.Modules
                    .Select(module =>
                        module.ModuleId)
                    .ToArray());
        }

        [Test]
        public void CapturesPassageState()
        {
            var bastion =
                new Bastion(
                    name: "passage-snapshot-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance left =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance right =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            bool adjacencyFound =
                bastion.TryGetModuleAdjacency(
                    left.Id,
                    right.Id,
                    out ModuleAdjacency adjacency);

            Assert.That(
                adjacencyFound,
                Is.True);

            ModulePassagePlacementResult placement =
                bastion.TryInstallPassage(
                    left.Id,
                    right.Id,
                    adjacency.SharedBoundaries[0],
                    ModulePassageType.Door,
                    ModulePassageTraversalMode
                        .Bidirectional);

            Assert.That(
                placement.IsSuccess,
                Is.True);

            placement.Passage.SetState(
                ModulePassageState.Locked);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.PassageCount,
                Is.EqualTo(1));

            PassagePresentationState passageState =
                state.Passages[0];

            Assert.That(
                passageState.PassageId,
                Is.EqualTo(
                    placement.Passage.Id));

            Assert.That(
                passageState.SourceModuleId,
                Is.EqualTo(left.Id));

            Assert.That(
                passageState.TargetModuleId,
                Is.EqualTo(right.Id));

            Assert.That(
                passageState.Type,
                Is.EqualTo(
                    ModulePassageType.Door));

            Assert.That(
                passageState.State,
                Is.EqualTo(
                    ModulePassageState.Locked));

            Assert.That(
                passageState.IsHorizontal,
                Is.True);
        }

        [Test]
        public void CapturedPassageDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-passage-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance left =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance right =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            bastion.TryGetModuleAdjacency(
                left.Id,
                right.Id,
                out ModuleAdjacency adjacency);

            ModulePassage passage =
                bastion.TryInstallPassage(
                        left.Id,
                        right.Id,
                        adjacency.SharedBoundaries[0],
                        ModulePassageType.Door,
                        ModulePassageTraversalMode
                            .Bidirectional)
                    .Passage;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            PassagePresentationState captured =
                state.Passages[0];

            passage.SetState(
                ModulePassageState.Blocked);

            Assert.That(
                captured.State,
                Is.EqualTo(
                    ModulePassageState.Open));

            Assert.That(
                passage.State,
                Is.EqualTo(
                    ModulePassageState.Blocked));
        }

        [Test]
        public void PassagesAreCapturedInDeterministicBoundaryOrder()
        {
            var bastion =
                new Bastion(
                    name: "passage-order-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance first =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance second =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            ModuleInstance third =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(2, 0))
                    .Module;

            ModulePassage rightPassage =
                AddDoor(
                    bastion,
                    second,
                    third);

            ModulePassage leftPassage =
                AddDoor(
                    bastion,
                    first,
                    second);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    leftPassage.Id,
                    rightPassage.Id
                },
                state.Passages
                    .Select(passage =>
                        passage.PassageId)
                    .ToArray());
        }

        private static ModulePassage AddDoor(
            Bastion bastion,
            ModuleInstance source,
            ModuleInstance target)
        {
            bool adjacencyFound =
                bastion.TryGetModuleAdjacency(
                    source.Id,
                    target.Id,
                    out ModuleAdjacency adjacency);

            Assert.That(
                adjacencyFound,
                Is.True);

            ModulePassagePlacementResult result =
                bastion.TryInstallPassage(
                    source.Id,
                    target.Id,
                    adjacency.SharedBoundaries[0],
                    ModulePassageType.Door,
                    ModulePassageTraversalMode
                        .Bidirectional);

            Assert.That(
                result.IsSuccess,
                Is.True);

            return result.Passage;
        }

        [Test]
        public void CapturesBrigadeStateAndOperationalPlacement()
        {
            var bastion =
                new Bastion(
                    name: "brigade-snapshot-test",
                    width: 6,
                    deckCount: 2);

            ModuleInstance repairBay =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardRepairBay),
                        new GridPosition(0, 0))
                    .Module;

            var brigade =
                new Brigade(
                    number: 7,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 5,
                    maximumPersonnel: 6,
                    experience: 65,
                    morale: 80,
                    fatigue: 15,
                    nickname: "Стальные руки");

            Assert.That(
                bastion.TryAddBrigade(
                    brigade),
                Is.True);

            BrigadeOperationalResult deployment =
                bastion.TryDeployBrigadeToModule(
                    brigade.Id,
                    repairBay.Id);

            Assert.That(
                deployment.IsSuccess,
                Is.True);

            BrigadeOperationalResult work =
                bastion.TryStartBrigadeWork(
                    brigade.Id);

            Assert.That(
                work.IsSuccess,
                Is.True);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.BrigadeCount,
                Is.EqualTo(1));

            BrigadePresentationState brigadeState =
                state.Brigades[0];

            Assert.That(
                brigadeState.BrigadeId,
                Is.EqualTo(brigade.Id));

            Assert.That(
                brigadeState.Number,
                Is.EqualTo(7));

            Assert.That(
                brigadeState.Type,
                Is.EqualTo(
                    BrigadeType.Mechanic));

            Assert.That(
                brigadeState.CurrentPersonnel,
                Is.EqualTo(5));

            Assert.That(
                brigadeState.MaximumUsefulPersonnel,
                Is.EqualTo(6));

            Assert.That(
                brigadeState.Experience,
                Is.EqualTo(65));

            Assert.That(
                brigadeState.Morale,
                Is.EqualTo(80));

            Assert.That(
                brigadeState.Fatigue,
                Is.EqualTo(15));

            Assert.That(
                brigadeState.Nickname,
                Is.EqualTo(
                    "Стальные руки"));

            Assert.That(
                brigadeState.CurrentModuleId,
                Is.EqualTo(
                    repairBay.Id));

            Assert.That(
                brigadeState.IsDeployed,
                Is.True);

            Assert.That(
                brigadeState.IsWorking,
                Is.True);
        }

        [Test]
        public void CapturedBrigadeDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-brigade-test",
                    width: 6,
                    deckCount: 2);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardRepairBay),
                        new GridPosition(0, 0))
                    .Module;

            var brigade =
                new Brigade(
                    number: 1,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6,
                    experience: 50,
                    morale: 90,
                    fatigue: 10);

            bastion.TryAddBrigade(
                brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                module.Id);

            bastion.TryStartBrigadeWork(
                brigade.Id);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            BrigadePresentationState captured =
                state.Brigades[0];

            brigade.ApplyCasualties(2);
            brigade.ChangeMorale(-30);
            brigade.ChangeFatigue(25);

            bastion.TryStopBrigadeWork(
                brigade.Id);

            Assert.That(
                captured.CurrentPersonnel,
                Is.EqualTo(6));

            Assert.That(
                captured.Morale,
                Is.EqualTo(90));

            Assert.That(
                captured.Fatigue,
                Is.EqualTo(10));

            Assert.That(
                captured.IsWorking,
                Is.True);

            Assert.That(
                brigade.CurrentPersonnel,
                Is.EqualTo(4));

            Assert.That(
                brigade.Morale,
                Is.EqualTo(60));

            Assert.That(
                brigade.Fatigue,
                Is.EqualTo(35));
        }

        [Test]
        public void BrigadesAreCapturedInDeterministicOrder()
        {
            var bastion =
                new Bastion(
                    name: "brigade-order-test",
                    width: 4,
                    deckCount: 2);

            var firstId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000001");

            var secondId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000002");

            var thirdId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000003");

            var laterNumber =
                new Brigade(
                    id: thirdId,
                    number: 3,
                    type: BrigadeType.Gunner,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            var sameNumberSecond =
                new Brigade(
                    id: secondId,
                    number: 2,
                    type: BrigadeType.Recruit,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            var sameNumberFirst =
                new Brigade(
                    id: firstId,
                    number: 2,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            // Добавляем в намеренно перемешанном порядке.
            bastion.TryAddBrigade(
                laterNumber);

            bastion.TryAddBrigade(
                sameNumberSecond);

            bastion.TryAddBrigade(
                sameNumberFirst);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    sameNumberFirst.Id,
                    sameNumberSecond.Id,
                    laterNumber.Id
                },
                state.Brigades
                    .Select(brigade =>
                        brigade.BrigadeId)
                    .ToArray());
        }
    }
}
