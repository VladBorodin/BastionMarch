using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private readonly Image[] _aimMarks=new Image[2], _hitMarks=new Image[2];
        private readonly Image[] _preview=new Image[108], _flight=new Image[48];
        private Image _searchZone, _ours, _target, _friend, _intruder, _bearing, _vapor, _scoutWaypoint;
        private readonly Image[] _positions=new Image[4];
        private int _radioPage;
        private const int Lines=3;
        private static bool FromPost(OpEvent e)=>e.Team>0 && e.Code is
            "fired" or "hit" or "miss" or "impactShort" or "impactLong" or "impactBounce" or
            "impactUnknown" or "impactShield" or "patrolFire" or "patrolDown" or "op.resupply" or "op.resupplyBelt";

        private void BuildMonitor(RenderTexture screen)
        {
            _receiver=Block(_front,"Relay",1044,10,534,448,Ink).rectTransform;
            Field(_receiver,"feed",12,0,510,36,17,Brass,true);
            _lens=Block(_receiver,"Optical field",12,36,510,255,Deep).rectTransform;
            _bigLens=Block(_front,"Wide optical field",0,0,1600,464,Deep).rectTransform;
            for(int j=0;j<2;j++)
            {
                var r=j==0 ? _lens : _bigLens;
                var area=r.sizeDelta;
                var image=Slot(r,j==0 ? "Station view" : "Wide view",0,0,area.x,area.y).gameObject.AddComponent<RawImage>();
                image.texture=screen;
                image.raycastTarget=false;
                if(j==0) _live=image; else _full=image;
                for(int n=1;n<area.x/17;n++)
                    Block(r,"Division",n*17,area.y-(n%5==0 ? 13 : 6),1,n%5==0 ? 13 : 6,Mint);
                _aimMarks[j]=Block(r,"Aim",0,0,2,2,Fault);
                _hitMarks[j]=Block(r,"Last observed strike",0,0,3,3,Brass);
                foreach(var cross in new[]{_aimMarks[j],_hitMarks[j]})
                {
                    bool hit=cross==_hitMarks[j];
                    cross.rectTransform.pivot=new Vector2(.5f,.5f);
                    if(hit) cross.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                    int length=hit ? 5 : 12;
                    for(int k=0;k<4;k++)
                    {
                        var arm=Block(cross.transform,"Mark",1,1,2,length,hit ? Brass : Fault).rectTransform;
                        arm.pivot=new Vector2(.5f,0);
                        arm.localRotation=Quaternion.Euler(0,0,k*90);
                        arm.anchoredPosition+=(Vector2)(Quaternion.Euler(0,0,k*90)*new Vector3(0,5));
                    }
                }
            }
            Field(_lens,"searchInfo",27,25,456,198,20,Muted,false,TextAnchor.MiddleCenter);
            BuildSurvey();
            Add(_front,"expand",843,13,181,44,()=>{_expanded=!_expanded; ResetLens(); _game.Refresh();});
            Add(_bigLens,"restoreView",18,13,218,44,()=>{_expanded=false;_game.Refresh();});
            Block(_bigLens,"Attenuator",245,13,744,44,Ink);
            Field(_bigLens,"wideHint",258,13,720,44,18,Letter,true);
        }

        private void UpdateScope(bool pending)
        {
            var b=Run.Battle;
            var i=_game.Bulletin;
            bool observed=_game.Contact;
            if(!observed)
            {
                _expanded=false;
                _impactLocal=null;
            }
            if(observed && !pending && b.VisiblePose is OpPose east)
            {
                foreach(var f in b.Flights)
                    if(f.Friendly && f.Hit)
                    {
                        _impactLocal=east.Local(f.End,f.Path.Instant ? 0 : f.Until-f.Age);
                        _impactTick=b.Tick;
                    }
            }
            Show(_bigLens,_expanded);
            Show(_receiver,!_expanded);
            Show(_frontViews,!_expanded);
            _buttons["expand"].button.gameObject.SetActive(!_expanded);
            Key("expand",T("expand"),Face,observed);
            Key("restoreView",T("restore"));
            _full.uvRect=Crop;
            _full.enabled=observed;
            _live.enabled=observed;
            _fields["searchInfo"].enabled=!observed;
            _fields["wideHint"].enabled=GamePreferences.Hints;
            Write("wideHint",T("lensHint",_relayZoom));
            string source=T("source"+Source(i.Signal));
            string distance=observed && b.SeenX is double x ? T("distanceTo",Math.Abs(x-b.X)) :
                i.MinX.HasValue && !i.Visual ? T("sectorX",i.MinX.Value,i.MaxX.Value,i.Age) : T("searching");
            Write("feed",(observed ? T("scope") : source)+"   /   "+distance);
            UpdateSurvey(i);
            if(!observed) Write("searchInfo",i.MinX.HasValue && !i.Visual ? T("zoneHint") :
                Run.Player.Find(OpRole.Hangar)==null ? T("noScoutHint") :
                Run.Player.Tactical && i.Patrol==ScoutStatus.Lost ? T("motorLoss") :
                i.Patrol==ScoutStatus.Lost ? T(b.Searching ? "replacement" : "replaceScout") : T("lookout"));
            var world=pending || Run.Player.Posts.Count==0 ? null : b.AimPoint(_game.Plan,Gun ? _station : 0);
            OpPoint? impact=null;
            if(observed && _impactLocal is OpPoint loc && b.Tick-_impactTick<=5 && b.VisiblePose is OpPose shown)
                impact=shown.World(loc);
            for(int j=0;j<2;j++)
            {
                Sight(_aimMarks[j],world,j==1);
                Sight(_hitMarks[j],GamePreferences.DamageLabels ? impact : null,j==1);
            }

            void Sight(Image mark,OpPoint? pt,bool wide)
            {
                var bounds=wide ? Crop : new Rect(0,0,1,1);
                var size=(wide ? _bigLens : _lens).sizeDelta;
                bool visible=false;
                if(observed && b.SeenX.HasValue && pt.HasValue)
                {
                    float scale=1/_game.View.Radius;
                    var uv=new Vector2(.5f+(float)(pt.Value.X-b.SeenX.Value)*scale*.25f,
                        .5f+(float)(pt.Value.Y-8)*scale*.5f);
                    var pos=Vector2.Scale(Rect.PointToNormalized(bounds,uv),size);
                    visible=pos.x>15 && pos.x<size.x-15 && pos.y>15 && pos.y<size.y-15;
                    mark.rectTransform.anchoredPosition=new Vector2(pos.x,pos.y-size.y);
                }
                Show(mark.rectTransform,visible);
            }
        }

        private static OpSignal Source(OpSignal s)
        {
            foreach(var kind in Signals)
                if((kind&s)!=0) return kind;
            return OpSignal.None;
        }

        private static readonly OpSignal[] Signals={ OpSignal.Optical, OpSignal.Radar, OpSignal.Emission, OpSignal.Flyover, OpSignal.Energy,
            OpSignal.Artillery, OpSignal.Light, OpSignal.Motion };

        private void BuildRadio()
        {
            Add(_receiver,"channel",12,299,394,36,()=>
            {
                _channel=(_channel+1)%6;
                _radioPage=0;
                UpdateRadio();
            });
            Add(_receiver,"newer",412,299,52,36,()=>{ _radioPage--; UpdateRadio(); });
            Add(_receiver,"older",470,299,52,36,()=>{ _radioPage++; UpdateRadio(); });
            for(int j=0;j<Lines;j++) Field(_receiver,"wire"+j,13,341+33*j,508,32,16);
        }

        private static int RadioBand(OpEvent e)=>e.Code switch
        {
            "op.patrolWalk" or "op.patrolDepart" or "op.patrolWreck" or "op.patrolRepair" or "op.patrolHome"
                or "op.patrolStand" or "op.pulseStart" or "op.pulseFail" or "op.pulsePlan" or "op.pulseEcho"
                or "op.pulseEmpty" or "op.pulseIntercept" or "bearingShaken" or "bearingPanic" or "bearingLeaving"
                or "bearingSteady" or "fix" or "lost" or "heard" or "bridge" or "patrolSeen" or "scoutLost"
                or "patrolFaded" or "lightSignal" or "movementSignal" or "thermalSignal" or "needSpotter" => 2,
            "crewLight" or "crewSevere" or "crewKilled" or "crewBled" or "crewEvac" or "crewAid" or "crewSaved" => 5,
            "fired" or "hit" or "miss" or "patrolFire" or "patrolDown" or "blind" or "empty" or "op.range"
                or "impactShort" or "impactLong" or "impactBounce" or "impactUnknown" or "impactShield" or
                "pending" or "charge" or "feed" or "loading" or "op.mount" or "op.arc" or "op.blindArc" or "op.blocked"
                or "unmanned" or "hot" or "power" or "deploy" or "stationary" or "op.resupply" or "op.resupplyBelt" => 3,
            "resultDisabled" or "resultScuttled" or "resultRouted" or "screen" or "retreat" or "depart" or "silenced" or "service" or "crewLegend" => 1,
            _=>4
        };

        private static bool Urgent(OpEvent e)=>e.Code is "fuse" or "blast" or "crewKilled" or "crewSevere"
            or "op.patrolWreck" or "scoutLost" or "bearingLeaving" or "fire" or "crewAlarmOn" or "crewAlarmOff" or "needSpotter";

        private void UpdateRadio()
        {
            var h=Run.Player;
            var events=h.Events;
            var skip=_radioPage*Lines;
            int count=0;
            // Keep emergency calls above routine traffic for three phases on
            // the common channel. Paging still visits every event once.
            bool prioritize=h.Tactical && _channel==0;
            for(int pass=prioritize ? 0 : 1;pass<2 && count<=skip+Lines;pass++)
            for(int j=events.Count-1;j>=0;j--)
            {
                var e=events[j];
                if(e.Archived) continue;
                if(prioritize && (pass==0)!=(e.Tick>=h.Tick-2 && Urgent(e)))
                {
                    if(pass==0 && e.Tick<h.Tick-2) break;
                    continue;
                }
                if(_channel!=0 && RadioBand(e)!=_channel) continue;
                if(count>=skip+Lines) { count++; break; }
                int index=count++-skip;
                if(index<0) continue;
                var prefix=FromPost(e) ? T("postNo",e.Team) : T("call"+RadioBand(e));
                var line=Event(h,e);
                if(e.Code=="fix") line=T("confirmed",e.Value);
                if(e.Code=="heard") line=T("received");
                Write("wire"+index,$"{e.Tick:000}   {prefix}   /   {line}",
                    Urgent(e) ? Fault :
                    e.Code is "hit" or "fix" or "patrolDown" ? Mint : index==0 ? Letter : Muted);
            }
            if(count<=skip && skip>0) { _radioPage=0; UpdateRadio(); return; }
            for(int n=count-skip;n<Lines;n++)
                Write("wire"+n,_channel==0 ? T("guidance"+n) : "—",Muted);
            Key("channel",T("channel"+_channel)+"    /    "+(_radioPage+1)+"   ›");
            Key("newer","‹",Face,_radioPage>0);
            Key("older","›",Face,count>skip+Lines);
        }

        private static float ProjectX(double x)=>Mathf.Clamp01((float)x/OpField.Length)*Span;

        private void BuildStrip()
        {
            Block(_front,"Plot backing",0,464,1600,76,Ink);
            _scale=Block(_front,"Fire line",24,468,Span,68,Deep).rectTransform;
            for(int n=0;n<=50;n++)
            {
                float x=ProjectX(n*100);
                bool main=n%5==0;
                Block(_scale,"Ruler",x,main ? 42 : 57,1,main ? 26 : 11,Face);
                if(main)
                    Label(_scale,"Bearing",Mathf.Clamp(x-28,0,Span-56),39,56,29,15,Muted,false,
                        TextAnchor.MiddleCenter).text=(100*n).ToString();
            }
            foreach(var obstacle in OpField.Cover)
                Block(_scale,"Parapet",ProjectX(obstacle.X)-2,22,4,19,Muted);
            _searchZone=Block(_scale,"Search area",0,10,1,31,0x765622);
            _vapor=Block(_scale,"Smoke",0,7,1,33,0x747c7a);
            _ours=Block(_scale,"Own vehicle",0,27,15,12,Mint);
            _target=Block(_scale,"Enemy fix",0,27,15,12,Fault);
            _friend=Block(_scale,"Recon",0,41,10,9,Mint);
            _intruder=Block(_scale,"Intruder",0,41,10,9,Fault);
            for(int j=0;j<_positions.Length;j++)
            {
                _positions[j]=Block(_scale,"Field position "+j,0,13,9,10,Fault);
                _positions[j].enabled=false;
            }
            _bearing=Block(_scale,"Intent",0,0,2,43,Brass);
            _scoutWaypoint=Block(_scale,"Rally",0,24,2,30,Mint);
            for(int j=0;j<_flight.Length;j++) _flight[j]=Block(_scale,"Round",0,0,6,5,Letter);
            for(int j=0;j<_preview.Length;j++) _preview[j]=Block(_scale,"Dotted path",0,0,3,2,Brass);
        }

        private static void PlotFront(Image dot,OpPoint pt)
        {
            dot.rectTransform.anchoredPosition=new Vector2(ProjectX(pt.X),-34+Mathf.Clamp((float)pt.Y*.024f,0,31));
        }

        private void UpdateStrip()
        {
            var b=Run.Battle;
            var intel=_game.Bulletin;
            var cmd=_game.Plan;
            void Band(Image dot,double? x,float y,float width)
            {
                dot.enabled=x.HasValue;
                if(!x.HasValue) return;
                dot.rectTransform.anchoredPosition=new Vector2(ProjectX(x.Value)-width/2,-y);
                dot.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
            }
            Band(_target,_game.Contact ? (double?)intel.IdentifiedX : null,27,_game.Contact ? ProjectX(b.Observed.Width) : 1);
            Band(_friend,(double?)intel.PatrolX,41,10);
            Band(_intruder,(double?)intel.EnemyPatrolX,41,10);
            Band(_vapor,(double?)intel.SmokeX,7,ProjectX((double)OpField.SmokeRadius*2));
            Band(_searchZone,intel.Visual ? null : (double?)((intel.MinX+intel.MaxX)/2),10,
                ProjectX((double)(intel.MaxX-intel.MinX ?? 0)));
            Band(_scoutWaypoint,_station==Scout && cmd.ScoutX>0 && cmd.Scout==ScoutOrder.Send ? cmd.ScoutX : null,24,2);
            var shot=Gun && _game.Planning ? b.Preview(cmd,_station) : default;
            Band(_bearing,Gun && !_game.Playing ? b.AimPoint(cmd,_station)?.X : null,0,3);
            for(int j=0;j<_preview.Length;j++)
            {
                _preview[j].enabled=shot.Valid;
                if(shot.Valid) PlotFront(_preview[j],shot.At(shot.AimTime*j/_preview.Length));
            }
        }

        private void BuildOutline()
        {
            _outline=Slot(_base,"Inspection",0,0,1,1);
            var border=new[]{Block(_outline,"Top",0,0,0,2,Brass),Block(_outline,"Base",0,0,0,2,Brass),
                Block(_outline,"Left",0,0,2,0,Brass),Block(_outline,"Right",0,0,2,0,Brass)};
            for(int n=0;n<4;n++)
            {
                var t=border[n].rectTransform;
                t.anchorMin=n==0 ? Vector2.up : n==3 ? Vector2.right : Vector2.zero;
                t.anchorMax=n==1 ? Vector2.right : n==2 ? Vector2.up : Vector2.one;
                t.pivot=n==1 ? Vector2.zero : n==3 ? Vector2.one : Vector2.up;
            }
            Show(_outline,false);
        }

        private void InstrumentMotion(OperationTheatre field)
        {
            int id=_game.Inspected;
            bool focus=id>=0 && !_expanded && !_game.OnPatrol;
            if(focus)
            {
                var room=_game.Hull.Rooms[id];
                Vector2 Project(double x,double y)
                {
                    var screen=field.MapPoint(new OpPoint(x,y));
                    if(!OnHull(screen)) focus=false;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_base,screen,_game.ViewCamera,out var q);
                    return q+new Vector2(800,-450);
                }
                var a=Project(room.Min.X,room.Max.Y);
                var v=Project(room.Max.X,room.Max.Y)-a;
                var w=Project(room.Min.X,room.Min.Y)-a;
                _outline.anchoredPosition=a;
                _outline.sizeDelta=new Vector2(v.magnitude,w.magnitude);
                _outline.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
            }
            Show(_outline,focus);
            if(!_game.Combat) return;
            var b=Run.Battle;
            var t=_game.ShotProgress;
            void Move(Image mark,float? x)
            {
                mark.enabled=x.HasValue;
                if(x.HasValue) mark.rectTransform.anchoredPosition=new Vector2(ProjectX(x.Value)-5,-41);
            }
            Move(_friend,_game.PatrolPosition(false));
            Move(_intruder,_game.PatrolPosition(true));
            for(int j=0;j<_positions.Length;j++)
            {
                var x=_game.PostPosition(j);
                _positions[j].enabled=x.HasValue;
                if(x.HasValue) _positions[j].rectTransform.anchoredPosition=new Vector2(ProjectX(x.Value)-4.5f,-13);
            }
            float wShip=ProjectX(b.Own.Width);
            _ours.rectTransform.anchoredPosition=new Vector2(ProjectX(b.WestPose.X+b.WestPose.Velocity*_game.Progress)-wShip/2,-27);
            _ours.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,wShip);
            int k=0;
            foreach(var shot in b.Flights)
            {
                if(k>=_flight.Length || shot.Path.Instant || shot.Age+t>=shot.Until) continue;
                var dot=_flight[k++];
                dot.enabled=true;
                dot.color=ShowcaseBatch.Paint(shot.Friendly ? Letter : Fault);
                PlotFront(dot,shot.Path.At(shot.Age+t));
            }
            while(k<_flight.Length) _flight[k++].enabled=false;
        }
    }
}
