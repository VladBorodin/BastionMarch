using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// One unconfirmed view intention and its intel-only estimate.
    /// No order id, live participant, session, accuracy or readiness result.
    /// </summary>
    public sealed class TechnicalBattleAimDraft
    {
        public Guid SourceParticipantId { get; }
        public Guid WeaponModuleId { get; }
        public string MountKey { get; }
        public BattleAimTarget Target { get; }
        public BattleIntelAimPresentationState Estimate { get; }

        internal TechnicalBattleAimDraft(Guid source, OwnedWeaponPresentationState weapon,
            BattleAimTarget target, BattleIntelAimPresentationState estimate)
        {
            SourceParticipantId = source;
            WeaponModuleId = weapon.ModuleId;
            MountKey = weapon.MountKey;
            Target = target;
            Estimate = estimate;
        }
    }

    /// <summary>
    /// An aim draft for exactly one selected own mount. World intentions never
    /// follow contacts. Local points must be explicitly requested against
    /// the focused, current disclosed envelope, not a module or collider.
    /// </summary>
    public sealed class TechnicalBattleAimSelection
    {
        private OwnedBattleBastionState _own;
        private OwnedWeaponPresentationState _weapon;
        private BattleIntelPresentationState _intel;
        private TechnicalBattleIntelOutline? _focus;

        public BattleAimKind Mode { get; private set; } = BattleAimKind.WorldPoint;
        public TechnicalBattleAimDraft Draft { get; private set; }
        public bool CanAimAtPoint => _weapon != null &&
            (_weapon.AimModes & WeaponAimModes.Point) != 0;
        public bool CanAimAtArea => _weapon != null &&
            (_weapon.AimModes & WeaponAimModes.Area) != 0;
        public bool CanAimAtContact => CanAimAtPoint && TryGetFocusedContact(out _);
        public bool CanRecallWorldAim => _weapon?.BoundWorldAim is BattleAimTarget target &&
            Supports(target.Kind) && !target.HasSameIntent(Draft?.Target);

        public void Reconcile(OwnedBattleBastionState own, OwnedWeaponPresentationState selected,
            BattleIntelPresentationState intel, TechnicalBattleIntelOutline? focus)
        {
            OwnedWeaponPresentationState weapon = null;
            if (own != null && intel != null && own.SideId == intel.ViewingSideId && selected != null)
                own.WeaponRoster.TryGetWeapon(selected.ModuleId, selected.MountKey, out weapon);

            bool sameSource = weapon != null && _weapon != null &&
                _own?.ParticipantId == own.ParticipantId && _intel?.ViewingSideId == intel.ViewingSideId &&
                _weapon.ModuleId == weapon.ModuleId &&
                string.Equals(_weapon.MountKey, weapon.MountKey, StringComparison.Ordinal);
            _own = own;
            _weapon = weapon;
            _intel = intel;
            _focus = focus;

            // Do not turn a lost or stale local contact into a new target.
            // A new world intention always requires another explicit gesture.
            if (!sameSource || !Supports(Mode))
            {
                Reset();
                return;
            }

            if (Draft == null)
                return;
            if (Draft.Target.Kind == BattleAimKind.ParticipantLocalPoint &&
                Draft.Target.ParticipantId != _focus?.ObservationId)
            {
                Clear();
                return;
            }
            // Re-estimate only from the new intel snapshot; do not resolve
            // against BattleSpace or accumulate rounding from screen pixels.
            if (!TryPublish(Draft.Target))
                Clear();
        }

        public bool TrySetMode(BattleAimKind mode)
        {
            if (!Supports(mode))
                return false;
            if (mode != Mode)
            {
                Clear();
                Mode = mode;
            }
            return true;
        }

        public bool TrySetPoint(BattlePosition point)
        {
            if (!CanAimAtPoint || _intel == null)
                return false;
            // Capture the disclosed plane only on an explicit gesture. Reconcile
            // and recall keep the exact world target even when the focus changes.
            if (Mode == BattleAimKind.WorldPoint)
                return TryPublish(BattleAimTarget.AtWorldPoint(point, _focus?.Plane ?? 0));

            if (Mode != BattleAimKind.ParticipantLocalPoint ||
                !TryGetFocusedContact(out var contact) ||
                !BattleParticipantCoordinateProjection.TryCreate(contact, out var projection) ||
                !projection.TryBattleToLocal(point, out var localPoint))
                return false;
            return TryPublish(BattleAimTarget.AtParticipant(contact.ParticipantId, localPoint));
        }

        public bool TrySetArea(BattleBounds area)
        {
            if (Mode != BattleAimKind.WorldArea || !CanAimAtArea || _intel == null ||
                area.Max.X <= area.Min.X || area.Max.Y <= area.Min.Y)
                return false;
            return TryPublish(BattleAimTarget.AtWorldArea(area, _focus?.Plane ?? 0));
        }

        // An explicit gesture restores only the selected mount's actual binding.
        // Switching mounts still clears the draft. No previous screen point or order is replayed.
        public bool TryRecallWorldAim()
        {
            if (!CanRecallWorldAim)
                return false;
            var target = _weapon.BoundWorldAim;
            if (!TryPublish(target))
                return false;
            Mode = target.Kind;
            return true;
        }

        public void Clear() => Draft = null;

        private bool Supports(BattleAimKind mode) => mode switch
        {
            BattleAimKind.WorldPoint => CanAimAtPoint,
            BattleAimKind.ParticipantLocalPoint => CanAimAtContact,
            BattleAimKind.WorldArea => CanAimAtArea,
            _ => false
        };

        private void Reset()
        {
            Clear();
            Mode = !CanAimAtPoint && CanAimAtArea ? BattleAimKind.WorldArea : BattleAimKind.WorldPoint;
        }

        private bool TryGetFocusedContact(out ObservedBattleContactState contact)
        {
            contact = null;
            return _intel != null && _focus.HasValue && !_focus.Value.IsArea &&
                _intel.TryGetContact(_focus.Value.ObservationId, out contact) &&
                contact.HasObservedGeometry && contact.Freshness == BattleContactFreshness.CurrentAtSnapshot;
        }

        private bool TryPublish(BattleAimTarget target)
        {
            var estimate = _intel.EstimateAim(target);
            if ((target.Kind == BattleAimKind.WorldArea ? !estimate.BattleArea.HasValue : !estimate.BattlePoint.HasValue) ||
                (target.Kind == BattleAimKind.ParticipantLocalPoint &&
                    estimate.Status != BattleIntelAimStatus.CurrentObservation))
                return false;
            Draft = new TechnicalBattleAimDraft(_own.ParticipantId, _weapon, target, estimate);
            return true;
        }
    }
}
