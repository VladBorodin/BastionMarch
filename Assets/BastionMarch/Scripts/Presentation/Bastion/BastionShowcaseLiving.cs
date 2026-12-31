using System;
using System.IO;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    public sealed partial class BastionShowcase
    {
        private readonly ShowcaseWatch _watch = new();
        private Transform _domestic, _selection, _shift;
        private string _notice;

        public bool Living { get; private set; }
        public bool JournalOpen { get; private set; }
        public GridPosition? LivingCell { get; private set; }
        public HabitationRoom SelectedRoom => LivingCell.HasValue ? Scenario.Habitation.RoomAt(LivingCell.Value) : null;
        internal string Notice => _notice;
        internal HabitationRoom HitTarget => LivingCell.HasValue ? SelectedRoom :
            Scenario.Habitation.Rooms.FirstOrDefault(r => r.Kind == HabitationKind.Galley);

        public void ShowLiving() => SwitchView(false, true);

        public void SelectLiving(GridPosition? cell)
        {
            LivingCell = cell.HasValue && Scenario.Hull.IsHullCell(cell.Value) ? cell : null;
            if (!Living) ShowLiving();
            FocusRoom();
            RefreshControls();
        }

        public void InspectLiving()
        {
            var cell = LivingCell ?? HitTarget.Position;
            var room = Scenario.Habitation.RoomAt(cell);
            var origin = room?.Position ?? cell;
            SetCamera(new Vector2(3 * origin.X + 1.5f * (room?.Width ?? 1), 2 * origin.Deck + .85f), 5f);
        }

        private void FocusRoom()
        {
            Clear(_selection);
            _selection = null;
            if (!LivingCell.HasValue) return;
            _selection = Node(_domestic, "Living inspection");
            var room = SelectedRoom;
            var origin = room?.Position ?? LivingCell.Value;
            var lines = new ShowcaseBatch();
            ShowcaseGuides.Brackets(lines, 3 * origin.X, 2 * origin.Deck, 3 * (room?.Width ?? 1),
                2, room == null ? 0xb4bab7 : room.Damaged ? 0xff694e : 0x73ecde);
            lines.Finish(_selection, "Living selection", _flat);
        }

        private void BuildLiving()
        {
            _domestic = Node(_world, "Living deck");
            ShowcaseRooms.BuildLiving(_domestic, Scenario, _kit, _inside, _sprites, _livingShaft);
            BuildWatch();
            FocusRoom();
        }

        private void InvalidateLiving()
        {
            _watch.Clear();
            Clear(_domestic);
            _domestic = _selection = _shift = null;
            if (Living) BuildLiving();
        }

        private void BuildWatch()
        {
            if (_domestic == null) return;
            Clear(_shift);
            _shift = Node(_domestic, "Off watch");
            _watch.Build(_shift, Scenario.Habitation.Rooms, Scenario.Resting, Scenario.WatchIndex,
                _sprites, Scenario.GeneratorOnline);
        }

        public void ChangeWatch()
        {
            Scenario.ChangeWatch();
            _notice = null;
            BuildWatch();
            RefreshControls();
        }

        public void ToggleAlarm()
        {
            Scenario.SetAlarm(!Scenario.Alarm);
            _notice = null;
            InvalidateLiving();
            RefreshControls();
        }

        public bool RefitQuarters()
        {
            if (!Scenario.TryRefitQuarters()) return false;
            _notice = null;
            InvalidateLiving();
            RefreshRooms();
            RefreshGuide();
            return true;
        }

        public bool HitLiving()
        {
            var target = HitTarget;
            if (target == null || !Scenario.TryLivingHit(target.Position)) return false;
            LivingCell = target.Position;
            _notice = null;
            InvalidateLiving();
            RefreshControls();
            return true;
        }

        public bool RepairLiving()
        {
            var target = SelectedRoom;
            if (target == null || !Scenario.TryLivingRepair(target.Position, 1)) return false;
            _notice = null;
            InvalidateLiving();
            RefreshControls();
            return true;
        }

        public void ToggleJournal()
        {
            JournalOpen = !JournalOpen;
            _notice = null;
            if (!HudVisible && JournalOpen) ToggleControls();
            RefreshControls();
        }

        internal void InspectEntry(int index)
        {
            var events = Scenario.Journal;
            if (index >= events.Count) return;
            JournalOpen = false;
            SelectLiving(events[events.Count - 1 - index].Position);
            InspectLiving();
        }

        // Intentionally local to this project, outside Assets. The stand has one
        // explicit housing slot. Batch regressions never open the interactive slot.
        internal static string LivingPath => Path.GetFullPath(Path.Combine(
            Application.isEditor ? Path.Combine(Application.dataPath, "..", "Library") : Application.persistentDataPath,
            "BastionMarch", "Showcase", Application.isBatchMode ? "Test-17.json" : "Living-17.json"));

        internal void LivingFile(bool save)
        {
            try
            {
                string path = LivingPath;
                if (save)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string next = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllText(next, JsonUtility.ToJson(Scenario.CaptureLiving(), true));
                    if (File.Exists(path)) File.Replace(next, path, null);
                    else File.Move(next, path);
                    _notice = "saved";
                }
                else if (ShowcaseScenario.TryOpenLiving(
                    JsonUtility.FromJson<ShowcaseLivingRecord>(File.ReadAllText(path)), out var restored))
                {
                    OpenDrill(restored);
                    ShowLiving();
                    JournalOpen = true;
                    _notice = "restored";
                }
                else _notice = "fileError";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                _notice = "fileError";
            }
            RefreshControls();
        }
    }
}
