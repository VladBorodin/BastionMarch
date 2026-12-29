using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    // Keep the existing fixture surface. The shared assembly contains no test dependency.
    internal sealed class ReferenceBattery
    {
        private readonly ShowcaseBattery _battery;
        internal Bastion Hull => _battery.Hull;
        internal ModuleInstance Quarters => _battery.Quarters;
        internal ModuleInstance Vent => _battery.Vent;
        internal ModuleInstance Shaft => _battery.Shaft;
        internal ModuleInstance Generator => _battery.Generator;
        internal ModuleInstance Shops => _battery.Shops;
        internal ModuleInstance Store => _battery.Store;
        internal ModuleInstance Beam => _battery.Beam;
        internal ModuleInstance Gun => _battery.Gun;
        internal ModuleInstance[] Drives { get; }
        internal ModulePassage GunLadder => _battery.GunLadder;
        internal ModulePassage StoreDoor => _battery.StoreDoor;
        internal AmmoPackageDefinition Package => _battery.Package;
        internal AmmoFeedLineState Line => _battery.Line;

        internal ReferenceBattery(bool mobile = false, bool original = false, BastionHullMask hullMask = null)
        {
            _battery = ShowcaseBattery.CreateReference(mobile, original, hullMask);
            Drives = _battery.Drives.ToArray();
        }

        internal Brigade Assign(ModuleInstance module, BrigadeType type, int number, int experience = 100)
        {
            var crew = new Brigade(number, type, 3, 3, experience: experience);
            Assert.That(Hull.TryAddBrigade(crew), Is.True);
            Assert.That(Hull.TryDeployBrigadeToModule(crew.Id, module.Id).IsSuccess, Is.True);
            return crew;
        }
    }
}
