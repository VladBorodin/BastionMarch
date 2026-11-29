namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Способ доставки воздействия до цели.
    /// Не определяет характер причиняемых повреждений.
    /// </summary>
    public enum WeaponDeliveryMode
    {
        InstantBeam,
        DirectProjectile,
        BallisticProjectile,
        GuidedProjectile
    }
}
