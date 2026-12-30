using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class DamageControl
    {
        // A seal consumes the same mobile team's watch as routine patching.
        internal ModuleInstance SealStation { get; set; }
        internal bool SealWorkGranted { get; set; }
    }

    public sealed partial class RangeImpactResolver
    {
        private RangeHazardFrame _frame;
        private FirstMarchAssignment _medical;
        private readonly List<BastionHullFace> _breaches = new();
        private readonly HashSet<Guid> _exposed = new();
        private int _sealStock = 2;

        private void ConfigureEmergencyService()
        {
            _medical = _crew.Assignments.Single(a => a.Brigade.Type == BrigadeType.Medical);
            // The exercise declares its ordinary doors and ladders explicitly.
            // Neither an unknown wall nor the shaft transit adapter is an air path.
            foreach (var door in Hull.Passages)
            {
                if (door.IsCargoShaftCorridor || door.IsCargoShaftLadder ||
                    Hull.TryGetPartitionIsolation(door.Boundary,out _)) continue;
                Hull.TryConfigurePartitionIsolation(door.Boundary,BattleInteriorIsolationState.NotIsolated);
            }
            _frame = new RangeHazardFrame { Seals = _sealStock, MedicalAt = _medical.Current?.Id };
            Hazards = new RangeHazardReport(0,Emergency,Array.Empty<RangeHazardSite>(),
                Array.Empty<RangeHazardBreach>(),_frame,_crew);
        }

        private void FindBreaches()
        {
            _control.SealStation = null;
            _breaches.Clear();
            _exposed.Clear();
            foreach (var face in Hull.HullMask.EnumerateExteriorFaces())
            {
                if (!Hull.TryGetBaseArmor(face,out var plate) || !plate.IsDestroyed) continue;
                var state = BastionArmorBreachQuery.AssessExterior(Hull,face);
                if (!state.IsBreached) continue;
                _breaches.Add(face);
                if (state.IsEmergencySealed || !Hull.TryGetModuleAt(face.Cell,out var post)) continue;
                _exposed.Add(post.Id);
                if (state.HasOpening || Emergency != RangeEmergency.SealBreach || _sealStock == 0 ||
                    !post.CanHostRoutineWork || _control.SealStation != null && face != Hazards.SealTarget)
                    continue;
                _control.SealStation = post;
                _frame.SealTarget = face;
            }
        }

        private RangeHazardBreach[] SealBreaches()
        {
            BastionHullFace? installed = null;
            if (_control.SealWorkGranted && _frame.SealTarget is BastionHullFace target)
            {
                _frame.Sealing = true;
                _frame.SealWork = 1 + (target == Hazards.SealTarget ? Hazards.SealProgress : 0);
                if (_frame.SealWork >= 2 && Hull.TryInstallEmergencySeal(target,20,out _))
                {
                    installed = target;
                    _sealStock--;
                }
            }
            _frame.Seals = _sealStock;
            return _breaches.Select(face =>
            {
                var state = BastionArmorBreachQuery.AssessExterior(Hull,face);
                bool fresh = !state.IsEmergencySealed && !Hazards.Breaches.Any(b => b.Face == face && b.Open);
                return new RangeHazardBreach(state,fresh,face == installed);
            }).ToArray();
        }

        private void FirstAid()
        {
            var med = _medical;
            _frame.MedicalAt = med.Current?.Id;
            if (!med.CanAct || med.Panicked || !FirstMarchReadiness.Intact(_battery.Hospital) ||
                Hazardous(med.Current)) return;
            FirstMarchAssignment patient = null;
            ModuleRoute route = null;
            foreach (var team in _crew.Assignments)
            {
                if (team.Brigade.SeverelyWoundedPersonnel == 0 || team.Current == null ||
                    Hazardous(team.Current)) continue;
                var path = _crew.EmergencyRoute(med.Current,team.Current);
                if (path == null || route != null && path.StepCount >= route.StepCount) continue;
                route = path;
                patient = team;
            }
            med.Target = patient?.Current ?? med.Home;
            med.Route = route ?? _crew.EmergencyRoute(med.Current,med.Home);
            med.Blocked = med.Route == null;
            if (med.Blocked) return;
            if (patient == null && med.Current == med.Home)
            {
                if (!med.Working) Hull.TryStartBrigadeWork(med.Brigade.Id);
                return;
            }
            _frame.MedicalTarget = med.Target.Id;
            if (med.Working && !Hull.TryStopBrigadeWork(med.Brigade.Id).IsSuccess) return;
            if (med.Route.StepCount > 0)
            {
                var step = med.Route.Steps[0];
                if (!Hull.TryGetModule(step.ToModuleId,out var destination) || Hazardous(destination) ||
                    !Hull.TryMoveBrigade(med.Brigade.Id,step.FromModuleId,step.ToModuleId,step.PassageId).IsSuccess)
                {
                    med.Blocked = true;
                    return;
                }
                _frame.MedicalAt = step.ToModuleId;
                med.Route = _crew.EmergencyRoute(destination,med.Target);
                return; // A crossing and treating someone take separate watches.
            }
            if (patient != null && patient.Brigade.TryStabilizeWound(Hull))
            {
                _frame.Stabilized = 1;
                _frame.AidedTeam = patient.Brigade.Number;
            }
        }

        private bool Hazardous(ModuleInstance post) => _smoke.TryGetValue(post,out int density) &&
            density >= 4 || _fires.TryGetValue(post.Id,out var fire) && fire.Intensity > 0;
    }
}
