using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // Commands are whole, immutable drawings. A pointer stroke can be previewed
    // without committing each hovered cell to the undo stack or the campaign.
    public sealed partial class OperationDraft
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
            OpBlueprint.Height),Current.Armor,Current.BowWeapon,Current.Paint,Current.Marking,Current.Modern);

        public OpBlueprint Configure(int armor,RangeWeapon weapon) =>
            new(Current.Frame,Current.Rows,armor,weapon,Current.Paint,Current.Marking,
                Current.Modern,Current.Dividers,Current.Bearings,Current.Blocks);

        public static bool Inside(int x,int y) => x>=0 && x<OpBlueprint.Width && y>=0 && y<OpBlueprint.Height;

        public OpBlueprint Paint(int x,int y,char key) => Stroke(x,y,x,y,key);

        // A rectangle of cells is especially useful for laying the keel.
        // Partial two-cell drives may be erased but cannot be stamped at an edge.
        public OpBlueprint Stroke(int x0,int y0,int x1,int y1,char key,OpSector bearing=OpSector.Auto)
        {
            var p=Current;
            if(!Inside(x0,y0) || !Inside(x1,y1)) return p;
            if(p.Modern || OpBlueprint.NewKeys.Contains(key))
                return Outfit(x0,y0,x1,y1,key,bearing:bearing);
            if(key!='.' && !OpBlueprint.Keys.Contains(key)) return p;
            if(key=='S')
            {
                if(x0!=x1) return p;
                int top=OpBlueprint.Height-1;
                while(top>0 && p.Rows[top].All(k=>k=='.')) top--;
                top=Math.Max(1,Math.Max(top,Math.Max(y0,y1)));
                // A click installs one complete shaft. Require an explicit
                // stroke over any equipment the player intends to replace.
                for(int d=0;d<=top;d++)
                    if((d<Math.Min(y0,y1) || d>Math.Max(y0,y1)) && p.Rows[d][x0] is not ('.' or 'X' or 'S'))
                        return p;
                y0=0;
                y1=top;
            }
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
            return new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon,p.Paint,p.Marking);
        }

        // Move/copy a complete bay, including multi-cell drives. An occupied
        // destination swaps equal areas on move. Copying is non-destructive.
        public OpBlueprint Transfer(int x,int y,int toX,int toY,bool copy)
        {
            var p=Current;
            if(!Inside(x,y) || !Inside(toX,toY)) return p;
            if(p.Modern) return Relocate(x,y,toX,toY,copy);
            char key=p.Rows[y][x];
            if(key=='.') return p;
            if(key=='S')
            {
                if(toX==x) return p;
                var column=p.Rows.ToArray();
                for(int d=0;d<column.Length;d++)
                {
                    if(column[d][x]!='S') continue;
                    if(column[d][toX]!='X') return p;
                    var cells=column[d].ToCharArray();
                    if(!copy) cells[x]='X';
                    cells[toX]='S';
                    column[d]=new string(cells);
                }
                return new OpBlueprint(p.Frame,column,p.Armor,p.BowWeapon,p.Paint,p.Marking);
            }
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
            if(other.Contains('S')) return p;
            if(copy && other.Any(k=>k!='.' && k!='X')) return p;
            if(!copy) rows[y]=rows[y].Remove(left,span).Insert(left,other);
            rows[toY]=rows[toY].Remove(dest,span).Insert(dest,new string(key,span));
            return new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon,p.Paint,p.Marking);
        }
    }

    // Same compact versioned format for the workshop shelves and the replay.
    // The check digit detects accidental file damage. It is not authentication.
    public static class OperationDrawing
    {
        public const int MaxBytes=1024;
        public static bool Same(OpBlueprint a,OpBlueprint b) =>
            ReferenceEquals(a,b) || a!=null && b!=null && a.Frame==b.Frame && a.Armor==b.Armor &&
            a.BowWeapon==b.BowWeapon && a.Paint==b.Paint && a.Marking==b.Marking &&
            a.Modern==b.Modern && a.Bearings==b.Bearings && a.Dividers.SequenceEqual(b.Dividers) &&
            a.Blocks==b.Blocks && a.Rows.SequenceEqual(b.Rows);

        public static string Write(OpBlueprint p)
        {
            if(p==null) throw new ArgumentNullException(nameof(p));
            string body=FormattableString.Invariant($"D1:{(int)p.Frame}:{p.Armor}:{(int)p.BowWeapon}:{string.Concat(p.Rows)}");
            if(p.Modern)
            {
                string seams=string.Concat(p.Dividers.Select(i=>i.ToString("X8",CultureInfo.InvariantCulture)));
                body=FormattableString.Invariant($"D3:{body.Substring(3)}:{p.Paint}:{p.Marking}:{seams}");
                if(p.Blocks.Length!=0) body="D5:"+body.Substring(3)+":"+p.Bearings+":"+p.Blocks;
                else if(p.Bearings.Length!=0) body="D4:"+body.Substring(3)+":"+p.Bearings;
            }
            else if(p.Paint!=0 || p.Marking.Length>0)
                body=FormattableString.Invariant($"D2:{body.Substring(3)}:{p.Paint}:{p.Marking}");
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
            if(string.IsNullOrEmpty(data) || data.Length>MaxBytes) return false;
            var v=data.Split(':');
            static bool Number(string s,out int result)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out result);
            bool sized=v[0]=="D5",oriented=sized || v[0]=="D4",modern=oriented || v[0]=="D3";
            bool decorated=modern || v[0]=="D2";
            var dividers=new uint[OpBlueprint.Height];
            if(modern)
            {
                if(v.Length!=(sized ? 11 : oriented ? 10 : 9) || v[7].Length!=8*dividers.Length) return false;
                for(int y=0;y<dividers.Length;y++)
                    if(!uint.TryParse(v[7].Substring(8*y,8),NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,out dividers[y])) return false;
            }
            int paint=0;
            if(decorated)
            {
                if(!modern && v.Length!=8 || !Number(v[5],out paint) || paint>=OpBlueprint.Finishes ||
                    v[6].Length>OpBlueprint.MarkingLimit || !v[6].All(OpBlueprint.Letter)) return false;
            }
            else if(v.Length!=6 || v[0]!="D1") return false;
            if(!Number(v[1],out int type) || type>(int)OpFrame.Gravity ||
                !Number(v[2],out int armor) || armor<OpBlueprint.MinArmor || armor>OpBlueprint.MaxArmor ||
                !Number(v[3],out int bow) || (RangeWeapon)bow is not (RangeWeapon.MachineGun or RangeWeapon.Laser or RangeWeapon.Plasma) ||
                v[4].Length!=OpBlueprint.Width*OpBlueprint.Height ||
                v[4].Any(c=>c!='.' && !OpBlueprint.Keys.Contains(c) && !(modern && OpBlueprint.NewKeys.Contains(c)))) return false;
            var rows=new string[OpBlueprint.Height];
            for(int y=0;y<rows.Length;y++) rows[y]=v[4].Substring(y*OpBlueprint.Width,OpBlueprint.Width);
            var candidate=new OpBlueprint((OpFrame)type,rows,armor,(RangeWeapon)bow,paint,decorated ? v[6] : "",
                modern,dividers,oriented ? v[8] : null,sized ? v[9] : null);
            if(Write(candidate)!=data) return false;
            design=candidate;
            return true;
        }
    }
}
