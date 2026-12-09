using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleWeaponLaunchPositionStatus
    {
        Resolved,
        ConnectionUnavailable,
        AnchorNotConfigured,
        AnchorOutsideModule,
        AnchorInHull,
        CoordinateUnrepresentable
    }

    /// <summary>Read-only snapshot of a configured origin, not permission to fire.</summary>
    public sealed class BattleWeaponLaunchPositionResult
    {
        public BattleWeaponLaunchPositionStatus Status { get; }
        public BastionWeaponExteriorConnection Connection { get; }
        public BattlePosition? Position { get; }

        internal BattleWeaponLaunchPositionResult(BattleWeaponLaunchPositionStatus status,
            BastionWeaponExteriorConnection connection, BattlePosition? position = null)
        {
            Status = status;
            Connection = connection;
            Position = position;
        }
    }

    /// <summary>Resolve the explicitly configured fixed launch anchor of one weapon
    /// against a supplied participant pose. No guessed muzzle or legacy fallback.
    /// Articulated muzzle geometry and path clearance are separate concerns.</summary>
    public static class BattleWeaponLaunchPositionQuery
    {
        public static BattleWeaponLaunchPositionResult Assess(BattleParticipant participant,
            Guid moduleId, string mountKey)
        {
            var transform = new BattleBastionGeometryTransform(participant);
            var bastion = participant.Bastion;
            var connection = BastionWeaponExteriorConnectionQuery.Assess(bastion, moduleId, mountKey);
            BattleWeaponLaunchPositionResult Reject(BattleWeaponLaunchPositionStatus status) =>
                new BattleWeaponLaunchPositionResult(status, connection);

            if (connection.Status != BastionWeaponExteriorConnectionStatus.Connected)
                return Reject(BattleWeaponLaunchPositionStatus.ConnectionUnavailable);
            var anchor = connection.Socket.LaunchAnchor;
            if (anchor == null)
                return Reject(BattleWeaponLaunchPositionStatus.AnchorNotConfigured);
            if (!bastion.TryGetModule(moduleId, out var module))
                return Reject(BattleWeaponLaunchPositionStatus.ConnectionUnavailable);

            try
            {
                var point = transform.ToBattlePoint(module.Position.X + anchor.X,
                    module.Position.Deck + anchor.Deck);
                if (connection.Opening != null)
                {
                    var size = module.Definition.Size;
                    if (anchor.X <= 0m || anchor.X >= size.Width ||
                        anchor.Deck <= 0m || anchor.Deck >= size.Height)
                        return Reject(BattleWeaponLaunchPositionStatus.AnchorOutsideModule);

                    // Rounding in the world transform must not turn a strict
                    // interior origin into an origin on the module boundary.
                    var bounds = transform.ToBattleBounds(new BastionAttachmentLocalBounds(
                        module.Position.X, module.Position.Deck,
                        (decimal)module.Position.X + size.Width, (decimal)module.Position.Deck + size.Height));
                    if (point.X <= bounds.Min.X || point.X >= bounds.Max.X ||
                        point.Y <= bounds.Min.Y || point.Y >= bounds.Max.Y)
                        return Reject(BattleWeaponLaunchPositionStatus.CoordinateUnrepresentable);
                }
                else
                {
                    // A point in any hull cell, including its boundary, cannot
                    // be the configured origin of an exterior weapon.
                    foreach (var cell in bastion.HullMask.EnumerateCells())
                    {
                        var bounds = transform.ToBattleBounds(new BastionAttachmentLocalBounds(
                            cell.X, cell.Deck, (decimal)cell.X + 1m, (decimal)cell.Deck + 1m));
                        if (bounds.Contains(point))
                            return Reject(BattleWeaponLaunchPositionStatus.AnchorInHull);
                    }
                }
                return new BattleWeaponLaunchPositionResult(BattleWeaponLaunchPositionStatus.Resolved, connection, point);
            }
            catch (OverflowException)
            {
                return Reject(BattleWeaponLaunchPositionStatus.CoordinateUnrepresentable);
            }
            catch (ArgumentException)
            {
                return Reject(BattleWeaponLaunchPositionStatus.CoordinateUnrepresentable);
            }
        }
    }
}
