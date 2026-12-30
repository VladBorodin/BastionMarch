using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static void ConvoyRoof(Press m, FirstMarchBattery battery, bool artillery = false)
        {
            static float Center(BastionExteriorAttachment fitting)
            {
                var zone = fitting.ContactBounds[0];
                return (float)(zone.MinX + zone.MaxX)*Pitch*.5f;
            }
            // Slotted parabolic reflector and feed horn on a braced pedestal.
            float r = Center(battery.Radar);
            m.Panel(r-.73f,8.35f,r+.73f,8.52f,1.52f,Coal,.048f);
            for (int side=-1;side<=1;side+=2)
            {
                m.Bar(P(r+.61f*side,8.43f),P(r-.16f,9.37f),.112f,1.37f,Steel,.026f);
                m.Bar(P(r-.62f+side*.18f,9.75f+side*.9f),P(r+.86f,10.36f),.035f,1.18f,Coal);
            }
            m.Panel(r-.27f,8.48f,r+.22f,9.32f,1.52f,Moss,.067f);
            m.Disk(r-.2f,9.37f,.24f,1.64f,Shade,16,.035f);
            m.Disk(r-.2f,9.37f,.114f,1.75f,Bare);
            Vector2 Dish(float u) => P(r-.7f+u*(u*.47f-.39f),9.83f+u+.15f*u*u);
            for (int j=0;j<14;j++)
            {
                float u = j/7f-1;
                Vector2 a = Dish(u), b = Dish(u+1/7f);
                m.Bar(a,b,.119f,1.62f,Steel,.025f);
                m.Bar(a,a+P(.19f,.069f),.056f,1.69f,Bare,.012f);
                if (j%3 == 0) m.Bar(a,P(r-.2f,9.37f),.056f,1.42f,Shade);
            }
            m.Bar(Dish(1),P(r+.86f,10.36f),.031f,1.37f,Coal);
            m.Bar(P(r+.66f,10.29f),P(r+1.04f,10.42f),.19f,1.61f,Rust,.025f);
            m.Bar(P(r+.78f,10.26f),P(r+.73f,10.42f),.075f,1.72f,Amber);

            // The long-gun mount traverses the conventional turret and
            // forward AA positions. The aft dish stays on its own footing.
            if (artillery) return;
            float c = Center(battery.RoofGun);
            bool remote = battery.RemoteTurret;
            int panel = remote ? Steel : Olive;
            float breech = c+(remote ? 1.52f : 1.97f);
            m.Panel(c-2.85f,8.1f,c+2.85f,8.35f,1.66f,Coal,.08f);
            m.Panel(c-2.46f,8.25f,c+2.46f,8.53f,1.74f,Steel,.081f);
            m.Studs(P(c-2.21f,8.34f),P(c+2.21f,8.34f),15,1.85f);
            float back = c-(remote ? 1.81f : 2.67f);
            m.Plate(1.86f,Shade,.85f,.081f,P(back,8.48f),P(back-.12f,9.26f),
                P(back+.33f,9.76f),P(breech-.42f,9.76f),P(breech+.62f,9.33f),
                P(breech+.49f,8.69f),P(breech-.26f,8.45f));
            m.Plate(1.96f,panel,.37f,.077f,P(back+.21f,8.63f),P(back+.09f,9.17f),
                P(back+.47f,9.61f),P(breech-.73f,9.61f),P(breech-.39f,8.64f));
            m.Panel(back+.44f,9.69f,c+.53f,9.88f,1.92f,Coal,.054f);
            m.Panel(back+.61f,9.81f,c+.37f,10.09f,1.99f,Steel,.078f);
            m.Panel(back+.44f,8.83f,back+1.52f,9.43f,2.1f,Shade,.067f);
            Slats(m,back+.56f,8.95f,back+1.4f,9.34f,2.19f,3);
            m.Studs(P(back+.36f,8.73f),P(breech-.52f,8.73f),10,2.12f);
            if (remote)
            {
                m.Disk(c+.23f,9.97f,.289f,2.13f,Shade,16,.032f);
                m.Disk(c+.23f,9.97f,.154f,2.21f,Ink);
                m.Disk(c+.23f,9.97f,.09f,2.29f,0x68ad99);
                m.Box(c+.18f,8.92f,c+.3f,9.42f,2.05f,Chalk);
                m.Box(c+.41f,8.92f,c+.53f,9.42f,2.05f,Chalk);
            }
            else
            {
                for (int i=0;i<5;i++)
                {
                    float x = back+.72f+.342f*i;
                    m.Box(x,9.85f,x+.224f,10.012f,2.12f,Ink);
                    m.Lamp(x+.02f,9.89f,x+.192f,9.955f,2.18f,Amber);
                }
                m.Panel(c-.75f,8.81f,c+.48f,9.47f,2.09f,Moss,.083f);
                m.Bar(P(c-.52f,9.09f),P(c+.18f,9.09f),.079f,2.16f,Bare,.019f);
                m.Panel(back+.46f,10.06f,c+.42f,10.235f,2.22f,Shade,.061f);
            }
            // The swept barrel clears the adjacent AA stand at its lowest elevation.
            Vector2 Axis(float d) => P(breech+d,9.24f+.163f*d);
            float end = remote ? 5.7f : 6.43f;
            m.Bar(Axis(0),Axis(end),.307f,1.39f,Coal,.052f);
            m.Bar(Axis(.16f),Axis(2.44f),.57f,1.52f,Steel,.091f);
            m.Bar(Axis(.08f)+P(0,.27f),Axis(1.54f)+P(0,.27f),.224f,1.64f,Shade,.042f);
            m.Bar(Axis(2.46f)+P(0,.071f),Axis(end)+P(0,.071f),.069f,1.55f,Bare);
            for(int i=0;i<4;i++)
                m.Bar(Axis(1.54f+i*.21f),Axis(1.63f+i*.21f),.61f,1.67f,Shade,.029f);
            m.Bar(Axis(3.1f),Axis(3.86f),.395f,1.68f,panel,.048f);
            m.Bar(Axis(end-.82f),Axis(end+.15f),.51f,1.73f,Steel,.052f);
            for(int i=0;i<4;i++)
            {
                float a = end-.68f+i*.18f;
                m.Bar(Axis(a),Axis(a+.089f),.285f,1.84f,Ink);
            }
            m.Disk(breech,9.14f,.54f,2.06f,Steel,20,.078f);
            m.Disk(breech,9.14f,.352f,2.17f,Coal,16,.06f);
            m.Disk(breech,9.14f,.223f,2.25f,Olive,12,.045f);
            float f = Center(battery.Flak);
            m.Panel(f-.68f,8.09f,f+.68f,8.32f,2.03f,Shade,.06f);
            m.Panel(f-.22f,8.24f,f+.2f,8.71f,2.14f,Steel,.047f);
            for (int i=0;i<2;i++)
            {
                float x = f+i*.16f;
                m.Bar(P(x-.27f,8.59f),P(x+.71f,9.15f),.106f,2.09f,Ink,.022f);
                m.Bar(P(x+.55f,9.06f),P(x+.75f,9.17f),.161f,2.15f,Bare,.031f);
            }
            m.Panel(f-.52f,8.49f,f+.32f,8.93f,2.21f,Moss,.082f);
            m.Disk(f,8.72f,.139f,2.29f,Coal);
            m.Box(f-.41f,8.55f,f-.32f,8.86f,2.26f,Ochre);
        }
    }
}
