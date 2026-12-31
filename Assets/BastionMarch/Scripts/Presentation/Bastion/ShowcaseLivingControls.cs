using System.IO;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShowcaseControls
    {
        private static readonly string[] DrillKeys = { "crew", "feed", "ladder", "door", "charge", "preview" };
        private static readonly string[] LivingKeys = { "watch", "alarm", "refit", "hit", "repair", "journal" };
        private RectTransform _journal;
        private Text _logTitle, _logInfo, _storage;

        private void BuildLivingControls(Transform bottom)
        {
            Add(bottom, "watch", 28, 76, 182, 45, _owner.ChangeWatch);
            Add(bottom, "alarm", 216, 76, 182, 45, _owner.ToggleAlarm);
            Add(bottom, "refit", 420, 76, 190, 45, () => _owner.RefitQuarters());
            Add(bottom, "hit", 616, 76, 190, 45, () => _owner.HitLiving());
            Add(bottom, "repair", 812, 76, 211, 45, () => _owner.RepairLiving());
            Add(bottom, "journal", 1259, 76, 129, 45, _owner.ToggleJournal);

            _journal = Block(_canvas.transform, "Living log", 1110, 98, 460, 374, Ink).rectTransform;
            Block(_journal, "Spine", 0, 0, 4, 374, Brass);
            _logTitle = Label(_journal, "Log title", 20, 7, 339, 36, 20, Brass, true);
            Add(_journal, "closeLog", 371, 9, 70, 32, _owner.ToggleJournal);
            _logInfo = Label(_journal, "Latest events", 20, 47, 420, 26, 16, Muted);
            for (int i = 0; i < 5; i++)
            {
                int row = i;
                Add(_journal, "entry" + i, 20, 78 + i * 36, 420, 33, () => _owner.InspectEntry(row));
            }
            Add(_journal, "logHit", 20, 267, 420, 36, () => _owner.HitLiving());
            Add(_journal, "savePlan", 20, 309, 206, 34, () => _owner.LivingFile(true));
            Add(_journal, "openPlan", 234, 309, 206, 34, () => _owner.LivingFile(false));
            _storage = Label(_journal, "Local plan", 20, 345, 420, 24, 15, Muted);
            _journal.gameObject.SetActive(false);
            foreach (var key in LivingKeys) _buttons[key].button.gameObject.SetActive(false);
        }

        private static string RoomName(HabitationKind kind) => T("room" + kind);
        private static string EventLine(HabitationEvent item) =>
            BastionTexts.Ui("showcase." + (item.Damaged ? "loss" : "fixed"),
                RoomName(item.Kind), item.Position.Deck + 1, item.Position.X + 1);

        private void RefreshJournal()
        {
            _journal.gameObject.SetActive(_owner.JournalOpen);
            if (!_owner.JournalOpen) return;

            var history = _owner.Scenario.Journal;
            _logTitle.text = T("logTitle");
            _logInfo.text = T(history.Count == 0 ? "logEmpty" : "logHelp");
            Key("closeLog", GameInput.Label(GameCommand.Cancel));
            for (int i = 0; i < 5; i++)
            {
                string key = "entry" + i;
                _buttons[key].button.gameObject.SetActive(i < history.Count);
                if (i >= history.Count) continue;
                var entry = history[history.Count - 1 - i];
                Key(key, EventLine(entry), i != 0 ? Face : entry.Damaged ? Fault : Mint);
            }
            var target = _owner.HitTarget;
            Key("logHit", target == null ? T("restricted") :
                BastionTexts.Ui("showcase.testHit", RoomName(target.Kind), target.Position.Deck + 1,
                    target.Position.X + 1), Face, target != null && !target.Damaged);
            Key("savePlan", T("savePlan"));
            Key("openPlan", T("openPlan"), Face, File.Exists(BastionShowcase.LivingPath));
            _storage.text = T(_owner.Notice ?? "slot");
            _storage.color = ShowcaseBatch.Paint(_owner.Notice == "fileError" ? Fault : Muted);
        }

        private void RefreshLiving()
        {
            var s = _owner.Scenario;
            var report = s.LivingConditions;
            var room = _owner.SelectedRoom;
            var target = _owner.HitTarget;
            _status.text = s.Alarm ? T("alert") : BastionTexts.Ui("showcase.duty",
                s.WatchIndex + 1, report.Personnel - s.Resting, s.Resting);
            _led.color = _status.color = ShowcaseBatch.Paint(s.Alarm ? Fault : Mint);
            Key("watch", T("changeWatch"), Face, !s.Alarm);
            Key("alarm", T(s.Alarm ? "standDown" : "alarm"), s.Alarm ? Fault : Face);
            Key("refit", T(s.UpperQuarters == null ? "addCabin" : "removeCabin"), Face, s.CanRefitQuarters);
            Key("hit", T(!_owner.LivingCell.HasValue ? "hitGalley" : "hit"),
                Face, target != null && !target.Damaged);
            Key("repair", T("repair"), room != null && room.Damaged ? Brass : Face, room != null && room.Damaged);
            Key("journal", T("journal"), _owner.JournalOpen ? Brass : Face);

            _inventory.text = BastionTexts.Ui("showcase.livingStats", report.Personnel, report.Beds,
                report.ComfortCapacity, report.AirCapacity, report.RestBonus);
            _detail.text = T("living") + "    /    " + T(s.UpperQuarters == null ? "oneCabin" : "twoCabins");
            string description = T(s.Alarm ? "alarmHint" : "livingHint");
            if (_owner.LivingCell.HasValue)
            {
                var cell = room?.Position ?? _owner.LivingCell.Value;
                string label = room == null ? T("restricted") : RoomName(room.Kind);
                _detail.text = label + "    /    " + BastionTexts.Ui("showcase.roomInfo", cell.Deck + 1, cell.X + 1);
                description = room == null ? Restriction(s, cell) : RoomInfo(room);
            }

            string limitation = !report.HasGalley ? T("noFood") : !report.HasWashroom ? T("noWash") :
                report.BedShortage > 0 ? BastionTexts.Ui("showcase.shortBeds", report.BedShortage) :
                report.ComfortMargin < 0 ? BastionTexts.Ui("showcase.crowded", -report.ComfortMargin) :
                report.AirMargin < 0 ? T("shortAir") :
                BastionTexts.Ui("showcase.margin", report.ComfortMargin, report.SupportedCapacity);
            _hint.text = description + "     /     " + limitation;
            var entries = s.Journal;
            _keys.text = !GamePreferences.Hints ? "" : entries.Count == 0 ? T("livingKeys") :
                T("journalKey") + "      " + EventLine(entries[entries.Count - 1]) + "      /      " + T("livingKeys");
        }

        private static string RoomInfo(HabitationRoom room)
        {
            if (room.Damaged) return BastionTexts.Ui("showcase.outage", room.RepairCost);
            string info = room.Kind == HabitationKind.Bunks
                ? BastionTexts.Ui("showcase.beds", room.InstalledBeds / 4, room.Beds, room.Beds * 2)
                : T("about" + room.Kind);
            if (room.Insulated) info += "  ·  " + T("insulation");
            return info;
        }

        private static string Restriction(ShowcaseScenario s, GridPosition cell)
        {
            var preview = BastionHabitationPreview.Assess(s.Hull, cell);
            if ((preview.Restrictions & HabitationRestriction.AdjacentOrdnance) != 0) return T("ordnance");
            if ((preview.Restrictions & HabitationRestriction.CheckServiceAccess) != 0) return T("service");
            if (s.Hull.TryGetModuleAt(cell, out var module))
                return (module == s.Shaft ? T("shaft") : BastionTexts.ModuleName(module.Definition.NameLocalizationKey))
                    + "  ·  " + T("fullDepth");
            return T("restricted");
        }
    }
}
