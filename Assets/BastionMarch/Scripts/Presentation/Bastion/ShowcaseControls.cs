using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Owner-only drill controls. Route hints always come from the current assessment.</summary>
    internal sealed partial class ShowcaseControls : RangeInstruments
    {
        private static readonly string[] Profiles={"square","compact","balanced","extended"};
        private readonly BastionShowcase _owner;
        private readonly Text _title, _subtitle, _status, _hint, _detail, _inventory, _keys;
        private readonly Image _led;

        internal ShowcaseControls(BastionShowcase owner,Transform runtime) : base(runtime, owner.ViewCamera)
        {
            _owner=owner;
            var top=Band(true,84);
            var bottom=Band(false,150);
            Block(top,"Datum",28,16,5,50,Brass);
            _title=Label(top,"Hull number",49,10,210,36,26,Letter,true);
            _subtitle=Label(top,"Range",50,46,210,24,15,Muted);
            Add(top,"exterior",265,19,116,46,()=>owner.SetView(false));
            Add(top,"interior",384,19,116,46,()=>owner.SetView(true));
            Add(top,"living",503,19,116,46,owner.ShowLiving);
            Add(top,"slope",636,19,208,46,()=>owner.SetProfile(
                (ArmorSlopeProfile)(((int)owner.Profile+1)%Profiles.Length)));
            Add(top,"detail",854,19,156,46,()=>
            {
                if(owner.Magnification>1.01f) owner.Fit();
                else if(owner.Living) owner.InspectLiving();
                else owner.InspectGun();
            });
            _led=Block(top,"Ready lamp",1046,35,13,13,Mint);
            _status=Label(top,"Clearance",1071,18,229,47,17,Mint,true);
            Add(top,"language",1304,20,69,44,()=>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en":"ru"));
            Add(top,"hide",1383,8,187,31,owner.ToggleControls);
            Add(top,"lift",1383,43,187,32,owner.ToggleShaft);

            _detail=Label(bottom,"Inspection",28,6,666,31,20,Brass,true);
            _inventory=Label(bottom,"Readouts",680,7,890,30,17,Letter,true,TextAnchor.MiddleRight);
            _hint=Label(bottom,"Guidance",29,39,1542,29,18,Letter);
            Add(bottom,"crew",28,76,182,45,()=>Switch(ShowcaseRoute.Crew));
            Add(bottom,"feed",216,76,182,45,()=>Switch(ShowcaseRoute.Feed));
            Add(bottom,"ladder",420,76,190,45,owner.ToggleLadder);
            Add(bottom,"door",616,76,190,45,owner.ToggleDoor);
            Add(bottom,"charge",812,76,211,45,()=>owner.DeliverPackage());
            Add(bottom,"power",1047,76,206,45,owner.ToggleGenerator);
            Add(bottom,"preview",1259,76,129,45,owner.TogglePreview);
            Add(bottom,"reset",1394,76,177,45,owner.ResetDrill);
            _keys=Label(bottom,"Keys",29,123,1542,25,14,Muted,false,TextAnchor.MiddleLeft);
            BuildLivingControls(bottom);
        }

        internal bool Contains(Vector2 point)
        {
            var c=_owner.ViewCamera;
            float px=c.pixelWidth/1600f;
            return point.y < 150*px || point.y > c.pixelHeight-84*px ||
                (_owner.JournalOpen && RectTransformUtility.RectangleContainsScreenPoint(_journal,point,c));
        }

        private void Switch(ShowcaseRoute route) =>
            _owner.ShowRoute(_owner.Cutaway && _owner.Highlight==route ? ShowcaseRoute.None : route);

        private static string T(string key) => BastionTexts.Ui("showcase."+key);
        internal void Refresh()
        {
            var s=_owner.Scenario;
            bool cut=_owner.Cutaway;
            _title.text=T("title");
            _subtitle.text=T("subtitle");
            _status.text=T(s.Report.CanDeploy?"ready":"caution");
            _led.color=_status.color=ShowcaseBatch.Paint(s.Report.CanDeploy?Mint:Fault);
            Key("exterior",T("exterior"),!cut && !_owner.Living?Brass:Face);
            Key("interior",T("interior"),cut?Brass:Face);
            Key("living",T("living"),_owner.Living?Brass:s.Alarm?Fault:Face);
            Key("slope",T(Profiles[(int)_owner.Profile]));
            Key("detail",T(_owner.Magnification>1.01f?"fit":_owner.Living?"inspect":"focus"));
            Key("language",BastionTexts.CurrentLanguageCode=="ru"?"EN":"RU");
            Key("hide",T("sky"));
            Key("lift",BastionTexts.Ui(_owner.ShaftCutaway ? "op.liftDoors" : "op.liftShaft"),
                Face,cut || _owner.Living);
            Key("power",T(s.GeneratorOnline?"powerOff":"powerOn"),!s.GeneratorOnline?Fault:Face);
            Key("reset",T("reset"));
            RefreshJournal();
            foreach(var key in DrillKeys) _buttons[key].button.gameObject.SetActive(!_owner.Living);
            foreach(var key in LivingKeys) _buttons[key].button.gameObject.SetActive(_owner.Living);
            if(_owner.Living)
            {
                RefreshLiving();
                return;
            }
            Key("crew",T("route"),cut && _owner.Highlight==ShowcaseRoute.Crew?Brass:Face);
            Key("feed",T("supply"),cut && _owner.Highlight==ShowcaseRoute.Feed?Mint:Face);
            Key("ladder",T(s.LadderBlocked?"unblock":"block"),s.LadderBlocked?Fault:Face);
            Key("door",T(s.StoreDoorOpen?"close":"open"),s.StoreDoorOpen?Mint:Face);
            Key("charge",T(s.FeedCompleted?"loaded":"load"),s.FeedCompleted?Mint:Face,s.FeedAvailable);
            string action = _owner.PreviewRunning ? "pause" : _owner.PreviewComplete ? "replay" :
                _owner.PreviewPhase>0 ? "resume" : "preview";
            Key("preview",T(action),_owner.PreviewRunning?Brass:Face,s.HasCrewRoute);

            string route=s.HasCrewRoute ? s.TravelPhases+" "+T("phases") : T("blocked");
            _inventory.text=$"{T("power")}  {s.Report.Propulsion.AvailableHorsePower:0} {T("hp")}      "+
                $"{T("crew")}  {s.Hull.CalculateCrewRosterSummary().TotalPersonnel}      "+
                $"{T("store")}  {s.StoredPackages}      {T("magazine")}  {s.LoadedRounds}      {T("passage")}  {route}";
            _keys.text=GamePreferences.Hints ? T("hintKey")+"     /     "+T("journalKey") : "";
            _detail.text=T("title")+"    /    "+T(cut?"interior":"exterior");
            string hint=cut?"insideHint":"defaultHint";
            string inspection=string.Empty;
            if(cut && _owner.Selected.HasValue)
            {
                var cell=_owner.Selected.Value;
                string room=T("reserve");
                if(s.Hull.TryGetModuleAt(cell,out var m))
                {
                    room=m==s.Shaft?T("shaft"):BastionTexts.ModuleName(m.Definition.NameLocalizationKey);
                    inspection=BastionTexts.Ui("showcase.stats",BastionTexts.EnumLabel(m.EffectivePowerMode),
                        m.CurrentDurability,m.Definition.MaxDurability,m.OccupyingBrigadeIds.Count,m.CurrentContinuousPowerDemand);
                    hint=null;
                    if(m==s.Quarters && s.Report.Issues.Any(i=>i.Code==BastionDesignIssueCode.UnsafeQuarters && i.ModuleId==m.Id))
                        hint="insulate";
                    if(m.EffectivePowerMode==BastionMarch.Simulation.Power.ModulePowerMode.Standby && m.Definition.Type==s.Shops.Definition.Type)
                        hint="standby";
                }
                else hint="vacant";
                _detail.text=room+"     /     "+BastionTexts.Ui("showcase.roomInfo",cell.Deck+1,cell.X+1);
            }
            if (cut && _owner.Highlight==ShowcaseRoute.Crew)
            {
                bool throughStore=s.CrewRoute.Any(p=>p.Deck==s.Store.Position.Deck && p.X==s.Gun.Position.X-1);
                hint=!s.HasCrewRoute?"blockedHint":throughStore?"detourHint":"crewHint";
            }
            if (!s.GeneratorOnline && (inspection.Length==0 || _owner.Highlight!=ShowcaseRoute.None)) hint="powerHint";
            if (cut && _owner.Highlight==ShowcaseRoute.Feed) hint=s.FeedCompleted?"ldHint":"feedHint";
            if(cut && _owner.PreviewPhase > 0)
                _hint.text=BastionTexts.Ui("showcase.phase",_owner.PreviewPhase,s.TravelPhases);
            else if (hint==null) _hint.text=inspection;
            else if (hint=="insulate" || hint=="standby") _hint.text=inspection+"     ·     "+T(hint);
            else _hint.text=GamePreferences.Hints || (hint!="insideHint" && hint!="defaultHint") ? T(hint) : "";
        }
    }
}
