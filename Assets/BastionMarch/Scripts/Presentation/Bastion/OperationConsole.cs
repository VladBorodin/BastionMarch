using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private RectTransform _strip,_sight;
        private Image _reticleX,_reticleY,_fix,_noise,_patrol,_enemyPatrol,_position,_cursor;
        private readonly Image[] _arc=new Image[72];
        private readonly Image[] _shots=new Image[16];
        private RawImage _optics,_large;
        private bool _enlarge;
        private OpPoint? _lastImpact;
        private OperationEngagement _lastContact;
        private RectTransform _selection;
        private static readonly int[] Angles={0,38,50,65};
        private const float Span=1552;
        private static float Scale(double x)=>Mathf.Clamp((float)x/3600,0,1)*Span;

        private void BuildCombat(RenderTexture screen)
        {
            _large=Slot(_fight,"Magnified relay",0,0,1040,496).gameObject.AddComponent<RawImage>();
            _large.texture=screen;
            _large.raycastTarget=false;
            _large.enabled=false;
            _selection=Slot(_fight,"Selected compartment",0,0,1,1);
            var border=new[]{Block(_selection,"Top",0,0,0,2,Brass),Block(_selection,"Base",0,0,0,2,Brass),
                Block(_selection,"Left",0,0,2,0,Brass),Block(_selection,"Right",0,0,2,0,Brass)};
            for(int j=0;j<4;j++)
            {
                var rt=border[j].rectTransform;
                rt.anchorMin=j==0 ? Vector2.up : j==3 ? Vector2.right : Vector2.zero;
                rt.anchorMax=j==1 ? Vector2.right : j==2 ? Vector2.up : Vector2.one;
                rt.pivot=j==1 ? Vector2.zero : j==3 ? Vector2.one : Vector2.up;
            }
            var p=Block(_fight,"Relay",1044,12,540,470,Ink).rectTransform;
            Field(p,"scope",14,2,514,36,19,Brass,true);
            _sight=Block(p,"Lens",14,41,512,256,Deep).rectTransform;
            _optics=Slot(_sight,"Video",0,0,512,256).gameObject.AddComponent<RawImage>();
            _optics.texture=screen;
            _optics.raycastTarget=false;
            for(int i=1;i<32;i++)
            {
                int size=i%4==0 ? 13 : 6;
                Block(_sight,"Scale",16*i,256-size,1,size,Mint);
                Block(_sight,"Scale",16*i,0,1,size,Mint);
            }
            Field(_sight,"blind",28,34,456,175,21,Muted,false,TextAnchor.MiddleCenter);
            _reticleX=Block(_sight,"Bearing",256,0,2,256,Fault);
            _reticleY=Block(_sight,"Elevation",0,128,512,2,Fault);
            Field(p,"signal",14,296,512,44,18,Mint,true);
            Block(p,"Rule",14,341,512,1,Face);
            for(int i=0;i<3;i++) Field(p,"event"+i,14,346+i*38,512,36,17,Letter);
            Add(_fight,"section",20,14,193,44,_game.Section);
            Add(_fight,"lens",221,14,144,44,_game.Magnify);
            Add(_fight,"effects",373,14,136,44,_game.ToggleFx);
            Add(_fight,"optics",517,14,187,44,()=>
            {
                _enlarge=!_enlarge;
                _game.Refresh();
            });
            var info=Block(_fight,"Diagnostic",20,402,1004,80,Ink).rectTransform;
            Field(info,"room",15,0,650,40,19,Letter,true);
            Field(info,"damage",15,38,722,38,18,Muted);
            Add(info,"priority",742,14,246,52,()=>Edit(()=>_game.Plan.Priority=-1));
            var bar=Block(_fight,"Orders",0,496,1600,312,Ink).rectTransform;
            Block(bar,"Rule",0,0,1600,2,Brass);
            _strip=Block(bar,"Range",24,10,Span,65,Deep).rectTransform;
            for(int i=0;i<=36;i++)
            {
                bool major=i%6==0;
                Block(_strip,"Tick",i*Span/36,major ? 38 : 57,1,major ? 27 : 8,Face);
                if(major)
                {
                    var tick=Label(_strip,"Distance",Mathf.Clamp(i*Span/36-24,0,Span-48),36,48,25,
                        14,Muted,false,TextAnchor.MiddleCenter);
                    tick.text=(i*100).ToString();
                }
            }
            _noise=Block(_strip,"Heard",0,12,12,28,0x684d34);
            _position=Block(_strip,"Friendly",0,29,25,11,Mint);
            _fix=Block(_strip,"Contact",0,29,25,11,Fault);
            _cursor=Block(_strip,"Target",0,0,3,65,Brass);
            _patrol=Block(_strip,"Scout",0,43,9,9,Mint);
            _enemyPatrol=Block(_strip,"Enemy scout",0,43,9,9,Fault);
            for(int i=0;i<_arc.Length;i++) _arc[i]=Block(_strip,"Solution",0,0,3,2,0xbc8b4d);
            for(int i=0;i<_shots.Length;i++) _shots[i]=Block(_strip,"Flight",0,0,8,6,Letter);

            void Button(string key,int x,int row,int w,Action action)=>Add(bar,key,x,84+row*45,w,39,action);
            void Control(string key,int x,int row,int w,Action action)=>Button(key,x,row,w,()=>Edit(action));
            Control("roof",20,0,135,()=>_game.Plan.Roof=!_game.Plan.Roof);
            Control("shell",161,0,243,()=>_game.Plan.Shell=(RangeWeapon)(((int)_game.Plan.Shell+1)%4));
            Control("bow",20,1,135,()=>_game.Plan.Bow=!_game.Plan.Bow);
            Control("direct",161,1,243,()=>_game.Plan.Direct=(RangeWeapon)(4+((int)_game.Plan.Direct+1)%4));
            Field(bar,"roofState",20,174,384,39,17);
            Field(bar,"bowState",20,219,384,39,17);
            Field(bar,"stores",20,264,384,39,17,Brass,true);
            Control("angle",420,0,143,()=>_game.Plan.Angle=Angles[(Array.IndexOf(Angles,_game.Plan.Angle)+1)%4]);
            Control("track",570,0,141,()=>_game.Plan.Track=!_game.Plan.Track);
            Control("lead",718,0,118,()=>_game.Plan.Lead=!_game.Plan.Lead);
            Control("left",420,1,45,()=>Nudge(-1));
            Field(bar,"marker",470,129,161,39,18,Letter,true,TextAnchor.MiddleCenter);
            Control("right",636,1,45,()=>Nudge(1));
            Control("lower",690,1,42,()=>_game.Plan.Height=Math.Max(0,_game.Plan.Height-1));
            Field(bar,"height",732,129,62,39,18,Letter,true,TextAnchor.MiddleCenter);
            Control("raise",794,1,42,()=>_game.Plan.Height=Math.Min(22,_game.Plan.Height+1));
            Field(bar,"solution",420,174,416,39,18,Mint);
            Control("mission",420,3,247,()=>_game.Plan.Kit=(EngineerMission)(((int)_game.Plan.Kit+1)%4));
            Control("scout",674,3,162,NextScout);
            Field(bar,"scouting",420,264,416,39,17,Muted);

            for(int i=0;i<3;i++)
            {
                int course=i-1;
                Control("course"+i,852+130*i,0,124,()=>_game.Plan.Course=course);
            }
            Control("order",852,1,384,()=>_game.Plan.Emergency=(OpOrder)(((int)_game.Plan.Emergency+1)%5));
            Field(bar,"personnel",852,174,385,39,18,Letter);
            Control("less",852,3,53,()=>_game.Plan.Phases=Math.Max(1,_game.Plan.Phases-1));
            Field(bar,"span",907,219,272,39,19,Letter,true,TextAnchor.MiddleCenter);
            Control("more",1183,3,53,()=>_game.Plan.Phases=Math.Min(12,_game.Plan.Phases+1));
            Button("retreat",852,4,186,()=>_game.Execute(true));
            Button("giveUp",1046,4,190,_game.Abandon);
            Add(bar,"go",1252,84,328,84,()=>_game.Execute());
            Button("serial",1252,2,206,_game.Repeat);
            Button("fast",1465,2,115,_game.Faster);
            Button("pause",1252,3,328,_game.Pause);
            Button("stop",1252,4,328,_game.Interrupt);
        }

        private void Edit(Action action)
        {
            if(!_game.Planning) return;
            _game.Notice=null;
            _game.Confirm=false;
            action();
            _game.Refresh();
        }

        private void NextScout()
        {
            var i=Run.Battle.Intel;
            _game.Plan.Scout=_game.Plan.Scout switch
            {
                ScoutOrder.Keep when i.CanSend=>ScoutOrder.Send,
                ScoutOrder.Send when i.CanRecall=>ScoutOrder.Recall,
                _=>ScoutOrder.Keep
            };
        }

        private void Nudge(int offset)
        {
            if(_game.Plan.Track && _game.Contact)
                _game.Plan.Offset=Math.Clamp(_game.Plan.Offset+offset,-42,42);
            else _game.Plan.X=Math.Clamp(_game.Plan.X+offset*5,0,3600);
        }

        internal void Pick(Vector2 screen,OperationTheatre field)
        {
            bool Hit(RectTransform rt,out Vector2 p)=>
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rt,screen,_game.ViewCamera,out p) && rt.rect.Contains(p);
            if(Hit(_strip,out var point))
            {
                Edit(()=>
                {
                    _game.Plan.X=Math.Clamp(Mathf.RoundToInt(point.x/Span*3600),0,3600);
                    _game.Plan.Track=false;
                });
            }
            else if(_game.Contact && Hit(_sight,out var q))
            {
                Edit(()=>
                {
                    _game.Plan.Offset=Math.Clamp(Mathf.RoundToInt((q.x-256)*field.Radius/128),-42,42);
                    _game.Plan.Height=Math.Clamp(Mathf.RoundToInt(8+(q.y+128)*field.Radius/128),0,22);
                    _game.Plan.Track=true;
                });
            }
            else if(Hit(_fight,out var panel) && panel.x<1040 && panel.y< -62 && panel.y> -399)
            {
                if(_enlarge && _game.Contact)
                {
                    _lastImpact=null;
                    var r=_large.uvRect;
                    float u=r.x+panel.x/1040*r.width;
                    float v=r.y+(1+panel.y/496)*r.height;
                    Edit(()=>
                    {
                        _game.Plan.Offset=Math.Clamp(Mathf.RoundToInt((u-.5f)*4*field.Radius),-42,42);
                        _game.Plan.Height=Math.Clamp(Mathf.RoundToInt(8+(v-.5f)*2*field.Radius),0,22);
                        _game.Plan.Track=true;
                    });
                    return;
                }
                int id=field.Select(screen);
                if(id>=0) Edit(()=>_game.Plan.Priority=id);
            }
        }

        private static string Mount(OpMount post,OperationHull h)
        {
            string label=T(post.Status);
            int ammo=post.Artillery ? post.Loaded : h.Charge;
            return T(post.Artillery ? "gunLine" : "bowLine",label,post.Angle,post.Heat,ammo);
        }

        private double TargetX()
        {
            var cmd=_game.Plan;
            return _game.Contact && cmd.Track && Run.Battle.SeenX is double x ? x+cmd.Offset : cmd.X;
        }

        private void UpdateCombat(bool pending)
        {
            var h=Run.Player;
            var b=Run.Battle;
            var cmd=_game.Plan;
            bool plan=_game.Planning;
            var i=b.Intel;
            bool contact=_game.Contact;
            if(!contact || _lastContact!=b)
            {
                _enlarge=false;
                _lastImpact=null;
                _lastContact=b;
            }
            // Only a disclosed impact may move the close-up. The aim cursor
            // stays on the commanded point in the full optical view.
            if(contact && !pending && b.VisiblePose is OpPose target)
            {
                foreach(var f in b.Flights)
                    if(f.Friendly && f.Hit)
                        _lastImpact=target.Local(f.End,f.Path.Instant ? 0 : f.Until-f.Age);
            }
            _large.enabled=_enlarge;
            Key("optics",T(_enlarge ? "restore" : "magnify"),_enlarge ? Brass : Face,contact);
            Key("section",T(_game.Cutaway ? "outside" : "inside"),Face,!_enlarge);
            Key("lens",T(_game.Zoom>1 ? "wide" : "close"),Face,!_enlarge);
            Key("effects",T("effects"),_game.Effects ? Mint : Face);
            Write("scope",T("scope")+"    /    "+T(b.Weather.ToString()));
            _optics.enabled=contact;
            _fields["blind"].enabled=!contact;
            if(!contact) Write("blind",T(i.Heard ? "zone" : "search"));
            _reticleX.enabled=_reticleY.enabled=contact;
            if(contact && b.SeenX.HasValue)
            {
                float k=512/((float)b.Observed.Width+15);
                float x=(float)(TargetX()-b.SeenX.Value)*k+256;
                _reticleX.enabled=x>=0 && x<=512;
                const float crop=.5f, height=crop*496*2/1040;
                float u=x/512, v=.5f+(cmd.Height-6)*k/256;
                if(_lastImpact is OpPoint mark && b.VisiblePose is OpPose enemy)
                {
                    var pt=enemy.World(mark);
                    u=.5f+(float)(pt.X-enemy.X)*k/512;
                    v=.5f+((float)pt.Y-6)*k/256;
                }
                _large.uvRect=new Rect(Mathf.Clamp(u-crop*.5f,0,1-crop),
                    Mathf.Clamp(v-height*.5f,0,1-height),crop,height);
                _reticleX.rectTransform.anchoredPosition=new Vector2(x-1,0);
                _reticleY.rectTransform.anchoredPosition=new Vector2(0,-128+(cmd.Height-8)*k);
            }
            Write("signal",contact ? T("optical",b.SeenX.Value) : !i.Visual && i.MinX.HasValue ?
                T("area",i.MinX.Value,i.MaxX.Value) : T("unseen"));
            if(!pending)
            {
                for(int line=0;line<3;line++)
                {
                    int n=h.Events.Count-1-line;
                    var e=n<0 ? default : h.Events[n];
                    Write("event"+line,n<0 ? T("tip"+line) : $"{e.Tick:000}   {Event(h,e)}",
                        e.Code is "crewKilled" or "crewSevere" or "blast" or "fuse" ? Fault : line==0 ? Brass : Muted);
                }
                Write("room",_enlarge ? T("focus") : cmd.Priority<0 ? T("chooseRoom") : Condition(h.Rooms[cmd.Priority]));
                Write("damage",T("damage",h.Openings,h.Rooms.Count(r=>r.Fire>0),h.Walls.Count(w=>w.MaxHp>0 && w.Hp==0),h.Kits,h.Seals));
                Write("personnel",h.Fuse>0 ? T("imminent",h.Fuse) : T("casualties",h.Crew.Severe,h.Crew.Dead,h.Crew.Rescued),
                    h.Fuse>0 || h.Crew.Severe>0 ? Fault : Muted);
            }
            Key("priority",T("unpin"),Face,plan && cmd.Priority>=0);
            Key("roof",T("roof"),cmd.Roof ? Mint : Face,plan);
            Key("bow",T("bow"),cmd.Bow ? Mint : Face,plan);
            Key("shell",Weapon(cmd.Shell)+"   ›",Face,plan);
            Key("direct",Weapon(cmd.Direct)+"   ›",Face,plan);
            Write("roofState",Mount(h.Roof,h));
            Write("bowState",Mount(h.Bow,h));
            Write("stores",T("stores",h.Shells,h.Bow.Loaded+h.Belts,h.Charge));
            Key("angle",cmd.Angle==0 ? T("angle") : cmd.Angle+"°    ›",Face,plan);
            Key("track",T("track"),cmd.Track ? Mint : Face,plan);
            Key("lead",T("lead"),cmd.Lead ? Mint : Face,plan);
            foreach(string k in new[]{"left","less","lower"}) Key(k,"−",Face,plan);
            foreach(string k in new[]{"right","more","raise"}) Key(k,"+",Face,plan);
            Write("marker",T("marker",TargetX()));
            Write("height",T("height",cmd.Height));
            var path=plan ? b.Preview(cmd,false) : default;
            Write("solution",plan ? path.Valid ? T("solution",path.Elevation,path.AimTime) : T(path.Error) :
                T(b.Stopped ? "secure" : b.Interrupting ? "stopping" : "running"));
            Key("mission",T("kit"+cmd.Kit)+"   ›",Face,plan && i.Patrol==ScoutStatus.Ready);
            Key("scout",T("scout"+cmd.Scout),cmd.Scout==ScoutOrder.Keep ? Face : Brass,plan);
            Write("scouting",T("scouting",T("patrol"+i.Patrol),i.PatrolX.HasValue ? T("height",i.PatrolX.Value) : "—",
                i.BridgeKnown ? T("crossed") : i.WaitingAtGap ? T("work",i.BuildWork,i.BuildPhases) : T("gap")));
            for(int k=0;k<3;k++) Key("course"+k,T("course"+k),k-1==cmd.Course ? Mint : Face,plan);
            Key("order",T("emergency",T(cmd.Emergency==OpOrder.Auto ? "peopleAutomatic" : "people"+cmd.Emergency))+"   ›",Face,plan);
            Write("span",T("phases",cmd.Phases));
            Key("retreat",T("withdraw"),Face,plan && h.CanLeave);
            Key("giveUp",T(_game.Confirm ? "yes" : "surrender"),_game.Confirm ? Fault : Face,plan);
            Key("go",T(plan ? "go" : b.Stopped ? "secure" : "running"),Brass,plan);
            Key("serial",T("repeat"),_game.Loop ? Brass : Face,!b.Stopped);
            Key("fast","× "+_game.Speed);
            Key("pause",T(_game.Paused ? "resume" : "pause"),_game.Paused ? Mint : Face,!plan);
            Key("stop",T("interrupt"),Face,!plan && !b.Stopped && (b.CanInterrupt || _game.Loop));
            for(int j=0;j<_arc.Length;j++)
            {
                var dot=_arc[j];
                dot.enabled=plan && path.Valid && cmd.Roof;
                if(dot.enabled) Plot(dot,path.At(path.AimTime*j/_arc.Length));
            }
        }

        private static string Condition(OpRoom room)=>
            T("health",Room(room),room.Hp,room.MaxHp,room.Fire,room.Smoke,room.Heat);

        private static void Plot(Image image,OpPoint p) =>
            image.rectTransform.anchoredPosition=new Vector2(Scale(p.X),-34+Mathf.Clamp((float)p.Y*.08f,0,32));

        private static void Mark(Image img,double? x,float y,float width)
        {
            img.enabled=x.HasValue;
            if(!x.HasValue) return;
            img.rectTransform.anchoredPosition=new Vector2(Scale(x.Value)-width*.5f,-y);
            img.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
        }

        internal void Motion(OperationTheatre field)
        {
            if(_game.Inspecting && (_game.Front || !_game.Combat))
            {
                InstrumentMotion(field);
                return;
            }
            if(!_game.Combat || _game.Personnel) return;
            var b=Run.Battle;
            var i=b.Intel;
            float t=_game.Playing ? Mathf.Clamp01((_game.Progress-.15f)/.85f) : 1;
            bool selected=_game.Plan.Priority>=0 && !_enlarge;
            if(selected)
            {
                var room=b.Own.Rooms[_game.Plan.Priority];
                Vector2 Project(double x,double y)
                {
                    var screen=field.MapPoint(new OpPoint(x,y));
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_fight,screen,_game.ViewCamera,out var q);
                    return q;
                }
                var a=Project(room.Min.X,room.Max.Y);
                var v=Project(room.Max.X,room.Max.Y)-a;
                var w=Project(room.Min.X,room.Min.Y)-a;
                selected=a.x>=2 && a.x+v.x<=1040 && -a.y>=62 && -a.y-w.y<=399;
                _selection.anchoredPosition=a;
                _selection.sizeDelta=new Vector2(v.magnitude,w.magnitude);
                _selection.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
            }
            Show(_selection,selected);
            Mark(_cursor,TargetX(),0,3);
            Mark(_position,b.WestPose.X+b.WestPose.Velocity*t,29,Scale(b.Own.Width));
            Mark(_fix,_game.Contact ? b.SeenX : null,29,_game.Contact ? Scale(b.Observed.Width) : 15);
            Mark(_patrol,(double?)i.PatrolX,43,9);
            Mark(_enemyPatrol,(double?)i.EnemyPatrolX,43,9);
            Mark(_noise,i.Visual ? null : (double?)((i.MinX+i.MaxX)*.5m),12,Scale((double)(i.MaxX-i.MinX ?? 0)));
            int n=0;
            foreach(var f in b.Flights)
            {
                if(n>=_shots.Length || f.Path.Instant || f.Age+t>=f.Until) continue;
                var img=_shots[n++];
                img.enabled=true;
                img.color=ShowcaseBatch.Paint(f.Friendly ? Letter : Fault);
                Plot(img,f.Path.At(f.Age+t));
            }
            for(;n<_shots.Length;n++) _shots[n].enabled=false;
        }
    }
}
