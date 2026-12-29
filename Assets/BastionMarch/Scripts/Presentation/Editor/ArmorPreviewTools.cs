using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>A stand-alone comparison sheet. No scene, import, rendering device or project settings required.</summary>
    public static class ArmorPreviewTools
    {
        private const int Width = 24;
        private const int Decks = 7;

        [MenuItem("BastionMarch/Design/Armor Preview")]
        private static void Open()
        {
            string path = Save();
            EditorUtility.OpenWithDefaultApp(path);
        }

        public static string Save()
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "BastionMarch"));
            string document = Render();
            Directory.CreateDirectory(directory);

            // Never replace an unrelated file. Identical runs share one preview.
            for (int version = 1; ; version++)
            {
                string name = version == 1 ? "ArmorPreview.svg" : $"ArmorPreview-{version}.svg";
                string path = Path.Combine(directory, name);
                if (Directory.Exists(path))
                    continue;
                if (File.Exists(path))
                {
                    if (File.ReadAllText(path) == document)
                        return path;
                    continue;
                }

                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(document);
                return path;
            }
        }

        internal static Bastion Example()
        {
            // Half-open deck spans, from the keel upwards. Each side is visible from outside.
            var spans = new[] { (3, 21), (1, 23), (0, 24), (0, 23), (5, 20), (5, 16), (8, 13) };
            var cells = new List<GridPosition>();
            for (int deck = 0; deck < spans.Length; deck++)
                for (int x = spans[deck].Item1; x < spans[deck].Item2; x++)
                    cells.Add(new GridPosition(x, deck));

            var hull = new Bastion("Armor preview", Width, Decks, new BastionHullMask(Width, Decks, cells));
            if (!hull.TryConfigureBaseArmor(new ArmorLayerDefinition("preview.base", 100, 30, 20, 1)))
                throw new InvalidOperationException("Failed to configure preview armor.");
            return hull;
        }

        internal static readonly BastionHullFace HatchFace =
            new BastionHullFace(new GridPosition(20, 3), GridDirection.Up);

        internal static BastionExteriorOpening FitHatch(Bastion hull)
        {
            var hatch = new BastionExteriorOpening(Guid.NewGuid(), HatchFace, BastionExteriorOpeningType.Hatch, 0.15m, 0.85m);
            if (!hull.TryInstallExteriorOpening(hatch))
                throw new InvalidOperationException("Failed to install preview hatch.");
            return hatch;
        }

        public static string Render()
        {
            var hull = Example();
            var sheet = new Sheet();
            sheet.Header(hull.HullMask.CellCount);
            var baseline = BastionArmorContour.Build(hull, ArmorSlopeProfile.Square);
            var compact = BastionArmorContour.Build(hull, ArmorSlopeProfile.Compact);
            var balanced = BastionArmorContour.Build(hull, ArmorSlopeProfile.Balanced);
            var extended = BastionArmorContour.Build(hull, ArmorSlopeProfile.Extended);
            sheet.Profile(hull, baseline, ArmorSlopeProfile.Square, 64, 183);
            sheet.Profile(hull, compact, ArmorSlopeProfile.Compact, 880, 183);
            sheet.Profile(hull, balanced, ArmorSlopeProfile.Balanced, 64, 487);
            sheet.Profile(hull, extended, ArmorSlopeProfile.Extended, 880, 487);

            var face = HatchFace;
            sheet.Detail(hull, balanced, face, 64, null);
            var hatch = FitHatch(hull);
            var protectedContour = BastionArmorContour.Build(hull, ArmorSlopeProfile.Balanced);
            sheet.Detail(hull, protectedContour, face, 880, hatch);
            return sheet.Finish(balanced.SlopedPanelCount, protectedContour.SlopedPanelCount);
        }

        // Bilingual labels belong only to the exported editor sheet, never to the game HUD.
        private static class Labels
        {
            internal const string Title = "Контур брони";
            internal const string Subtitle = "Armor contour";
            internal const string Cells = "Ячейки / Cells";
            internal const string Faces = "Исходные грани / Source faces";
            internal const string Slopes = "Скосы / Slopes";
            internal const string Area = "Прирост площади / Added area";
            internal const string Opening = "Люк / Hatch";
            internal const string Before = "Свободная грань / Clear face";
            internal const string After = "Установлен люк / Hatch fitted";
        }

        private sealed class Sheet
        {
            private const string Ink = "#172F3A";
            private const string Muted = "#4B6570";
            private const string Teal = "#00766F";
            private const string Amber = "#B64B15";
            private readonly StringBuilder _svg = new StringBuilder(80000);

            // All geometry remains in local cell units. The transform below flips only the display Y axis.
            private void Add(FormattableString line) => _svg.AppendLine(line.ToString(CultureInfo.InvariantCulture));

            private void Text(int x, int y, string value, int size, string color = Ink, int weight = 500,
                string anchor = "start") =>
                Add($"<text x='{x}' y='{y}' font-size='{size}' font-weight='{weight}' fill='{color}' text-anchor='{anchor}'>{value}</text>");

            internal void Header(long count)
            {
                Add($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 1680 1190' font-family='Segoe UI, Arial, sans-serif'>");
                Add($"<title>BastionMarch · {Labels.Title} / {Labels.Subtitle}</title>");
                Add($"<rect width='1680' height='1190' fill='#F5F7F6'/>");
                Text(64, 64, Labels.Title, 43, Ink, 700);
                Text(426, 64, Labels.Subtitle, 34, Muted);
                Text(1616, 62, $"BASTIONMARCH    /    {Width} × {Decks}", 24, Muted, 600, "end");

                Add($"<rect x='65' y='96' width='29' height='22' fill='#294C59'/>");
                Text(111, 115, $"{Labels.Cells}   {count}", 24);
                Add($"<path d='M397 108h54' stroke='{Muted}' stroke-width='3' stroke-dasharray='8 6'/>");
                Text(470, 115, Labels.Faces, 24);
                Add($"<path d='M962 119l45-22v22Z' fill='#97D9CC'/><path d='M962 119l45-22' stroke='{Teal}' stroke-width='6'/>");
                Text(1025, 115, Labels.Slopes, 24);
                Add($"<path d='M1404 107h43' stroke='{Amber}' stroke-width='10'/>");
                Text(1464, 115, Labels.Opening, 24);
                Add($"<path d='M64 141H1616M64 445H1616M64 750H1616' stroke='#BBCBCD' stroke-width='2'/>");
            }

            internal void Profile(Bastion hull, BastionArmorContour contour, ArmorSlopeProfile profile, int x, int y)
            {
                Add($"<g id='{profile}' transform='translate({x} {y})' data-slopes='{contour.SlopedPanelCount}'>");
                Text(0, 0, profile.ToString(), 31, Ink, 650);
                string area = contour.AddedSectionArea.ToString("0.#", CultureInfo.InvariantCulture);
                Text(736, 0, $"{Labels.Area}   +{area}", 23, Teal, 600, "end");
                Add($"<g transform='translate(32 230) scale(28 -28)'>");
                Draw(hull, contour);
                _svg.AppendLine("</g>");
                if (profile == ArmorSlopeProfile.Balanced)
                {
                    Add($"<rect x='543' y='73' width='151' height='78' fill='none' stroke='#F5F7F6' stroke-width='3'/>");
                    Add($"<rect x='543' y='73' width='151' height='78' fill='none' stroke='{Ink}' stroke-width='2' stroke-dasharray='7 5'/>");
                    Text(706, 91, "A", 22, Ink, 700);
                }
                _svg.AppendLine("</g>");
            }

            internal void Detail(Bastion hull, BastionArmorContour contour, BastionHullFace face, int x,
                BastionExteriorOpening hatch)
            {
                string id = hatch == null ? "clear" : "hatch";
                var target = contour.Panels.Single(p => p.Faces.Contains(face));
                Add($"<g id='{id}' transform='translate({x} 806)' data-target-slope='{(target.IsSloped ? 1 : 0)}'>");
                Text(0, 0, "A    /    3×", 24, Muted, 600);
                Text(736, 0, hatch == null ? Labels.Before : Labels.After, 26, Ink, 600, "end");
                Add($"<clipPath id='crop-{id}'><rect y='23' width='736' height='277'/></clipPath>");
                Add($"<g clip-path='url(#crop-{id})'><g transform='translate(-1386 510) scale(84 -84)'>");
                Draw(hull, contour);
                if (hatch == null && target.IsSloped)
                    DrawInclination(target);
                if (hatch != null)
                {
                    decimal start = face.Cell.X + hatch.StartOffset;
                    decimal end = face.Cell.X + hatch.EndOffset;
                    int y = face.Cell.Deck + 1;
                    Add($"<path d='M{start} {y}H{end}' stroke='#FFF8E9' stroke-width='.21'/>");
                    Add($"<path d='M{start} {y}H{end}' stroke='{Amber}' stroke-width='.125'/>");
                    Add($"<path d='M{start} {y - .12m}v.24M{end} {y - .12m}v.24' stroke='{Amber}' stroke-width='.065'/>");
                }
                _svg.AppendLine("</g></g></g>");
            }

            private void DrawInclination(ArmorContourPanel panel)
            {
                // Detail A descends to the right. Keep the annotation upright in the Y-up drawing.
                decimal run = Math.Abs(panel.X2 - panel.X1);
                decimal rise = Math.Abs(panel.Y2 - panel.Y1);
                double degrees = panel.InclinationDegrees(1m, 1m);
                double radians = degrees * Math.PI / 180;
                string angle = degrees.ToString("F1", CultureInfo.InvariantCulture).Replace('.', ',');
                Add($"<g class='inclination' transform='translate({Math.Min(panel.X1, panel.X2)} {Math.Max(panel.Y1, panel.Y2)}) scale(1 -1)'>");
                Add($"<path d='M.08 0H{run + .48m}' stroke='{Muted}' stroke-width='.031' stroke-dasharray='.12 .08'/>");
                Add($"<path d='M1 0A1 1 0 0 1 {Math.Cos(radians):0.####} {Math.Sin(radians):0.####}' fill='none' stroke='{Teal}' stroke-width='.046'/>");
                Add($"<text x='1.34' y='.46' font-size='.39' font-weight='700' fill='{Teal}'>{angle}°</text>");
                Add($"<text x='2.68' y='.46' font-size='.34' font-weight='600' fill='{Muted}'>{run:0.#}:{rise:0.#}</text>");
                _svg.AppendLine("</g>");
            }

            private void Draw(Bastion hull, BastionArmorContour contour)
            {
                foreach (var cell in hull.HullMask.EnumerateCells())
                    Add($"<rect class='cell' x='{cell.X}' y='{cell.Deck}' width='1' height='1' fill='#294C59' stroke='#63818B' stroke-width='.03'/>");

                foreach (var panel in contour.Panels.Where(panel => panel.IsSloped))
                {
                    int x = panel.Corner.Value.X;
                    int y = panel.Corner.Value.Deck;
                    Add($"<path class='wedge' d='M{panel.X1} {panel.Y1}L{x} {y}L{panel.X2} {panel.Y2}Z' fill='#97D9CC'/>");
                    Add($"<path class='source' d='M{panel.X1} {panel.Y1}L{x} {y}L{panel.X2} {panel.Y2}' fill='none' stroke='#E4F6F0' stroke-width='.068' stroke-dasharray='.17 .12'/>");
                }

                foreach (var panel in contour.Panels)
                {
                    string kind = panel.IsSloped ? "slope" : "flat";
                    string color = panel.IsSloped ? Teal : Ink;
                    Add($"<line class='{kind}' x1='{panel.X1}' y1='{panel.Y1}' x2='{panel.X2}' y2='{panel.Y2}' stroke='{color}' stroke-width='.17' stroke-linecap='round'/>");
                }
            }

            internal string Finish(int before, int after)
            {
                Text(64, 1158, "Balanced     /     X 20     Y 3     ↑", 23, Muted);
                Text(1616, 1158, $"{Labels.Slopes}   {before} → {after}", 23, Muted, 600, "end");
                return _svg.AppendLine("</svg>").ToString();
            }
        }
    }
}
