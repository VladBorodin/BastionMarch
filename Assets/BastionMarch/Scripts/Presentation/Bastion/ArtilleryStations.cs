using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ArtilleryControls
    {
        private RectTransform _board;
        private Text _boardName,_service,_incidents,_wounds,_countdown,_response;
        private readonly Text[] _mountHead=new Text[2], _mountStatus=new Text[2], _mountStock=new Text[2];
        private bool StationsOpen => _board && _board.gameObject.activeSelf;

        internal void ToggleStations(BastionArtillery v)
        {
            bool open=!StationsOpen;
            ResetWindows();
            _board.gameObject.SetActive(open);
            Windows(v);
        }

        private void BuildStations(BastionArtillery v,RectTransform sheet)
        {
            _board=sheet;
            Add(_low,"bStations",767,336,147,36,()=>ToggleStations(v));
            Add(_low,"bPartner",920,336,209,36,()=>v.ToggleStation(!v.Order.Direct));
            _boardName=Label(sheet,"Battery",20,2,740,40,22,Brass,true);
            Add(sheet,"bClose",880,6,135,32,()=>ToggleStations(v));

            for (int i=0;i<2;i++)
            {
                bool bow=i==1;
                int x=20+505*i;
                Block(sheet,"Mount",x,52,492,143,0x1e2b2c);
                _mountHead[i]=Label(sheet,"Station "+i,x+9,55,470,29,18,Mint,true);
                _mountStatus[i]=Label(sheet,"Cycle "+i,x+9,86,470,30,18,Letter,true);
                _mountStock[i]=Label(sheet,"Supply "+i,x+9,116,470,27,17,Letter);
                Add(sheet,"bSelect"+i,x+8,151,240,35,()=>Window(v,false,bow));
                Add(sheet,"bFire"+i,x+254,151,116,35,()=>v.ToggleStation(bow));
                Add(sheet,"bShow"+i,x+376,151,107,35,()=>v.GoTo(
                    (bow ? v.Battle.Own.Equipment.Gun : v.Battle.Own.Equipment.TurretPost).Id));
            }

            _service=Label(sheet,"Service",20,200,401,36,20,Brass,true);
            _countdown=Label(sheet,"Magazine warning",425,200,583,36,20,Letter,true,TextAnchor.MiddleRight);
            _incidents=Label(sheet,"Damage summary",20,239,550,31,17,Letter);
            _wounds=Label(sheet,"Medical",570,239,440,31,17,Letter,true,TextAnchor.MiddleRight);
            for (int i=0;i<3;i++)
            {
                int n=i;
                Add(sheet,"bOrder"+i,20+258*i,277,251,39,()=>v.Emergency((RangeEmergency)n));
            }
            Add(sheet,"bStore",795,277,220,39,()=>v.GoTo(v.Battle.Own.Equipment.Store.Id));
            Add(sheet,"bDrill",20,330,300,38,()=>v.MagazineDrill());
            _response=Label(sheet,"Safety",337,323,678,54,17,Letter);
            _drillHelp=Label(sheet,"Drill orders",20,378,990,37,17,Brass);
        }

        private Text _drillHelp;

        private static string Cycle(RangeMountReport step) => T(step.Work.ToString(),step.Delay);

        private void Stations(BastionArtillery v)
        {
            var range=v.Battle;
            var own=range.Own;
            var state=v.Hazards;
            int smoke=state.Sites.Count(s=>s.Smoke>0);
            int holes=state.Breaches.Count(b=>b.Open);
            bool crisis=state.MagazineCountdown>0;
            Key("bStations",T("stations"),crisis ? Fault : StationsOpen ? Mint : Face);
            Key("bPartner",T(v.OtherEnabled ? "otherOn" : "otherOff",v.Order.Direct ? 9 : 12),
                v.OtherEnabled ? Brass : Face,v.Planning);

            _help.color=ShowcaseBatch.Paint(crisis ? Fault : Letter);
            _help.text=crisis ? T("magazineRisk",state.MagazineCountdown,state.MagazineProgress) :
                range.DrillQueued ? T("trainingAlert") :
                v.Paused ? D("paused") :
                v.OtherEnabled && !v.Playing && !v.CanIssue ? T("pairedGate") :
                v.VisibleFires+smoke+holes>0 ? T("actionAlarm",v.VisibleFires,smoke,holes,state.TotalWounded) :
                v.OtherEnabled && range.Last!=null ? T("twinStatus",Cycle(own.Roof),Cycle(own.Bow)) :
                GamePreferences.Hints ? T(v.Planning ? "orderTip" : "watchHelp") : "";

            if (!StationsOpen) return;
            _boardName.text=T("boardTitle");
            Key("bClose",T("closePanel"));
            for (int i=0;i<2;i++)
            {
                bool bow=i==1;
                var order=bow ? v.BowOrder : v.RoofOrder;
                var work=bow ? own.Bow : own.Roof;
                var post=bow ? own.Equipment.Gun : own.Equipment.TurretPost;
                _mountHead[i].text=T(bow ? "bowStation" : "roofStation")+"    /    "+
                    v.Health(post)+" / "+post.Definition.MaxDurability;
                _mountHead[i].color=ShowcaseBatch.Paint(v.Health(post)<=post.Definition.CriticalDurabilityThreshold ?
                    Fault : Mint);
                _mountStatus[i].text=T("stationOrder",T(order.Weapon.ToString()),Cycle(work),work.Shots);
                _mountStock[i].text=bow ? T("resources",own.Charge,own.Heat,own.Belt) :
                    T("stockData",own.Rounds,v.Magazines,order.Angle);
                Key("bSelect"+i,T("stationSelect",T(order.Weapon.ToString())),v.Order.Direct==bow ? Mint : Face,v.Planning);
                Key("bFire"+i,T(order.Fire ? "fire" : "hold"),order.Fire ? Brass : Face,v.Planning);
                Key("bShow"+i,T("stationOpen"));
            }
            _service.text=T("controlTitle");
            _countdown.text=crisis ? T("magazineRisk",state.MagazineCountdown,state.MagazineProgress) :
                v.Health(own.Equipment.Store)==0 ? T("stockOut") : T("magazineClear",v.Packages);
            _countdown.color=ShowcaseBatch.Paint(crisis || v.Health(own.Equipment.Store)==0 ? Fault : Mint);
            _incidents.text=T("caseState",v.VisibleFires,smoke,holes,state.Seals);
            var destination=state.MedicalTarget ?? state.MedicalAt;
            _wounds.text=T("triage",state.TotalWounded,state.Severe,
                destination.HasValue && own.Equipment.Hull.TryGetModule(destination.Value,out var m) ?
                    Name(m) : Name(own.Equipment.Hospital));
            for (int i=0;i<3;i++)
                Key("bOrder"+i,T(((RangeEmergency)i).ToString()),(int)own.Emergency==i ? Mint : Face,v.Planning);
            Key("bStore",T("toMagazine"));
            Key("bDrill",T(range.DrillQueued ? "drillWait" : "igniteMagazineDrill"),range.Practice ? Fault : Face,
                v.Planning && range.Practice && own.CanDrillMagazine);
            _response.text=T(own.Emergency==RangeEmergency.SealBreach ? "sealHelp" : "emergencyHelp");
            _drillHelp.text=T(range.Practice ? "drillHelp" : "offDrill");
        }
    }
}
