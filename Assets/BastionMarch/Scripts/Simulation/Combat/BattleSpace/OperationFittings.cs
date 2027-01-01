using System;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationDraft
    {
        private OpBlueprint Replace(string[] rows,uint[] seams,string bearings=null,string blocks=null)=>
            new(Current.Frame,rows,Current.Armor,Current.BowWeapon,Current.Paint,Current.Marking,true,seams,
                bearings ?? Current.Bearings,blocks ?? Current.Blocks);

        public OpBlueprint FrameRect(int x0,int y0,int x1,int y1,bool erase=false)
        {
            if(!Inside(x0,y0) || !Inside(x1,y1)) return Current;
            var rows=Current.Rows.ToArray();
            for(int y=Math.Min(y0,y1);y<=Math.Max(y0,y1);y++)
            {
                var cells=rows[y].ToCharArray();
                for(int x=Math.Min(x0,x1);x<=Math.Max(x0,x1);x++)
                    if(cells[x]==(erase ? 'X' : '.')) cells[x]=erase ? '.' : 'X';
                rows[y]=new string(cells);
            }
            return Replace(rows,Current.Dividers.ToArray());
        }

        // A damaged or imported draft may contain only part of a vertical
        // module. Never move or remove an unrelated bay inside its bounds.
        private bool Intact((int X,int Y,int Width,int Height) box,char key)
        {
            for(int d=box.Y;d<box.Y+box.Height;d++)
            for(int i=box.X;i<box.X+box.Width;i++)
                if(Current.Rows[d][i]!=key || Current.Footprint(i,d)!=box) return false;
            return true;
        }

        // A single action always handles the whole installation. Removing a
        // fitting exposes its floor. Cutting the hull is a separate tool.
        public OpBlueprint Dismantle(int x,int y)
        {
            var p=Current;
            if(!Inside(x,y) || p.Rows[y][x] is '.' or 'X') return p;
            var box=p.Footprint(x,y);
            if(!Intact(box,p.Rows[y][x])) return p;
            string[] rows=p.Rows.ToArray();
            for(int d=box.Y;d<box.Y+box.Height;d++)
                rows[d]=rows[d].Remove(box.X,box.Width).Insert(box.X,new string('X',box.Width));
            return new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon,p.Paint,p.Marking,p.Modern,p.Dividers,p.Bearings,p.Blocks);
        }

        public OpBlueprint Shield(int x,int y,int width)
        {
            if(width is not (1 or 2 or 4) || !Inside(x,y) || x+width>OpBlueprint.Width) return Current;
            return Outfit(x,y,x+width-1,y,'J',width);
        }

        private OpBlueprint Outfit(int x0,int y0,int x1,int y1,char key,int unit=0,OpSector bearing=OpSector.Auto,
            int levels=1)
        {
            if(key=='X') return FrameRect(x0,y0,x1,y1);
            if(key=='.') return Dismantle(x0,y0);
            if(!OpBlueprint.Keys.Contains(key) && !OpBlueprint.NewKeys.Contains(key)) return Current;
            var p=Current.Upgrade();
            int left=Math.Min(x0,x1),right=Math.Max(x0,x1),bottom=Math.Min(y0,y1),top=Math.Max(y0,y1);
            var part=p.Part(key);
            int w=unit==0 ? part.Width : unit, h=unit==0 ? part.Height : levels;
            if(key=='S')
            {
                if(left!=right || !p.CanMount(left,bottom,key) || top>=p.DeckCount) return Current;
                bottom=0;
                h=p.DeckCount;
                top=h-1;
            }
            bool fixedSize=unit!=0 || key is 'S' or 'D' or 'a' or 'x' or 'y' || OpWeapons.For(key)!=null;
            int xEnd=left+((right-left)/w+1)*w;
            int yEnd=bottom+((top-bottom)/h+1)*h;
            if(xEnd>OpBlueprint.Width || yEnd>OpBlueprint.Height) return Current;
            var rows=p.Rows.ToArray();
            var seams=p.Dividers.ToArray();
            if(bearing<OpSector.Auto || bearing>OpSector.Both) return Current;
            char[] map=bearing==OpSector.Auto || OpWeapons.For(key)?.Turret!=true ? null :
                (p.Bearings.Length==0 ? new string('0',OpBlueprint.Width*OpBlueprint.Height) : p.Bearings).ToCharArray();
            bool anchor=unit==2 && (levels==2 || p.SpanLimit(key)==1);
            char[] blocks=!anchor ? null :
                (p.Blocks.Length==0 ? new string('0',OpBlueprint.Width*OpBlueprint.Height) : p.Blocks).ToCharArray();
            for(int d=bottom;d<yEnd;d++)
            {
                var cells=rows[d].ToCharArray();
                for(int i=left;i<xEnd;i++)
                {
                    if(cells[i]!='X') return Current;
                    cells[i]=key;
                    if(map!=null && (i-left)%w==0) map[d*OpBlueprint.Width+i]=(char)('0'+(int)bearing);
                    if(blocks!=null && (i-left)%w==0 && (d-bottom)%h==0)
                        blocks[d*OpBlueprint.Width+i]=(char)('0'+h);
                    if(i==left || fixedSize && (i-left)%w==0) seams[d]|=1u<<i;
                }
                if(xEnd<OpBlueprint.Width) seams[d]|=1u<<xEnd;
                rows[d]=new string(cells);
            }
            return Replace(rows,seams,map==null ? null : new string(map),blocks==null ? null : new string(blocks));
        }

        private OpBlueprint Relocate(int x,int y,int toX,int toY,bool copy)
        {
            var p=Current;
            var key=p.Rows[y][x];
            if(key is '.' or 'X') return p;
            var source=p.Footprint(x,y);
            int a=toX-x+source.X,b=key=='S' ? source.Y : toY-y+source.Y;
            if(!Inside(a,b) || !Inside(a+source.Width-1,b+source.Height-1)) return p;
            if(Math.Abs(a-source.X)<source.Width && Math.Abs(b-source.Y)<source.Height) return p;
            if(!Intact(source,key)) return p;
            char other=p.Rows[b][a];
            if(other!='X' && (copy || other=='.' ||
                !Intact((a,b,source.Width,source.Height),other))) return p;
            var rows=p.Rows.ToArray();
            var seams=p.Dividers.ToArray();
            void Put(int left,int d,char value)
            {
                rows[d]=rows[d].Remove(left,source.Width).Insert(left,new string(value,source.Width));
                if(value=='X') return;
                seams[d]|=1u<<left;
                if(left+source.Width<OpBlueprint.Width) seams[d]|=1u<<(left+source.Width);
            }
            for(int i=0;i<source.Height;i++)
            {
                if(p.Rows[b+i].Substring(a,source.Width).Any(k=>k!=other)) return p;
                if(!copy) Put(source.X,source.Y+i,other);
                Put(a,b+i,key);
            }
            string TransferAnchor(string state)
            {
                if(state.Length==0) return state;
                var map=state.ToCharArray();
                int from=source.Y*OpBlueprint.Width+source.X,to=b*OpBlueprint.Width+a;
                map[to]=state[from];
                if(!copy) map[from]=state[to];
                return new string(map);
            }
            return Replace(rows,seams,TransferAnchor(p.Bearings),TransferAnchor(p.Blocks));
        }
    }
}
