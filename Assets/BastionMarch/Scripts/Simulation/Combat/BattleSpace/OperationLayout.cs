using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // D3 still uses the original drawing board. Only a vertical seam between
    // adjacent equal letters needs additional information in a saved design.
    public sealed partial class OpBlueprint
    {
        public const string NewKeys="abcdefghijklmnopqrstuvwxy";
        public bool Modern { get; }
        internal bool Accepts(char key)=>Keys.Contains(key) || Modern && NewKeys.Contains(key);
        internal IReadOnlyList<uint> Dividers { get; }
        public OpBlueprint Upgrade()=>Modern ? this :
            new OpBlueprint(Frame,Rows,Armor,BowWeapon,Paint,Marking,true);

        public static OpBlueprint Exhibition(OpFrame frame)
        {
            if(frame==OpFrame.Tracked)
                return new OpBlueprint(frame,new[]
                {
                    "..DFFXXDXGGGDXXSBBKKDXMMMMDkk",
                    "...XJJXXWXXPPXXSVVHHXXLXXXUX",
                    ".....hXQQXCCCCXSXXXQQXXiXX",
                    ".......aXRXXOOXSXXXccX",
                    "..........AXTTXSXd"
                },48,RangeWeapon.Laser,3,"МАРШ",true);
            var original=Template(frame);
            var rows=original.Rows.ToArray();
            switch(frame)
            {
                case OpFrame.Walker:
                    rows[3]=rows[3].Replace("URASTTXU","dRASTTXU");
                    break;
                case OpFrame.Wheeled:
                    rows[1]=rows[1].Replace("HHHXXXX","HHHXXXb");
                    break;
                case OpFrame.Gravity:
                    rows[3]=rows[3].Replace("UAXSTT","UAXSff");
                    break;
            }
            return new OpBlueprint(frame,rows,original.Armor-4,original.BowWeapon,2,"",true);
        }

        public OpPart Part(char key)=>Modern && OpWeapons.For(key)!=null ? MountPart(key) : Part(key,Frame);
        private static OpPart MountPart(char key)
        {
            var spec=OpWeapons.For(key);
            return new OpPart(key,spec.Width,spec.MassKg,spec.Demand,spec.Height);
        }

        public bool Mandatory(char key)
        {
            if(key=='I') return !Rows.Any(row=>row.Contains('K'));
            if(!Required.Contains(key)) return false;
            if(key=='K' && Rows.Any(row=>row.Contains('I'))) return false;
            if(!Modern) return true;
            if(key is 'N' or 'T') return false;
            return key!='M' || Rows.Any(row=>row.Any(c=>OpWeapons.For(c,BowWeapon)?.Energy==false));
        }

        private static uint[] NormalizeDividers(string[] grid,IReadOnlyList<uint> input)
        {
            var result=new uint[Height];
            if(input==null) return result;
            for(int y=0;y<Height && y<input.Count;y++)
            for(int x=1;x<Width;x++)
                if(grid[y][x] is not ('.' or 'X') && grid[y][x]==grid[y][x-1])
                    result[y]|=input[y] & (1u<<x);
            return result;
        }

        internal int SpanLimit(char key)
        {
            if(key=='D') return Part('D').Width;
            if(Modern)
            {
                if(key=='x') return 2;
                if(key is 'a' or 'y') return 1;
                // Old continuous bow rooms retain their depth on upgrade.
                if(key!='N' && OpWeapons.For(key) is { } gun) return gun.Width;
            }
            return key is 'U' or 'S' or 'L' or 'I' or 'E' or 'Z' ? 1 : 4;
        }

        private bool Seam(int x,int y)=>(Dividers[y]&(1u<<x))!=0;

        public (int X,int Y,int Width,int Height) Footprint(int x,int y)
        {
            if(!OperationDraft.Inside(x,y)) return (-1,-1,0,0);
            char key=Rows[y][x];
            if(key=='.' || key=='X') return (x,y,1,1);
            if(TryBlock(x,y,out var block)) return block;
            int start=x;
            while(start>0 && Rows[y][start-1]==key && !Seam(start,y)) start--;
            int limit=SpanLimit(key);
            int left=start+((x-start)/limit)*limit;
            int end=left+1;
            while(end<Width && end-left<limit && Rows[y][end]==key && !Seam(end,y)) end++;
            int high=key=='S' ? Height : OpWeapons.For(key)?.Height ?? 1;
            if(high==1) return (left,y,end-left,1);
            int bottom=y;
            while(bottom>0 && Rows[bottom-1][x]==key) bottom--;
            bottom+=((y-bottom)/high)*high;
            int top=bottom+1;
            while(top<Height && top-bottom<high && Rows[top][x]==key) top++;
            return (left,bottom,end-left,top-bottom);
        }

        internal static bool Exterior(char key)=>key is 'A' or 'a' || OpWeapons.For(key)?.Bow==false;

        // The entire bearing surface must be exposed. A bow ray leaves the
        // actual forward face of this deck. Firing arcs are checked separately.
        internal bool OpenFace(int x,int y,int width,int height,char key)
        {
            if(x<0 || y<0 || x+width>Width || y+height>Height) return false;
            if(OpWeapons.For(key)?.Bow==true)
            {
                for(int i=x+width;i<Width;i++) if(Rows[y][i]!='.') return false;
            }
            else if(Exterior(key))
            {
                for(int d=y+height;d<Height;d++)
                    for(int i=x;i<x+width;i++) if(Rows[d][i]!='.') return false;
            }
            return true;
        }

        internal int DeckCount
        {
            get
            {
                int decks=Height;
                while(decks>0 && Rows[decks-1].All(c=>c=='.')) decks--;
                return decks;
            }
        }

        public bool CanMount(int x,int y,char key,int width=0,int height=0)
        {
            if(!OperationDraft.Inside(x,y) || !Accepts(key)) return false;
            if((width!=0 || height!=0) && (!Modern || !SupportsBlock(key,width,height))) return false;
            if(Modern && key=='S')
            {
                int decks=DeckCount;
                if(decks<2 || y>=decks) return false;
                for(int d=0;d<decks;d++) if(Rows[d][x]!='X') return false;
                return true;
            }
            var part=Part(key,width,height);
            if(!OpenFace(x,y,part.Width,part.Height,key)) return false;
            if(key is 'D' or 'K' && y!=0) return false;
            for(int d=y;d<y+part.Height;d++)
            for(int i=x;i<x+part.Width;i++)
                if(Rows[d][i]!='X') return false;
            return true;
        }
    }
}
