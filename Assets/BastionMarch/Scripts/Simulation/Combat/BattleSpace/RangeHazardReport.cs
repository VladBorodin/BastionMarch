using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum RangeEmergency { Automatic, SaveMagazine, SealBreach }

    public readonly struct RangeHazardBreach
    {
        public BastionHullFace Face { get; }
        public bool Open { get; }
        public bool New { get; }
        public bool Sealed { get; }
        public bool HasOpening { get; }

        internal RangeHazardBreach(BastionArmorBreachSnapshot state, bool fresh, bool sealedNow)
        {
            Face = state.ExteriorFace.Value;
            Open = !state.IsEmergencySealed;
            New = fresh;
            Sealed = sealedNow;
            HasOpening = state.HasOpening;
        }
    }

    public readonly struct RangeHazardSite
    {
        public Guid ModuleId { get; }
        public GridPosition Position { get; }
        public int Smoke { get; }
        public int Fire { get; }
        public int Damage { get; }
        public int TeamNumber { get; }
        public int Wounded { get; }
        public IReadOnlyList<int> WoundedTeams { get; }
        public int Morale { get; }
        public bool Spread { get; }
        public GridPosition? From { get; }
        public GridPosition? SmokeFrom { get; }
        public bool Blast { get; }

        internal RangeHazardSite(ModuleInstance post, int smoke, int fire, int damage,
            FirstMarchAssignment team, int[] woundedTeams, GridPosition? from, GridPosition? smokeFrom, bool blast)
        {
            ModuleId = post.Id;
            Position = post.Position;
            Smoke = smoke;
            Fire = fire;
            Damage = damage;
            TeamNumber = team?.Brigade.Number ?? 0;
            Morale = team?.Brigade.Morale ?? -1;
            Wounded = woundedTeams.Length;
            WoundedTeams = Array.AsReadOnly(woundedTeams);
            From = from;
            SmokeFrom = smokeFrom;
            Spread = from.HasValue;
            Blast = blast;
        }
    }

    /// <summary>One immutable owner-side observation. Event counts apply
    /// to this phase, while smoke, injuries and openings can persist.</summary>
    public sealed class RangeHazardReport
    {
        internal static readonly RangeHazardReport Empty = new();
        public int Phase { get; }
        public RangeEmergency Emergency { get; }
        public int MagazineCountdown { get; }
        public int MagazineProgress { get; }
        public int LostPackages { get; }
        public int Wounded { get; }
        public int TotalWounded { get; }
        public int Severe { get; }
        public bool Drill { get; }
        public bool Detonated => LostPackages > 0;
        public bool Saved { get; }
        public bool PumpActive { get; }
        public bool Sealing { get; }
        public BastionHullFace? SealTarget { get; }
        public int SealProgress { get; }
        public int Seals { get; }
        public int Stabilized { get; }
        public int AidedTeam { get; }
        public Guid? MedicalAt { get; }
        public Guid? MedicalTarget { get; }
        public IReadOnlyList<RangeHazardSite> Sites { get; } = Array.Empty<RangeHazardSite>();
        public IReadOnlyList<RangeHazardBreach> Breaches { get; } = Array.Empty<RangeHazardBreach>();

        private RangeHazardReport() { }
        internal RangeHazardReport(int phase, RangeEmergency order, RangeHazardSite[] sites,
            RangeHazardBreach[] breaches, RangeHazardFrame frame, FirstMarchCrew crew)
        {
            Phase = phase;
            Emergency = order;
            Sites = Array.AsReadOnly(sites);
            Breaches = Array.AsReadOnly(breaches);
            MagazineCountdown = frame.Countdown;
            MagazineProgress = frame.Cooling;
            LostPackages = frame.Lost;
            Drill = frame.Drill;
            Saved = frame.Saved;
            PumpActive = frame.Pump;
            Sealing = frame.Sealing;
            SealTarget = frame.SealTarget;
            SealProgress = frame.SealWork;
            Seals = frame.Seals;
            Stabilized = frame.Stabilized;
            AidedTeam = frame.AidedTeam;
            MedicalAt = frame.MedicalAt;
            MedicalTarget = frame.MedicalTarget;
            Wounded = sites.Sum(s => s.Wounded);
            Severe = crew.Assignments.Sum(a => a.Brigade.SeverelyWoundedPersonnel);
            TotalWounded = Severe + crew.Assignments.Sum(a => a.Brigade.LightlyWoundedPersonnel);
        }
    }

    internal sealed class RangeHazardFrame
    {
        internal int Countdown, Cooling, Lost, SealWork, Seals, Stabilized, AidedTeam;
        internal bool Drill, Saved, Pump, Sealing;
        internal Guid? MedicalAt, MedicalTarget;
        internal BastionHullFace? SealTarget;
    }

    public sealed partial class GunneryBattery
    {
        public bool HazardsEnabled => _effects?.HazardsEnabled == true;
        public RangeHazardReport Hazards => _effects?.Hazards ?? RangeHazardReport.Empty;
        public RangeEmergency Emergency => _effects?.Emergency ?? RangeEmergency.Automatic;
        public bool CanDrillMagazine => _effects?.CanDrillMagazine == true;
        internal void EnableHazards()
        {
            if (!Mobile || !BattleStations) throw new InvalidOperationException("Battle stations required.");
            Effects.EnableHazards();
        }

        internal bool TryDrillMagazine() => HazardsEnabled && Effects.TryDrillMagazine();
        internal bool TrySetEmergency(RangeEmergency order) => HazardsEnabled && Effects.TrySetEmergency(order);
    }

    public sealed partial class RangeImpactResolver
    {
        private bool _drillQueued, _drillUsed;
        public RangeHazardReport Hazards { get; private set; } = RangeHazardReport.Empty;
        public bool HazardsEnabled { get; private set; }
        public RangeEmergency Emergency { get; private set; }
        public bool CanDrillMagazine => HazardsEnabled && !_drillQueued && !_drillUsed &&
            Hazards.MagazineCountdown == 0 && _battery.Store.CurrentDurability > 0 &&
            _battery.Store.AmmoStorage.StoredPackageIds.Count > 0;

        public RangeImpactResolver(FirstMarchBattery battery, FirstMarchCrew crew, bool hazards)
            : this(battery,crew)
        {
            if (hazards) EnableHazards();
        }

        internal void EnableHazards()
        {
            if (HazardsEnabled || _control.Phase != 0)
                throw new InvalidOperationException("The emergency service must be set up at deployment.");
            Hull.EnsureTurnSessionAvailable();
            ConfigureEmergencyService();
            HazardsEnabled = true;
        }

        public bool TryDrillMagazine()
        {
            if (!CanDrillMagazine) return false;
            Hull.EnsureTurnSessionAvailable();
            _drillQueued = true;
            return true;
        }

        public bool TrySetEmergency(RangeEmergency order)
        {
            if (!HazardsEnabled || order < RangeEmergency.Automatic ||
                order > RangeEmergency.SealBreach || Emergency == order) return false;
            Hull.EnsureTurnSessionAvailable();
            Emergency = order;
            return true;
        }
    }
}
