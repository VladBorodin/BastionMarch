using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OpBlueprint
    {
        // A wide bay takes one duty team per deck. A two-deck installation
        // is installed as a whole, with separate doors, damage and access
        // checks on each deck. No extra vertical passage is implied.
        public static bool SupportsBlock(char key,int width,int height)
        {
            if(height==2) return width==2 && "FGMWHQIEZ".Contains(key);
            if(height!=1 || width<1 || width>4) return false;
            return "FGMCORVBPWHQK".Contains(key) || width<=2 && key is 'I' or 'E' or 'Z';
        }

        public OpPart Part(char key,int width,int height)
        {
            if(width==0 && height==0) return Part(key);
            if(!SupportsBlock(key,width,height)) throw new ArgumentException("Unsupported bay size.");
            return new OpPart(Part(key),width,height);
        }

        // D3 already encodes wide service rooms through the seams. D5 only
        // adds lower-left anchors where old plans cannot express the size:
        // 1 for a double specialist post, 2 for a two-deck assembly.
        internal string Blocks { get; }

        private string NormalizeBlocks(string input)
        {
            if(!Modern || input==null || input.Length!=Width*Height) return "";
            char[] map=null;
            for(int i=0;i<input.Length;i++)
            {
                if(input[i] is not ('1' or '2')) continue;
                int x=i%Width,y=i/Width,h=input[i]-'0';
                if(x+2>Width || y+h>Height || y>0 && map?[i-Width]=='2') continue;
                char key=Rows[y][x];
                if(!SupportsBlock(key,2,h) || h==1 && SpanLimit(key)!=1) continue;
                if(!Pair(x,y,key) || h==2 && !Pair(x,y+1,key)) continue;
                map??=new string('0',Width*Height).ToCharArray();
                map[i]=input[i];
            }
            return map==null ? "" : new string(map);
        }

        private bool Pair(int x,int y,char key)
        {
            string row=Rows[y];
            return row[x]==key && row[x+1]==key && !Seam(x+1,y) &&
                (x==0 || row[x-1]!=key || Seam(x,y)) &&
                (x+2==Width || row[x+2]!=key || Seam(x+2,y));
        }

        internal bool TryBlock(int x,int y,out (int X,int Y,int Width,int Height) box)
        {
            box=default;
            if(Blocks.Length==0) return false;
            for(int d=y;d>=0 && d>=y-1;d--)
            for(int i=x;i>=0 && i>=x-1;i--)
            {
                int h=Blocks[d*Width+i]-'0';
                if(d+h<=y) continue;
                box=(i,d,2,h);
                return true;
            }
            return false;
        }
    }

    public sealed partial class OperationDraft
    {
        public OpBlueprint SystemBlock(int x,int y,char key,int width,int height) =>
            SystemStroke(x,y,x,y,key,width,height);

        public OpBlueprint SystemStroke(int x0,int y0,int x1,int y1,char key,int width,int height)
        {
            if(!Current.Modern || !Inside(x0,y0) || !Inside(x1,y1) ||
                !OpBlueprint.SupportsBlock(key,width,height)) return Current;
            // Keep the original freehand stroke on a one-cell brush.
            return width==1 ? Stroke(x0,y0,x1,y1,key) : Outfit(x0,y0,x1,y1,key,width,levels:height);
        }
    }
}
