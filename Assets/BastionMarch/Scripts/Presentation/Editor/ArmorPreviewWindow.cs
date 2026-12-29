using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    public enum ArmorProbeSide { Off, Above, Right, Below, Left }

    public readonly struct ArmorProbeReading
    {
        internal Vector2 Origin { get; }
        internal Vector2 Contact { get; }
        public double? FromNormal { get; }
        public bool OnSelectedPanel { get; }

        internal ArmorProbeReading(Vector2 origin, Vector2 contact, double? degrees, bool onSelectedPanel)
        {
            Origin = origin;
            Contact = contact;
            FromNormal = degrees;
            OnSelectedPanel = onSelectedPanel;
        }
    }

    /// <summary>A disposable draft shared by the editor and its tests. It never uses the active scene.</summary>
    public sealed class ArmorPreviewDraft
    {
        private readonly Dictionary<GridPosition, ArmorTransition> _choices = new();
        private BastionExteriorOpening _hatch;
        internal Bastion Hull { get; } = ArmorPreviewTools.Example();
        internal BastionArmorContour Contour { get; private set; }
        internal GridPosition Selected { get; private set; } = new GridPosition(20, 4);
        internal bool IsManual(GridPosition vertex) => _choices.ContainsKey(vertex);
        internal ArmorTransition? Choice => _choices.TryGetValue(Selected, out var item) ? item : null;
        internal ArmorContourPanel SelectedPanel => Contour.Panels.FirstOrDefault(p => p.Corner == Selected);
        public bool HatchInstalled => _hatch != null;
        public int Slopes => Contour.SlopedPanelCount;
        public bool HasConflict => Contour.Issues.Any(i => i.IsError);
        public double? Angle(decimal deckAspect) => SelectedPanel?.InclinationDegrees(1m, deckAspect);

        public ArmorPreviewDraft() => SetProfile((int)ArmorSlopeProfile.Balanced);

        // Aim through the midpoint, extending past it so contact is never an artificial endpoint.
        public ArmorProbeReading? Probe(ArmorProbeSide side, decimal deckAspect)
        {
            var panel = SelectedPanel;
            if (panel == null || side == ArmorProbeSide.Off)
                return null;
            decimal x = (panel.X1 + panel.X2) / 2m, y = (panel.Y1 + panel.Y2) / 2m;
            decimal startX = x, startY = y;
            switch (side)
            {
                case ArmorProbeSide.Above: startY = Hull.HullMask.DeckCount + 0.25m; break;
                case ArmorProbeSide.Right: startX = Hull.HullMask.Width + 0.25m; break;
                case ArmorProbeSide.Below: startY = -0.25m; break;
                case ArmorProbeSide.Left: startX = -0.25m; break;
                default: throw new ArgumentOutOfRangeException(nameof(side));
            }
            decimal dx = (x - startX) * 2, dy = (y - startY) * 2;
            var result = ArmorContourProbe.Trace(Contour, startX, startY, startX + dx, startY + dy, 1m, deckAspect);
            if (!result.Fraction.HasValue)
                return null;
            decimal t = result.Fraction.Value;
            return new ArmorProbeReading(new Vector2((float)startX, (float)startY),
                new Vector2((float)(startX + dx * t), (float)(startY + dy * t)),
                result.AngleFromNormalDegrees, result.Panel == panel);
        }

        public void SetProfile(int index) =>
            Contour = BastionArmorContour.Build(Hull, (ArmorSlopeProfile)index, _choices.Values);

        private void Refresh() => SetProfile((int)Contour.Profile);

        public void SelectCorner(int x, int y)
        {
            var vertex = new GridPosition(x, y);
            if (!Contour.Corners.Contains(vertex))
                throw new ArgumentOutOfRangeException(nameof(x), "Select an exposed step.");
            Selected = vertex;
        }

        public void SetTransition(int run, int rise)
        {
            _choices[Selected] = new ArmorTransition(Selected, run, rise);
            Refresh();
        }

        public void UseProfile()
        {
            _choices.Remove(Selected);
            Refresh();
        }

        public void ToggleHatch()
        {
            if (_hatch == null)
                _hatch = ArmorPreviewTools.FitHatch(Hull);
            else if (Hull.TryRemoveExteriorOpening(_hatch.Id, out _))
                _hatch = null;
            Refresh();
        }
    }

    /// <summary>Temporary silhouette study. Closing the window discards the example.</summary>
    public sealed class ArmorPreviewWindow : EditorWindow
    {
        private static readonly Color Ink = new Color32(14, 33, 45, 255);
        private static readonly Color Teal = new Color32(65, 217, 180, 255);
        private static readonly Color Amber = new Color32(255, 186, 80, 255);
        private static readonly Color Red = new Color32(255, 110, 93, 255);
        private static readonly string[] Profiles = Enum.GetNames(typeof(ArmorSlopeProfile));
        private static readonly string[] En = { "Auto", "Square", "1:1", "2:1", "3:1", "1:2", "2:2", "3:2", "1:3", "2:3", "3:3" };
        private static readonly string[] Ru = { "Авто", "Уступ", "1:1", "2:1", "3:1", "1:2", "2:2", "3:2", "1:3", "2:3", "3:3" };
        private bool _english;
        private ArmorProbeSide _side;
        private static readonly string[] DirectionsRu = { "Выкл.", "Сверху", "Справа", "Снизу", "Слева" };
        private static readonly string[] DirectionsEn = { "Off", "Above", "Right", "Below", "Left" };
        private int _aspect = 100;
        private ArmorPreviewDraft _draft;
        private string T(string ru, string en) => _english ? en : ru;

        [MenuItem("BastionMarch/Design/Armor Workshop")]
        private static void Open()
        {
            var window = GetWindow<ArmorPreviewWindow>("Armor Workshop");
            window.minSize = new Vector2(680, 470);
            window.Show();
        }

        private void OnGUI()
        {
            _draft ??= new ArmorPreviewDraft();
            using (new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(T("Наружная броня   /   Макет 24 × 7", "Exterior armor   /   Study 24 × 7"),
                        EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(T("Сбросить", "Reset"), GUILayout.Width(90)))
                    {
                        _draft = new ArmorPreviewDraft();
                        _aspect = 100;
                        _side = ArmorProbeSide.Off;
                    }
                    if (GUILayout.Button(T("EN", "RU"), GUILayout.Width(38)))
                        _english = !_english;
                }

                int profile = GUILayout.Toolbar((int)_draft.Contour.Profile, Profiles);
                if (profile != (int)_draft.Contour.Profile)
                    _draft.SetProfile(profile);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Toggle(_draft.HatchInstalled, T("Люк (20, 3) ↑", "Hatch (20, 3) ↑"),
                        GUILayout.Width(132)) != _draft.HatchInstalled)
                        _draft.ToggleHatch();
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(T("Высота / ширина клетки, %", "Height / width of cell, %"));
                    _aspect = EditorGUILayout.IntSlider(_aspect, 50, 150, GUILayout.MinWidth(150));
                }

                ArmorProbeReading? probe;
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(T("Проба", "Probe"), GUILayout.Width(52));
                    _side = (ArmorProbeSide)GUILayout.Toolbar((int)_side, _english ? DirectionsEn : DirectionsRu,
                        GUILayout.Width(304));
                    probe = _draft.Probe(_side, _aspect / 100m);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(ProbeLabel(probe), EditorStyles.miniBoldLabel);
                }
                var rect = GUILayoutUtility.GetRect(200, 190, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                DrawHull(rect, probe);
                var corner = _draft.Selected;
                string angle = _draft.Angle(_aspect / 100m)?.ToString("0.#") + "°";
                if (_draft.SelectedPanel == null) angle = "—";
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(T("Угол", "Corner") + $"  ({corner.X}, {corner.Deck})     {angle}", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(T("Скосы", "Slopes") + $"   {_draft.Slopes}       " +
                        T("Площадь сечения", "Section area") +
                        $"    {_draft.Hull.HullMask.CellCount} + {_draft.Contour.AddedSectionArea:0.#}");
                }

                var choice = _draft.Choice;
                int index = !choice.HasValue ? 0 : choice.Value.KeepSquare ? 1 :
                    1 + (choice.Value.Rise - 1) * 3 + choice.Value.Run;
                int selected = GUILayout.Toolbar(index, _english ? En : Ru);
                if (selected != index)
                {
                    if (selected == 0) _draft.UseProfile();
                    else if (selected == 1) _draft.SetTransition(0, 0);
                    else _draft.SetTransition(1 + (selected - 2) % 3, 1 + (selected - 2) / 3);
                }
                ShowHint();
            }
        }

        private void ShowHint()
        {
            if (_draft.HasConflict)
            {
                var point = _draft.Contour.Issues.First(i => i.IsError).Corner.Value;
                string reason = _draft.HatchInstalled && point == new GridPosition(20, 4)
                    ? T("Люк перекрывает скос.", "Hatch blocks the slope.")
                    : T("Заданный скос не помещается.", "The requested slope does not fit.");
                EditorGUILayout.HelpBox($"({point.X}, {point.Deck})   {reason} " +
                    T("Выберите красную точку и измените переход.", "Select the red point to change its transition."),
                    MessageType.Warning);
            }
            else
                EditorGUILayout.HelpBox(T("Выберите точку и задайте ширину и подъём в клетках. Авто возвращает профиль. Уступ сохраняет прямые грани. Изменения временные.",
                    "Pick a point and set run and rise in cells. Auto follows the profile. Square keeps the original faces. Changes are temporary."), MessageType.Info);
        }

        private string ProbeLabel(ArmorProbeReading? reading)
        {
            if (_side == ArmorProbeSide.Off)
                return T("Проверка геометрии без урона", "Geometry only, no damage");
            if (!reading.HasValue)
                return T("Выберите скос", "Select a slope");
            var hit = reading.Value;
            if (!hit.FromNormal.HasValue)
                return T("Стык или касание", "Seam or grazing contact");
            string label = hit.OnSelectedPanel ? T("От нормали", "From normal") :
                T("Раньше другая панель, от нормали", "Other panel first, from normal");
            return label + $"   {hit.FromNormal.Value:0.#}°";
        }

        private void DrawHull(Rect rect, ArmorProbeReading? probe)
        {
            var mask = _draft.Hull.HullMask;
            var contour = _draft.Contour;
            float aspect = _aspect / 100f;
            float w = Mathf.Min((rect.width - 24) / (mask.Width + .5f), (rect.height - 24) / ((mask.DeckCount + .5f) * aspect));
            float h = w * aspect;
            Vector3 Point(decimal x, decimal y) => new Vector3(
                rect.center.x + ((float)x - mask.Width * .5f) * w,
                rect.center.y - ((float)y - mask.DeckCount * .5f) * h);
            Vector3 Vertex(GridPosition v) => Point(v.X, v.Deck);

            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, Ink);
                foreach (var cell in mask.EnumerateCells())
                {
                    var p = Point(cell.X, cell.Deck + 1);
                    EditorGUI.DrawRect(new Rect(p.x, p.y, w - 1, h - 1), new Color32(47, 81, 95, 255));
                }
                using (new Handles.DrawingScope(Color.white))
                {
                    foreach (var panel in contour.Panels)
                    {
                        var a = Point(panel.X1, panel.Y1);
                        var b = Point(panel.X2, panel.Y2);
                        if (panel.IsSloped)
                        {
                            Handles.color = new Color32(23, 118, 110, 255);
                            Handles.DrawAAConvexPolygon(a, Vertex(panel.Corner.Value), b);
                        }
                        bool active = panel.Corner == _draft.Selected;
                        Handles.color = active ? Amber : panel.IsSloped ? Teal : new Color32(150, 178, 186, 255);
                        Handles.DrawAAPolyLine(active ? 5f : 3f, a, b);
                    }
                    if (_draft.HatchInstalled)
                    {
                        Handles.color = Amber;
                        Handles.DrawAAPolyLine(7f, Point(20.15m, 4), Point(20.85m, 4));
                    }
                    foreach (var v in contour.Corners)
                    {
                        bool invalid = contour.Issues.Any(i => i.IsError && i.Corner == v);
                        bool selected = _draft.Selected == v;
                        Handles.color = selected ? Amber : Ink;
                        Handles.DrawSolidDisc(Vertex(v), Vector3.forward, selected ? 8 : 6);
                        Handles.color = invalid ? Red : _draft.IsManual(v) ? Teal : Color.white;
                        Handles.DrawSolidDisc(Vertex(v), Vector3.forward, 4);
                    }
                    if (probe.HasValue)
                    {
                        var ray = probe.Value;
                        var start = Point((decimal)ray.Origin.x, (decimal)ray.Origin.y);
                        var contact = Point((decimal)ray.Contact.x, (decimal)ray.Contact.y);
                        Handles.color = ray.OnSelectedPanel ? Color.white : Red;
                        Handles.DrawAAPolyLine(2f, start, contact);
                        Handles.DrawSolidDisc(contact, Vector3.forward, 5);
                    }
                }
            }

            foreach (var v in contour.Corners)
            {
                var p = Vertex(v);
                var button = new Rect(p.x - 9, p.y - 9, 18, 18);
                EditorGUIUtility.AddCursorRect(button, MouseCursor.Link);
                if (GUI.Button(button, GUIContent.none, GUIStyle.none))
                {
                    _draft.SelectCorner(v.X, v.Deck);
                    Repaint();
                }
            }
        }
    }
}
