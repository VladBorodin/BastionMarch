using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions
{
    public readonly struct BastionPostRequirement
    {
        public Guid ModuleId { get; }
        public Guid BrigadeId { get; }
        public WorkType Work { get; }

        public BastionPostRequirement(Guid moduleId, Guid brigadeId, WorkType work)
        {
            ModuleId = moduleId;
            BrigadeId = brigadeId;
            Work = work;
        }
    }

    /// <summary>Simultaneous duties on this particular hull. A fire order includes its gunnery post.</summary>
    public sealed class BastionMission
    {
        public Guid MusterModuleId { get; }
        public IReadOnlyList<BastionFireRequirement> Fire { get; }
        public IReadOnlyList<BastionPostRequirement> Posts { get; }
        public bool RequireMovement { get; }
        public long GrossMassKg { get; }
        public int KilogramsPerHorsePower { get; }
        public int? MaxTravelPhases { get; }

        public BastionMission(Guid musterModuleId, IEnumerable<BastionFireRequirement> fire = null,
            IEnumerable<BastionPostRequirement> posts = null, bool requireMovement = false,
            long grossMassKg = 0, int kilogramsPerHorsePower = 0, int? maxTravelPhases = null)
        {
            if (maxTravelPhases < 0)
                throw new ArgumentOutOfRangeException(nameof(maxTravelPhases));
            MusterModuleId = musterModuleId;
            Fire = Array.AsReadOnly(fire?.ToArray() ?? Array.Empty<BastionFireRequirement>());
            if (Fire.Any(order => order == null))
                throw new ArgumentException("Missing fire requirement.", nameof(fire));
            Posts = Array.AsReadOnly(posts?.ToArray() ?? Array.Empty<BastionPostRequirement>());
            RequireMovement = requireMovement;
            GrossMassKg = grossMassKg;
            KilogramsPerHorsePower = kilogramsPerHorsePower;
            MaxTravelPhases = maxTravelPhases;
        }
    }

    public enum BastionDesignSeverity { Construction, Mission, Warning }

    public enum BastionDesignIssueCode
    {
        DisconnectedHull,
        MissingShaft,
        UnsupportedInternalHatch,
        UnknownDefinition,
        DefinitionMismatch,
        MissingExteriorConnection,
        MissingTurretAccess,
        ArmorContour,
        EmptyMission,
        InvalidMuster,
        InvalidPost,
        PostUnavailable,
        MissingBrigade,
        BrigadeUnavailable,
        BrigadeConflict,
        InsufficientPersonnel,
        NoRoute,
        RequiresCompartmentRoute,
        RequiresLadderRoute,
        TravelTooLong,
        Fire,
        PowerReduced,
        MissingRunningGear,
        MissingLoadData,
        InvalidGrossMass,
        ExceedsDesignLoad,
        InsufficientTraction,
        ReducedPropulsion,
        InsufficientVentilation,
        OverNominalAccommodation,
        UnsafeQuarters,
        MixedRunningGear
    }

    public sealed class BastionDesignIssue
    {
        public BastionDesignSeverity Severity { get; }
        public BastionDesignIssueCode Code { get; }
        public GridPosition? Cell { get; }
        public Guid? ModuleId { get; }
        public Guid? BrigadeId { get; }
        public Guid? PassageId { get; }
        public BastionFireIssueCode? FireCode { get; }
        public ArmorContourIssueCode? ContourCode { get; }
        public GridPosition? ContourCorner { get; }
        public HabitationRestriction Restrictions { get; }
        public int? RequiredTravelPhases { get; }

        internal BastionDesignIssue(BastionDesignSeverity severity, BastionDesignIssueCode code,
            GridPosition? cell = null, Guid? moduleId = null, Guid? brigadeId = null, Guid? passageId = null,
            BastionFireIssueCode? fireCode = null, HabitationRestriction restrictions = HabitationRestriction.None,
            int? requiredTravelPhases = null, ArmorContourIssueCode? contourCode = null,
            GridPosition? contourCorner = null)
        {
            Severity = severity;
            Code = code;
            Cell = cell;
            ModuleId = moduleId;
            BrigadeId = brigadeId;
            PassageId = passageId;
            FireCode = fireCode;
            ContourCode = contourCode;
            ContourCorner = contourCorner;
            Restrictions = restrictions;
            RequiredTravelPhases = requiredTravelPhases;
        }
    }

    public sealed class BastionDesignReport
    {
        public bool CanApply { get; }
        public bool MissionChecked { get; }
        public bool CanDeploy { get; }
        public IReadOnlyList<BastionDesignIssue> Issues { get; }
        public BastionArmorContour Contour { get; }
        public BastionPowerDistributionResult Power { get; }
        public BastionPropulsionAssessment Propulsion { get; }
        public BastionLoadAssessment Load { get; }

        internal BastionDesignReport(bool missionChecked, List<BastionDesignIssue> issues, BastionArmorContour contour,
            BastionPowerDistributionResult power, BastionPropulsionAssessment propulsion, BastionLoadAssessment load)
        {
            MissionChecked = missionChecked;
            Issues = Array.AsReadOnly(issues.ToArray());
            CanApply = Issues.All(issue => issue.Severity != BastionDesignSeverity.Construction);
            CanDeploy = missionChecked && CanApply && Issues.All(issue => issue.Severity != BastionDesignSeverity.Mission);
            Contour = contour;
            Power = power;
            Propulsion = propulsion;
            Load = load;
        }
    }
}
