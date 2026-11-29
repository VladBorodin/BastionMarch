namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Текущее состояние оружейной установки.
    /// </summary>
    public enum WeaponMountStage
    {
        Idle,
        Preparing,
        Aiming,
        ReadyToFire,
        Recovering
    }
}
