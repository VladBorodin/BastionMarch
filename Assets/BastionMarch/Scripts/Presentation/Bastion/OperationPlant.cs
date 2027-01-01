using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // The rotor is in front of its winding, behind the fixed bearing
        // and the safety cage. Do not turn a crop of the cage with the fan.
        internal static Transform Rotor(Transform parent, Material steel, bool fan, float radius, Vector2 axis)
        {
            var m = new Press();
            var cap = new Press();
            float r = radius;
            var z = Vector2.zero;
            int rim = fan ? 0x7d8983 : 0x9c895c;
            m.Turned(z, 40, (0,.026f,Ink),(.86f*r,.026f,fan?0x191f21:0x44332b),
                (.905f*r,.047f,Ink),(.963f*r,.062f,rim),(r,.04f,Shade));
            if (!fan)
            {
                // Inset copper windings are visible through the six spokes.
                for (int j=0; j<9; j++)
                {
                    float d = (.464f + j*.046f)*r;
                    m.Turned(z, 40, (d,.036f,Ink),(d+.014f*r,.045f,0x95623d),
                        (d+.023f*r,.048f,0xce935c),(d+.042f*r,.036f,0x562b1f));
                }
            }

            int count = fan ? 8 : 6;
            for (int j=0;j<count;j++)
            {
                float a = j*Mathf.PI*2/count;
                Vector2 Ray(float s,float turn) => Polar(a+turn)*(r*s);
                if (fan)
                {
                    m.Plate(.068f,0x616d66,.018f,.012f,Ray(.13f,-.21f),Ray(.8f,.14f),
                        Ray(.876f,.26f),Ray(.85f,.61f),Ray(.22f,.33f));
                    m.Bar(Ray(.18f,-.17f),Ray(.802f,.17f),.027f*r,.079f,rim);
                }
                else
                {
                    m.Plate(.079f,0x747452,.026f,.018f,Ray(.28f,-.35f),Ray(.925f,-.116f),
                        Ray(.925f,.116f),Ray(.28f,.35f));
                    m.Bar(Ray(.41f,-.13f),Ray(.85f,-.05f),.057f*r,.086f,Bare);
                    m.Stud(Ray(.82f,0).x,Ray(.82f,0).y,.107f,.035f*r);
                }
            }
            m.Turned(z, 32, (0,.081f,Steel),(.324f*r,.09f,Shade),(.361f*r,.094f,rim),(.393f*r,.07f,Ink));
            m.Bar(P(0,.288f*r),P(0,.362f*r),.051f*r,.098f,0xe7d2a7);
            if (fan)
            {
                // A fixed cage lets the eye distinguish rotation from vibration.
                for (int j=-4; j<=4; j++)
                {
                    float u=j*.197f*r, v=Mathf.Sqrt(r*r-u*u)*.94f;
                    cap.Bar(P(u,-v),P(u,v),.018f*r,.112f,0x494e47);
                    cap.Bar(P(-v,u),P(v,u),.018f*r,.118f,0x41463f);
                }
            }
            else
            {
                for (int side=-1;side<=1;side+=2)
                {
                    cap.Bar(P(0,-.05f*r),P(side*.574f*r,-.918f*r),.155f*r,.116f,0x635f48);
                    cap.Stud(side*.547f*r,-.879f*r,.149f,.051f*r);
                }
            }
            cap.Turned(z, 24, (0,.181f,Bare),(.108f*r,.181f,rim),
                (.18f*r,.163f,Moss),(.228f*r,.157f,Bare),(.26f*r,.142f,Ink));
            cap.Stud(0,0,.187f,.114f*r);

            Transform Attach(Press shape, string name)
            {
                shape.Mount(parent,name,steel);
                var part = parent.GetChild(parent.childCount-1);
                part.localPosition = axis;
                return part;
            }
            Attach(cap,fan ? "Ventilation guard" : "Generator guard");
            return Attach(m,fan ? "Ventilation fan" : "Generator flywheel");
        }
    }
}
