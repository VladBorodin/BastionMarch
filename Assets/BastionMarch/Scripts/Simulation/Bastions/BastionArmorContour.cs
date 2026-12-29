using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Maximum terrace run in cells on either axis. Square keeps the original faces.</summary>
    public enum ArmorSlopeProfile { Square = 0, Compact = 1, Balanced = 2, Extended = 3 }

    /// <summary>Exact local exception to a profile at an exposed reentrant grid vertex.
    /// Zero on both axes keeps this step square. Positive spans are measured in cells.</summary>
    public readonly struct ArmorTransition
    {
        public GridPosition Corner { get; }
        public int Run { get; }
        public int Rise { get; }
        public bool KeepSquare => Run == 0 && Rise == 0;

        public ArmorTransition(GridPosition corner, int run, int rise)
        {
            Corner = corner;
            Run = run;
            Rise = rise;
        }
    }

    public enum ArmorContourIssueCode
    {
        PreviewTooLarge,
        InvalidTransition,
        DuplicateTransition,
        MissingCorner,
        TransitionBlocked,
        Opening,
        Socket,
        Attachment,
        AdditionalPlate,
        EmergencySeal,
        DamagedArmor,
        InsufficientClearance
    }

    public readonly struct ArmorContourIssue
    {
        public ArmorContourIssueCode Code { get; }
        public BastionHullFace Face { get; }
        public GridPosition Cell => Face.Cell;
        public GridPosition? Corner { get; }
        public bool IsError => Code == ArmorContourIssueCode.PreviewTooLarge || Corner.HasValue;

        internal ArmorContourIssue(ArmorContourIssueCode code, BastionHullFace face, GridPosition? corner = null)
        {
            Code = code;
            Face = face;
            Corner = corner;
        }
    }

    /// <summary>
    /// A straight piece of the proposed skin, oriented with the hull on its right.
    /// Its immutable source faces remain authoritative for armor, openings and damage.
    /// </summary>
    public sealed class ArmorContourPanel
    {
        public decimal X1 { get; }
        public decimal Y1 { get; }
        public decimal X2 { get; }
        public decimal Y2 { get; }
        public bool IsSloped => X1 != X2 && Y1 != Y2;
        public GridPosition? Corner { get; }
        public IReadOnlyList<BastionHullFace> Faces { get; }
        public int LoopIndex { get; }

        internal ArmorContourPanel(int loop, GridPosition start, GridPosition end, BastionHullFace[] faces,
            GridPosition? corner)
        {
            LoopIndex = loop;
            Corner = corner;
            X1 = start.X;
            Y1 = start.Deck;
            X2 = end.X;
            Y2 = end.Deck;
            Faces = Array.AsReadOnly(faces);
        }

        // Inclination is relative to the horizontal in the chosen physical scale, not a ballistic bonus.
        public double InclinationDegrees(decimal cellWidth, decimal deckHeight)
        {
            if (cellWidth <= 0m)
                throw new ArgumentOutOfRangeException(nameof(cellWidth));
            if (deckHeight <= 0m)
                throw new ArgumentOutOfRangeException(nameof(deckHeight));
            return Math.Atan2((double)Math.Abs(Y2 - Y1) * (double)deckHeight,
                (double)Math.Abs(X2 - X1) * (double)cellWidth) * 180.0 / Math.PI;
        }
    }

    /// <summary>
    /// Read-only construction preview. A sloped panel bridges an exposed step outside the mask.
    /// It never removes structural cells, installs armor or changes the live contact geometry.
    /// </summary>
    public sealed class BastionArmorContour
    {
        // This is a materialized preview budget only. Hull dimensions themselves remain unrestricted.
        public const long MaxPreviewCells = 65536;
        public ArmorSlopeProfile Profile { get; }
        public IReadOnlyList<GridPosition> Corners { get; }
        public IReadOnlyList<ArmorContourPanel> Panels { get; }
        public IReadOnlyList<ArmorContourIssue> Issues { get; }
        public int SlopedPanelCount { get; }
        public decimal AddedSectionArea { get; }
        public bool HasBaseArmor { get; }

        private BastionArmorContour(ArmorSlopeProfile profile, bool hasBaseArmor,
            List<ArmorContourPanel> panels, List<ArmorContourIssue> issues, Edge[] corners)
        {
            Profile = profile;
            Corners = Array.AsReadOnly(corners.Select(e => e.End).ToArray());
            HasBaseArmor = hasBaseArmor;
            Panels = panels.AsReadOnly();
            Issues = issues.AsReadOnly();
            SlopedPanelCount = panels.Count(panel => panel.IsSloped);
            AddedSectionArea = panels.Sum(panel => Math.Abs((panel.X2 - panel.X1) * (panel.Y2 - panel.Y1)) / 2m);
        }

        // Internal vertices also use GridPosition, but denote grid corners, not cell membership.
        private sealed class Edge
        {
            internal readonly BastionHullFace Face;
            internal readonly GridPosition Start;
            internal readonly GridPosition End;
            internal Edge Next;
            internal Edge Previous;
            internal bool Exposed;
            internal bool Covered;
            internal bool Visited;
            internal Edge Last;
            internal GridPosition? Corner;

            internal Edge(BastionHullFace face)
            {
                Face = face;
                var segment = BastionLocalBoundarySegment.FromFace(face);
                var a = new GridPosition((int)segment.StartX, (int)segment.StartDeck);
                var b = new GridPosition((int)segment.EndX, (int)segment.EndDeck);
                bool reverse = face.Direction == GridDirection.Down || face.Direction == GridDirection.Right;
                Start = reverse ? b : a;
                End = reverse ? a : b;
                Last = this;
            }

            internal bool StartsRecess =>
                (End.X - Start.X) * (Next.End.Deck - End.Deck) -
                (End.Deck - Start.Deck) * (Next.End.X - End.X) > 0;
        }

        public static BastionArmorContour Build(Bastion hull, ArmorSlopeProfile profile = ArmorSlopeProfile.Balanced,
            IEnumerable<ArmorTransition> transitions = null)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));
            if (!Enum.IsDefined(typeof(ArmorSlopeProfile), profile))
                throw new ArgumentOutOfRangeException(nameof(profile));

            var issues = new List<ArmorContourIssue>();
            var panels = new List<ArmorContourPanel>();
            if (hull.HullMask.CellCount > MaxPreviewCells)
            {
                issues.Add(new ArmorContourIssue(ArmorContourIssueCode.PreviewTooLarge, default));
                return new BastionArmorContour(profile, hull.BaseArmorDefinition != null, panels, issues, Array.Empty<Edge>());
            }

            var edges = hull.HullMask.EnumerateExteriorFaces().Select(face => new Edge(face)).ToArray();
            LinkLoops(edges);
            var corners = edges.Where(e => e.StartsRecess && e.Exposed && e.Next.Exposed).ToArray();
            if (profile != ArmorSlopeProfile.Square || transitions != null)
            {
                var layout = new Layout(hull, issues);
                layout.Apply(corners, profile, transitions);
            }

            int loop = 0;
            foreach (var start in edges)
            {
                if (start.Covered || start.Visited)
                    continue;
                var current = start;
                do
                {
                    current.Visited = true;
                    var last = current.Last;
                    var faces = new List<BastionHullFace> { current.Face };
                    for (var edge = current; edge != last;)
                    {
                        edge = edge.Next;
                        faces.Add(edge.Face);
                    }
                    panels.Add(new ArmorContourPanel(loop, current.Start, last.End, faces.ToArray(), current.Corner));
                    current = last.Next;
                } while (current != start);
                loop++;
            }
            return new BastionArmorContour(profile, hull.BaseArmorDefinition != null, panels, issues, corners);
        }

        private static void LinkLoops(Edge[] edges)
        {
            var outgoing = edges.ToLookup(edge => edge.Start);
            // At a diagonal-only touch there are two outgoing edges. Follow the same cell.
            foreach (var edge in edges)
            {
                var next = outgoing[edge.End];
                edge.Next = next.Count() == 1 ? next.First() : next.Single(e => e.Face.Cell == edge.Face.Cell);
                edge.Next.Previous = edge;
            }

            // Only the outermost boundary per row/column and direction can be bridged.
            // This excludes cavities, overhangs behind other cells and the walls of deep slots.
            foreach (var line in edges.GroupBy(e => (e.Face.Direction,
                e.Start.X == e.End.X ? e.Face.Cell.Deck : e.Face.Cell.X)))
            {
                var direction = line.Key.Direction;
                bool vertical = direction == GridDirection.Left || direction == GridDirection.Right;
                bool positive = direction == GridDirection.Right || direction == GridDirection.Up;
                int Outer(Edge e) => vertical ? e.Face.Cell.X : e.Face.Cell.Deck;
                var limit = positive ? line.Max(Outer) : line.Min(Outer);
                foreach (var edge in line)
                    edge.Exposed = Outer(edge) == limit;
            }
        }

        private sealed class Layout
        {
            private readonly Bastion _hull;
            private readonly List<ArmorContourIssue> _issues;
            private readonly HashSet<BastionHullFace> _openings = new();
            private readonly HashSet<BastionHullFace> _mounts = new();
            private readonly HashSet<BastionHullFace> _sockets = new();
            private readonly List<BastionAttachmentLocalBounds> _occupied = new();
            private readonly HashSet<GridPosition> _reserved = new();

            internal Layout(Bastion hull, List<ArmorContourIssue> issues)
            {
                _hull = hull;
                _issues = issues;
                foreach (var opening in hull.ExteriorOpenings)
                    _openings.Add(opening.Face);
                foreach (var item in hull.ExteriorAttachments)
                {
                    _mounts.UnionWith(item.MountingFaces);
                    _occupied.AddRange(item.MountingZones);
                    _occupied.AddRange(item.ContactBounds);
                    _occupied.AddRange(item.FireObstructionBounds);
                }
                foreach (var module in hull.Modules)
                {
                    foreach (var socket in module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>())
                    {
                        var cell = new GridPosition(module.Position.X + socket.LocalCell.X,
                            module.Position.Deck + socket.LocalCell.Deck);
                        _sockets.Add(new BastionHullFace(cell, socket.Direction));
                    }
                }
            }

            private ArmorContourIssueCode? Blocker(BastionHullFace face)
            {
                if (_openings.Contains(face)) return ArmorContourIssueCode.Opening;
                if (_mounts.Contains(face)) return ArmorContourIssueCode.Attachment;
                if (_sockets.Contains(face)) return ArmorContourIssueCode.Socket;
                if (_hull.TryGetAdditionalArmorPlate(face, out _)) return ArmorContourIssueCode.AdditionalPlate;
                if (_hull.TryGetEmergencySeal(face, out _)) return ArmorContourIssueCode.EmergencySeal;
                if (_hull.TryGetBaseArmor(face, out var armor) && !armor.IsIntact)
                    return ArmorContourIssueCode.DamagedArmor;
                return null;
            }

            // Explicit choices have priority. Failed choices stay square and block application
            // instead of silently turning into a shorter or differently angled panel.
            internal void Apply(Edge[] corners, ArmorSlopeProfile profile, IEnumerable<ArmorTransition> transitions)
            {
                var specified = new HashSet<GridPosition>();
                if (transitions != null)
                {
                    var byCorner = corners.ToDictionary(e => e.End);
                    foreach (var group in transitions.GroupBy(t => t.Corner)
                                 .OrderBy(g => g.Key.Deck).ThenBy(g => g.Key.X))
                    {
                        var request = group.First();
                        specified.Add(group.Key);
                        if (group.Count() != 1)
                            Reject(ArmorContourIssueCode.DuplicateTransition);
                        else if (!byCorner.TryGetValue(group.Key, out var edge))
                            Reject(ArmorContourIssueCode.MissingCorner);
                        else if (!request.KeepSquare)
                        {
                            const int max = (int)ArmorSlopeProfile.Extended;
                            if (request.Run < 1 || request.Rise < 1 || request.Run > max || request.Rise > max)
                                Reject(ArmorContourIssueCode.InvalidTransition);
                            else if (!Bridge(edge, request.Run, request.Rise, true))
                                Reject(ArmorContourIssueCode.TransitionBlocked);
                        }
                        void Reject(ArmorContourIssueCode code) =>
                            _issues.Add(new ArmorContourIssue(code, default, group.Key));
                    }
                }
                if (profile == ArmorSlopeProfile.Square)
                    return;
                foreach (var edge in corners)
                    if (!specified.Contains(edge.End))
                        Bridge(edge, (int)profile, (int)profile, false);
            }

            private List<Edge> Run(Edge start, bool reverse, int limit)
            {
                var run = new List<Edge>(limit);
                for (var edge = start; run.Count < limit && edge.Face.Direction == start.Face.Direction &&
                     edge.Exposed && !edge.Covered && edge.Last == edge;
                     edge = reverse ? edge.Previous : edge.Next)
                {
                    var blocker = Blocker(edge.Face);
                    if (blocker.HasValue)
                    {
                        _issues.Add(new ArmorContourIssue(blocker.Value, edge.Face));
                        break;
                    }
                    run.Add(edge);
                }
                return run;
            }

            private bool Bridge(Edge incoming, int run, int rise, bool exact)
            {
                bool horizontal = incoming.Start.Deck == incoming.End.Deck;
                var before = Run(incoming, true, horizontal ? run : rise);
                var after = Run(incoming.Next, false, horizontal ? rise : run);
                if (before.Count == 0 || after.Count == 0)
                    return false;
                if (exact && before.Count * after.Count != run * rise)
                    return false;

                // Prefer the largest clear triangle. Symmetric tie-breaks keep the
                // same slope after mirroring the blueprint horizontally.
                var corner = incoming.End;
                Edge first = null, last = null;
                int bestArea = 0, bestWidth = 0;
                foreach (var left in before)
                foreach (var right in after)
                {
                    int width = Math.Abs(right.End.X - left.Start.X);
                    int height = Math.Abs(right.End.Deck - left.Start.Deck);
                    int area = width * height;
                    if ((exact && area != run * rise) ||
                        area < bestArea || (area == bestArea && width <= bestWidth) ||
                        !Clear(left.Start, right.End, corner))
                        continue;
                    first = left;
                    last = right;
                    bestArea = area;
                    bestWidth = width;
                }

                if (bestArea < before.Count * after.Count)
                    _issues.Add(new ArmorContourIssue(ArmorContourIssueCode.InsufficientClearance, incoming.Face));
                if (first == null)
                    return false;

                first.Last = last;
                first.Corner = corner;
                for (var edge = first; edge != last; edge = edge.Next)
                    edge.Next.Covered = true;
                foreach (var cell in Footprint(first.Start, last.End))
                    _reserved.Add(cell);
                return true;
            }

            private static IEnumerable<GridPosition> Footprint(GridPosition a, GridPosition b)
            {
                for (int x = Math.Min(a.X, b.X); x < Math.Max(a.X, b.X); x++)
                    for (int y = Math.Min(a.Deck, b.Deck); y < Math.Max(a.Deck, b.Deck); y++)
                        yield return new GridPosition(x, y);
            }

            private bool Clear(GridPosition a, GridPosition b, GridPosition corner)
            {
                // Check the whole terrace for foreign hull cells and previously reserved wedges.
                foreach (var cell in Footprint(a, b))
                    if (_hull.IsHullCell(cell) || _reserved.Contains(cell))
                        return false;

                decimal x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X);
                decimal y0 = Math.Min(a.Deck, b.Deck), y1 = Math.Max(a.Deck, b.Deck);
                foreach (var box in _occupied)
                {
                    if (box.MaxX <= x0 || box.MinX >= x1 || box.MaxDeck <= y0 || box.MinDeck >= y1)
                        continue;

                    // Minimum normalized distance to the right-angle vertex within the
                    // overlapping rectangle. Contact only along the proposed seam is allowed.
                    decimal dx = corner.X == x0 ? Math.Max(0m, box.MinX - x0) : Math.Max(0m, x1 - box.MaxX);
                    decimal dy = corner.Deck == y0 ? Math.Max(0m, box.MinDeck - y0) : Math.Max(0m, y1 - box.MaxDeck);
                    if (dx * (y1 - y0) + dy * (x1 - x0) < (x1 - x0) * (y1 - y0))
                        return false;
                }
                return true;
            }
        }
    }
}
