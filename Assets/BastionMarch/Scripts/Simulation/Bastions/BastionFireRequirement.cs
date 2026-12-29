using System;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// One mount's demand for a series of standard salvos. Shots counts actions,
    /// not individual rounds. Package and FeedLine describe optional replenishment.
    /// The brigade and its route are checked by the mission validator.
    /// </summary>
    public sealed class BastionFireRequirement
    {
        public Guid ModuleId { get; }
        public string MountKey { get; }
        public Guid BrigadeId { get; }
        public int Shots { get; }
        public AmmoPackageDefinition Package { get; }
        public AmmoFeedLineState FeedLine { get; }

        public BastionFireRequirement(Guid moduleId, string mountKey, Guid brigadeId, int shots,
            AmmoPackageDefinition package = null, AmmoFeedLineState feedLine = null)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Weapon module id is required.", nameof(moduleId));
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException("Weapon mount key is required.", nameof(mountKey));
            if (shots < 1)
                throw new ArgumentOutOfRangeException(nameof(shots));

            ModuleId = moduleId;
            MountKey = mountKey;
            BrigadeId = brigadeId;
            Shots = shots;
            Package = package;
            FeedLine = feedLine;
        }
    }
}
