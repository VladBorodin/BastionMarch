namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Source of the pulse energy required for a weapon action. This describes
    /// energy consumption, not electrical dependencies of aiming or guidance.
    /// </summary>
    public enum WeaponEnergySupplyMode
    {
        None,
        DirectGrid,
        LocalAccumulator,
        // Connected capacitor bank in a different installed Bastion module.
        SharedAccumulator
    }
}
