using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    // One world axis for aiming, the scout, observations and plotted shots.
    // Elevation is compressed independently of horizontal gun range.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ArtilleryPlot : MaskableGraphic, IPointerDownHandler, IDragHandler
    {
        internal BastionArtillery Owner;
        private const int Brass=0xffc266, Aqua=0x77decd, Rust=0xff8061, Paper=0xfff0cc;
        private float _base;
        private float _yScale;

        protected override void Awake()
        {
            base.Awake();
            useLegacyMeshGeneration = false;
        }

        private bool _customDrag;

        // UGUI still dispatches ordinary left clicks. Other bindings use the
        // same coordinate transform and never start a drag outside this graph.
        internal void ReadSelection(Vector2? point, Camera camera)
        {
            if (GameInput.Blocked || !point.HasValue || GameInput.Token(GameCommand.Select) == "MouseLeft")
            {
                _customDrag = false;
                return;
            }
            if (GameInput.Pressed(GameCommand.Select))
                _customDrag = RectTransformUtility.RectangleContainsScreenPoint(rectTransform, point.Value, camera);
            else if (!GameInput.Held(GameCommand.Select))
                _customDrag = false;
            if (_customDrag) AimAt(point.Value, camera);
        }

        public void OnPointerDown(PointerEventData e) => Aim(e);
        public void OnDrag(PointerEventData e)
        {
            // A pointer captured before F10 may still send UGUI drag events.
            if (GameInput.Held(GameCommand.Select)) Aim(e);
        }

        private void Aim(PointerEventData e)
        {
            if (!GameInput.Blocked && GameInput.Token(GameCommand.Select) == "MouseLeft" &&
                e.button == PointerEventData.InputButton.Left)
                AimAt(e.position, e.pressEventCamera);
        }

        private void AimAt(Vector2 point, Camera camera)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, point, camera, out var p))
                Owner.SetAim(Mathf.RoundToInt(Mathf.Clamp01(p.x/rectTransform.rect.width)*Owner.Battle.Extent));
        }

        private Vector2 V(float x, float y) => new(x*rectTransform.rect.width/Owner.Battle.Extent, _base+y);

        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, int color, byte alpha=255)
        {
            int n = vh.currentVertCount;
            Color32 tint = ShowcaseBatch.Paint(color);
            tint.a = alpha;
            vh.AddVert(a, tint, Vector2.zero);
            vh.AddVert(b, tint, Vector2.zero);
            vh.AddVert(c, tint, Vector2.zero);
            vh.AddVert(d, tint, Vector2.zero);
            vh.AddTriangle(n,n+1,n+2);
            vh.AddTriangle(n,n+2,n+3);
        }

        private void Line(VertexHelper vh, float x, float y, float u, float v, float width, int tone, byte alpha=255)
        {
            Vector2 a=V(x,y), b=V(u,v);
            Vector2 edge = Vector2.Perpendicular(b-a).normalized * (width*.5f);
            Quad(vh,a-edge,a+edge,b+edge,b-edge,tone,alpha);
        }

        private void Band(VertexHelper vh, float x, float end, float y, float top, int color, byte alpha=255)
        {
            Quad(vh,V(x,y),V(x,top),V(end,top),V(end,y),color,alpha);
        }

        private void Mark(VertexHelper vh, float x, float y, int color, float r)
        {
            float half=r*Owner.Battle.Extent/rectTransform.rect.width;
            Quad(vh,V(x-half,y),V(x,y+r),V(x+half,y),V(x,y-r),color);
        }

        private void Arc(VertexHelper vh, GunneryArc arc, float start, float stop, int ink, bool dashed)
        {
            int segments = Mathf.Max(8, Mathf.CeilToInt((stop-start)*12));
            BattlePosition a = arc.At((decimal)start);
            for (int i=1;i<=segments;i++)
            {
                BattlePosition b = arc.At((decimal)Mathf.Lerp(start,stop,i/(float)segments));
                if (!dashed || i%3!=0)
                    Line(vh,(float)a.X,(float)a.Y*_yScale,(float)b.X,(float)b.Y*_yScale,dashed ? 1.65f : 2.6f,
                        ink,dashed ? (byte)165 : (byte)240);
                a=b;
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!Owner || Owner.Battle == null) return;
            var battle = Owner.Battle;
            var intel = Owner.Observer;
            var phase = battle.Last;
            _base = -rectTransform.rect.height+21;
            float top = -_base-10;
            int end=battle.Extent;
            int grid=battle.Mobile ? 200 : 100;
            _yScale = (top-9)/(battle.Mobile ? 1950f : 870f);
            Band(vh,0,end,-21,top+10,0x101c1f);
            for (int x=0;x<=end;x+=grid/5)
            {
                bool major = x%grid == 0;
                Line(vh,x,0,x,major ? top : 5,1,major ? 0x36484a : 0x486063);
            }
            for (int y=2*grid;y<=8*grid;y+=2*grid) Line(vh,0,y*_yScale,end,y*_yScale,1,0x263839);
            if (!battle.Practice && intel.MinX.HasValue && !intel.Visual)
            {
                float a=(float)intel.MinX.Value, b=(float)intel.MaxX.Value;
                Band(vh,a,b,0,top,Rust,34);
                for (float j=a;j+9<=b;j+=12) Line(vh,j,3,j+9,13,2,Rust,130);
                Line(vh,a,0,a,top,2,Rust);
                Line(vh,b,0,b,top,2,Rust);
            }
            // The chosen fire zone is independent of the contact estimate.
            var order=Owner.Order.Direct && Owner.RoofOrder.Fire ? Owner.RoofOrder : Owner.Order;
            if (battle.TryForecast(order, out var preview))
            {
                if (order.Radius > 0)
                    Band(vh,(float)order.Lower(battle.Own),(float)order.Upper(battle.Own),0,top,Brass,42);
                Arc(vh,preview,0,(float)preview.Duration,Brass,true);
                if (battle.Mobile)
                {
                    float strike=(float)preview.Endpoint;
                    float error=(float)battle.ForecastSpread(order);
                    Band(vh,Mathf.Clamp(strike-error,0,end),Mathf.Clamp(strike+error,0,end),0,11,Brass,155);
                }
            }
            Line(vh,0,0,end,0,2,0x687777);
            if (battle.Mobile)
            {
                const float a=(float)RangeIntel.GapWest, b=(float)RangeIntel.GapEast;
                int bridge=intel.BridgeKnown ? Aqua : Rust;
                Band(vh,a,b,-5,6,0x101c1f);
                Line(vh,a,-4,a,8,2,bridge);
                Line(vh,b,-4,b,8,2,bridge);
                if (intel.BridgeKnown) Line(vh,a,3,b,3,3,Aqua);
            }
            void Hull(float x, int tone)
            {
                Band(vh,x-24,x+24,0,8,tone);
                Band(vh,x-11,x+11,8,13,tone);
            }
            Hull(Owner.HomeX,Aqua);
            if (Owner.EnemyX is float enemy) Hull(enemy,Rust);
            if (Owner.Patrol is float own) Mark(vh,own,17,Aqua,6);
            if (Owner.OtherPatrol is float other) Mark(vh,other,16,Rust,6);
            float aim = (float)order.X;
            Line(vh,aim,0,aim,top,2,Brass);
            Mark(vh,aim,top-5,Brass,5);
            float cross=grid*.09f;
            Line(vh,aim-cross,24,aim+cross,24,2,Brass);
            if (Owner.Order.Direct || Owner.BowOrder.Fire)
            {
                float reach=Mathf.Min(end,Owner.HomeX+RangeArmament.Reach(Owner.BowOrder.Weapon));
                Line(vh,Owner.HomeX,29,reach,29,2,Aqua,110);
                Line(vh,reach,22,reach,36,2,Aqua);
            }
            if (phase == null || !Owner.Effects) return;
            foreach (var ray in phase.Rays)
            {
                if (!Owner.Playing || !ray.Friendly && !Owner.Sighting.HasValue) continue;
                float t=Owner.ShellTime;
                if (t<=0) continue;
                int hue=ray.Friendly ? Aqua : Rust;
                if (ray.Weapon==RangeWeapon.Plasma)
                {
                    if (t>(float)ray.Until) continue;
                    float x=Mathf.Lerp((float)ray.Start.X,(float)ray.End.X,t/(float)ray.Until);
                    Mark(vh,x,14,hue,7);
                    Mark(vh,x,14,Paper,3);
                }
                else if (ray.Weapon!=RangeWeapon.Laser || t<.24f)
                    Line(vh,(float)ray.Start.X,11,(float)ray.End.X,9,3,hue);
            }
            for (int i=0;i<phase.Flights.Count;i++)
            {
                var shot = phase.Flights[i];
                if (!shot.Friendly && !Owner.Sighting.HasValue) continue;
                float t=Owner.ShellTime;
                if (shot.Age == 0 && t <= 0 || t > (float)shot.Until) continue;
                float age=shot.Age+t;
                int color=shot.Friendly ? Aqua : Rust;
                var point=shot.Arc.At((decimal)age);
                Arc(vh,shot.Arc,Mathf.Max(0,age-1.6f),age,color,false);
                Mark(vh,(float)point.X,(float)point.Y*_yScale,color,6);
                Mark(vh,(float)point.X,(float)point.Y*_yScale,Paper,3);
            }
            for (int i=0;i<phase.Events.Count;i++)
            {
                var hit=phase.Events[i];
                if (hit.Friendly && hit.Strike.Hit && !Owner.Sighting.HasValue) continue;
                if (Owner.ShellTime < (float)hit.Time) continue;
                float x=(float)hit.Strike.Point.X;
                for (int j=-1;j<=1;j++) Line(vh,x,5,x+j*grid*.13f,29-Mathf.Abs(j)*8,3,hit.Strike.Hit ? Rust : Paper);
            }
        }
    }
}
