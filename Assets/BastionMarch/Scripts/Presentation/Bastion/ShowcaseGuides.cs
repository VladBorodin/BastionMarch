using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static class ShowcaseGuides
    {
        private const int Ink = 0x111917;
        private const int Amber = 0xffc25a;
        private const int Cyan = 0x73ecde;
        private const int Red = 0xff694e;

        internal static void Build(Transform parent,ShowcaseScenario state,ShowcaseRoute mode,
            GridPosition? pick,Material material)
        {
            var b = new ShowcaseBatch();
            bool feed = mode == ShowcaseRoute.Feed;
            int color = feed ? Cyan : mode == ShowcaseRoute.Crew && !state.HasCrewRoute ? Red : Amber;
            if(pick.HasValue)
            {
                float x=pick.Value.X*3, y=pick.Value.Deck*2, width=3, height=2;
                if(state.Hull.TryGetModuleAt(pick.Value,out var m))
                {
                    x = m.Position.X*3;
                    y = m.Position.Deck*2;
                    width = m.Definition.Size.Width*3;
                    height = m.Definition.Size.Height*2;
                }
                Brackets(b,x,y,width,height,color);
            }
            if (mode != ShowcaseRoute.None)
            {
                var cells = feed ? state.FeedRoute : state.CrewRoute;
                for(int j=0;j<cells.Count;j++)
                {
                    Vector2 to=Point(state,cells[j],feed);
                    if (j>0)
                        Line(b,Point(state,cells[j-1],feed),to,color,feed);
                    if(j==0 || j==cells.Count-1)
                    {
                        b.Disc(to.x,to.y,.165f,.165f,-3.3f,Ink,20);
                        b.Disc(to.x,to.y,.122f,.122f,-3.31f,color,20);
                        b.Disc(to.x,to.y,.064f,.064f,-3.32f,Ink,16);
                    }
                }
                if (!feed && !state.HasCrewRoute)
                {
                    var x = state.Gun.Position.X*3 + ShowcaseRooms.LadderOffset(state,state.Gun.Position.X);
                    b.Disc(x,2.38f,.34f,.34f,-3.12f,Ink,20);
                    b.Line(x-.185f,2.195f,x+.185f,2.565f,.09f,-3.15f,Red);
                    b.Line(x-.185f,2.565f,x+.185f,2.195f,.09f,-3.15f,Red);
                }
            }
            b.Finish(parent,"Access assessment",material);
        }

        internal static Vector2 Point(ShowcaseScenario state,GridPosition cell,bool feed)
        {
            float x=cell.X*3+1.5f;
            if(!feed && cell==state.Quarters.Position)
                x=ShowcaseRooms.CrewX(state,state.Quarters);
            if(!feed && cell.X==state.Gun.Position.X && cell.Deck==state.Beam.Position.Deck)
                x=cell.X*3+ShowcaseRooms.LadderOffset(state,cell.X);
            return new Vector2(x,cell.Deck*2+(feed?1.48f:.46f));
        }

        private static void Line(ShowcaseBatch b,Vector2 a,Vector2 c,int color,bool feed)
        {
            // A lateral threshold is reached at floor level, never diagonally through a wall.
            if(a.x!=c.x && a.y!=c.y)
            {
                var elbow=new Vector2(a.x,c.y);
                Line(b,a,elbow,color,feed);
                Line(b,elbow,c,color,feed);
                return;
            }
            float length = Vector2.Distance(a,c);
            Vector2 dir = (c-a).normalized;
            Vector2 side = new Vector2(-dir.y,dir.x);
            b.Line(a.x,a.y,c.x,c.y,.126f,-3.11f,Ink);
            if (!feed)
                b.Line(a.x,a.y,c.x,c.y,.051f,-3.13f,color);
            else for(float i=0;i<length;i+=.29f)
            {
                Vector2 p=a+dir*i, q=a+dir*Mathf.Min(i+.18f,length);
                b.Line(p.x,p.y,q.x,q.y,.075f,-3.13f,color);
            }
            if(length<.82f) return;
            Vector2 mid=(a+c)*.5f;
            Vector2 left=mid-dir*.09f-side*.118f,right=mid-dir*.09f+side*.118f,tip=mid+dir*.112f;
            b.Triangle(left.x,left.y,right.x,right.y,tip.x,tip.y,-3.21f,color);
        }

        internal static void Brackets(ShowcaseBatch b,float x,float y,float width,float height,int color)
        {
            for(int j=0;j<4;j++)
            {
                float a=j%2==0?x:x+width,c=j<2?y:y+height;
                float u=j%2==0?.42f:-.42f,v=j<2?.37f:-.37f;
                b.Line(a,c,a+u,c,.10f,-3.1f,Ink);
                b.Line(a,c,a,c+v,.10f,-3.1f,Ink);
                b.Line(a,c,a+u,c,.066f,-3.2f,color);
                b.Line(a,c,a,c+v,.066f,-3.2f,color);
            }
        }
    }
}
