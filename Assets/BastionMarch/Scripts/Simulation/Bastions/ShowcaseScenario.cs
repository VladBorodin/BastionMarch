using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// An isolated 12 × 3 training assembly. The displayed route is a preview, not a
    /// movement order. Only explicit controls modify this assembly. Create a fresh
    /// instance to restart the drill, never attach a live battle to it.
    /// </summary>
    public sealed partial class ShowcaseScenario
    {
        private readonly ShowcaseBattery _battery;
        private readonly WeaponMagazineState _magazine;
        public Bastion Hull => _battery.Hull;
        public ModuleDefinitionCatalog Catalog => _battery.Catalog;
        public ModuleInstance Gun => _battery.Gun;
        public ModuleInstance Beam => _battery.Beam;
        public ModuleInstance Quarters => _battery.Quarters;
        public ModuleInstance UpperQuarters { get; private set; }
        public ModuleInstance Generator => _battery.Generator;
        public ModuleInstance Shaft => _battery.Shaft;
        public ModuleInstance Store => _battery.Store;
        public ModuleInstance Vent => _battery.Vent;
        public ModuleInstance Shops => _battery.Shops;
        public IReadOnlyList<ModuleInstance> Drives => _battery.Drives;

        // Forward descent at X=11. The alternative descent at X=10 enters the store.
        public ModulePassage GunLadder => _battery.GunLadder;
        public bool LadderBlocked => GunLadder.State == ModulePassageState.Blocked;

        // X=10 to X=11 on deck 0. This door controls people, not the overhead feed.
        public ModulePassage StoreDoor => _battery.StoreDoor;
        public bool StoreDoorOpen => StoreDoor.State == ModulePassageState.Open;
        public bool GeneratorOnline => Generator.EffectivePowerMode == ModulePowerMode.Active;
        public BastionMission Mission { get; }
        public BastionDesignReport Report { get; private set; }

        /// <summary>Cells for drawing, including the horizontal corridor behind the lift.
        /// Travel time comes from the route steps, not the number of cells.</summary>
        public IReadOnlyList<GridPosition> CrewRoute { get; private set; }
        /// <summary>Index into CrewRoute reached at the end of each actual route step.</summary>
        public IReadOnlyList<int> PhaseEnds { get; private set; }
        public bool HasCrewRoute => TravelPhases.HasValue;
        public int? TravelPhases { get; private set; }

        public AmmoFeedLineState Line => _battery.Line;
        public AmmoPackageDefinition Package => _battery.Package;
        public IReadOnlyList<GridPosition> FeedRoute => Line.Definition.RouteCells;
        public int DeliveryPhases => Line.Definition.DeliveryPhases;
        public int StoredPackages => Store.AmmoStorage.GetFullPackageCount(Package.Id);
        public int LoadedRounds => _magazine.RemainingRounds;
        public bool FeedCompleted { get; private set; }
        public bool FeedAvailable => !FeedCompleted &&
            AmmoFeedLineAssessor.Assess(Hull.ResourceSupplyGrid, Line, Package).IsAllowed;

        public static ShowcaseScenario Create() => new ShowcaseScenario();

        private ShowcaseScenario()
        {
            _battery = ShowcaseBattery.CreateThreeDeck();
            UpperQuarters = _battery.UpperQuarters;
            if (!Gun.TryGetWeaponMount("projectile", out var mount) || mount.Magazine == null)
                throw new InvalidOperationException("The training assembly requires a magazine.");
            _magazine = mount.Magazine;
            var gunners = Deploy(Quarters, BrigadeType.Gunner, 1);
            var beamCrew = Deploy(UpperQuarters, BrigadeType.Gunner, 2);
            _beamCrewId = beamCrew.Id;
            var engineers = Deploy(Generator, BrigadeType.Engineer, 3);
            var logistics = Deploy(Store, BrigadeType.Logistics, 4);
            for (int i = 0; i < Drives.Count; i++)
            {
                var mechanics = Deploy(Drives[i], BrigadeType.Mechanic, 5 + i, 50);
                if (!Hull.TryStartBrigadeWork(mechanics.Id).IsSuccess)
                    throw new InvalidOperationException("Could not staff the drive.");
            }

            // Gross mass and kg/hp are explicit training assumptions, not a mass derived
            // from a decorative mesh or a balance change for real machines.
            Mission = new BastionMission(Quarters.Id, new[]
            {
                new BastionFireRequirement(Gun.Id, "projectile", gunners.Id, 5, Package, Line),
                new BastionFireRequirement(Beam.Id, "beam", beamCrew.Id, 1)
            }, new[]
            {
                new BastionPostRequirement(Generator.Id, engineers.Id, WorkType.Engineering),
                new BastionPostRequirement(Store.Id, logistics.Id, WorkType.Logistics)
            }, requireMovement: true, grossMassKg: 200000, kilogramsPerHorsePower: 100);
            Habitation = HabitationPlan.Create(Hull, insulated: true);
            Refresh();
        }

        private Brigade Deploy(ModuleInstance module, BrigadeType type, int number, int experience = 100)
        {
            var crew = new Brigade(number, type, 3, 3, experience: experience);
            if (!Hull.TryAddBrigade(crew) || !Hull.TryDeployBrigadeToModule(crew.Id, module.Id).IsSuccess)
                throw new InvalidOperationException("Could not deploy brigade " + number);
            return crew;
        }

        public void SetLadderBlocked(bool blocked)
        {
            Hull.EnsureTurnSessionAvailable();
            GunLadder.SetState(blocked ? ModulePassageState.Blocked : ModulePassageState.Open);
            Refresh();
        }

        public void SetStoreDoorOpen(bool open)
        {
            Hull.EnsureTurnSessionAvailable();
            StoreDoor.SetState(open ? ModulePassageState.Open : ModulePassageState.Closed);
            Refresh();
        }

        public void SetGeneratorOnline(bool online)
        {
            Hull.EnsureTurnSessionAvailable();
            Generator.SetPowerMode(online ? ModulePowerMode.Active : ModulePowerMode.Offline);
            Hull.ResolvePowerDistribution();
            Refresh();
        }

        /// <summary>Explicit, single-phase feed drill. The real delivery manager owns the
        /// inventory transaction. This instance has no battle session or shared turn clock.</summary>
        public bool TryFeed()
        {
            Hull.EnsureTurnSessionAvailable();
            if (!FeedAvailable || DeliveryPhases != 1)
                return false;

            var delivery = new AmmoFeedDeliveryManager(Hull.ResourceSupplyGrid);
            if (delivery.TryStart(Line, Package, out var job) != AmmoFeedDeliveryStartFailureReason.None)
                return false;
            var outcome = delivery.Advance(job.JobId, turnNumber: 1, actionPhase: 1);
            FeedCompleted = outcome.Status == AmmoFeedDeliveryStatus.Delivered;
            Refresh();
            return FeedCompleted;
        }

        /// <summary>Re-evaluate after external changes to the draft. No work or delivery is advanced.</summary>
        public void Refresh()
        {
            Report = BastionDesignValidator.Assess(Hull, Mission, Catalog);
            var result = Hull.FindModuleRoute(Quarters.Id, Gun.Id);
            TravelPhases = result.IsSuccess ? result.Route.StepCount : (int?)null;
            if (result.IsSuccess)
                CrewRoute = ExpandRoute(result.Route);
            else
            {
                CrewRoute = Array.Empty<GridPosition>();
                PhaseEnds = Array.Empty<int>();
            }
        }

        // Every room along this route is one deck high and one or two cells wide.
        // Include both cells of a wide room and expand logical shaft passages from
        // their actual topology. Never interpolate through a missing passage.
        private IReadOnlyList<GridPosition> ExpandRoute(ModuleRoute route)
        {
            var cells = new List<GridPosition> { Quarters.Position };
            var ends = new List<int>();
            void Add(GridPosition next)
            {
                var previous = cells[cells.Count - 1];
                if (previous == next)
                    return;
                if (Math.Abs(previous.X - next.X) + Math.Abs(previous.Deck - next.Deck) != 1)
                    throw new InvalidOperationException("Non-adjacent training path at " + next);
                cells.Add(next);
            }

            foreach (var step in route.Steps)
            {
                if (step.CorridorSection != null)
                {
                    var corridor = step.CorridorSection;
                    bool forward = corridor.LeftModuleId == step.FromModuleId;
                    Add(forward ? corridor.LeftCell : corridor.RightCell);
                    Add(corridor.ShaftCell);
                    Add(forward ? corridor.RightCell : corridor.LeftCell);
                }
                else if (step.LadderSection != null)
                {
                    var ladder = step.LadderSection;
                    bool up = ladder.Lower.AdjacentModuleId == step.FromModuleId;
                    var enter = up ? ladder.Lower : ladder.Upper;
                    var leave = up ? ladder.Upper : ladder.Lower;
                    Add(enter.AdjacentCell);
                    Add(enter.ShaftCell);
                    Add(leave.ShaftCell);
                    Add(leave.AdjacentCell);
                }
                else
                {
                    var edge = step.Boundary;
                    bool forward = Hull.TryGetModuleAt(edge.CellA, out var atA) && atA.Id == step.FromModuleId;
                    Add(forward ? edge.CellA : edge.CellB);
                    Add(forward ? edge.CellB : edge.CellA);
                }
                ends.Add(cells.Count - 1);
            }
            PhaseEnds = ends.AsReadOnly();
            return cells.AsReadOnly();
        }
    }
}
