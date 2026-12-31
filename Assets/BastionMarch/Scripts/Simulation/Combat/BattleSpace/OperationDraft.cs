using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // Commands are whole, immutable drawings. A pointer stroke can be previewed
    // without committing each hovered cell to the undo stack or the campaign.
    public sealed class OperationDraft
    {
        private const int Limit=96;
        private readonly List<OpBlueprint> _versions=new();
        private int _index;
        public OpBlueprint Current => _versions[_index];
        public bool CanUndo => _index>0;
        public bool CanRedo => _index+1<_versions.Count;
        public OperationDraft(OpBlueprint initial) => _versions.Add(initial ?? throw new ArgumentNullException(nameof(initial)));

        public bool Undo()
        {
            if(!CanUndo) return false;
            _index--;
            return true;
        }

        public bool Redo()
        {
            if(!CanRedo) return false;
            _index++;
            return true;
        }

        public bool Commit(OpBlueprint next)
        {
            if(next==null || Current.Frame!=next.Frame || OperationDrawing.Same(Current,next)) return false;
            if(CanRedo) _versions.RemoveRange(_index+1,_versions.Count-_index-1);
            _versions.Add(next);
            if(_versions.Count>Limit) _versions.RemoveAt(0);
            else _index++;
            return true;
        }

        public OpBlueprint Blank() => new(Current.Frame,Enumerable.Repeat(new string('.',OpBlueprint.Width),
            OpBlueprint.Height),Current.Armor,Current.BowWeapon);

        public OpBlueprint Configure(int armor,RangeWeapon weapon) => new(Current.Frame,Current.Rows,armor,weapon);

        public static bool Inside(int x,int y) => x>=0 && x<OpBlueprint.Width && y>=0 && y<OpBlueprint.Height;

        public OpBlueprint Paint(int x,int y,char key) => Stroke(x,y,x,y,key);

        // A rectangle of cells is especially useful for laying the keel.
        // Partial two-cell drives may be erased but cannot be stamped at an edge.
        public OpBlueprint Stroke(int x0,int y0,int x1,int y1,char key)
        {
            var p=Current;
            if(!Inside(x0,y0) || !Inside(x1,y1) || key!='.' && !OpBlueprint.Keys.Contains(key)) return p;
            int width=key=='.' ? 1 : OpBlueprint.Part(key,p.Frame).Width;
            int left=Math.Min(x0,x1), right=Math.Max(x0,x1);
            if(left+width>OpBlueprint.Width) return p;
            var rows=p.Rows.ToArray();
            for(int y=Math.Min(y0,y1);y<=Math.Max(y0,y1);y++)
            {
                var cells=rows[y].ToCharArray();
                for(int x=left;x<=right && x+width<=cells.Length;x+=width)
                    for(int i=0;i<width;i++) cells[x+i]=key;
                rows[y]=new string(cells);
            }
            return new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon);
        }

        // Move/copy a complete bay, including multi-cell drives. An occupied
        // destination swaps equal areas on move. Copying is non-destructive.
        public OpBlueprint Transfer(int x,int y,int toX,int toY,bool copy)
        {
            var p=Current;
            if(!Inside(x,y) || !Inside(toX,toY)) return p;
            char key=p.Rows[y][x];
            if(key=='.') return p;
            int a=x,b=x+1;
            while(a>0 && p.Rows[y][a-1]==key) a--;
            while(b<OpBlueprint.Width && p.Rows[y][b]==key) b++;
            int limit=key=='D' ? OpBlueprint.Part(key,p.Frame).Width : key is 'U' or 'S' or 'L' or 'I' or 'E' or 'Z' ? 1 : 4;
            int left=a+((x-a)/limit)*limit, span=Math.Min(limit,b-left);
            int dest=toX-(x-left);
            if(dest<0 || dest+span>OpBlueprint.Width ||
                y==toY && dest<left+span && dest+span>left) return p;
            var rows=p.Rows.ToArray();
            string other=rows[toY].Substring(dest,span);
            if(copy && other.Any(k=>k!='.' && k!='X')) return p;
            if(!copy) rows[y]=rows[y].Remove(left,span).Insert(left,other);
            rows[toY]=rows[toY].Remove(dest,span).Insert(dest,new string(key,span));
            return new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon);
        }
    }

    // Same compact versioned format for the workshop shelves and the replay.
    // The check digit detects accidental file damage. It is not authentication.
    public static class OperationDrawing
    {
        public static bool Same(OpBlueprint a,OpBlueprint b) =>
            ReferenceEquals(a,b) || a!=null && b!=null && a.Frame==b.Frame && a.Armor==b.Armor &&
            a.BowWeapon==b.BowWeapon && a.Rows.SequenceEqual(b.Rows);

        public static string Write(OpBlueprint p)
        {
            if(p==null) throw new ArgumentNullException(nameof(p));
            string body=FormattableString.Invariant($"D1:{(int)p.Frame}:{p.Armor}:{(int)p.BowWeapon}:{string.Concat(p.Rows)}");
            return body+":"+Checksum(body.AsSpan());
        }

        internal static string Checksum(ReadOnlySpan<char> body)
        {
            uint check=0;
            foreach(char c in body) check=unchecked(check*31+c);
            return check.ToString("X8",CultureInfo.InvariantCulture);
        }

        public static bool Read(string data,out OpBlueprint design)
        {
            design=null;
            if(string.IsNullOrEmpty(data) || data.Length>240) return false;
            var v=data.Split(':');
            static bool Number(string s,out int result)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out result);
            if(v.Length!=6 || v[0]!="D1" || !Number(v[1],out int type) || type>(int)OpFrame.Gravity ||
                !Number(v[2],out int armor) || armor<OpBlueprint.MinArmor || armor>OpBlueprint.MaxArmor ||
                !Number(v[3],out int bow) || (RangeWeapon)bow is not (RangeWeapon.MachineGun or RangeWeapon.Laser or RangeWeapon.Plasma) ||
                v[4].Length!=OpBlueprint.Width*OpBlueprint.Height ||
                v[4].Any(c=>c!='.' && !OpBlueprint.Keys.Contains(c))) return false;
            var rows=new string[OpBlueprint.Height];
            for(int y=0;y<rows.Length;y++) rows[y]=v[4].Substring(y*OpBlueprint.Width,OpBlueprint.Width);
            var candidate=new OpBlueprint((OpFrame)type,rows,armor,(RangeWeapon)bow);
            if(Write(candidate)!=data) return false;
            design=candidate;
            return true;
        }
    }
}
