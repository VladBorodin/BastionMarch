using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed class FirstMarchControls : RangeInstruments
    {
        private readonly BastionMarchDemo _owner;
        private readonly Text _phase, _telemetry, _condition, _detail, _hint, _team, _abilities, _target;
        private readonly RectTransform _progress;
        private int _lastUnit = -1, _lastPitch = -999;
        private const int Top = 84, Bottom = 170;

        internal FirstMarchControls(BastionMarchDemo owner, Transform parent) : base(parent, owner.ViewCamera)
        {
            _owner = owner;
            var top = Band(true, Top);
            var bottom = Band(false, Bottom);
            Block(top, "Serial", 24, 16, 5, 50, Brass);
            _title = Label(top, "Battery", 43, 9, 198, 35, 23, Letter, true);
            _subtitle = Label(top, "Location", 44, 44, 198, 24, 15, Muted);
            Add(top, "outer", 242, 19, 110, 45, () => owner.SetView(MarchView.Exterior));
            Add(top, "posts", 357, 19, 110, 45, () => owner.SetView(MarchView.Posts));
            Add(top, "living", 472, 19, 102, 45, () => owner.SetView(MarchView.Living));
            Add(top, "detail", 591, 19, 122, 45, Detail);
            _phase = Label(top, "Progress", 738, 10, 300, 30, 18, Letter, true);
            _telemetry = Label(top, "Running data", 738, 43, 463, 25, 16, Muted);
            _condition = Label(top, "Mobility", 1037, 9, 216, 32, 18, Mint, true, TextAnchor.MiddleRight);
            Add(top, "language", 1273, 19, 60, 45, () =>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode == "ru" ? "en" : "ru"));
            Add(top, "hide", 1338, 19, 119, 45, owner.ToggleHud);
            Add(top, "reset", 1462, 19, 114, 45, owner.ResetRange);
            _progress = Block(top, "Chainage", 0, 80, 1, 4, Brass).rectTransform;

            Add(bottom, "reverse", 24, 15, 122, 44, () => owner.Issue(MarchOrder.Reverse));
            Add(bottom, "hold", 151, 15, 122, 44, () => owner.Issue(MarchOrder.Hold));
            Add(bottom, "forward", 278, 15, 136, 44, () => owner.Issue(MarchOrder.Forward));
            Add(bottom, "duration", 429, 15, 181, 44, owner.CycleDuration);
            Add(bottom, "pause", 615, 15, 143, 44, owner.TogglePause);
            Add(bottom, "step", 763, 15, 151, 44, owner.Step);
            _abilities = Label(bottom, "Readiness", 936, 11, 635, 27, 17, Letter, true, TextAnchor.MiddleRight);
            _target = Label(bottom, "Destination", 936, 39, 635, 25, 16, Muted, false, TextAnchor.MiddleRight);
            Block(bottom, "Brace", 24, 70, 1552, 1, 0x43504c);
            Add(bottom, "prev", 24, 82, 44, 42, () => owner.CycleTeam(-1));
            _team = Label(bottom, "Brigade", 77, 80, 394, 45, 17, Letter, true, TextAnchor.MiddleCenter);
            Add(bottom, "next", 480, 82, 44, 42, () => owner.CycleTeam(1));
            _detail = Label(bottom, "Inspection", 549, 81, 410, 44, 18, Brass, true);
            Add(bottom, "assign", 967, 82, 155, 42, () => owner.Assign(false));
            Add(bottom, "release", 1127, 82, 100, 42, () => owner.Assign(true));
            Add(bottom, "damage", 1246, 82, 171, 42, () => owner.DamageOrPrioritize());
            Add(bottom, "refit", 1422, 82, 154, 42, () => owner.Refit());
            _hint = Label(bottom, "Orders", 25, 131, 904, 29, 17, Muted);
            Add(bottom, "lift", 936, 129, 182, 34, owner.ToggleShaft);
            Add(bottom, "hatch", 1124, 129, 171, 34, () => owner.ToggleHatch());
            Add(bottom, "chassis", 1300, 129, 137, 34, owner.NextChassis);
            Add(bottom, "march", 1442, 129, 134, 34, owner.ToggleMode);
        }

        private readonly Text _title, _subtitle;

        private void Detail()
        {
            var p = _owner.Selected;
            if (_owner.Magnification > 1.01f) _owner.Fit();
            else if (_owner.View == MarchView.Exterior) _owner.SetCamera(new Vector2(41,-1.09f), 3.36f);
            else _owner.SetCamera(new Vector2(3*p.X+1.5f, 2*p.Deck+1), 4.1f);
        }

        internal void ZoomLabel() => Key("detail", T(_owner.Magnification > 1.01f ? "fit" : "close"));

        internal bool Contains(Vector2 point)
        {
            var c = _owner.ViewCamera;
            float px = c.pixelWidth / 1600f;
            return point.y < Bottom*px || point.y > c.pixelHeight-Top*px;
        }

        private static string T(string key, params object[] values) => BastionTexts.Ui("march."+key, values);
        private static string Name(ModuleInstance module) => module == null ?
            T("empty") : BastionTexts.ModuleName(module.Definition.NameLocalizationKey);

        internal void Telemetry()
        {
            int unit = Mathf.RoundToInt(_owner.Travel), angle = Mathf.RoundToInt(_owner.Pitch*10);
            _progress.sizeDelta = new Vector2(_owner.Travel * (1600f / FirstMarchRoad.End), 4);
            var s = _owner.Scenario;
            if (unit != _lastUnit)
            {
                _phase.text = T("phase", s.Phase, unit, FirstMarchRoad.End);
                _lastUnit = unit;
            }
            if (angle == _lastPitch) return;
            _lastPitch = angle;
            _telemetry.text = T("telemetry", s.Speed.ToString("0.0#"), (angle*.1f).ToString("+0.0;-0.0;0.0"),
                _owner.Status.AvailableHorsePower.ToString("0"), s.Battery.FuelUnits);
        }

        private string Condition(FirstMarchReadiness a)
        {
            if (!a.HasFuel) return "blockFuel";
            if (!a.HasPower) return "power";
            if (!a.HasCommand) return "hq";
            if (!a.HasHelm) return "helm";
            if (!a.HasAir) return "air";
            if (!a.HasTraction) return "traction";
            if (_owner.Scenario.Battery.Shaft == null ||
                _owner.Scenario.Crew.IsFailed(_owner.Scenario.Battery.Shaft)) return "shaft";
            if (!a.CanMarch) return "blockStations";
            if (_owner.Scenario.Crew.SlowOnly) return "blockWithdrawal";
            if (_owner.Paused) return "pause";
            return _owner.Playing ? _owner.Order switch
            {
                MarchOrder.Forward => "forward", MarchOrder.Reverse => "reverse", _ => "hold"
            } : "ready";
        }

        internal void Refresh()
        {
            var v = _owner;
            var s = v.Scenario;
            var a = v.Status;
            var crew = s.Crew;
            var post = v.Post;
            var team = v.Team;
            _title.text = T("title");
            _subtitle.text = BastionTexts.Ui("convoy.trialTitle", BastionTexts.Ui("convoy." + v.Chassis));
            Key("chassis", BastionTexts.Ui("convoy.gear")+"  "+GameInput.Label(GameCommand.Chassis));
            Key("lift", BastionTexts.Ui(v.ShaftCutaway ? "op.liftDoors" : "op.liftShaft"),
                Face, v.View != MarchView.Exterior && s.Battery.Shaft != null);
            Key("march", BastionTexts.Ui("convoy.return"), Brass);
            _lastUnit = -1;
            _lastPitch = -999;
            Telemetry();
            _condition.text = T(Condition(a));
            _condition.color = ShowcaseBatch.Paint(!a.CanMarch ? Fault : crew.SlowOnly ? Brass : Mint);
            _abilities.text = string.Join("     /     ", T(a.CanCommunicate ? "radio" : "silent"),
                T(a.Automatic ? "relay" : "gunners"), T(!a.CanFire ? "locked" : a.CanSustainFire ? "salvo" : "magazine"));
            _target.text = T("destination", Name(team.Target));
            _team.text = T("team", team.Brigade.Number, BastionTexts.EnumLabel(team.Brigade.Type),
                team.Brigade.CurrentPersonnel, T(team.PlayerPriority ? "manual" : "auto"),
                team.Repairing ? T("repairing") : team.Blocked ? T("blocked") : team.RemainingSteps > 0 ?
                T("walk",team.RemainingSteps) : T(team.Working ? "working" : "idle"));
            var room = s.Habitation.RoomAt(v.Selected);
            string label = v.View != MarchView.Living ? Name(post) :
                BastionTexts.Ui(room != null ? "showcase.room"+room.Kind : "showcase.fullDepth");
            _detail.text = T("selected",v.Selected.Deck+1,label) +
                (crew.IsFailed(post) ? "  /  "+T("alarm") : crew.IsPatched(post) ? "  /  "+T("repaired") : "");
            Key("outer", T("outer"), v.View == MarchView.Exterior ? Brass : Face);
            Key("posts", T("posts"), v.View == MarchView.Posts ? Brass : Face);
            Key("living", T("living"), v.View == MarchView.Living ? Brass : Face);
            ZoomLabel();
            Key("hide", T("hide"));
            Key("reset", T("reset"));
            Key("language", BastionTexts.CurrentLanguageCode == "ru" ? "EN" : "RU");
            Key("hatch", BastionTexts.Ui(v.HatchRequested ? "convoy.stow" : "convoy.deploy"),
                v.HatchRequested ? Brass : Face, v.HatchRequested || v.CanDeploy);
            Key("reverse", T("reverse"), v.Playing && v.Order == MarchOrder.Reverse ? Mint : Face, !v.HatchLocked);
            Key("forward", T("forward"), v.Playing && v.Order == MarchOrder.Forward ? Mint : Face, !v.HatchLocked);
            Key("hold", T("hold"), v.Playing && v.Order == MarchOrder.Hold ? Brass : Face, !v.HatchLocked);
            Key("duration", v.Duration == 0 ? T("continuous") : T("duration", v.Duration));
            Key("pause", T(v.Paused ? "resume" : "pause"), v.Paused ? Brass : Face, v.Playing);
            Key("step", T(v.Playing ? "finish" : "step"), Face, !v.HatchLocked);
            Key("prev", "<");
            Key("next", ">");
            bool posts = v.View == MarchView.Posts;
            Key("assign", T("assign"), Face, posts && crew.IsPost(post));
            Key("release", T("release"), team.PlayerPriority ? Mint : Face, team.PlayerPriority);
            Key("damage", T(crew.IsFailed(post) ? "patch" : "damage"), crew.IsFailed(post) ? Fault : Face,
                !v.HatchLocked && v.View != MarchView.Living &&
                (crew.CanDamage(post) || crew.IsFailed(post)) && !s.Removed.HasValue);
            Key("refit", T(s.Removed.HasValue ? "restore" : "remove"), s.Removed.HasValue ? Brass : Face,
                v.CanRefit && (s.Removed.HasValue || posts && post != null));
            _hint.color = ShowcaseBatch.Paint(crew.Alert ? Fault : crew.SlowOnly ? Brass : Muted);
            if (v.HatchLocked)
                _hint.text = BastionTexts.Ui("convoy.interlock");
            else if (crew.Alert)
                _hint.text = T(crew.Panicked ? "panic" : "repairs", crew.RepairKits);
            else if (crew.SlowOnly)
                _hint.text = T("retreat");
            else if (v.Notice != null)
                _hint.text = T(v.Notice);
            else if (v.View == MarchView.Living)
            {
                var report = s.Habitation.Assess(a.Personnel/2, a.Personnel-a.Personnel/2, a.AirCapacity);
                _hint.text = T("hab", a.Personnel, report.Beds, a.AirCapacity, report.SupportedCapacity);
            }
            else _hint.text = GamePreferences.Hints ? T(posts ? "postHint" : "hint") : "";
        }
    }
}
