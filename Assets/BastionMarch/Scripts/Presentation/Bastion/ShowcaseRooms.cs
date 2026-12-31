using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // One equipment sprite per module. The structural shell, doors and ladders
    // are built separately from the physical grid, including unoccupied bays.
    internal static partial class ShowcaseRooms
    {
        private const int Ink = 0x171d1e;
        private const int Rim = 0x787566;
        private const int Orange = 0xdb9040;

        internal static void Build(Transform parent, ShowcaseScenario state, ShowcaseInterior kit,
            ShowcaseCrew people, Material plating, Material sprites, ShaftDisplay shaft)
        {
            var hull = state.Hull;
            var frame = new ShowcaseBatch();
            bool power = state.GeneratorOnline;
            kit.BeginLayout();
            foreach (var m in hull.Modules)
            {
                float x = 3*m.Position.X;
                float y = 2*m.Position.Deck;
                float width = 3*m.Definition.Size.Width;
                if (m == state.Shaft)
                {
                    shaft.Bind(parent, m, plating, power);
                    continue;
                }

                Wall(frame,x,y,width,power,false,m==state.Store);
                bool active = power && m.EffectivePowerMode != ModulePowerMode.Standby;
                var sprite = kit.Get(m.Definition.Id, m.Definition.Size.Width, active, state.FeedCompleted);
                if (sprite != null)
                    Picture(parent,m.Definition.Id,x+width*.5f,y+1f,.02f,sprite,sprites,
                        active ? Color.white : new Color(.73f,.70f,.68f));
                kit.AddMotion(parent,m.Definition.Id,new Vector2(x,y),sprites,active);
                foreach (var id in m.OccupyingBrigadeIds)
                {
                    if (!hull.TryGetBrigade(id,out var crew)) continue;
                    var figure = people.Get(crew.Type);
                    float offset = m == state.Quarters && crew.Number == 2 ? -1.35f : 0f;
                    Picture(parent,"Crew " + crew.Type,CrewX(state,m)+offset,y+.555f,-.41f,figure,sprites,
                        power ? Color.white : new Color(.79f,.72f,.68f));
                }
            }

            Structure(frame, hull, state.Shaft, state.Gun, power);

            // The overhead feed crosses the bulkhead independently of the door below.
            float feedX = state.Gun.Position.X*3;
            float feedY = state.Gun.Position.Deck*2+1.48f;
            frame.Plate(feedX-.27f,feedY-.082f,.54f,.164f,-1.06f,0x645745);
            frame.Rect(feedX-.3f,feedY-.02f,.6f,.054f,-1.09f,Orange);
            frame.Finish(parent,"Cutaway structure",plating);
        }

        private static void Structure(ShowcaseBatch frame, Bastion hull, ModuleInstance shaft,
            ModuleInstance gun, bool power)
        {
            var shaftCorridors = hull.CargoShaftCorridorPassages.Select(p => p.CorridorSection.ShaftCell).ToArray();
            foreach (var cell in hull.HullMask.EnumerateCells())
            {
                float x=cell.X*3, y=cell.Deck*2;
                if (!hull.TryGetModuleAt(cell,out var module))
                    Wall(frame,x,y,3f,power,true);

                // Each internal edge is owned exactly once, by the left or bottom cell.
                var right = new GridPosition(cell.X+1,cell.Deck);
                if (!hull.IsHullCell(right)) EndCap(frame,x+3,y);
                else if (module == null || !hull.TryGetModuleAt(right,out var other) || other != module)
                {
                    var boundary = new GridBoundarySegment(cell,right);
                    var door = Door(hull,boundary);
                    if (shaftCorridors.Contains(cell) || shaftCorridors.Contains(right))
                        door = ModulePassageState.Open;
                    Partition(frame,x+3,y,door,power);
                }
                if (cell.X == 0 || !hull.IsHullCell(new GridPosition(cell.X-1,cell.Deck)))
                    EndCap(frame,x,y);

                var up = new GridPosition(cell.X,cell.Deck+1);
                var segment = new GridBoundarySegment(cell,up);
                if (module != null && module == shaft && hull.TryGetModuleAt(up,out var above) && module == above)
                    continue;
                if (hull.TryGetPassageAtBoundary(segment,out var hatch) && hatch.Type == ModulePassageType.Ladder)
                {
                    float axis = cell.X == gun?.Position.X ? .45f : 1.5f;
                    Rail(frame,x,y+2,axis-.29f);
                    Rail(frame,x+axis+.29f,y+2,3f-axis-.29f);
                    Ladder(frame,x+axis,y+.1f,2.4f,-.23f);
                    if (hatch.State == ModulePassageState.Blocked)
                        Barricade(frame,x+axis,y+2);
                }
                else Rail(frame,x,y+2,3);
            }
            foreach (var face in hull.HullMask.EnumerateExteriorFaces())
                if (face.Direction == GridDirection.Down)
                    Rail(frame,face.Cell.X*3,face.Cell.Deck*2,3);
        }

        internal static float LadderOffset(ShowcaseScenario state,int x) =>
            x == state.Gun.Position.X ? .45f : 1.5f;

        internal static float CrewX(ShowcaseScenario state, ModuleInstance module)
        {
            float spot = module == state.Generator || module == state.Store ? .3f : .63f;
            return 3 * (module.Position.X + module.Definition.Size.Width * spot);
        }

        private static ModulePassageState? Door(Bastion hull, GridBoundarySegment edge)
        {
            if (hull.TryGetPassageAtBoundary(edge,out var passage))
                return passage.State;
            if (hull.TryGetCompartmentDoorAtBoundary(edge,out var door))
                return door.State;
            return null;
        }

        private static void Picture(Transform parent,string label,float x,float y,float z,
            Sprite image,Material material,Color color)
        {
            var node = new GameObject(label,typeof(SpriteRenderer));
            node.transform.SetParent(parent,false);
            node.transform.localPosition = new Vector3(x,y,z);
            var view = node.GetComponent<SpriteRenderer>();
            view.sprite = image;
            view.sharedMaterial = material;
            view.color = color;
            view.sortingOrder = z < 0 ? 4 : 1;
        }

        private static void Wall(ShowcaseBatch b, float x,float y,float width,bool power,bool reserve,
            bool hasStoreLadder=false)
        {
            b.Rect(x,y,width,2,1.52f,Ink);
            int panels = Mathf.RoundToInt(width);
            for (int j=0;j<panels;j++)
            {
                float u=x+j;
                b.Plate(u+.01f,y+.08f,.98f,1.72f,1.24f, (j%3==0)?0x343b3a:0x393e3b,.06f);
                b.Rect(u+.09f,y+.21f,.815f,1.46f,1.19f,0x292f30);
                b.Rect(u+.103f,y+.24f,.788f,1.38f,1.16f,reserve ? 0x313634 : 0x383c3b);
                for (int k=0;k<4;k++)
                    b.Disc(u+.065f+(k%2)*.87f, y+.18f+(k/2)*1.5f,.024f,.024f,1.10f,0x706f61);
            }
            b.Plate(x,y+.13f,width,.13f,.93f,0x43423b);
            b.Rect(x,y+1.68f,width,.13f,.99f,0x272a26);
            b.Rect(x,y+1.78f,width,.09f,.85f,0x151819);
            int count = panels/3;
            for(int j=0;j<count;j++)
            {
                float c=x+j*3+1.5f;
                if (hasStoreLadder && j==count-1) c+=.84f;
                b.Plate(c-.48f,y+1.76f,.96f,.115f,-.52f,0x3e403d);
                b.Rect(c-.38f,y+1.767f,.76f,.046f,-.552f,power?0xffde9c:0x8c4c30);
                b.Rect(c-.32f,y+1.774f,.64f,.026f,-.56f,power?0xfff8cc:0x8b5236);
            }
            if (!reserve) return;

            // Unfitted bays show structure, accessible trunking and mounting rails.
            // There are no fake machines, workstations or crates of ammunition.
            b.Rect(x+.12f,y+.62f,width-.24f,.17f,1.03f,0x1d2121);
            b.Rect(x+.12f,y+.66f,width-.24f,.023f,1.01f,0x827464);
            b.Rect(x+.12f,y+.71f,width-.24f,.022f,1.01f,0x605745);
            for(int j=0;j<4;j++)
            {
                float u=x+.34f+j*.72f;
                b.Plate(u,y+.19f,.065f,1.45f,.85f,0x484d49,.013f);
                b.Rect(u-.023f,y+.62f,.112f,.16f,.74f,0x545450);
            }
            int sign = (int)(x+y)%2==0?1:-1;
            for(int j=0;j<12;j++)
            {
                float a=j/12f,d=(j+1)/12f;
                float offset = .15f*sign;
                b.Line(x+.1f+2.8f*a,y+1.7f-.35f*4*a*(1-a)+offset*a,
                    x+.1f+2.8f*d,y+1.7f-.35f*4*d*(1-d)+offset*d,.032f,.53f,Ink);
            }
            for(int j=0;j<5;j++)
                b.Line(x+.18f+.13f*j,y+.23f,x+.26f+.13f*j,y+.32f,.048f,.76f,0xb18648);
        }

        private static void Rail(ShowcaseBatch b,float x,float y,float w)
        {
            b.Plate(x,y-.092f,w,.184f,-.86f,0x373c39,.027f,1.9f);
            b.Rect(x,y-.036f,w,.056f,-.89f,0x1d2121);
            b.Rect(x,y+.058f,w,.019f,-.91f,0x787568);
            for(float t=.16f;t<w-.05f;t+=.42f)
                b.Disc(x+t,y,.024f,.024f,-.925f,0x818073,8);
        }

        private static void EndCap(ShowcaseBatch b,float x,float y)
        {
            b.Plate(x-.076f,y,.152f,2f,-.9f,0x303735,.028f,2.15f);
            b.Rect(x-.03f,y,.06f,2f,-.94f,0x171a1a);
        }

        private static void Partition(ShowcaseBatch b,float x,float y, ModulePassageState? state,bool power)
        {
            if (!state.HasValue) { EndCap(b,x,y); return; }
            b.Plate(x-.085f,y+1.28f,.17f,.72f,-.84f,0x454947,.026f,1.95f);
            b.Plate(x-.18f,y+1.22f,.36f,.112f,-.95f,0x5e6257,.018f);
            b.Plate(x-.12f,y+.08f,.24f,.046f,-.94f,0x5f655c,.014f);
            bool open = state.Value == ModulePassageState.Open;
            if(!open)
            {
                b.Plate(x-.082f,y+.11f,.164f,1.13f,-.78f,0x7d5741,.025f,1.8f);
                for (int n=0;n<6;n++)
                    b.Line(x-.063f,y+.18f+n*.167f,x+.063f,y+.27f+n*.167f,.051f,-.82f,Orange);
            }
            b.Rect(x-.077f,y+1.245f,.154f,.054f,-.99f,!power?0x676056:open?0x9fe0c1:0xff6937);
        }

        private static void Ladder(ShowcaseBatch b,float x,float y,float h,float z)
        {
            for(int k=-1;k<=1;k+=2)
            {
                b.Plate(x+k*.192f-.024f,y,.048f,h,z,0x877051,.013f);
                b.Rect(x+k*.192f-.022f,y,.011f,h,z-.015f,0xceab68);
            }
            for(float i=.104f;i<h-.05f;i+=.157f)
                b.Plate(x-.181f,y+i,.362f,.035f,z-.022f,0xaf9e79,.01f);
        }

        private static void Barricade(ShowcaseBatch b,float x,float y)
        {
            b.Plate(x-.33f,y-.071f,.66f,.142f,-.96f,0x622b22);
            for(int j=0;j<4;j++)
                b.Line(x-.29f+j*.15f,y-.055f,x-.22f+j*.15f,y+.055f,.065f,-1.04f,0xf0873b);
            b.Line(x-.21f,y+.17f,x+.21f,y+.59f,.087f,-1.08f,0xff6538);
            b.Line(x+.21f,y+.17f,x-.21f,y+.59f,.087f,-1.08f,0xff6538);
        }

        // The small demonstrations have a stationary car. Switching the projection
        // does not rebuild rooms, reset a walking preview, or replay a battle report.
        internal sealed class ShaftDisplay
        {
            private GameObject _shaft, _wall;
            private float _left;
            internal bool Cutaway { get; private set; } = true;

            internal void Bind(Transform parent, ModuleInstance module, Material steel, bool powered)
            {
                _left = module.Position.X * 3f;
                float bottom = module.Position.Deck * 2f;
                int decks = module.Definition.Size.Height;
                var section = new ShowcaseBatch();
                Shaft(section, _left, bottom, decks * 2f, powered);
                _shaft = section.Finish(parent, "Cargo shaft section", steel);
                _wall = new GameObject("Cargo shaft facade");
                _wall.transform.SetParent(parent, false);
                ShowcaseExterior.LandingDoors(_wall.transform, _left, bottom, decks, steel, powered);
                Show(Cutaway);
            }

            internal void Show(bool cutaway)
            {
                Cutaway = cutaway;
                if (_shaft) _shaft.SetActive(cutaway);
                if (_wall) _wall.SetActive(!cutaway);
            }

            internal void Project(SpriteRenderer person, float x, bool vertical)
            {
                bool inside = _shaft && CargoShaftProjection.Inside(x, _left, _left + 3f);
                person.enabled = !inside || !vertical || Cutaway;
                var color = person.color;
                color.a = CargoShaftProjection.Opacity(Cutaway, inside && !vertical);
                person.color = color;
            }
        }

        private static void Shaft(ShowcaseBatch b,float x,float y,float h,bool power)
        {
            b.Rect(x,y,3,h,1.55f,0x191f20);
            for(int j=0;j<7;j++)
            {
                float u=x+.16f+.45f*j;
                b.Plate(u,y,.08f,h,1.34f,0x353934);
                for(float a=.3f;a<h;a+=.47f)
                    b.Rect(u-.023f,y+a,.126f,.13f,1.28f,0x50504a);
            }
            const float axis = 3f * CargoShaftProjection.LadderAxis;
            Ladder(b,x+1.5f-axis,y+.13f,h-.28f,.58f);
            Ladder(b,x+1.5f+axis,y+.13f,h-.28f,.58f);
            for(int j=0;j<4;j++)
                b.Rect(x+1.34f+j*.10f,y,.036f,h,.68f,0x928369);
            for(int j=0;j<2;j++)
            {
                float u=x+.76f+1.45f*j;
                b.Plate(u,y,.095f,h,.27f,0x756d59);
                b.Disc(u+.052f,y+h-.23f,.169f,.169f,.14f,0x665442,18);
                b.Disc(u+.052f,y+h-.23f,.091f,.091f,.1f,0xb69555,14);
            }
            float cy=y+.17f;
            b.Plate(x+.32f,cy,2.36f,1.52f,-.63f,0x605948,.063f,.8f);
            b.Plate(x+.44f,cy+.15f,2.12f,1.15f,-.72f,0x292e2d);
            for(int j=0;j<12;j++)
                b.Rect(x+.49f+j*.18f,cy+.17f,.063f,1.11f,-.78f,0x51534b);
            for(int j=0;j<14;j++)
                b.Line(x+.44f+j*.151f,cy+1.37f,x+.53f+j*.151f,cy+1.49f,.07f,-.82f,0xd7a24f);
            for(float a=y+1.9f;a<y+h;a+=2f)
                b.Rect(x+1.23f,a-.1f,.54f,.047f,-.6f,power?0xffcc79:0x493832);
        }
    }
}
