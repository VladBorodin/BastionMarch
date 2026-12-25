using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Неизменяемый снимок данных бастиона,
    /// необходимых текущему Presentation-слою.
    /// </summary>
    public sealed class BastionPresentationState
    {
        public Guid BastionId { get; }

        public string Name { get; }

        public int Width { get; }

        public int DeckCount { get; }

        public IReadOnlyList<ModulePresentationState>
            Modules
        {
            get;
        }

        public IReadOnlyList<PassagePresentationState>
            Passages
        {
            get;
        }

        // Logical transit paths are not physical passages or rendered apertures.
        public IReadOnlyList<PassagePresentationState> CargoShaftCorridors { get; }
        public IReadOnlyList<PassagePresentationState> CargoShaftLadders { get; }

        public IReadOnlyList<BrigadePresentationState>
            Brigades
        {
            get;
        }

        /// <summary>
        /// Constructive hull/non-hull faces, not a claim about armor,
        /// openings or whether a void communicates with the outside.
        /// Empty when no hull geometry was supplied to the snapshot.
        /// </summary>
        public IReadOnlyList<BastionHullFace> HullFaces { get; }

        /// <summary>
        /// All structural cells, including empty compartments. An omitted
        /// projection is not an empty hull or a full rectangular mask.
        /// </summary>
        public bool HasCompartmentSnapshot { get; }
        public IReadOnlyList<BastionCompartment> Compartments { get; }
        public int CompartmentCount => Compartments.Count;
        public IReadOnlyList<CompartmentDoorPresentationState> CompartmentDoors { get; }
        private readonly Dictionary<Guid, CompartmentDoorPresentationState> _compartmentDoorsById = new();
        public bool TryGetCompartmentDoor(Guid doorId, out CompartmentDoorPresentationState door) =>
            _compartmentDoorsById.TryGetValue(doorId, out door);
        private readonly Dictionary<GridPosition, BastionCompartment> _compartmentsByCell = new();

        /// <summary>
        /// Constructive shared boundaries between compartments. A passage
        /// can occupy part of a partition; this list does not imply a solid wall.
        /// Empty when no partition topology was supplied.
        /// </summary>
        public IReadOnlyList<GridBoundarySegment> PartitionBoundaries { get; }

        /// <summary>
        /// Installed exterior elements and their explicit geometry.
        /// Not additional hull cells, modules or a claim about weapon readiness.
        /// </summary>
        public IReadOnlyList<ExteriorAttachmentPresentationState> ExteriorAttachments { get; }

        public int ExteriorAttachmentCount => ExteriorAttachments.Count;

        /// <summary>Structurally exterior named sockets, independent of installed equipment.</summary>
        public IReadOnlyList<ExteriorSocketPresentationState> ExteriorSockets { get; }

        public int ExteriorSocketCount => ExteriorSockets.Count;

        /// <summary>
        /// Complete per-face protection projection when supplied. A topology-only
        /// snapshot must not be interpreted as intact or unarmored hull.
        /// </summary>
        public bool HasHullProtectionSnapshot { get; }
        public IReadOnlyList<HullFaceProtectionPresentationState> HullFaceProtection { get; }
        public IReadOnlyList<ExteriorOpeningPresentationState> ExteriorOpenings { get; }
        public int ExteriorOpeningCount => ExteriorOpenings.Count;

        /// <summary>
        /// Complete per-partition protection projection when supplied.
        /// Topology without this projection does not establish protection or isolation.
        /// </summary>
        public bool HasPartitionProtectionSnapshot { get; }
        public IReadOnlyList<PartitionProtectionPresentationState> PartitionProtection { get; }

        /// <summary>
        /// Full per-module shield projection when supplied. An omitted projection
        /// is distinct from a bastion with no installed shield modules.
        /// </summary>
        public bool HasShieldSnapshot { get; }
        public IReadOnlyList<ShieldPresentationState> Shields { get; }
        public int ShieldCount => Shields.Count;

        public int ModuleCount =>
            Modules.Count;

        public int PassageCount =>
            Passages.Count;

        public int BrigadeCount =>
            Brigades.Count;

        public BastionPresentationState(
            Guid bastionId,
            string name,
            int width,
            int deckCount,
            IEnumerable<ModulePresentationState>
                modules)
            : this(
                bastionId,
                name,
                width,
                deckCount,
                modules,
                Array.Empty<
                    PassagePresentationState>(),
                Array.Empty<
                    BrigadePresentationState>())
        {
        }

        public BastionPresentationState(
            Guid bastionId,
            string name,
            int width,
            int deckCount,
            IEnumerable<ModulePresentationState>
                modules,
            IEnumerable<PassagePresentationState>
                passages)
            : this(
                bastionId,
                name,
                width,
                deckCount,
                modules,
                passages,
                Array.Empty<
                    BrigadePresentationState>())
        {
        }

        public BastionPresentationState(
            Guid bastionId,
            string name,
            int width,
            int deckCount,
            IEnumerable<ModulePresentationState>
                modules,
            IEnumerable<PassagePresentationState>
                passages,
            IEnumerable<BrigadePresentationState>
                brigades,
            IEnumerable<BastionHullFace> hullFaces = null,
            IEnumerable<GridBoundarySegment> partitionBoundaries = null,
            IEnumerable<ExteriorAttachmentPresentationState> exteriorAttachments = null,
            IEnumerable<ExteriorSocketPresentationState> exteriorSockets = null,
            IEnumerable<HullFaceProtectionPresentationState> hullFaceProtection = null,
            IEnumerable<PartitionProtectionPresentationState> partitionProtection = null,
            IEnumerable<ShieldPresentationState> shields = null,
            IEnumerable<PassagePresentationState> cargoShaftCorridors = null,
            IEnumerable<PassagePresentationState> cargoShaftLadders = null,
            IEnumerable<BastionCompartment> compartments = null,
            IEnumerable<CompartmentDoorPresentationState> compartmentDoors = null)
        {
            if (bastionId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Bastion id cannot be empty.",
                    nameof(bastionId));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException(
                    "Bastion name cannot be empty.",
                    nameof(name));
            }

            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(width));
            }

            if (deckCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deckCount));
            }

            if (modules == null)
            {
                throw new ArgumentNullException(
                    nameof(modules));
            }

            if (passages == null)
            {
                throw new ArgumentNullException(
                    nameof(passages));
            }

            if (brigades == null)
            {
                throw new ArgumentNullException(
                    nameof(brigades));
            }

            ModulePresentationState[] moduleArray =
                modules.ToArray();

            PassagePresentationState[] passageArray =
                passages.ToArray();

            var corridorArray = cargoShaftCorridors == null
                ? Array.Empty<PassagePresentationState>() : cargoShaftCorridors.ToArray();
            var ladderArray = cargoShaftLadders == null
                ? Array.Empty<PassagePresentationState>() : cargoShaftLadders.ToArray();

            BrigadePresentationState[] brigadeArray =
                brigades.ToArray();

            ValidateNoNullItems(
                moduleArray,
                nameof(modules));

            ValidateNoNullItems(
                passageArray,
                nameof(passages));

            ValidateNoNullItems(corridorArray, nameof(cargoShaftCorridors));
            ValidateNoNullItems(ladderArray, nameof(cargoShaftLadders));
            if (passageArray.Any(item => item.IsCargoShaftCorridor || item.IsCargoShaftLadder) ||
                corridorArray.Any(item => !item.IsCargoShaftCorridor) ||
                ladderArray.Any(item => !item.IsCargoShaftLadder))
                throw new ArgumentException("Logical cargo routes must be separate from physical passages.",
                    nameof(cargoShaftCorridors));

            ValidateNoNullItems(
                brigadeArray,
                nameof(brigades));

            ValidateUniqueIds(
                moduleArray.Select(
                    module =>
                        module.ModuleId),
                "Module collection contains duplicate ids.",
                nameof(modules));

            ValidateUniqueIds(
                passageArray.Concat(corridorArray).Concat(ladderArray).Select(
                    passage =>
                        passage.PassageId),
                "Passage collection contains duplicate ids.",
                nameof(passages));

            ValidateUniqueIds(
                brigadeArray.Select(
                    brigade =>
                        brigade.BrigadeId),
                "Brigade collection contains duplicate ids.",
                nameof(brigades));

            var moduleIds =
                new HashSet<Guid>(
                    moduleArray.Select(
                        module =>
                            module.ModuleId));

            bool passageReferencesMissingModule =
                passageArray.Concat(corridorArray).Concat(ladderArray).Any(
                    passage =>
                        !moduleIds.Contains(
                            passage.SourceModuleId) ||
                        !moduleIds.Contains(
                            passage.TargetModuleId));

            if (passageReferencesMissingModule)
            {
                throw new ArgumentException(
                    "Passage references a module " +
                    "outside the snapshot.",
                    nameof(passages));
            }

            if (corridorArray.Any(item => !moduleIds.Contains(item.CorridorSection.ShaftModuleId)))
                throw new ArgumentException("Cargo corridor references a missing shaft.", nameof(cargoShaftCorridors));

            if (ladderArray.Any(item => !moduleIds.Contains(item.LadderSection.ShaftModuleId)))
                throw new ArgumentException("Cargo ladder references a missing shaft.", nameof(cargoShaftLadders));

            bool brigadeReferencesMissingModule =
                brigadeArray.Any(
                    brigade =>
                        brigade.CurrentModuleId.HasValue &&
                        !moduleIds.Contains(
                            brigade.CurrentModuleId.Value));

            if (brigadeReferencesMissingModule)
            {
                throw new ArgumentException(
                    "Brigade references a module " +
                    "outside the snapshot.",
                    nameof(brigades));
            }

            foreach (var brigade in brigadeArray.Where(item => item.LadderLanding.HasValue))
            {
                var landing = brigade.LadderLanding.Value;
                var shaft = moduleArray.FirstOrDefault(module => module.ModuleId == landing.ShaftModuleId);
                if (shaft == null || shaft.Type != ModuleType.CargoShaft ||
                    landing.Deck < shaft.Position.Deck || landing.Deck >= shaft.Position.Deck + shaft.Size.Height)
                    throw new ArgumentException("Brigade references a missing ladder landing.", nameof(brigades));
            }

            HasCompartmentSnapshot = compartments != null;
            var compartmentArray = compartments == null ? Array.Empty<BastionCompartment>() :
                compartments.ToArray();
            ValidateNoNullItems(compartmentArray, nameof(compartments));
            if (HasCompartmentSnapshot && compartmentArray.Length == 0)
                throw new ArgumentException("A supplied hull compartment snapshot cannot be empty.", nameof(compartments));
            foreach (var compartment in compartmentArray)
            {
                var cell = compartment.Cell;
                if (cell.X < 0 || cell.X >= width || cell.Deck < 0 || cell.Deck >= deckCount ||
                    _compartmentsByCell.ContainsKey(cell))
                    throw new ArgumentException("Compartment cells must be unique and inside the grid.", nameof(compartments));

                if (!compartment.IsEmpty && !moduleIds.Contains(compartment.ModuleId.Value))
                    throw new ArgumentException("Compartment refers to a missing module.", nameof(compartments));
                _compartmentsByCell.Add(cell, compartment);
            }

            if (HasCompartmentSnapshot)
            {
                var occupied = new HashSet<GridPosition>();
                foreach (var module in moduleArray)
                {
                    for (int deck = 0; deck < module.Size.Height; deck++)
                    for (int x = 0; x < module.Size.Width; x++)
                    {
                        var cell = new GridPosition(module.Position.X + x, module.Position.Deck + deck);
                        if (!_compartmentsByCell.TryGetValue(cell, out var compartment) ||
                            compartment.ModuleId != module.ModuleId ||
                            compartment.RequiresDeckAwareTraversal != (module.Type == ModuleType.CargoShaft) ||
                            !occupied.Add(cell))
                            throw new ArgumentException("Compartment occupancy must match the captured module footprint.",
                                nameof(compartments));
                    }
                }
                if (compartmentArray.Any(compartment => !compartment.IsEmpty && !occupied.Contains(compartment.Cell)))
                    throw new ArgumentException("Occupied compartment lies outside its module footprint.", nameof(compartments));
            }
            foreach (var brigade in brigadeArray.Where(item => item.EmptyCompartment.HasValue))
            {
                if (!HasCompartmentSnapshot ||
                    !_compartmentsByCell.TryGetValue(brigade.EmptyCompartment.Value, out var compartment) ||
                    !compartment.IsEmpty)
                    throw new ArgumentException("Brigade references a missing or occupied empty compartment.", nameof(brigades));
            }
            Compartments = Array.AsReadOnly(compartmentArray);

            BastionHullFace[] hullFaceArray =
                hullFaces == null ? Array.Empty<BastionHullFace>() : hullFaces.ToArray();
            var uniqueHullFaces = new HashSet<BastionHullFace>();
            foreach (var face in hullFaceArray)
            {
                if (face.Cell.X < 0 || face.Cell.X >= width ||
                    face.Cell.Deck < 0 || face.Cell.Deck >= deckCount)
                    throw new ArgumentException("Hull face cell lies outside the snapshot.", nameof(hullFaces));
                if (!uniqueHullFaces.Add(face))
                    throw new ArgumentException("Hull faces contain a duplicate.", nameof(hullFaces));
                if (HasCompartmentSnapshot && (!_compartmentsByCell.ContainsKey(face.Cell) ||
                    _compartmentsByCell.ContainsKey(face.AdjacentCell)))
                    throw new ArgumentException("Exterior face must separate a compartment from non-hull space.", nameof(hullFaces));
            }
            HullFaces = new ReadOnlyCollection<BastionHullFace>(hullFaceArray);

            GridBoundarySegment[] partitionArray = partitionBoundaries == null
                ? Array.Empty<GridBoundarySegment>() : partitionBoundaries.ToArray();
            var uniquePartitions = new HashSet<GridBoundarySegment>();
            foreach (var boundary in partitionArray)
            {
                if (boundary.CellA.X < 0 || boundary.CellA.X >= width ||
                    boundary.CellA.Deck < 0 || boundary.CellA.Deck >= deckCount ||
                    boundary.CellB.X < 0 || boundary.CellB.X >= width ||
                    boundary.CellB.Deck < 0 || boundary.CellB.Deck >= deckCount)
                    throw new ArgumentException("Partition cell lies outside the snapshot.", nameof(partitionBoundaries));
                if (HasCompartmentSnapshot && (!_compartmentsByCell.ContainsKey(boundary.CellA) ||
                    !_compartmentsByCell.ContainsKey(boundary.CellB)))
                    throw new ArgumentException("A partition must join two captured compartments.", nameof(partitionBoundaries));
                // Use the domain's segment conversion to reject malformed/default keys.
                BastionLocalBoundarySegment.FromPartition(boundary);
                if (!uniquePartitions.Add(boundary))
                    throw new ArgumentException("Partition boundaries contain a duplicate.", nameof(partitionBoundaries));
            }
            PartitionBoundaries = new ReadOnlyCollection<GridBoundarySegment>(partitionArray);

            var doorArray = compartmentDoors == null ? Array.Empty<CompartmentDoorPresentationState>() :
                compartmentDoors.ToArray();
            ValidateNoNullItems(doorArray, nameof(compartmentDoors));
            ValidateUniqueIds(doorArray.Select(door => door.DoorId),
                "Compartment doors contain duplicate ids.", nameof(compartmentDoors));
            var doorBoundaries = new HashSet<GridBoundarySegment>(passageArray.Select(passage => passage.Boundary));
            foreach (var door in doorArray)
            {
                if (!HasCompartmentSnapshot || !door.Boundary.IsHorizontalPassage ||
                    !uniquePartitions.Contains(door.Boundary) || !doorBoundaries.Add(door.Boundary) ||
                    !_compartmentsByCell.TryGetValue(door.SourceCell, out var from) ||
                    !_compartmentsByCell.TryGetValue(door.TargetCell, out var to) ||
                    from.RequiresDeckAwareTraversal || to.RequiresDeckAwareTraversal ||
                    (from.ModuleId.HasValue && from.ModuleId == to.ModuleId))
                    throw new ArgumentException("Compartment door must occupy a unique ordinary internal partition.",
                        nameof(compartmentDoors));
                _compartmentDoorsById.Add(door.DoorId, door);
            }
            CompartmentDoors = Array.AsReadOnly(doorArray);

            var attachmentArray = exteriorAttachments == null
                ? Array.Empty<ExteriorAttachmentPresentationState>() : exteriorAttachments.ToArray();
            ValidateNoNullItems(attachmentArray, nameof(exteriorAttachments));
            ValidateUniqueIds(attachmentArray.Select(attachment => attachment.AttachmentId),
                "Exterior attachments contain duplicate ids.", nameof(exteriorAttachments));
            foreach (var attachment in attachmentArray)
            {
                if (attachment.MountingFaces.Any(face => !uniqueHullFaces.Contains(face)))
                    throw new ArgumentException("Exterior attachment references a face outside the snapshot hull.",
                        nameof(exteriorAttachments));
                if (attachment.HasSocketBinding && !moduleIds.Contains(attachment.SocketModuleId.Value))
                    throw new ArgumentException("Exterior attachment socket references a module outside the snapshot.",
                        nameof(exteriorAttachments));
            }
            ExteriorAttachments = new ReadOnlyCollection<ExteriorAttachmentPresentationState>(attachmentArray);

            var socketArray = exteriorSockets == null
                ? Array.Empty<ExteriorSocketPresentationState>() : exteriorSockets.ToArray();
            ValidateNoNullItems(socketArray, nameof(exteriorSockets));
            var modulesById = moduleArray.ToDictionary(module => module.ModuleId);
            var socketsByKey = new Dictionary<(Guid, string), ExteriorSocketPresentationState>();
            foreach (var socket in socketArray)
            {
                if (!modulesById.TryGetValue(socket.ModuleId, out var module) ||
                    !uniqueHullFaces.Contains(socket.Face) || !IsSocketOnModulePerimeter(socket, module))
                    throw new ArgumentException("Socket must be on its module's exterior face.", nameof(exteriorSockets));
                if (!socketsByKey.TryAdd((socket.ModuleId, socket.SocketKey), socket))
                    throw new ArgumentException("Duplicate named module socket.", nameof(exteriorSockets));
            }

            // Legacy callers may omit socket data entirely. A supplied socket
            // projection must agree with the captured named attachment bindings.
            if (exteriorSockets != null)
            {
                foreach (var attachment in attachmentArray.Where(item => item.HasSocketBinding))
                {
                    if (!socketsByKey.TryGetValue((attachment.SocketModuleId.Value, attachment.SocketKey), out var socket) ||
                        socket.Face != attachment.SocketFace.Value || socket.Function != attachment.RequiredSocketFunction ||
                        !socket.IsReserved)
                        throw new ArgumentException("Attachment binding does not match a reserved socket.", nameof(exteriorSockets));
                }
            }

            ExteriorSockets = new ReadOnlyCollection<ExteriorSocketPresentationState>(socketArray);

            HasHullProtectionSnapshot = hullFaceProtection != null;
            var protectionArray = hullFaceProtection == null
                ? Array.Empty<HullFaceProtectionPresentationState>() : hullFaceProtection.ToArray();
            ValidateNoNullItems(protectionArray, nameof(hullFaceProtection));
            var protectedFaces = new HashSet<BastionHullFace>();
            foreach (var faceProtection in protectionArray)
            {
                if (faceProtection.BastionId != bastionId || !uniqueHullFaces.Contains(faceProtection.Face) ||
                    !protectedFaces.Add(faceProtection.Face))
                    throw new ArgumentException("Hull protection references a foreign or duplicate face.",
                        nameof(hullFaceProtection));
            }
            if (HasHullProtectionSnapshot && !protectedFaces.SetEquals(uniqueHullFaces))
                throw new ArgumentException("Hull protection must cover exactly the snapshot hull faces.",
                    nameof(hullFaceProtection));

            var openingArray = protectionArray.SelectMany(item => item.Openings).ToArray();
            ValidateUniqueIds(openingArray.Select(opening => opening.OpeningId),
                "Exterior openings contain duplicate ids.", nameof(hullFaceProtection));
            foreach (var opening in openingArray.Where(item => item.HasSocketBinding))
            {
                if (!moduleIds.Contains(opening.SocketModuleId.Value))
                    throw new ArgumentException("Exterior opening socket references a module outside the snapshot.",
                        nameof(hullFaceProtection));
                if (exteriorSockets != null &&
                    (!socketsByKey.TryGetValue((opening.SocketModuleId.Value, opening.SocketKey), out var socket) ||
                     socket.Face != opening.Face || !socket.IsReserved))
                    throw new ArgumentException("Exterior opening does not match a reserved socket.",
                        nameof(hullFaceProtection));
            }
            HullFaceProtection = Array.AsReadOnly(protectionArray);
            ExteriorOpenings = Array.AsReadOnly(openingArray);

            HasPartitionProtectionSnapshot = partitionProtection != null;
            var partitionProtectionArray = partitionProtection == null
                ? Array.Empty<PartitionProtectionPresentationState>() : partitionProtection.ToArray();
            if (HasPartitionProtectionSnapshot)
                ValidatePartitionProtection(bastionId, uniquePartitions, passageArray, partitionProtectionArray);
            PartitionProtection = Array.AsReadOnly(partitionProtectionArray);

            HasShieldSnapshot = shields != null;
            var shieldArray = shields == null ? Array.Empty<ShieldPresentationState>() : shields.ToArray();
            ValidateNoNullItems(shieldArray, nameof(shields));
            var installedShieldModules = new HashSet<Guid>(moduleArray.Where(module => module.HasShield)
                .Select(module => module.ModuleId));
            var capturedShieldModules = new HashSet<Guid>();
            foreach (var shield in shieldArray)
            {
                if (shield.BastionId != bastionId || !installedShieldModules.Contains(shield.ModuleId) ||
                    !capturedShieldModules.Add(shield.ModuleId))
                    throw new ArgumentException("Shield references a foreign, duplicate or non-shield module.", nameof(shields));
            }
            if (HasShieldSnapshot && !capturedShieldModules.SetEquals(installedShieldModules))
                throw new ArgumentException("Shield projection must cover exactly the installed shield modules.", nameof(shields));
            Shields = Array.AsReadOnly(shieldArray);

            BastionId = bastionId;
            Name = name;
            Width = width;
            DeckCount = deckCount;

            Modules =
                new ReadOnlyCollection<
                    ModulePresentationState>(
                        moduleArray);

            Passages =
                new ReadOnlyCollection<
                    PassagePresentationState>(
                        passageArray);

            CargoShaftCorridors = Array.AsReadOnly(corridorArray);
            CargoShaftLadders = Array.AsReadOnly(ladderArray);

            Brigades =
                new ReadOnlyCollection<
                    BrigadePresentationState>(
                        brigadeArray);
        }

        private static void ValidatePartitionProtection(Guid bastionId, HashSet<GridBoundarySegment> partitions,
            IEnumerable<PassagePresentationState> passages, PartitionProtectionPresentationState[] partitionProtection)
        {
            ValidateNoNullItems(partitionProtection, nameof(partitionProtection));
            var passagesByBoundary = new Dictionary<GridBoundarySegment, Guid>();
            foreach (var passage in passages)
            {
                if (!partitions.Contains(passage.Boundary) ||
                    !passagesByBoundary.TryAdd(passage.Boundary, passage.PassageId))
                    throw new ArgumentException("Passage must occupy a unique snapshot partition.", nameof(passages));
            }

            var protectedPartitions = new HashSet<GridBoundarySegment>();
            foreach (var protection in partitionProtection)
            {
                if (protection.BastionId != bastionId || !partitions.Contains(protection.Boundary) ||
                    !protectedPartitions.Add(protection.Boundary))
                    throw new ArgumentException("Partition protection references a foreign or duplicate boundary.",
                        nameof(partitionProtection));
                Guid? passageId = passagesByBoundary.TryGetValue(protection.Boundary, out var id)
                    ? id : (Guid?)null;
                if (protection.PassageId != passageId)
                    throw new ArgumentException("Partition protection must match its captured passage.",
                        nameof(partitionProtection));
            }
            if (!protectedPartitions.SetEquals(partitions))
                throw new ArgumentException("Partition protection must cover exactly the snapshot partitions.",
                    nameof(partitionProtection));
        }

        private static bool IsSocketOnModulePerimeter(ExteriorSocketPresentationState socket,
            ModulePresentationState module)
        {
            long x = (long)socket.Face.Cell.X - module.Position.X;
            long deck = (long)socket.Face.Cell.Deck - module.Position.Deck;
            if (x < 0 || deck < 0 || x >= module.Size.Width || deck >= module.Size.Height)
                return false;

            switch (socket.Face.Direction)
            {
                case GridDirection.Left: return x == 0;
                case GridDirection.Right: return x == module.Size.Width - 1;
                case GridDirection.Down: return deck == 0;
                case GridDirection.Up: return deck == module.Size.Height - 1;
                default: return false;
            }
        }

        public bool TryGetCompartment(GridPosition cell, out BastionCompartment compartment) =>
            _compartmentsByCell.TryGetValue(cell, out compartment);

        public bool TryGetShield(Guid moduleId, out ShieldPresentationState shield)
        {
            shield = Shields.FirstOrDefault(item => item.ModuleId == moduleId);
            return shield != null;
        }

        public bool TryGetPartitionProtection(GridBoundarySegment boundary, out PartitionProtectionPresentationState protection)
        {
            protection = PartitionProtection.FirstOrDefault(item => item.Boundary.Equals(boundary));
            return protection != null;
        }

        public bool TryGetHullFaceProtection(BastionHullFace face, out HullFaceProtectionPresentationState protection)
        {
            protection = HullFaceProtection.FirstOrDefault(item => item.Face == face);
            return protection != null;
        }

        public bool TryGetExteriorOpening(Guid openingId, out ExteriorOpeningPresentationState opening)
        {
            opening = ExteriorOpenings.FirstOrDefault(item => item.OpeningId == openingId);
            return opening != null;
        }

        public bool TryGetExteriorSocket(Guid moduleId, string socketKey, out ExteriorSocketPresentationState socket)
        {
            socket = ExteriorSockets.FirstOrDefault(item =>
                item.ModuleId == moduleId && string.Equals(item.SocketKey, socketKey, StringComparison.Ordinal));
            return socket != null;
        }

        public bool TryGetExteriorAttachment(Guid attachmentId, out ExteriorAttachmentPresentationState attachment)
        {
            attachment = ExteriorAttachments.FirstOrDefault(item => item.AttachmentId == attachmentId);
            return attachment != null;
        }

        public bool TryGetModule(
            Guid moduleId,
            out ModulePresentationState module)
        {
            module =
                Modules.FirstOrDefault(
                    item =>
                        item.ModuleId ==
                        moduleId);

            return module != null;
        }

        public bool TryGetPassage(
            Guid passageId,
            out PassagePresentationState passage)
        {
            passage =
                Passages.Concat(CargoShaftCorridors).Concat(CargoShaftLadders).FirstOrDefault(
                    item =>
                        item.PassageId ==
                        passageId);

            return passage != null;
        }

        public bool TryGetBrigade(
            Guid brigadeId,
            out BrigadePresentationState brigade)
        {
            brigade =
                Brigades.FirstOrDefault(
                    item =>
                        item.BrigadeId ==
                        brigadeId);

            return brigade != null;
        }

        private static void ValidateNoNullItems<T>(
            IEnumerable<T> items,
            string parameterName)
            where T : class
        {
            if (items.Any(
                    item => item == null))
            {
                throw new ArgumentException(
                    "Collection cannot contain null.",
                    parameterName);
            }
        }

        private static void ValidateUniqueIds(
            IEnumerable<Guid> ids,
            string message,
            string parameterName)
        {
            bool containsDuplicates =
                ids.GroupBy(id => id)
                    .Any(group =>
                        group.Count() > 1);

            if (containsDuplicates)
            {
                throw new ArgumentException(
                    message,
                    parameterName);
            }
        }
    }
}