using System;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>View-only selection bound to one own immutable roster.</summary>
    public sealed class TechnicalBattleWeaponSelection
    {
        private OwnedWeaponRosterPresentationState _roster;
        public OwnedWeaponPresentationState Selected { get; private set; }

        // The current domain only fires the installed ammunition type.
        // Another stock package is a reload operation, not a HUD selection.
        public string SelectedAmmunitionId => Selected?.HasAmmunitionForDefaultAction == true
            ? Selected.LoadedAmmunitionId : null;

        public void Reconcile(OwnedWeaponRosterPresentationState roster)
        {
            OwnedWeaponPresentationState replacement = null;
            if (Selected != null && roster != null && _roster?.BastionId == roster.BastionId)
                roster.TryGetWeapon(Selected.ModuleId, Selected.MountKey, out replacement);
            _roster = roster;
            Selected = replacement;
        }

        public bool TrySelect(Guid moduleId, string mountKey)
        {
            if (_roster == null || !_roster.TryGetWeapon(moduleId, mountKey, out var weapon))
                return false;
            Selected = weapon;
            return true;
        }

        public void Clear() => Selected = null;
    }
}
