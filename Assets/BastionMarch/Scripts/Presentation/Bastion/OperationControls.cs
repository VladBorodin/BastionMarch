using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private const int Pilot=-1, Scout=-2, Safety=-3, TimePanel=-4;
        private int _station=Pilot, _channel;
        private float _relayZoom=2;
        private Vector2 _relayCenter=new(.5f,.5f);
        private RectTransform _bigLens, _lens, _scale, _receiver, _outline;
        private RawImage _live, _full;
        private bool _expanded;
        private int _impactTick=-1;
        private OpPoint? _impactLocal;
        internal bool ScoutSelected => _station==Scout && !_expanded;
        private bool Gun => _station>=0 && _station<_game.Hull.Posts.Count;

        internal void ResetStation()
        {
            _game.WatchHostile=false;
            _game.WatchPost=-1;
            _station=Pilot;
            _pageStart=0;
            _batteryGroup=OpBatteryGroup.All;
            _channel=_radioPage=0;
            _expanded=false;
            _impactLocal=null;
            _impactTick=-1;
            ResetLens();
            _menuPending=false;
        }

        private string Inspection(OperationHull h)
        {
            var id=_game.Inspected;
            if(id<0) return T("mouse");
            var room=h.Rooms[id];
            if(!_game.Domestic) return Condition(room)+Storage(h,room);
            var kind=_game.View.Habitat(id);
            return (kind==null ? T("unavailable") : BastionTexts.Ui("showcase.room"+kind))+
                "   /   "+T("under",Room(room))+"   /   "+T("watching",_game.View.Resting);
        }

        private static string Storage(OperationHull hull,OpRoom room)
        {
            if(hull.Design==null) return "";
            return room.Role switch
            {
                OpRole.Magazine=>"    "+T("yardDepot",hull.ShellsAt(room.Id),hull.BeltsAt(room.Id),hull.FuseAt(room.Id)),
                OpRole.Workshop=>"    "+T("yardParts",hull.KitsAt(room.Id)),
                OpRole.Suppression=>"    "+T("foamCount",hull.FoamAt(room.Id),OperationHull.FoamCapacity),
                OpRole.Engine when hull.Tactical=>"    "+T("tractionStatus",hull.AvailableHorsePower,hull.SpeedLimit),
                OpRole.Generator=>"    "+T("yardGrid",hull.AvailablePower,hull.Demand),
                OpRole.Shield when hull.Shields.FirstOrDefault(e=>e.RoomId==room.Id) is { } field=>
                    "    "+T(!field.Powered ? "fieldInactive" : field.Active ? "fieldLive" : "fieldCharging")+
                    "    "+field.Charge+" / "+field.Capacity,
                _=>""
            };
        }

        private void BuildViews(RectTransform root,string prefix)
        {
            for(int i=0;i<3;i++)
            {
                int n=i;
                Add(root,prefix+i,20+i*137,13,131,44,()=>_game.SelectLayer(n));
            }
            Add(root,prefix+"magnify",434,13,144,44,_game.Magnify);
            Add(root,prefix+"home",584,13,127,44,()=>{Home();_game.Refresh();});
            Add(root,prefix+"fx",717,13,118,44,_game.ToggleFx);
        }

        private void ViewKeys(string prefix)
        {
            for(int n=0;n<3;n++) Key(prefix+n,T("layer"+n),_game.Layer==n ? Mint : Face);
            Key(prefix+"magnify",T(_game.Zoom>1 ? "wide" : "close"));
            Key(prefix+"home",T("centre"));
            Key(prefix+"fx",T("effects"),_game.Effects ? Mint : Face);
        }

        private void ResetLens()
        {
            _relayZoom=2;
            _relayCenter=new Vector2(.5f,.5f);
        }

        internal void Home()
        {
            if(_expanded) ResetLens();
            else _game.View.Home(_game);
        }

        internal bool Back()
        {
            if(_expanded) _expanded=false;
            else if(_station!=Pilot) { _game.WatchHostile=false; _game.WatchPost=-1; _station=Pilot; }
            else if(_game.Inspected<0) return false;
            _game.Inspect(-1);
            return true;
        }

        private bool Local(RectTransform r,Vector2 screen,out Vector2 p) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(r,screen,_game.ViewCamera,out p) && r.rect.Contains(p);

        internal bool OnHull(Vector2 screen)
        {
            if(!Local(_base,screen,out var p)) return false;
            p+=new Vector2(800,-450);
            if(Run==null) return p.x<1070 && -p.y>92 && -p.y<585;
            if(!_game.Combat) return -p.y>153 && -p.y<752;
            return p.x<1040 && -p.y>155 && -p.y<(_game.Front ? 550 : 490);
        }

        private Rect Crop
        {
            get
            {
                float w=1/_relayZoom,h=w*2*_bigLens.rect.height/_bigLens.rect.width;
                return new Rect(Mathf.Clamp(_relayCenter.x-w/2,0,1-w),
                    Mathf.Clamp(_relayCenter.y-h/2,0,1-h),w,h);
            }
        }

        internal bool CameraAt(Vector2 screen,float wheel,Vector2 delta)
        {
            if(!_game.Front || !_game.Contact || _game.Hidden) return false;
            var lens=_expanded ? _bigLens : _lens;
            if(!Local(lens,screen,out var local)) return _expanded;
            if(SurveyOpen) return true;
            var uv=Rect.PointToNormalized(lens.rect,local);
            var before=_expanded ? Crop : new Rect(0,0,1,1);
            if(!_expanded && wheel<=0) return true;
            if(!_expanded) _relayZoom=1.6f;
            _expanded=true;
            _relayZoom=Mathf.Clamp(_relayZoom*Mathf.Pow(1.17f,wheel),1,6);
            var size=Crop.size;
            var drag=Vector2.Scale(delta,new Vector2(before.width/lens.rect.width,before.height/lens.rect.height));
            _relayCenter=before.center+Vector2.Scale(before.size-size,uv-new Vector2(.5f,.5f))-
                drag/_canvas.GetComponent<Canvas>().scaleFactor;
            _relayCenter=Crop.center;
            return true;
        }

        private void ObservePatrol(bool enemy)
        {
            if(!enemy && !_game.PatrolPosition(false).HasValue) Choose(Pilot);
            else Choose(Scout,enemy && _game.PatrolPosition(true).HasValue);
        }

        private void Choose(int station,bool enemy=false,int post=-1)
        {
            _game.WatchHostile=enemy;
            _game.WatchPost=post;
            _station=station>=_game.Hull.Posts.Count ? Pilot : station;
            if(_station==Pilot) _expanded=false;
            _game.Confirm=false;
            _game.Notice=null;
            _game.Refresh();
        }

        private void Assign(Func<OpPostOrder,OpPostOrder> change)
        {
            if(!Gun) return;
            Edit(()=>_game.Plan.SetPost(_station,change(_game.Plan.GetPost(_station))));
        }

        private void OrderTarget(int x,int y,bool tracking)
        {
            if(_game.Hull.Posts.Count==0) return;
            if(!Gun) _station=0;
            Assign(order=>
            {
                order.Mode=OpMode.Player;
                order.Track=tracking;
                if(tracking) order.Offset=Math.Clamp(x,-42,42);
                else order.X=Math.Clamp(x,0,OpField.Length);
                order.Height=Math.Clamp(y,0,22);
                return order;
            });
        }

        internal void SelectAt(Vector2 screen,OperationTheatre field)
        {
            if(_game.Combat)
            {
                if(_expanded && Local(_bigLens,screen,out var top) && -top.y<60 && top.x<990) return;
                if(Local(_scale,screen,out var mark))
                {
                    int x=Mathf.RoundToInt(mark.x/Span*OpField.Length);
                    float DistanceTo(Image dot)=>dot.enabled && -mark.y>30 ?
                        Mathf.Abs(dot.rectTransform.anchoredPosition.x+5-mark.x) : float.PositiveInfinity;
                    float ally=DistanceTo(_friend),enemy=DistanceTo(_intruder);
                    bool hostile=enemy<14 && enemy<=ally;
                    if(-mark.y>=10 && -mark.y<=25)
                        for(int j=0;j<_positions.Length;j++)
                            if(_positions[j].enabled && Mathf.Abs(_positions[j].rectTransform.anchoredPosition.x+4.5f-mark.x)<6 &&
                                _game.PostPosition(j) is float at)
                            {
                                if(Gun) OrderTarget(Mathf.RoundToInt(at),1,false);
                                else Choose(Scout,false,j);
                                return;
                            }
                    // Use the rendered hull, including its motion between phases.
                    // Keep the lower row available for a patrol under the hull.
                    var hull=_ours.rectTransform;
                    var hit=hull.rect;
                    hit.xMin-=4;
                    hit.xMax+=4;
                    hit.yMax+=4;
                    if(hit.Contains(mark-hull.anchoredPosition))
                        Choose(Pilot);
                    else if(hostile && _game.Hull.FieldOps && Gun)
                        Assign(order=>{ order.Mode=OpMode.Patrol; return order; });
                    else if(hostile && _station==Scout)
                        ObservePatrol(true);
                    else if(ally<14 && ally<=enemy)
                        Choose(Scout);
                    else if(hostile)
                        Choose(_game.Hull.Posts.FirstOrDefault(p=>p.Intercepts)?.Id ?? Scout);
                    else if(_station==Scout)
                        Edit(()=>{if(Run.Battle.CanDispatch(_game.Plan.Kit))
                            { _game.Plan.ScoutX=Math.Max(1,x); _game.Plan.Scout=ScoutOrder.Send; }});
                    else if(Gun) OrderTarget(x,_game.Plan.GetPost(_station).Height,false);
                    else Choose(0);
                    return;
                }
                var lens=_expanded ? _bigLens : _lens;
                if(SurveyOpen && Local(lens,screen,out var cell))
                {
                    InspectSurvey(cell);
                    return;
                }
                if(_game.Contact && Local(lens,screen,out var point))
                {
                    var q=Rect.PointToNormalized(lens.rect,point);
                    if(_expanded) q=Rect.NormalizedToPoint(Crop,q);
                    if(!Gun) Choose(0);
                    else OrderTarget(Mathf.RoundToInt((q.x-.5f)*4*field.Radius),
                        Mathf.RoundToInt(8+(q.y-.5f)*2*field.Radius),true);
                    return;
                }
                if(_expanded) return;
            }
            if(!OnHull(screen) || _game.OnPatrol) return;
            int id=field.Select(screen);
            if(_game.Combat)
            {
                float nearest=24;
                int post=-1;
                foreach(var mount in _game.Hull.Posts)
                {
                    float d=Vector2.Distance(screen,field.MapPoint(mount.Pivot));
                    bool inside=id>=0 && (mount.RoomId==id || _game.Hull.Rooms[id].Instance==mount.RoomId);
                    if(d<nearest || inside && _game.Cutaway && !_game.Domestic)
                    { nearest=d; post=mount.Id; }
                }
                _station=post>=0 ? post : id>=0 ? Safety : Pilot;
            }
            _game.Inspect(id);
        }

        private void SetMode()
        {
            Assign(q=>
            {
                int modes=_game.Hull.FieldOps || _game.Hull.Posts[_station].Intercepts ? 4 : 3;
                q.Mode=(OpMode)(((int)q.Mode+1)%modes);
                if(q.Mode==OpMode.Player) q.Track=true;
                return q;
            });
        }

        private void NextRound()
        {
            Assign(q=>
            {
                var options=_game.Hull.Posts[_station].Options;
                for(int i=0;i<options.Count;i++)
                    if(options[i]==q.Weapon) { q.Weapon=options[(i+1)%options.Count]; break; }
                return q;
            });
        }
    }
}
