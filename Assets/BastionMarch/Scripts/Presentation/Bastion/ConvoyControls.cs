using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed class ConvoyControls : RangeInstruments
    {
        private readonly BastionMarchDemo _view;
        private readonly Text _title, _subtitle, _progress, _motion, _duty, _load, _range, _cost, _post, _hint;
        private readonly RectTransform _bar;
        private const int Top = 84, Bottom = 178;
        private int _unit = -1, _angle, _speed;

        internal ConvoyControls(BastionMarchDemo view, Transform parent) : base(parent, view.ViewCamera)
        {
            _view = view;
            var top = Band(true, Top);
            Block(top, "Serial", 24, 16, 5, 50, Brass);
            _title = Label(top, "Title", 43, 9, 164, 35, 24, Letter, true);
            _subtitle = Label(top, "Battery", 44, 44, 160, 24, 16, Muted);
            Add(top, "cOuter", 202, 19, 110, 45, () => view.SetView(MarchView.Exterior));
            Add(top, "cPosts", 317, 19, 110, 45, () => view.SetView(MarchView.Posts));
            Add(top, "cLiving", 432, 19, 102, 45, () => view.SetView(MarchView.Living));
            Add(top, "cGear", 548, 19, 132, 45, () => Detail(false));
            Add(top, "cRoof", 685, 19, 108, 45, () => Detail(true));
            _progress = Label(top, "Progress", 816, 11, 265, 31, 20, Letter, true);
            _motion = Label(top, "Running data", 816, 43, 270, 25, 16, Muted);
            _duty = Label(top, "Watch status", 1081, 16, 268, 51, 17, Mint, true, TextAnchor.MiddleCenter);
            Add(top, "cLanguage", 1362, 19, 54, 45, () =>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode == "ru" ? "en" : "ru"));
            Add(top, "cHide", 1421, 19, 155, 45, view.ToggleHud);
            _bar = Block(top, "Chainage", 0, 80, 1, 4, Brass).rectTransform;

            var bottom = Band(false, Bottom);
            for (int i = 0; i < 4; i++)
            {
                var chassis = (MarchChassis)i;
                var route = (ConvoyRoute)i;
                Add(bottom, "c"+chassis, 24+135*i, 14, 130, 43, () => view.SelectChassis(chassis));
                Add(bottom, "c"+route, 24+135*i, 65, 130, 43, () => view.SelectRoute(route));
            }
            _load = Label(bottom, "Load", 589, 10, 390, 33, 18, Letter, true);
            _range = Label(bottom, "Range", 589, 45, 390, 29, 17, Muted);
            _cost = Label(bottom, "Budget", 589, 78, 390, 29, 17, Muted);
            Add(bottom, "cPause", 994, 14, 140, 43, view.TogglePause);
            Add(bottom, "cReplay", 1139, 14, 130, 43, view.Replay);
            Add(bottom, "cWatch", 1283, 14, 156, 43, view.ChangeWatch);
            Add(bottom, "cAlarm", 1444, 14, 132, 43, view.ToggleAlarm);
            _post = Label(bottom, "Inspection", 994, 61, 582, 50, 17, Letter, true, TextAnchor.MiddleRight);
            Block(bottom, "Brace", 24, 119, 1552, 1, 0x43504c);
            _hint = Label(bottom, "Notes", 25, 126, 822, 42, 17, Muted);
            Add(bottom, "cLift", 852, 127, 182, 40, view.ToggleShaft);
            Add(bottom, "cPark", 1039, 127, 176, 40, () => view.ToggleParking());
            Add(bottom, "cHatch", 1220, 127, 183, 40, () => view.ToggleHatch());
            Add(bottom, "cRange", 1410, 127, 166, 40, view.ToggleMode);
        }

        internal bool Contains(Vector2 pos)
        {
            var c = _view.ViewCamera;
            float scale = c.pixelWidth / 1600f;
            return pos.y < Bottom*scale || pos.y > c.pixelHeight-Top*scale;
        }

        private static string T(string key, params object[] args) => BastionTexts.Ui("convoy."+key, args);
        private static string M(string key) => BastionTexts.Ui("march."+key);

        private void Detail(bool roof)
        {
            if (!roof && _view.Magnification > 1.01f) { _view.Fit(); return; }
            if (roof)
            {
                _view.SetView(MarchView.Exterior);
                _view.SetCamera(new Vector2(28, 8.3f), 2.26f);
            }
            else if (_view.View == MarchView.Exterior)
                _view.SetCamera(new Vector2(39.2f, -1.67f), 3.18f);
            else
                _view.SetCamera(new Vector2(_view.Selected.X*3+1.5f, _view.Selected.Deck*2+.86f), 4.12f);
        }

        internal void ZoomLabel() => Key("cGear", _view.Magnification > 1.01f ? M("fit") :
            _view.View == MarchView.Exterior ? T("gear") : M("close"));

        internal void Telemetry()
        {
            int unit = Mathf.RoundToInt(_view.Travel), angle = Mathf.RoundToInt(_view.Pitch*10),
                speed = Mathf.RoundToInt(_view.TransitSpeed*100);
            _bar.sizeDelta = new Vector2(_view.Travel * (1600f/FirstMarchRoad.End), 4);
            if (unit == _unit && angle == _angle && speed == _speed) return;
            _unit = unit;
            _angle = angle;
            _speed = speed;
            _progress.text = !_view.Playing ? T("arrived") : _view.Stopped ? T("parked") :
                T("progress", unit, FirstMarchRoad.End, T(_view.Survey.Route.ToString()));
            _motion.text = T("motion", (speed*.01f).ToString("0.0#"), (angle*.1f).ToString("+0.0;-0.0;0.0"));
        }

        internal void Refresh()
        {
            var v = _view;
            var battery = v.Scenario.Battery;
            var survey = v.Survey;
            _title.text = T("title");
            _subtitle.text = T("subtitle");
            _unit = -1;
            Telemetry();
            Key("cOuter", M("outer"), v.View == MarchView.Exterior ? Brass : Face);
            Key("cPosts", M("posts"), v.View == MarchView.Posts ? Brass : Face);
            Key("cLiving", M("living"), v.View == MarchView.Living ? Brass : Face);
            Key("cLift", BastionTexts.Ui(v.ShaftCutaway ? "op.liftDoors" : "op.liftShaft"),
                Face, v.View != MarchView.Exterior && battery.Shaft != null);
            ZoomLabel();
            Key("cRoof", T("deck"));
            Key("cHide", M("hide"));
            Key("cLanguage", BastionTexts.CurrentLanguageCode == "ru" ? "EN" : "RU");
            Key("cPause", M(v.Paused ? "resume" : "pause"), v.Paused ? Brass : Face);
            Key("cReplay", T("restart"), Face, !v.HatchLocked);
            Key("cPark", T(v.Parking ? "driveOn" : "park"), v.Parking ? Mint : Face, v.CanPark);
            Key("cHatch", T(v.HatchRequested ? "stow" : "deploy"), v.HatchRequested ? Brass : Face,
                v.HatchRequested || v.CanDeploy);
            Key("cWatch", T("watch"), Face, !v.Alarm);
            Key("cAlarm", T(v.Alarm ? "clear" : "alarm"), v.Alarm ? Fault : Face, !v.Overdrive);
            Key("cRange", T("trial"));
            for (int i = 0; i < 4; i++)
            {
                var chassis = (MarchChassis)i;
                var route = (ConvoyRoute)i;
                Key("c"+chassis, T(chassis.ToString()), chassis == v.Chassis ? Brass : Face);
                Key("c"+route, T(route.ToString()), survey.Route == route ? Mint : Face, !v.HatchLocked);
                if (route > ConvoyMobility.Limit(v.Chassis))
                    _buttons["c"+route].label.color = ShowcaseBatch.Paint(Fault);
            }
            _duty.color = ShowcaseBatch.Paint(v.Alarm ? Fault : Mint);
            _duty.text = T("status", v.WatchIndex+1, v.OnDuty, v.Resting);
            _load.text = T("drive", survey.DriveCount, v.Status.AvailableHorsePower.ToString("0"),
                battery.LoadedMassKg/1000m, survey.LoadLimitKg/1000m);
            _range.text = T("range", survey.FuelRate, survey.RoadRange);
            _cost.text = T("cost", survey.RouteFuel, battery.FuelUnits);
            var room = v.Scenario.Habitation.RoomAt(v.Selected);
            var title = v.View == MarchView.Living ?
                BastionTexts.Ui(room != null ? "showcase.room"+room.Kind : "showcase.fullDepth") :
                v.Post == null ? M("empty") : BastionTexts.ModuleName(v.Post.Definition.NameLocalizationKey);
            string turret = T(battery.RemoteTurret ? "remote" : "crew");
            _post.text = v.View == MarchView.Exterior ? T("outfit", turret) :
                BastionTexts.Ui("march.selected", v.Selected.Deck+1, title);
            _hint.color = ShowcaseBatch.Paint(v.Notice != null || v.Alarm ? Fault : Muted);
            _hint.text = v.HatchLocked ? T("interlock") : v.Notice != null ? T(v.Notice) :
                v.Overdrive ? T("priority", survey.Generation) : v.Alarm ? T("alert") :
                v.Stopped ? T(v.Parked ? "parkInfo" : "settling", v.LoweredBy.ToString("0.00")) :
                v.View != MarchView.Posts ? (GamePreferences.Hints ? T("info") : "") :
                v.Post == battery.Reserve ? T("bank") : v.Post == battery.FirePump ? T("pump") :
                v.Post == battery.TurretPost ? turret :
                T("load", T(v.Status.CanFire ? "standby" : "locked"), T(v.Status.CanSustainFire ? "standby" : "locked"));
        }
    }
}
