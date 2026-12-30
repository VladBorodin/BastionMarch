using BastionMarch.Simulation.Bastions;
using UnityEngine;
using Random = System.Random;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class FirstMarchLandscape
    {
        // Cable galleries on the far face of a collapsed industrial haul road.
        // Leave the opening clear at road height. The bed mesh clips the far wall.
        private static void Cutting(Transform parent, FirstMarchRoad road, Material material)
        {
            const float left = (float)ConvoyMobility.GapStart;
            const float right = left + (float)ConvoyMobility.GapWidth;
            const int dark = 0x292d2b, iron = 0x524c42, oxide = 0x845337, rim = 0xada07a;
            var b = new ShowcaseBatch();
            var rng = new Random(198);
            float top = (float)road.Height((decimal)((left+right)*.5f)) + 1.65f;
            for (int j=0;j<68;j++)
            {
                float y = top - j*.30f;
                int red = 110 - Mathf.Min(81,j*3);
                b.Rect(left-.1f,y-.31f,right-left+.2f,.32f,14.4f,red*65536+(red-5)*256+red-14);
                for (int k=0;k<8;k++)
                    b.Rect(left+(float)rng.NextDouble()*12,y-.2f, .01f*rng.Next(36,184),
                        .01f*rng.Next(2,7),14.32f,(red-9)*65536+(red-14)*256+red-21);
            }
            for (int j=0;j<6;j++)
            {
                float x = left+.8f+j*2.36f;
                b.Rect(x,top-18,.33f,18,14,dark);
                b.Rect(x,top-11,.048f,11,13.89f,iron);
                for (int k=0;k<5;k++)
                {
                    float y = top-k*3.1f;
                    b.Line(x+.1f,y-.19f,x+2.42f,y-3.1f,.15f,13.8f,dark);
                    b.Line(x+.06f,y-3.12f,x+2.48f,y-.2f,.13f,13.7f,dark);
                    b.Line(x+.1f,y-3.1f,x+2.47f,y-.22f,.024f,13.6f,iron);
                }
            }
            for (int j=0;j<3;j++)
            {
                float y = top-j*5.7f;
                b.Plate(left,y-.36f,right-left,.43f,13.4f,dark);
                b.Rect(left,y-.02f,right-left,.059f,13.3f,iron);
                for (int i=0;i<5;i++)
                {
                    float x = left+1.17f+i*2.86f;
                    b.Plate(x,y-.47f,.46f,.23f,13.1f,iron);
                    b.Rect(x+.06f,y-.44f,.34f,.09f,13,i%3==0 ? 0xfeb664 : 0xb37442);
                }
            }
            for(int side=-1;side<=1;side+=2)
            {
                int sign = -side;
                float edge = side == -1 ? left : right;
                float y = (float)road.Height((decimal)edge);
                float origin = side == -1 ? edge-1.42f : edge;
                b.Plate(origin,y-4.9f,1.42f,5.16f,4.2f,dark);
                b.Plate(origin+.12f,y-4.87f,1.18f,4.93f,4.1f,iron);
                for (int i=0;i<9;i++)
                {
                    float h = y-4.54f+i*.51f;
                    b.Line(origin+.19f,h,origin+1.19f,h+.24f,.22f,4,i%3==1?0xbd8034:dark);
                    b.Disc(origin+.14f,h,.061f,.061f,3.8f,rim);
                }
                for(int j=0;j<3;j++)
                {
                    float x = edge+sign*(.39f+.32f*j);
                    float length = .85f+1.57f*j;
                    b.Plate(x-.16f,y-13,.32f,12-length,11,iron);
                    b.Rect(x-.081f,y-12,.061f,11-length,10.8f,oxide);
                    b.Plate(x-.23f,y-1.18f-length,.46f,.17f,10.6f,dark);
                    for(int i=0;i<3;i++)
                    {
                        float a = x+sign*(.06f+i*.42f), h = y-length-.8f-i*.81f;
                        b.Line(a,h,a+sign*.44f,h-.85f,.088f,10.4f,dark);
                    }
                }
                // Loose ends of the broken cable tray on the near shoulder.
                b.Line(edge-3*sign,y-4.65f,edge,y-4.73f,.37f,-6.14f,dark);
                b.Line(edge-3*sign,y-4.55f,edge,y-4.62f,.067f,-6.2f,rim);
                for(int i=0;i<3;i++)
                {
                    float x = edge, h = y-4.73f;
                    for(int k=0;k<8+i*2;k++)
                    {
                        float a = x+sign*(.34f-k*.032f+i*.023f);
                        float next = h-.12f-.039f*k;
                        b.Line(x,h,a,next,.092f-i*.018f,-6.22f,i==0?oxide:dark);
                        x=a;
                        h=next;
                    }
                }
            }
            b.Finish(parent,"Collapsed causeway",material);
        }
    }
}
