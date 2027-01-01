using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private RectTransform _motorPool, _surveyBoard;
        private int _vehicleSlot;
        private OpSurvey _survey;
        private readonly List<Image> _echoes = new();
        private Rect _surveyGrid;
        private bool _preferOptics;
        private GridPosition? _selectedModule;

        private void BuildMotorPool(RectTransform map)
        {
            _motorPool=Block(map,"Field workshop",38,168,259,215,Ink).rectTransform;
            Field(_motorPool,"fleet",10,5,239,32,17,Mint,true,TextAnchor.MiddleCenter);
            Add(_motorPool,"motorSelected",10,43,239,44,()=>
            {
                _vehicleSlot=(_vehicleSlot+1)%Run.Player.PatrolFleet.Count;
                _game.Refresh();
            });
            Field(_motorPool,"motorHelp",10,92,239,57,17,Letter,false,TextAnchor.MiddleCenter);
            Add(_motorPool,"motorOrder",10,157,239,47,()=>
            {
                if(Run.ServicePatrol(_vehicleSlot+1)) _game.Refresh();
            });
        }

        private void UpdateMotorPool()
        {
            var h=Run.Player;
            bool available=h.Tactical && h.PatrolFleet.Count>0;
            Show(_motorPool,available);
            if(!available) return;
            _vehicleSlot%=h.PatrolFleet.Count;
            var vehicle=h.PatrolFleet[_vehicleSlot];
            Write("fleet",T("motorPool",h.PatrolReady,h.PatrolFleet.Count,h.PatrolSupplies));
            Key("motorSelected",T("motorUnit",vehicle.Id,T(vehicle.Lost ? "motorLost" :
                vehicle.Ready ? "motorReady" : "motorDamage",vehicle.Damage))+
                (h.PatrolFleet.Count>1 ? "  ›" : ""),Face,h.PatrolFleet.Count>1);
            bool can=Run.CanServicePatrol(vehicle.Id);
            Write("motorHelp",T(vehicle.Ready ? "motorKits" :
                vehicle.Lost && Run.Place!=OpPlace.Home ? "motorGarrison" :
                vehicle.ServiceCost>h.PatrolSupplies ? "motorLow" : can ? "motorDay" : "motorShop"));
            Key("motorOrder",vehicle.Ready ? T("motorParked") :
                T(vehicle.Lost ? "motorBuy" : "motorFix",vehicle.ServiceCost),can ? Brass : Face,can);
        }

        private void UpdatePulse()
        {
            var h=Run.Player;
            bool visible=h.Tactical;
            _buttons["pulse"].button.gameObject.SetActive(visible);
            _fields["scoutLine"].rectTransform.sizeDelta=new Vector2(visible ? 762 : 1038,38);
            if(!visible) return;
            string title=h.ScanLeft>0 ? T("scanLeft",h.ScanLeft) :
                h.ScanCooldown>0 ? T("scanWait",h.ScanCooldown) : !h.RadarOnline ? T("scanOffline") :
                !h.CanScan ? T("scanCharge",h.ScanDraw) :
                T(h.ScannerOnline ? "scanDeep" : "scanPulse",h.ScanPhases,h.ScanDraw);
            bool queued=_game.Plan.Scan;
            Key("pulse",queued ? T("scanCancel") : title,queued ? Brass : Face,
                _game.Planning && !Run.Battle.Stopped && (h.CanScan || queued));
        }

        private void ShowTacticalPatrol(RangeIntelView i)
        {
            var h=Run.Player;
            var cmd=_game.Plan;
            bool garage=PatrolAccess(h);
            string crossing=i.BridgeKnown ? T("crossed") : i.WaitingAtGap && i.Engineers ?
                T("work",i.BuildWork,i.BuildPhases) : T("gap");
            string status=!garage ? T("noGarageShort") : i.Patrol==ScoutStatus.Lost ? T("patrolLost") :
                !i.PatrolLinked ? T("noLink") : i.Evacuating ? T("motorSurvivors") :
                i.Patrol==ScoutStatus.Ready ? T("motorRoster",h.PatrolReady,h.PatrolFleet.Count,
                    h.AvailableSpecialists(OpRole.Scouts),h.AvailableSpecialists(OpRole.Engineers)) :
                T("motorTeam",h.PatrolTeam,T("patrol"+i.Patrol),i.PatrolX.GetValueOrDefault(),i.PatrolDamage,
                    i.PatrolSightRadius,crossing);
            bool pending=i!=Run.Battle.Intel;
            if(h.Landing.Pending)
                status=T("landing"+h.Landing.Stage,T("kit"+h.Landing.Kit));
            Write("scoutLine",pending ? T("motorWaiting") : status);
            string radar=!h.RadarOnline ? T("scanPassiveOff") : T("scanLimit",
                Run.Weather==RangeWeather.Rain ? OperationHull.RadarRange*4/5 : OperationHull.RadarRange,
                h.Charge)+(h.ScannerOnline ? "   ·   "+T("scanNear",OperationHull.SurveyRange) : "");
            string task=cmd.Scout==ScoutOrder.Send && cmd.ScoutX>0 ? T("waypoint",cmd.ScoutX) :
                Run.Battle.Searching && cmd.Scout==ScoutOrder.Keep ? T("autoSearch") : T("scout"+cmd.Scout);
            string help=!garage ? T("noScoutHint") :
                _game.Planning && i.Patrol==ScoutStatus.Ready && !Run.Battle.CanDispatch(cmd.Kit) ?
                    T(cmd.Kit is EngineerMission.Carrier or EngineerMission.Foot &&
                        h.AvailableSpecialists(OpRole.Engineers)==0 ? "motorNeedTeam" : "motorUnavailable") :
                i.BridgeKnown ? T("mapHint") : T("motorBridge");
            if(h.FieldOps && (i.EnemyPatrolX.HasValue || Run.Battle.VisiblePosts.Count>0)) help=T("coverHint");
            Write("scoutTask",radar+"     /     "+(i.EnemyPatrolX is decimal enemy ?
                T("enemyScout",enemy) : task)+"\n"+help);
        }

        private void BuildSurvey()
        {
            Add(_receiver,"echoPlan",393,3,129,30,()=>{ _preferOptics=!_preferOptics; _game.Refresh(); });
            _surveyBoard=Block(_lens,"Last transmitted scan",0,0,510,255,Deep).rectTransform;
            Field(_surveyBoard,"surveyDate",10,6,490,30,17,Mint,true,TextAnchor.MiddleCenter);
            Field(_surveyBoard,"surveyLegend",10,178,490,30,16,Muted,false,TextAnchor.MiddleCenter);
            Field(_surveyBoard,"surveyRoom",10,208,490,40,17,Letter,true,TextAnchor.MiddleCenter);
            Show(_surveyBoard,false);
        }

        private bool SurveyOpen=>_surveyBoard && _surveyBoard.gameObject.activeSelf && !_expanded;

        private void UpdateSurvey(RangeIntelView view)
        {
            var scan=view.Survey;
            bool available=scan!=null && _station==Scout;
            _buttons["echoPlan"].button.gameObject.SetActive(available);
            _fields["feed"].rectTransform.sizeDelta=new Vector2(available ? 372 : 510,36);
            if(scan==null) _preferOptics=false;
            bool open=available && !_preferOptics;
            Show(_surveyBoard,open);
            if(!available) return;
            Key("echoPlan",T(open ? "surveyOptics" : "surveyMap"),open ? Face : Mint);
            if(!open) return;
            if(_survey!=scan)
            {
                _survey=scan;
                _selectedModule=null;
                DrawSurvey();
            }
            Write("surveyDate",T("surveyDate",scan.Grade,scan.Turn,scan.Phase));
            Write("surveyLegend",T(scan.Grade<3 ? "surveyLegend" : "surveyHeat",scan.LifeSigns.Count));
            string detail=T("surveyHelp");
            if(_selectedModule is GridPosition at)
            {
                string role=scan.Plan.TryGetModuleAt(at,out var module) ? T("room"+module.DefinitionId) :
                    T(scan.Plan.GetCellKnowledge(at)==BattleIntelStructuralCellKnowledge.EmptyCompartment ?
                        "roomHull" : "surveyAbsent");
                detail=T("surveyCompartment",at.Deck+1,at.X+1,role);
            }
            Write("surveyRoom",detail);
        }

        private void InspectSurvey(Vector2 point)
        {
            if(!_surveyGrid.Contains(point)) return;
            var plan=_survey.Plan;
            var uv=Rect.PointToNormalized(_surveyGrid,point);
            int x=plan.Width-1-(int)(uv.x*plan.Width);
            int y=(int)(uv.y*plan.DeckCount);
            _selectedModule=new GridPosition(x,y);
            _game.Refresh();
        }

        // Local schematic only, bow left. No world hit test or live hull
        // access. Colour marks the family and one dot indicates a life sign.
        private void DrawSurvey()
        {
            int n=0;
            void Shape(float x,float y,float width,float height,int color)
            {
                if(n==_echoes.Count) _echoes.Add(Block(_surveyBoard,"Return",0,0,1,1,color));
                var image=_echoes[n++];
                image.gameObject.SetActive(true);
                image.color=ShowcaseBatch.Paint(color);
                image.rectTransform.sizeDelta=new Vector2(width,height);
                image.rectTransform.anchoredPosition=new Vector2(x,-y);
            }
            var plan=_survey.Plan;
            float w=Mathf.Min(474f/plan.Width,195f/plan.DeckCount);
            float h=w*2/3;
            float left=(510-w*plan.Width)/2,top=106-h*plan.DeckCount/2;
            _surveyGrid=new Rect(left,-top-h*plan.DeckCount,w*plan.Width,h*plan.DeckCount);
            float X(GridPosition p,int cells=1)=>left+(plan.Width-p.X-cells)*w;
            float Y(GridPosition p,int decks=1)=>top+(plan.DeckCount-p.Deck-decks)*h;
            for(int y=0;y<plan.DeckCount;y++)
            for(int x=0;x<plan.Width;x++)
            {
                var cell=new GridPosition(x,y);
                var state=plan.GetCellKnowledge(cell);
                if(state==BattleIntelStructuralCellKnowledge.EmptyCompartment) Shape(X(cell),Y(cell),w-1,h-1,Face);
                else if(state==BattleIntelStructuralCellKnowledge.Unknown) Shape(X(cell)+w/2,Y(cell)+h/2,2,2,Face);
            }
            foreach(var m in plan.Modules)
            {
                int color=m.DefinitionId switch
                {
                    nameof(OpRole.Gun) or nameof(OpRole.Turret) or nameof(OpRole.Magazine) => Brass,
                    nameof(OpRole.Engine) or nameof(OpRole.Generator) or nameof(OpRole.Shield) or
                        nameof(OpRole.Scanner) or nameof(OpRole.Radar) or nameof(OpRole.Battery) => Mint,
                    _ => 0x648489
                };
                Shape(X(m.Position,m.Size.Width),Y(m.Position,m.Size.Height),
                    w*m.Size.Width-1,h*m.Size.Height-1,color);
            }
            foreach(var at in _survey.LifeSigns)
            {
                float x=X(at)+w/2,y=Y(at)+h/2;
                Shape(x-4,y-4,8,8,Ink);
                Shape(x-2,y-2,4,4,Fault);
            }
            for(int k=n;k<_echoes.Count;k++) _echoes[k].gameObject.SetActive(false);
        }
    }
}
