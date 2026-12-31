using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed class DuelControls : RangeInstruments
    {
        private readonly Text _west, _east, _ours, _theirs, _westLoad, _eastLoad, _turn, _range;
        private readonly Text _journal, _last, _previous, _hint, _course, _target, _duration;
        private readonly Image[] _phases = new Image[DuelRange.MaximumDuration];
        private static string T(string key, params object[] args) => BastionTexts.Ui("duel."+key, args);

        private readonly RectTransform _top, _low;

        internal bool Contains(Vector2 p) =>
            RectTransformUtility.RectangleContainsScreenPoint(_top, p, _camera) ||
            RectTransformUtility.RectangleContainsScreenPoint(_low, p, _camera);

        private readonly Camera _camera;

        internal DuelControls(BastionDuel v, Transform root) : base(root, v.ViewCamera)
        {
            _camera = v.ViewCamera;
            var top = _top = Band(true, 114);
            var low = _low = Band(false, 205);
            const TextAnchor center = TextAnchor.MiddleCenter;
            const TextAnchor right = TextAnchor.MiddleRight;
            Block(top, "Own pennant", 0, 0, 8, 112, Mint);
            Block(top, "Enemy pennant", 1592, 0, 8, 112, Fault);
            _west = Label(top, "Battery", 28, 8, 490, 31, 21, Mint, true);
            _east = Label(top, "Opponent", 1082, 8, 490, 31, 21, Fault, true, right);
            _ours = Label(top, "Our armour", 28, 40, 490, 30, 20, Letter);
            _theirs = Label(top, "Enemy armour", 1082, 40, 490, 30, 20, Letter, false, right);
            _westLoad = Label(top, "Our gun", 28, 70, 490, 30, 18, Muted);
            _eastLoad = Label(top, "Enemy gun", 1082, 70, 490, 30, 18, Muted, false, right);
            _turn = Label(top, "Clock", 530, 9, 540, 36, 25, Brass, true, center);
            _range = Label(top, "Distance", 530, 68, 540, 36, 18, Letter, false, center);
            for (int i=0;i<_phases.Length;i++)
                _phases[i] = Block(top, "Phase "+(i+1), 580+37*i, 54, 33, 6, Face);

            _journal = Label(low, "Log", 24, 8, 242, 30, 17, Brass, true);
            Add(low, "dRepair", 24, 39, 224, 29, ()=>v.ToggleGunPriority());
            _last = Label(low, "Report", 270, 7, 806, 32, 19, Letter, true);
            _previous = Label(low, "Previous", 270, 38, 806, 30, 18, Muted);
            Add(low, "dReset", 1090, 14, 146, 41, ()=>v.Restart());
            Add(low, "dView", 1242, 14, 160, 41, ()=>v.SetView((v.View+1)%4));
            Add(low, "dSpeed", 1408, 14, 84, 41, v.ChangeSpeed);
            Add(low, "dLanguage", 1498, 14, 78, 41, ()=>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode == "ru" ? "en" : "ru"));
            Block(low, "Rule", 24, 72, 1552, 1, Face);
            _course = Label(low, "Manoeuvre", 24, 76, 434, 28, 17, Muted);
            _target = Label(low, "Select target", 474, 76, 432, 28, 17, Muted);
            _duration = Label(low, "Duration", 924, 76, 216, 28, 17, Muted, false, center);
            Add(low, "dBack", 24, 108, 132, 45, ()=>v.Plan(v.Duration, MarchOrder.Reverse, v.Aim));
            Add(low, "dHold", 162, 108, 143, 45, ()=>v.Plan(v.Duration, MarchOrder.Hold, v.Aim));
            Add(low, "dGo", 311, 108, 143, 45, ()=>v.Plan(v.Duration, MarchOrder.Forward, v.Aim));
            Add(low, "dSafe", 474, 108, 140, 45, ()=>v.Plan(v.Duration, v.Course, DuelAim.Hold));
            Add(low, "dGun", 620, 108, 133, 45, ()=>v.Plan(v.Duration, v.Course, DuelAim.Gun));
            Add(low, "dUpper", 759, 108, 145, 45, ()=>v.Plan(v.Duration, v.Course, DuelAim.Upper));
            Add(low, "dLess", 924, 108, 60, 45, ()=>v.Plan(v.Duration-1, v.Course, v.Aim));
            Add(low, "dLength", 990, 108, 84, 45, ()=>v.Plan(v.Duration == 12 ? 1 : 12, v.Course, v.Aim));
            Add(low, "dMore", 1080, 108, 60, 45, ()=>v.Plan(v.Duration+1, v.Course, v.Aim));
            Add(low, "dPause", 1160, 108, 158, 45, v.TogglePause);
            Add(low, "dIssue", 1324, 108, 252, 45, ()=> { if (v.Planning) v.Issue(); else v.Interrupt(); });
            _hint = Label(low, "Orders", 24, 162, 1552, 32, 18, Letter);
        }

        internal void Show(BastionDuel v, bool impactShown)
        {
            var r = v.Range;
            var phase = r.Last;
            bool plan = v.Planning;
            int last = r.Reports.Count - (impactShown ? 1 : 2);
            var shown = last >= 0 ? r.Reports[last] : null;
            _west.text = T("west");
            _east.text = T("east");
            _ours.text = T("hull", shown?.WestArmor ?? r.West.InitialArmor, r.West.InitialArmor,
                shown?.WestGun ?? 100, r.West.Fuel);
            _theirs.text = T("hull", shown?.EastArmor ?? r.East.InitialArmor, r.East.InitialArmor,
                shown?.EastGun ?? 100, r.East.Fuel);
            // Until the muzzle flash, a reserved round is still in the chamber.
            int Remaining(DuelMachine machine, DuelTask? task) =>
                machine.Rounds + (v.Progress < DuelEffects.Fire && task == DuelTask.Fire ? 1 : 0);
            _westLoad.text = T("ammo", Remaining(r.West, phase?.WestTask), r.West.Stock, T((phase?.WestTask ?? DuelTask.Idle).ToString()));
            _eastLoad.text = T("ammo", Remaining(r.East, phase?.EastTask), r.East.Stock, T((phase?.EastTask ?? DuelTask.Idle).ToString()));
            _turn.text = plan ? T("plan", (phase?.Turn ?? 0)+1) : T("turn", phase.Turn, phase.Phase, phase.Planned);
            _range.text = T("range", r.Gap.ToString("0.0"), v.VisibleShells);
            for (int i=0;i<_phases.Length;i++)
                _phases[i].color = ShowcaseBatch.Paint(i >= v.Duration ? Face : plan ? Muted :
                    i+1 == phase.Phase ? Brass : i < phase.Phase ? Mint : r.Interrupting ? Fault : Muted);

            _journal.text = T("journal");
            _last.text = last < 0 ? T("first") : Describe(r, last);
            _previous.text = last < 0 ? T("preview") : last == 0 ? "" : Describe(r, last-1);
            var control = r.West.Control;
            if (shown != null && shown.WestControl.State != DamageControlState.Idle)
                _previous.text = ArtilleryControls.TeamMessage(shown.WestControl);
            Key("dRepair", BastionTexts.Ui("arty."+(control.PriorityId.HasValue ? "auto" : "duelRepair")),
                control.PriorityId.HasValue ? Mint : Face,
                plan && (control.PriorityId.HasValue || control.CanPrioritize(r.West.Equipment.Gun.Id)));
            _course.text = T("course");
            _target.text = T("target");
            _duration.text = T("duration");
            Key("dReset", T("reset"), Face, plan);
            Key("dView", T("view"+v.View));
            Key("dSpeed", "× "+(v.Speed * GamePreferences.Speed).ToString("0.##"));
            Key("dLanguage", BastionTexts.CurrentLanguageCode == "ru" ? "EN" : "RU");
            Key("dBack", T("back"), v.Course == MarchOrder.Reverse ? Mint : Face, plan);
            Key("dHold", T("stop"), v.Course == MarchOrder.Hold ? Mint : Face, plan);
            Key("dGo", T("go"), v.Course == MarchOrder.Forward ? Mint : Face, plan);
            Key("dSafe", T("safe"), v.Aim == DuelAim.Hold ? Mint : Face, plan);
            Key("dGun", T("gun"), v.Aim == DuelAim.Gun ? Mint : Face, plan);
            Key("dUpper", T("upper"), v.Aim == DuelAim.Upper ? Mint : Face, plan);
            Key("dLess", "−", Face, plan && v.Duration > 1);
            Key("dLength", v.Duration.ToString(), Brass, plan);
            Key("dMore", "+", Face, plan && v.Duration < DuelRange.MaximumDuration);
            Key("dPause", T(v.Paused ? "resume" : "pause"), v.Paused ? Mint : Face, v.Playing);
            bool reacting = r.Interrupting || phase?.Interrupted == true && v.Playing;
            string action = plan ? "issue" : reacting ? "pending" : r.CanInterrupt ? "interrupt" : "last";
            Key("dIssue", T(action), plan ? Brass : Fault, plan || v.CanInterrupt);
            _hint.text = v.Paused ? T("paused") : reacting ? T("reaction") : !plan ? (GamePreferences.Hints ? T("running") : "") :
                phase == null ? (GamePreferences.Hints ? T("hint") : "") : phase.Interrupted ? T("ended", phase.Turn, phase.Phase, phase.Planned) :
                T("done", phase.Turn);
        }

        private static string Describe(DuelRange r, int index)
        {
            var p = r.Reports[index];
            var prior = index > 0 ? r.Reports[index-1] : null;
            string Loss(string side, long armor, int gun) =>
                armor > 0 || gun > 0 ? T("hit", T(side), armor, gun)+"    " : "";
            string damage = Loss("ours", (prior?.WestArmor ?? r.West.InitialArmor)-p.WestArmor,
                (prior?.WestGun ?? 100)-p.WestGun) +
                Loss("theirs", (prior?.EastArmor ?? r.East.InitialArmor)-p.EastArmor, (prior?.EastGun ?? 100)-p.EastGun);
            foreach (var trace in p.Traces)
                if (!trace.Resolved) damage += T("unknown", T(trace.FromWest ? "ours" : "theirs"))+"    ";
            return T("log", p.Turn, p.Phase, T(p.WestTask.ToString()), T(p.EastTask.ToString()), damage);
        }
    }
}
