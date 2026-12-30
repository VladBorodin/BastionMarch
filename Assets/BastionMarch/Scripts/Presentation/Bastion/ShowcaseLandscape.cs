using UnityEngine;
using Random = System.Random;

namespace BastionMarch.Presentation.Bastions
{
    // Decorative silhouettes only. The test range has no obstacles or additional targets.
    internal static class ShowcaseLandscape
    {
        internal static Transform Build(Transform root, Material atmosphere, Material paint, bool moving = false)
        {
            var backdrop = new ShowcaseBatch();
            backdrop.Rect(-180,-92,400,200,42,0xffffff);
            var far = backdrop.Finish(root,"Overcast",atmosphere).transform;
            var skyline = new ShowcaseBatch();
            var rand = new Random(33125);
            float R(float min, float max) => min + (max-min)*(float)rand.NextDouble();
            const int haze = 0xb2a58b;
            const int shadow = 0x918c78;
            const int iron = 0x777967;
            for (float x=-36;x<82;x+=R(.65f,3.8f))
            {
                float w = R(.7f,4.8f);
                float y = .4f + R(.09f,1.3f);
                int tone = rand.Next(4) == 1 ? 0xb8a98d : 0xaca28a;
                skyline.Rect(x,.28f,w,y-.28f,34,tone);
                skyline.Rect(x+.3f,y,w*.2f,.15f,34,tone);
                skyline.Triangle(x,y,x+w*.75f,y+.35f,x+w,y,34,tone);
                if (rand.Next(2) == 1)
                    skyline.Rect(x+.37f,y,.065f,R(.6f,2),34,tone);
            }
            // Grouped process stacks, catwalks and hard-edged concrete hoppers.
            void Mill(float x,float height,float z,int color)
            {
                float w = height*.088f;
                skyline.Rect(x,.26f,w,height,z,color);
                skyline.Rect(x-.021f,height+.16f,w+.042f,.1f,z-.02f,color);
                skyline.Rect(x-.01f,height*.73f,w+.02f,w*.61f,z-.04f,haze);
                skyline.Rect(x-.08f,height*.52f,w+.16f,.059f,z-.04f,color);
                for (int j=0;j<5;j++)
                    skyline.Line(x-.04f,height*.52f+j*.14f,x+w*.5f,height*.52f+j*.14f,.02f,z,color);
                skyline.Rect(x-1.42f,.26f,1.6f,height*.26f,z-.07f,color);
                skyline.Rect(x-1.23f,height*.26f,.8f,.44f,z-.08f,color);
                skyline.Line(x-2.67f,.55f,x+.06f,height*.48f,.10f,z-.08f,color);
                skyline.Line(x-2.67f,.70f,x+.06f,height*.48f+.15f,.025f,z-.08f,color);
            }
            Mill(-2.2f,4.5f,30,shadow);
            Mill(-.95f,3.7f,30,shadow);
            Mill(2.2f,2.2f,30,haze);
            Mill(36.8f,3.2f,30,shadow);
            Mill(38.45f,5.25f,30,shadow);
            Mill(39.16f,5.07f,30,shadow);
            Mill(44,3.6f,30,shadow);
            Mill(50,5.2f,30,shadow);
            // Power pylons carry a pair of sagging conductors beyond the range.
            void Mast(float x, float y)
            {
                skyline.Line(x-.27f,.3f,x,y,.065f,26,iron);
                skyline.Line(x+.27f,.3f,x,y,.065f,26,iron);
                for (int j=1;j<10;j++)
                {
                    float d = (1-j*.1f)*.27f;
                    skyline.Line(x-d,y*j*.1f,x+d,y*(j+1)*.1f,.036f,26,iron);
                    skyline.Line(x+d,y*j*.1f,x-d,y*(j+1)*.1f,.036f,26,iron);
                }
                for (int j=0;j<2;j++)
                {
                    float y2 = y-.34f-j*.44f;
                    skyline.Rect(x-.57f,y2,1.14f,.061f,26,iron);
                    skyline.Line(x-.56f,y2,x,y2+.26f,.032f,26,iron);
                    skyline.Line(x+.56f,y2,x,y2+.26f,.032f,26,iron);
                }
            }
            void Wire(float x,float y,float end,float top)
            {
                for (int wire=0;wire<2;wire++)
                {
                    float H(float t) => Mathf.Lerp(y,top,t)-4*t*(1-t)*(1.2f+wire*.24f)-.34f-wire*.44f;
                    for (int j=0;j<32;j++)
                    {
                        float a=j/32f,b=(j+1)/32f;
                        skyline.Line(Mathf.Lerp(x,end,a),H(a),Mathf.Lerp(x,end,b),H(b),.036f,25,shadow);
                    }
                }
            }
            Mast(2.1f, 4.65f);
            Mast(17.4f, 5.6f);
            Mast(32.4f, 5.85f);
            Mast(43.1f, 4.65f);
            Wire(-11,6,2.1f,4.65f);
            Wire(2.1f,4.65f,17.4f,5.6f);
            Wire(17.4f,5.6f,32.4f,5.85f);
            Wire(32.4f,5.85f,43.1f,4.65f);
            Wire(43.1f,4.65f,55,7);
            skyline.Finish(far,"Ore processing district",paint);
            if (moving) return far;

            var ground = new ShowcaseBatch();
            for(int j=0;j<1900;j++)
            {
                float x = R(-20,60);
                float y = R(-11,.3f);
                float w = R(.014f,.16f);
                float h = w*R(.12f,.33f);
                int tone = y > -2 ? 0x756953 : y > -4 ? 0x574e40 : 0x37332d;
                ground.Triangle(x,y,x+w*.76f,y+h,x+w,y,11,tone);
                if (j%3==0)
                    ground.Line(x,y-.01f,x+w*1.6f,y-.01f,h*.65f,11,tone);
            }
            // Track impressions and the worn edge of the service road.
            for(float x=-14;x<35;x+=.31f)
            {
                float depth = R(.055f,.098f);
                float y = -1.57f+R(-.024f,.024f);
                int shade = x < .4f ? 0x64513d : 0x393026;
                ground.Line(x-.09f,y,x+.047f,y-.21f,depth,8,shade);
                ground.Line(x+.047f,y-.21f,x+.12f,y-.32f,depth*.81f,8,shade);
                ground.Line(x+.12f,y-.32f,x+.19f,y-.33f,.027f,8,0x736047);
            }
            for(float x=-19;x<56;x+=2.66f)
            {
                float y=-3.72f+R(-.012f,.012f);
                ground.Line(x,y,x+1.6f,y,.084f,9,0x94815a);
                for(int j=0;j<10;j++)
                {
                    float a=R(x,x+1.6f);
                    ground.Rect(a,y-.04f,R(.018f,.09f),R(.012f,.085f),8.95f,0x625746);
                }
            }
            // The broad contact shadow is in the ground shader. Two narrow bands touch the tracks.
            ground.Disc(7.5f,-1.54f,7.88f,.183f,4,0x1d1b18,36);
            ground.Disc(27,-1.54f,9.36f,.183f,4,0x1d1b18,36);
            for (float x=-21;x<60;x+=4.13f)
            {
                ground.Rect(x,-5.7f,.18f,1.01f,-5.2f,0x302e28);
                ground.Rect(x,-5,.18f,.18f,-5.25f,0xae7740);
                ground.Rect(x,-5.76f,.42f,.09f,-5.25f,0x292621);
                ground.Line(x+.1f,-4.96f,x+4.23f,-4.96f,.062f,-5.3f,0x39362f);
                ground.Line(x+.1f,-5.27f,x+4.23f,-5.27f,.033f,-5.3f,0x39362f);
            }
            ground.Finish(root,"Quarry road",paint);
            return far;
        }
    }
}
