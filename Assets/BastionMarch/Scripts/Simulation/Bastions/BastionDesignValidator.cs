using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using static BastionMarch.Simulation.Bastions.BastionDesignSeverity;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Validate the installed draft, then the requested simultaneous duties.
    /// This does not start a session, issue orders, allocate power or consume supplies.</summary>
    public static partial class BastionDesignValidator
    {
        public static BastionDesignReport Assess(Bastion hull, BastionMission mission = null,
            ModuleDefinitionCatalog catalog = null, ArmorSlopeProfile profile = ArmorSlopeProfile.Balanced,
            IEnumerable<ArmorTransition> transitions = null)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));

            var issues = new List<BastionDesignIssue>();
            var contour = BastionArmorContour.Build(hull, profile, transitions);
            foreach (var issue in contour.Issues)
                issues.Add(new BastionDesignIssue(issue.IsError ? Construction : Warning,
                    BastionDesignIssueCode.ArmorContour, issue.IsError ? (GridPosition?)null : issue.Cell,
                    contourCode: issue.Code, contourCorner: issue.Corner));

            var power = hull.PreviewPowerDistribution();
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            var propulsion = BastionPropulsionAssessment.Calculate(hull, profiles, power);
            if (hull.HullMask.CellCount > BastionArmorContour.MaxPreviewCells)
                return new BastionDesignReport(false, issues, contour, power, propulsion, null);

            var modules = hull.Modules.OrderBy(m => m.Position.Deck).ThenBy(m => m.Position.X).ToArray();
            CheckHull(hull.HullMask, modules, issues);
            foreach (var passage in hull.Passages.Where(p => p.Type == ModulePassageType.Hatch))
                issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.UnsupportedInternalHatch,
                    passage.Boundary.CellA, passageId: passage.Id));
            CheckDefinitions(hull, modules, catalog ?? GameModuleDefinitions.CreateCatalog(), issues);
            CheckSupport(hull, modules, power, issues);
            BastionLoadAssessment load = null;
            if (mission != null)
            {
                var check = new MissionCheck(hull, mission, power, profiles, issues);
                check.CheckPosts();
                if (mission.RequireMovement)
                    load = check.CheckMovement(propulsion, modules);
                BastionFireValidator.Assess(hull, mission.Fire, Math.Max(0L, power.PowerReserve), (code, id) =>
                {
                    hull.TryGetModule(id, out var module);
                    issues.Add(new BastionDesignIssue(Mission, BastionDesignIssueCode.Fire,
                        module?.Position, id, fireCode: code));
                });
            }
            return new BastionDesignReport(mission != null, issues, contour, power, propulsion, load);
        }

        private static void CheckHull(BastionHullMask mask, ModuleInstance[] modules, List<BastionDesignIssue> issues)
        {
            // Equipment connectivity and structural connectivity are independent.
            var cells = mask.EnumerateCells().ToArray();
            if (mask.CellCount != (long)mask.Width * mask.DeckCount)
            {
                var remaining = new HashSet<GridPosition>(cells);
                var pending = new Queue<GridPosition>();
                void Visit(int x, int deck)
                {
                    var cell = new GridPosition(x, deck);
                    if (remaining.Remove(cell))
                        pending.Enqueue(cell);
                }

                Visit(cells[0].X, cells[0].Deck);
                while (pending.Count != 0)
                {
                    var cell = pending.Dequeue();
                    Visit(cell.X - 1, cell.Deck);
                    Visit(cell.X + 1, cell.Deck);
                    Visit(cell.X, cell.Deck - 1);
                    Visit(cell.X, cell.Deck + 1);
                }
                if (remaining.Count != 0)
                    issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.DisconnectedHull,
                        cells.First(remaining.Contains)));
            }

            // Staggered short shafts cannot substitute for one full-height cargo lift.
            int bottom = cells[0].Deck;
            int height = cells[cells.Length - 1].Deck - bottom + 1;
            if (height > 1 && !modules.Any(m => m.Definition.Type == ModuleType.CargoShaft &&
                    m.Position.Deck == bottom && m.Definition.Size.Height == height))
                issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.MissingShaft, cells[0]));
        }

        private static void CheckDefinitions(Bastion hull, ModuleInstance[] modules,
            ModuleDefinitionCatalog catalog, List<BastionDesignIssue> issues)
        {
            BastionExteriorAttachmentKind? chassis = null;
            foreach (var module in modules)
            {
                var actual = module.Definition;
                if (!catalog.TryGet(actual.Id, out var expected))
                    issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.UnknownDefinition,
                        module.Position, module.Id));
                else if (expected.Type != actual.Type || expected.Category != actual.Category ||
                    !expected.Size.Equals(actual.Size) || !SameFunctions(expected, actual))
                    issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.DefinitionMismatch,
                        module.Position, module.Id));

                // Compare the internal drives even if a draft has no undercarriage yet.
                // Legacy stand-alone motors have no running-gear profile.
                if (actual.TryGetFeature<PropulsionFeatureDefinition>(out var motor) && motor.RunningGear != null)
                {
                    var kind = motor.RunningGear.Kind;
                    chassis ??= kind;
                    if (chassis != kind)
                        issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.MixedRunningGear,
                            module.Position, module.Id));
                    if (!hull.HasRunningGear(module.Id, kind))
                        issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.MissingExteriorConnection,
                            module.Position, module.Id));
                }

                foreach (var weapon in module.WeaponMounts)
                    if (BastionWeaponExteriorConnectionQuery.Assess(hull, module.Id, weapon.MountKey).Status !=
                        BastionWeaponExteriorConnectionStatus.Connected)
                        issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.MissingExteriorConnection,
                            module.Position, module.Id));

                if (actual.Id == ModuleDefinitionIds.CrewedTurretStation &&
                    (!hull.IsExteriorSocketReserved(module.Id, "turret") ||
                     !hull.IsExteriorSocketReserved(module.Id, "ladder") ||
                     !hull.HullMask.HasOpenHorizontalSpan(module.Position.X, module.Position.X + 1,
                         module.Position.Deck, GridDirection.Up)))
                    issues.Add(new BastionDesignIssue(Construction, BastionDesignIssueCode.MissingTurretAccess,
                        module.Position, module.Id));
            }
        }

        // Compare functional identity across independently materialized catalogs, not object references.
        private static bool SameFunctions(ModuleDefinition expected, ModuleDefinition actual)
        {
            if (expected.NameLocalizationKey != actual.NameLocalizationKey ||
                expected.MassKg != actual.MassKg || expected.Cost != actual.Cost ||
                expected.MaxDurability != actual.MaxDurability ||
                expected.DamagedDurabilityThreshold != actual.DamagedDurabilityThreshold ||
                expected.CriticalDurabilityThreshold != actual.CriticalDurabilityThreshold ||
                expected.HeatGeneration != actual.HeatGeneration ||
                expected.ActivePowerConsumption != actual.ActivePowerConsumption ||
                expected.IdlePowerConsumption != actual.IdlePowerConsumption ||
                expected.Features.Count != actual.Features.Count ||
                !expected.Features.Select(f => f?.GetType()).OrderBy(t => t?.FullName, StringComparer.Ordinal)
                    .SequenceEqual(actual.Features.Select(f => f?.GetType()).OrderBy(t => t?.FullName, StringComparer.Ordinal)))
                return false;
            if (expected.CrewRequirement.WorkRequirements.Count != actual.CrewRequirement.WorkRequirements.Count)
                return false;
            foreach (var job in expected.CrewRequirement.WorkRequirements)
                if (!actual.CrewRequirement.TryGetRequirement(job.WorkType, out var current) ||
                    current.MinimumPersonnel != job.MinimumPersonnel || current.OptimalPersonnel != job.OptimalPersonnel ||
                    current.MaximumUsefulPersonnel != job.MaximumUsefulPersonnel)
                    return false;
            var sockets = actual.GetFeatures<ExteriorSocketFeatureDefinition>();
            foreach (var socket in expected.GetFeatures<ExteriorSocketFeatureDefinition>())
                if (!sockets.Any(s => s.SocketKey == socket.SocketKey && s.Direction == socket.Direction &&
                    s.LocalCell == socket.LocalCell && s.Function == socket.Function &&
                    s.WeaponMountKey == socket.WeaponMountKey && s.LaunchAnchor?.X == socket.LaunchAnchor?.X &&
                    s.LaunchAnchor?.Deck == socket.LaunchAnchor?.Deck))
                    return false;
            var weapons = actual.GetFeatures<WeaponMountFeatureDefinition>();
            foreach (var weapon in expected.GetFeatures<WeaponMountFeatureDefinition>())
                if (!weapons.Any(w => SameWeapon(w, weapon)))
                    return false;

            // These are single-profile functions in the construction catalog.
            bool Same<T, TValue>(Func<T, TValue> values) where T : class, IModuleFeatureDefinition =>
                expected.Features.OfType<T>().Select(values).SequenceEqual(actual.Features.OfType<T>().Select(values));

            return Same((PowerGenerationFeatureDefinition p) => (p.MaximumPowerOutput, p.FuelConsumptionPerTurn)) &&
                Same((PropulsionFeatureDefinition p) =>
                    (p.HorsePower, p.RunningGear?.Kind, p.FuelConsumptionPerTurn, p.BaseWearPerTurn)) &&
                Same((AmmoStorageFeatureDefinition s) => (s.CapacityVolumeUnits, s.OutputThroughputPerTurn)) &&
                Same((CrewAccommodationFeatureDefinition h) =>
                    (h.BerthCount, h.NominalPersonnelCapacity, h.EmergencyPersonnelCapacity)) &&
                Same((VentilationFeatureDefinition v) =>
                    (v.SupportedPersonnelCapacity, v.SmokeExtractionPerTurn, v.HeatRemovalPerTurn)) &&
                Same((RepairSupportFeatureDefinition r) =>
                    (r.RepairPointsPerTurn, r.MaximumConcurrentJobs, r.SparePartsCapacityUnits));
        }

        private static bool SameWeapon(WeaponMountFeatureDefinition a, WeaponMountFeatureDefinition b) =>
            a.MountKey == b.MountKey && a.WeaponTypeId == b.WeaponTypeId &&
            a.DeliveryMode == b.DeliveryMode && a.EnergySupplyMode == b.EnergySupplyMode &&
            a.EnergyAccumulatorKey == b.EnergyAccumulatorKey &&
            a.EnergyPerShot == b.EnergyPerShot && a.RequiredGunners == b.RequiredGunners &&
            a.PreparationPhases == b.PreparationPhases && a.AimingPhases == b.AimingPhases &&
            a.ReloadPhases == b.ReloadPhases && a.CooldownPhases == b.CooldownPhases &&
            a.CanReloadManually == b.CanReloadManually && a.ManualReloadPhases == b.ManualReloadPhases &&
            a.AimModes == b.AimModes && a.AimSector?.CenterDegrees == b.AimSector?.CenterDegrees &&
            a.AimSector?.HalfWidthDegrees == b.AimSector?.HalfWidthDegrees &&
            a.AccuracyProfile?.BaseDeviationDegrees == b.AccuracyProfile?.BaseDeviationDegrees &&
            a.DeliveryProfile?.MaximumRange == b.DeliveryProfile?.MaximumRange &&
            a.DeliveryProfile?.TravelDistancePerPhase == b.DeliveryProfile?.TravelDistancePerPhase &&
            a.DeliveryProfile?.BypassesShields == b.DeliveryProfile?.BypassesShields &&
            a.DeliveryProfile?.ReleasesPayloadOnShieldContact == b.DeliveryProfile?.ReleasesPayloadOnShieldContact &&
            a.DeliveryProfile?.ReleasesPayloadOnInteriorEntry == b.DeliveryProfile?.ReleasesPayloadOnInteriorEntry &&
            a.ImpactProfile?.KineticUnits == b.ImpactProfile?.KineticUnits &&
            a.ImpactProfile?.ThermalUnits == b.ImpactProfile?.ThermalUnits &&
            a.ImpactProfile?.ExplosiveUnits == b.ImpactProfile?.ExplosiveUnits &&
            a.ImpactProfile?.ExplosiveRadius == b.ImpactProfile?.ExplosiveRadius &&
            a.Magazine?.CompatibilityKey == b.Magazine?.CompatibilityKey &&
            a.Magazine?.FeedFormatId == b.Magazine?.FeedFormatId &&
            a.Magazine?.CapacityRounds == b.Magazine?.CapacityRounds &&
            a.Magazine?.DefaultRoundsPerAction == b.Magazine?.DefaultRoundsPerAction;

        private static void CheckSupport(Bastion hull, ModuleInstance[] modules,
            BastionPowerDistributionResult power, List<BastionDesignIssue> issues)
        {
            if (power.HasLoadShedding)
                issues.Add(new BastionDesignIssue(Warning, BastionDesignIssueCode.PowerReduced));
            var people = hull.CalculateCrewRosterSummary().TotalPersonnel;
            var capacity = hull.CalculateCrewCapacity();
            if (people > capacity.NominalAccommodationCapacity)
                issues.Add(new BastionDesignIssue(Warning, BastionDesignIssueCode.OverNominalAccommodation));
            long ventilation = 0;
            foreach (var module in modules)
            {
                if (module.Definition.TryGetFeature<VentilationFeatureDefinition>(out var vent) &&
                    power.Allocations.Any(a => a.ModuleId == module.Id && a.EffectiveMode == ModulePowerMode.Active))
                    ventilation += vent.SupportedPersonnelCapacity;

                if (!module.Definition.TryGetFeature<CrewAccommodationFeatureDefinition>(out _))
                    continue;
                for (int y = 0; y < module.Definition.Size.Height; y++)
                for (int x = 0; x < module.Definition.Size.Width; x++)
                {
                    var cell = new GridPosition(module.Position.X + x, module.Position.Deck + y);
                    var preview = BastionHabitationPreview.Assess(hull, cell);
                    if (preview.Space != HabitationSpace.ExistingQuarters || preview.Restrictions != HabitationRestriction.None)
                        issues.Add(new BastionDesignIssue(Warning, BastionDesignIssueCode.UnsafeQuarters,
                            cell, module.Id, restrictions: preview.Restrictions));
                }
            }
            if (people > ventilation)
                issues.Add(new BastionDesignIssue(Warning, BastionDesignIssueCode.InsufficientVentilation));
        }
    }
}
