using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    // One procedural drawing for the whole board. Coordinates are in the
    // drawing's cells, independent of resolution, camera position and zoom.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ShipyardGrid : MaskableGraphic, IPointerDownHandler, IPointerUpHandler,
        IDragHandler, IInitializePotentialDragHandler, IScrollHandler, IPointerExitHandler
    {
        internal ShipyardDesk Desk;
        internal OpBlueprint Plan;
        internal OperationHull Model;
        internal OperationHull FieldPreview;
        internal ShipyardSight Sight;
        internal Text[] ColumnLabels,DeckLabels;
        internal char Brush='.';
        internal int EmitterWidth;
        internal (int Width,int Height) BlockSize;
        internal bool Cut;
        internal int Layer;
        internal Vector2Int Hover=new(-1,-1), Pin=new(-1,-1);
        internal readonly List<int> Route=new();
        internal float Cell { get; private set; }
        private Vector2 _center, _offset;
        private VertexHelper _v;
        private const int Steel=0x5c777b, Wheat=0xe6b05e, Cyan=0x87d9c4, Red=0xf77153;
        private float W=>rectTransform.sizeDelta.x;
        private float H=>rectTransform.sizeDelta.y;
        private Vector2 Origin=>new Vector2(W*.5f,H*.55f)-_center*Cell+_offset;
        private Vector2 At(float x,float y)=>Origin+new Vector2(x,-y)*Cell;
        private bool _panning;
        private Vector2 _last;
        private static bool Valid(Vector2Int p)=>OperationDraft.Inside(p.x,p.y);

        internal void Fit()
        {
            _offset=Vector2.zero;
            int x0=32,x1=0;
            for(int y=0;y<OpBlueprint.Height;y++)
                for(int x=0;x<OpBlueprint.Width;x++)
                    if(Plan.Rows[y][x]!='.') { x0=Math.Min(x0,x); x1=Math.Max(x1,x+1); }
            if(x0>=x1) { x0=0; x1=32; }
            _center=new Vector2((x0+x1)*.5f,-3);
            Cell=Mathf.Min(48,(W-64)/Math.Min(x1-x0+4,32));
            Clamp();
        }

        internal void Zoom(float factor,Vector2? anchor=null)
        {
            float before=Cell;
            var old=Origin;
            var point=anchor ?? new Vector2(W/2,H/2);
            Cell=Mathf.Clamp(Cell*factor,(W-64)/32,88);
            _offset+=point-(point-old)*(Cell/before)-Origin;
            Clamp();
        }

        internal void Reveal(int x,int y)
        {
            if(!OperationDraft.Inside(x,y)) return;
            var p=At(x+.5f,y+.5f);
            if(p.x<42 || p.x>W-42 || p.y<35 || p.y>H-35)
                _offset+=new Vector2(W*.5f,H*.5f)-p;
            Clamp();
        }

        private void Clamp()
        {
            var end=At(32,6);
            _offset+=new Vector2(Mathf.Clamp(Origin.x,Mathf.Min(32,W-32-Cell*32),Mathf.Max(32,W-32-Cell*32))-Origin.x,
                Mathf.Clamp(end.y,Mathf.Min(46,H-62-6*Cell),Mathf.Max(46,H-62-6*Cell))-end.y);
            if(ColumnLabels!=null)
                for(int i=0;i<ColumnLabels.Length;i++)
                    ColumnLabels[i].rectTransform.anchoredPosition=new Vector2(At(i+.5f,0).x-13,23-H);
            if(DeckLabels!=null)
                for(int i=0;i<DeckLabels.Length;i++)
                    DeckLabels[i].rectTransform.anchoredPosition=new Vector2(Mathf.Max(1,Origin.x-27),11-At(0,i+.5f).y);
            SetVerticesDirty();
        }

        public Vector2 CellPosition(int x,int y)
        {
            var point=At(x+.5f,y+.5f);
            return RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                rectTransform.TransformPoint(point.x,-point.y,0));
        }

        private Vector2 Local(Vector2 point)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,point,canvas.worldCamera,out var v);
            return new Vector2(v.x,-v.y);
        }

        private Vector2Int Under(Vector2 xy)
        {
            var n=(xy-Origin)/Cell;
            return new Vector2Int(Mathf.FloorToInt(n.x),Mathf.FloorToInt(-n.y));
        }

        internal void Point(Vector2 screen)
        {
            var xy=Local(screen);
            var p=xy.x>=0 && xy.x<W && xy.y>=0 && xy.y<H ? Under(xy) : new Vector2Int(-1,-1);
            if(!Valid(p)) p=new Vector2Int(-1,-1);
            if(Hover==p) return;
            Hover=p;
            Desk.Aim(p);
            SetVerticesDirty();
        }

        private bool _gesture;
        internal void StopGesture()=>_gesture=_panning=false;

        private void BeginGesture(Vector2 point,bool pan)
        {
            _last=Local(point);
            _gesture=true;
            _panning=pan;
            if(pan) return;
            Point(point);
            if(Valid(Hover)) Desk.Begin(Hover);
        }

        private void MoveGesture(Vector2 point)
        {
            var now=Local(point);
            if(_panning) { _offset+=GameCameraInput.Drag(now-_last); Clamp(); }
            _last=now;
            Point(point);
        }

        private void EndGesture(Vector2 point)
        {
            bool commit=_gesture && !_panning;
            StopGesture();
            Point(point);
            if(commit) Desk.End(Hover);
        }

        private void Magnify(Vector2 point,float wheel)
        {
            Zoom(Mathf.Pow(1.16f,Mathf.Clamp(wheel,-3,3)),Local(point));
            Point(point);
        }

        // Native pointer capture owns standard gestures. Rebound actions use
        // the very same editing path, including drag beyond the viewport.
        internal void ReadInput(Vector2 point,bool moved)
        {
            if(moved) Point(point);
            var pan=GameCameraInput.KeyboardPan;
            if(pan!=Vector2.zero)
            {
                _offset+=new Vector2(pan.x,-pan.y)/canvas.scaleFactor;
                Clamp();
                Point(point);
            }
            bool over=RectTransformUtility.RectangleContainsScreenPoint(rectTransform,point,canvas.worldCamera);
            if(!GameInput.DefaultZoom && over && GameCameraInput.Wheel!=0)
                Magnify(point,GameCameraInput.Wheel);
            if(GameInput.DefaultPointer) return;
            if(!_gesture && over)
            {
                if(GameInput.Pressed(GameCommand.Pan)) BeginGesture(point,true);
                else if(GameInput.Pressed(GameCommand.Select)) BeginGesture(point,false);
            }
            if(!_gesture) return;
            if(moved) MoveGesture(point);
            var command=_panning ? GameCommand.Pan : GameCommand.Select;
            if(GameInput.Released(command)) EndGesture(point);
            else if(!GameInput.Held(command)) Desk.SuspendInput();
        }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold=false;
        public void OnPointerDown(PointerEventData e)
        {
            if(!GameInput.Blocked && GameInput.DefaultPointer)
                BeginGesture(e.position,e.button!=PointerEventData.InputButton.Left);
        }
        public void OnDrag(PointerEventData e)
        {
            if(!GameInput.Blocked && GameInput.DefaultPointer && _gesture) MoveGesture(e.position);
        }
        public void OnPointerUp(PointerEventData e)
        {
            if(!GameInput.Blocked && GameInput.DefaultPointer && _gesture &&
                _panning==(e.button!=PointerEventData.InputButton.Left)) EndGesture(e.position);
        }
        public void OnPointerExit(PointerEventData e)
        {
            if(!GameInput.Blocked) Point(e.position);
        }
        public void OnScroll(PointerEventData e)
        {
            if(!GameInput.Blocked && GameInput.DefaultZoom)
                Magnify(e.position,Mathf.Sign(e.scrollDelta.y)*GamePreferences.ZoomSpeed);
        }

        internal static int Tint(char k)=>k switch
        {
            'J'=>0x54cdf3,'X' or 'S'=>0x668188,'D' or 'B' or 'F' or 'G'=>0xc69a56,
            'M' or 'L'=>0xc97355,
            'C' or 'O' or 'R' or 'A' or 'a' or 'x'=>0x608fbd,'I' or 'E' or 'Z' or 'K'=>0x9693c3,
            _ when OpWeapons.For(k) is { } gun=>gun.Rocket ? 0xc98eab : gun.Energy ? 0x7cc4da :
                gun.Heavy ? 0xf1aa57 : gun.Flak ? 0xf8c572 : 0xc97355,
            _=>0x58ab99
        };

        private void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 color)
        {
            int n=_v.currentVertCount;
            _v.AddVert(new Vector3(a.x,-a.y,0),color,Vector2.zero);
            _v.AddVert(new Vector3(b.x,-b.y,0),color,Vector2.zero);
            _v.AddVert(new Vector3(c.x,-c.y,0),color,Vector2.zero);
            _v.AddVert(new Vector3(d.x,-d.y,0),color,Vector2.zero);
            _v.AddTriangle(n,n+1,n+2);
            _v.AddTriangle(n,n+2,n+3);
        }

        private void Rect(float x,float y,float w,float h,int color,byte alpha=255)
        {
            var tint=ShowcaseBatch.Paint(color);
            tint.a=alpha;
            Quad(new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h),tint);
        }

        private void Edge(Vector2 a,Vector2 b,float w,int color,byte alpha=255)
        {
            var side=new Vector2(a.y-b.y,b.x-a.x).normalized*(w*.5f);
            var tint=ShowcaseBatch.Paint(color);
            tint.a=alpha;
            Quad(a+side,b+side,b-side,a-side,tint);
        }

        private void Rim(Vector2 a,float s,int c,float n=2)
        {
            Box(a,s,s,c,n);
        }

        private void Box(Vector2 a,float w,float h,int c,float n=2)
        {
            Rect(a.x,a.y,w,n,c);Rect(a.x,a.y+h-n,w,n,c);
            Rect(a.x,a.y,n,h,c);Rect(a.x+w-n,a.y,n,h,c);
        }

        private void Wheel(Vector2 xy,float radius,float width,int c)
        {
            var old=new Vector2(radius,0);
            for(int i=1;i<=12;i++)
            {
                float t=i*Mathf.PI/6;
                var next=new Vector2(Mathf.Cos(t),Mathf.Sin(t))*radius;
                Edge(xy+old,xy+next,width,c);
                old=next;
            }
        }

        private void Icon(char k,Vector2 p,int color)
        {
            float u=Cell*.052f;
            void L(float x,float y,float a,float b,float w=1.35f)=>
                Edge(p+new Vector2(x,y)*u,p+new Vector2(a,b)*u,Mathf.Max(1,u*w),color);
            void Ring(float n)=>Wheel(p,u*n,Mathf.Max(1,u*1.25f),color);
            if(OpWeapons.For(k) is { } gun)
            {
                if(gun.Rocket)
                {
                    L(-3,6,-3,-1);L(3,6,3,-1);L(-3,-1,0,-6);L(0,-6,3,-1);
                    L(-2,3,2,3);L(-3,3,-6,6);L(3,3,6,6);
                    if(gun.Height>1) L(-6,8,6,8);
                    return;
                }
                float lift=gun.Bow ? 0 : gun.Flak || k=='h' ? -6 : -4;
                L(-6,5,5,5,2);
                if(gun.Turret) { L(-5,3,-4,-1); L(-4,-1,-1,-2); L(-1,-2,2,3); }
                else L(-3,4,-1,0,2);
                L(-1,0,6,lift,gun.Heavy ? 3 : 1.6f);
                if(gun.Rotary) { L(-1,-2,6,lift-2); L(-1,2,6,lift+2); }
                if(gun.Energy) { L(3,lift-1,5,lift+2); L(6,lift-2,7,lift); }
                if(gun.Heavy) L(-5,7,5,7);
                return;
            }
            switch(k)
            {
                case 'X': L(-5,-5,5,5); L(5,-5,-5,5); break;
                case 'J': L(-5,-4,0,-6);L(0,-6,5,-4);L(5,-4,4,2);L(4,2,0,6);L(0,6,-4,2);L(-4,2,-5,-4);L(0,-3,0,2);break;
                case 'S': L(-4,-6,-4,6); L(4,-6,4,6); L(-4,-4,4,-4); L(-4,0,4,0); L(-4,4,4,4); break;
                case 'C': L(-6,-3,0,0,2); L(0,0,6,-3,2); L(-6,1,0,4,2); L(0,4,6,1,2); break;
                case 'D': Ring(5); Ring(2); L(-6,0,-3,0); L(3,0,6,0); break;
                case 'G': L(2,-6,-3,0,2); L(-4,0,4,0,2); L(3,0,-2,6,2); break;
                case 'M': for(int j=-4;j<=4;j+=4){L(j,5,j,-3,2.4f); L(j,-3,j,-5);}break;
                case 'B': L(-5,-4,5,-4);L(-5,5,5,5);L(-5,-5,-5,5);L(5,-5,5,5);L(-2,-6,2,-6);L(-2,0,2,0);L(0,-2,0,2);break;
                case 'F': L(-4,-5,4,-5);L(-4,-6,-4,5);L(4,-6,4,5);L(-4,5,4,5);L(-4,1,4,1,3);break;
                case 'H': L(0,-5,0,5,3);L(-5,0,5,0,3);break;
                case 'Q': L(-6,2,6,2,2);L(-5,-4,-5,5);L(5,1,5,5);L(-3,-1,5,-1,2);break;
                case 'O': Ring(5); L(0,-6,0,6);L(-6,0,6,0);break;
                case 'A': Ring(5);L(0,0,5,-5);L(-1,0,1,0,2);break;
                case 'x': Ring(5); Ring(2); L(0,0,4,-4); L(-6,0,-3,0); L(3,0,6,0); break;
                case 'y': Ring(4); L(-3,-4,-1,-6); L(-1,-6,3,-4); L(-4,5,4,5); L(0,-6,0,3); break;
                case 'a': L(0,-5,0,6);L(-4,6,4,6);L(-5,-1,-5,-5);L(5,-1,5,-5);L(-2,-3,2,-3,2);break;
                case 'R': L(0,-4,0,6);L(-4,6,4,6); L(-5,-4,-3,0);L(-3,0,3,0);L(3,0,5,-4);break;
                case 'K': L(-5,-5,5,-5);L(-5,-6,-5,5);L(5,-6,5,5);L(-3,-2,3,-2);L(-3,1,3,1);break;
                case 'L': L(-6,0,6,0,2);L(2,-4,6,0);L(2,4,6,0);break;
                case 'W': case 'E': L(-5,5,3,-3,2); L(0,-5,0,-2);L(0,-2,3,0);L(3,0,6,-2);if(k=='E')L(-4,-5,5,5);break;
                case 'I': L(0,-6,-5,5); L(0,-6,5,5); L(-3,1,3,1); break;
                case 'Z': L(-6,0,0,-4);L(0,-4,6,0);L(-6,0,0,4);L(0,4,6,0);Ring(1.7f);break;
                case 'P': Ring(4);L(-7,0,-4,0);L(4,0,7,0);L(-1,-2,2,0);L(-1,2,2,0);break;
                default: Ring(5);L(0,-5,0,0,2);L(0,0,-4,3,2);L(0,0,4,3,2);break;
            }
        }

        private Vector2 Place(OpPoint p) => At(PlanLeft+(float)p.X/3,(float)p.Y/2);
        private int PlanLeft => Model.DesignLeft;

        private void DisplayFields()
        {
            var hull=FieldPreview ?? Model;
            if(hull==null || Layer!=0) return;
            int tint=Tint('J');
            Vector2 PointAt(OpPoint p)=>At(hull.DesignLeft+(float)p.X/3,(float)p.Y/2);
            bool global=false;
            foreach(var field in hull.Shields)
            {
                var a=PointAt(field.Start);
                var b=PointAt(field.End);
                if(field.Side==OpShieldSide.Global)
                {
                    if(global) continue;
                    global=true;
                    Box(new Vector2(a.x,b.y),b.x-a.x,a.y-b.y,tint,2);
                }
                else Edge(a,b,3,tint);
                Rect(a.x-3,a.y-3,6,6,tint);
                Rect(b.x-3,b.y-3,6,6,tint);
            }
        }

        private void MountGuides()
        {
            if(Brush is '.' or 'X' or 'J') return;
            if(BlockSize.Width<=1 && Brush is not ('A' or 'a' or 'D' or 'K' or 'S') && OpWeapons.For(Brush)==null) return;
            for(int y=0;y<OpBlueprint.Height;y++)
            for(int x=0;x<OpBlueprint.Width;x++)
            {
                if(Plan.Rows[y][x]!='X' || !Plan.CanMount(x,y,Brush,BlockSize.Width,BlockSize.Height)) continue;
                var mark=At(x+.5f,y+.5f);
                Rect(mark.x-Cell*.4f,mark.y-Cell*.4f,Cell*.8f,Cell*.8f,Cyan,82);
                Rect(mark.x-Cell*.23f,mark.y+Cell*.29f,.46f*Cell,3,Cyan);
            }
        }

        private void ShowSectors()
        {
            if(Sight==null || Model==null || Layer!=ShipyardDesk.Sectors) return;
            var gun=Sight.Gun;
            var pivot=Place(gun.Pivot);
            float reach=Mathf.Clamp(Cell*4.5f,92,155);
            for(int side=0;side<2;side++)
            {
                bool rear=side==1;
                // The board uses square cells. A real cell is 3 m wide and 2 m high.
                Vector2 Ray(float angle)
                {
                    float t=angle*Mathf.Deg2Rad;
                    return new Vector2((rear ? -1 : 1)*Mathf.Cos(t),-1.5f*Mathf.Sin(t)).normalized;
                }
                bool live=gun.Covers(rear);
                var a=Ray(gun.MinElevation-.5f);
                for(int angle=gun.MinElevation;angle<=gun.MaxElevation;angle++)
                {
                    var b=Ray(angle+.5f);
                    bool clear=Sight.Open(rear,angle);
                    int color=clear ? Cyan : Red;
                    var wash=ShowcaseBatch.Paint(color);
                    wash.a=(byte)(!live ? 18 : clear ? 60 : 38);
                    Quad(pivot+8*a,pivot+reach*a,pivot+reach*b,pivot+8*b,wash);
                    if(live || angle%5<3)
                        Edge(pivot+reach*a,pivot+reach*b,3,color,(byte)(live ? 255 : 140));
                    if(live && (angle%10==0 || angle==gun.MinElevation || angle==gun.MaxElevation))
                        Edge(pivot+(reach-7)*a,pivot+reach*a,1.3f,color);
                    a=b;
                }
            }
            Wheel(pivot,10,2,Sight.Masked ? Red : Cyan);
        }

        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();
            if(Plan==null || Cell<1) return;
            _v=v;
            int decks=OpBlueprint.MaxDecks(Plan.Frame);
            float top=At(0,decks).y;
            Rect(Origin.x,top,Cell*32,Cell*decks,0x203b42,125);
            for(int i=0;i<=32;i++)
            {
                var a=At(i,0);
                Edge(At(i,6),a,i%4==0 ? 1.4f : 1,Steel,(byte)(i%4==0?130:60));
                Rect(a.x-.6f,a.y,1.2f,i%4==0 ? 11 : 6,Steel);
                if(i%4==0) Rect(a.x-2,top-2,4,4,0x6daaa5);
            }
            for(int y=0;y<=6;y++)
            {
                Edge(At(0,y),At(32,y),1,Steel,110);
                if(y<decks) Rect(Origin.x-9,At(0,y+.5f).y-1,7,2,Steel);
            }
            Edge(At(0,decks),At(32,decks),1,Wheat,155);
            Edge(At(0,0),At(32,0),1.4f,0x90b0a9);
            for(int y=0;y<6;y++)
            for(int x=0;x<32;x++)
            {
                char k=Plan.Rows[y][x];
                var a=At(x,y+1);
                var center=At(x+.5f,y+.5f);
                if(k=='.')
                {
                    if(y<decks) Rect(center.x-1,center.y-1,2,2,Steel,105);
                    continue;
                }
                if(k=='S')
                {
                    bool end=y==5 || Plan.Rows[y+1][x]!='S';
                    int tint=Layer==2 ? 0x7d938d : 0xe7b25c;
                    Rect(a.x+2,a.y,Cell-4,Cell,0x243b43);
                    for(int sign=-1;sign<=1;sign+=2)
                        Rect(center.x+Cell*.35f*sign-1,a.y,2,Cell,tint);
                    if(end || y==0) Rect(a.x+3,a.y+(end ? 1 : Cell-4),Cell-6,3,tint);
                    if(y==0)
                    {
                        Rect(center.x-.26f*Cell,a.y+Cell*.14f,Cell*.52f,Cell*.68f,tint);
                        Rect(center.x-.20f*Cell,a.y+Cell*.22f,Cell*.4f,Cell*.53f,0x203337);
                        Rect(center.x-1,a.y+Cell*.22f,2,Cell*.53f,tint);
                    }
                    else Icon('S',center,0xbbcec3);
                    continue;
                }
                int wide=1,high=1;
                if(k=='D' || Layer!=3)
                {
                    var box=Plan.Footprint(x,y);
                    if(box.X!=x || box.Y!=y) continue;
                    wide=box.Width;
                    high=box.Height;
                    a=At(x,y+high);
                    center=At(x+wide*.5f,y+high*.5f);
                }
                int color=Tint(k);
                if(Layer==3 && Model!=null)
                {
                    var r=Model.RoomAt(new OpPoint((x-PlanLeft+.5)*3,(y+.5)*2));
                    k=r?.Habitat switch
                    {
                        HabitationKind.Bunks=>'Q',HabitationKind.Galley=>'F',HabitationKind.Utility=>'W',
                        HabitationKind.Washroom=>'P',HabitationKind.Lounge=>'O',_=>'X'
                    };
                    color=k switch { 'Q'=>Cyan,'F'=>Wheat,'X'=>0x263e43,_=>0x77acc0 };
                }
                else if(Layer!=0 && Model!=null && k!='S' && (Layer!=ShipyardDesk.Sectors || OpWeapons.For(k)==null))
                    color=0x45646b;
                if(y>=decks) color=Red;
                Rect(a.x+1,a.y+1,Cell*wide-2,Cell*high-2,color);
                Rect(a.x+2,a.y+2,Cell*wide-4,Cell*high-4,0x0d1b20,162);
                Rect(a.x+2,a.y+2,Cell*wide-4,2,color,150);
                for(int i=1;i<wide;i++) Rect(a.x+i*Cell-1,a.y+Cell*high-6,2,4,color,156);
                for(int i=1;i<high;i++) Rect(a.x+2,a.y+i*Cell-1,4,2,color,156);
                int ink=Layer==0 || k=='S' ? 0xf0f0d8 : color;
                if(high==2 && OpBlueprint.SupportsBlock(k,wide,high))
                {
                    // One outline for the fitting, one working room per deck.
                    // Keep the solid floor visible under the passage overlay.
                    Rect(a.x+2,center.y-1,Cell*wide-4,2,color,180);
                    Icon(k,At(x+wide*.5f,y+.5f),ink);
                    Icon(k,At(x+wide*.5f,y+1.5f),ink);
                }
                else Icon(k,center,ink);
                if(Plan.Rows[y][x]=='D' && y==0)
                {
                    float axis=x+wide*.5f;
                    var hub=At(axis,-.41f);
                    if(Plan.Frame==OpFrame.Gravity)
                    {
                        Rect(hub.x-Cell*.4f,hub.y-6,Cell*.8f,4,Cyan);
                        Rect(hub.x-Cell*.3f,hub.y+1,Cell*.6f,2,Cyan);
                    }
                    else if(Plan.Frame==OpFrame.Walker)
                    {
                        Edge(At(axis,0),hub,3,Wheat);
                        Edge(hub,At(axis-.25f,-.72f),3,Wheat);
                        Edge(At(axis-.5f,-.75f),At(axis+.1f,-.75f),3,Wheat);
                    }
                    else
                    {
                        Wheel(hub,Cell*.32f,2,Wheat);
                        Wheel(hub,Cell*.11f,2,Wheat);
                        if(Plan.Frame==OpFrame.Tracked)
                            Edge(At(x-.18f,-.8f),At(x+1.18f,-.8f),3,Wheat);
                    }
                }
            }

            if(Model!=null)
            {
                foreach(var panel in Model.Panels)
                    Edge(Place(panel.Start),Place(panel.End),Mathf.Clamp(panel.Thickness/18f,1.75f,5),0xb9c9b8);
                foreach(var gun in Model.Posts)
                {
                    var point=Place(gun.Pivot);
                    var tip=Place(gun.Pivot+new OpPoint(gun.Length,0).Rotated(gun.Angle));
                    Edge(point,tip,gun.Light ? 3 : 6,Wheat);
                    Wheel(point,gun.Light ? 4 : 7,3,Wheat);
                    Edge(point,Place(Model.Rooms[gun.RoomId].Center),1,Wheat);
                }
                if(Layer==1)
                {
                    foreach(var gate in Model.Walls)
                    {
                        if(!gate.Passage) continue;
                        var mid=Place((gate.Start+gate.End)*.5);
                        Edge(Place(Model.Rooms[gate.A].Center),mid,1.6f,Cyan);
                        Edge(Place(Model.Rooms[gate.B].Center),mid,1.6f,Cyan);
                        Rect(mid.x-2.5f,mid.y-2.5f,5,5,0xf5ebbd);
                    }
                }
                if(Layer==2)
                {
                    for(int i=0;i<Route.Count;i++)
                    {
                        var room=Model.Rooms[Route[i]];
                        var pt=Place(room.Center);
                        if(i>0) Edge(Place(Model.Rooms[Route[i-1]].Center),pt,3,Wheat);
                        if(i==0 || i==Route.Count-1)
                            Rect(pt.x-6,pt.y-6,12,12,Wheat);
                        Wheel(pt,4,2,Cyan);
                    }
                }
            }

            DisplayFields();
            ShowSectors();
            MountGuides();
            foreach(var issue in Plan.TacticalReview().Issues)
                if(issue.Severity>0 && OperationDraft.Inside(issue.X,issue.Y))
                {
                    var a=At(issue.X,issue.Y+1);
                    int c=issue.Severity==2 ? Red : Wheat;
                    Rim(a,Cell,c);
                    Rect(a.x+Cell-8,a.y,8,8,c);
                }
            if(Valid(Pin))
            {
                var span=Plan.Footprint(Pin.x,Pin.y);
                Box(At(span.X,span.Y+span.Height),span.Width*Cell,span.Height*Cell,0xffdb82,3);
            }
            if(Valid(Hover))
            {
                int x=Hover.x,y=Hover.y,wide=1,high=1;
                int tint=Cut ? Red : 0xf4fff3;
                if(Brush is not ('.' or 'X') && Plan.Rows[y][x]==Brush)
                {
                    // A completed installation under a stationary cursor is
                    // an inspected footprint, not an invalid second stamp.
                    (x,y,wide,high)=Plan.Footprint(x,y);
                    tint=Cyan;
                }
                else if(Brush=='S')
                {
                    tint=Plan.CanMount(x,y,Brush) ? Cyan : Red;
                    if(y<Plan.TacticalReview().Decks) { y=0; high=Plan.TacticalReview().Decks; }
                }
                else if(Brush is not ('.' or 'X'))
                {
                    var part=Plan.Part(Brush,BlockSize.Width,BlockSize.Height);
                    wide=Brush=='J' ? EmitterWidth : part.Width;
                    high=part.Height;
                    tint=Brush=='J' ? FieldPreview==null ? Red : Cyan :
                        Plan.CanMount(x,y,Brush,BlockSize.Width,BlockSize.Height) ? Cyan : Red;
                }
                else if(Cut || Brush=='.')
                    (x,y,wide,high)=Plan.Footprint(x,y);
                var a=At(x,y+high);
                Rect(a.x,a.y,Cell*wide,Cell*high,tint,42);
                Box(a,Cell*wide,Cell*high,tint);
            }
            _v=null;
        }
    }
}
