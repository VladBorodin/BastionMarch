using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private readonly Dictionary<int,GarageDoor> _gates=new();

        internal static float Opening(OpLanding ramp,float progress)=>ramp.Stage switch
        {
            OpLandingStage.Opening=>Mathf.SmoothStep(0,1,progress),
            OpLandingStage.Open=>1,
            OpLandingStage.Closing=>Mathf.SmoothStep(1,0,progress),
            _=>0
        };

        // This is the same bay the fleet removed its vehicle from. No
        // animation clock of its own, including during pause and reload.
        private void Doors(bool cut,float clearance,float progress)
        {
            if(!_owner || !_hull.FieldOps) return;
            var ramp=_hull.Landing;
            foreach(var room in _hull.Rooms)
            {
                if(room.Role!=OpRole.Hangar) continue;
                if(!_gates.TryGetValue(room.Id,out var gate))
                    _gates[room.Id]=gate=new GarageDoor(Root,_steel,room);
                gate.Sample(cut,clearance,ramp.Room==room.Id ? Opening(ramp,progress) : 0);
            }
        }

        private sealed class GarageDoor
        {
            private readonly Transform _front,_leaf,_apron,_signal;
            private readonly float _floor;
            internal GarageDoor(Transform hull,Material steel,OpRoom bay)
            {
                _floor=(float)bay.Min.Y;
                float w=bay.Width*3-.19f;
                _front=Node(hull,"Motor pool doors");
                _front.localPosition=new Vector3((float)bay.Center.X,_floor,-3.04f);
                var b=new ShowcaseBatch();
                b.Plate(-w/2,-.04f,w,2.01f,0,0x353934);
                b.Rect(-w/2+.11f,.05f,w-.22f,1.79f,-.04f,0x151d1c);
                b.Plate(-w/2+.108f,1.712f,w-.216f,.212f,-.194f,0x5e6257,.048f);
                b.Rect(-w/2+.216f,1.77f,w-.432f,.072f,-.204f,0xbd7539);
                for(int i=0;i<2;i++)
                {
                    float sign=i==0 ? -1 : 1;
                    float x=sign*(w/2-.073f);
                    b.Plate(x-.076f,-.01f,.152f,1.94f,-.18f,0x636654);
                    b.Plate(x-.142f,.098f,.284f,.376f,-.219f,0x55584d);
                    b.Rect(x-.117f,.193f,.234f,.071f,-.228f,0xd18d42);
                    b.Plate(x-sign*.23f-.228f,1.694f,.456f,.262f,-.221f,0x353933);
                    b.Rect(x-sign*.23f-.154f,1.754f,.308f,.142f,-.232f,0x202827);
                    for(int j=0;j<4;j++)
                    {
                        float y=.426f+.366f*j;
                        b.Plate(x-.102f,y-.087f,.204f,.174f,-.252f,0x383d37);
                        b.Disc(x,y,.056f,.056f,-.267f,0x969184,8);
                    }
                }
                b.Finish(_front,"Bay tracks",steel);
                b=new ShowcaseBatch();
                for(int i=0;i<8;i++)
                {
                    float y=-1.85f+.231f*i;
                    b.Plate(-w/2+.14f,y,w-.28f,.224f,-.125f,i%2==0 ? 0x4c5546 : 0x555f4c);
                    b.Rect(-w/2+.17f,y+.046f,w-.34f,.047f,-.142f,0x353b38);
                    b.Rect(-w/2+.17f,y+.17f,w-.34f,.018f,-.14f,0x899083);
                    // The straps travel with their own roller shutter.
                    for(int j=-1;j<=1;j+=2)
                    {
                        float x=j*(w/2-.423f);
                        b.Plate(x-.147f,y+.019f,.294f,.181f,-.15f,0x444942);
                        b.Disc(x,y+.107f,.037f,.037f,-.167f,0x9e9a87,8);
                    }
                }
                b.Rect(-w/2+.14f,-1.85f,w-.28f,.23f,-.15f,0x272d2a);
                for(float x=.25f-w/2;x<w/2-.43f;x+=.38f)
                    b.Line(x,-1.83f,x+.134f,-1.64f,.129f,-.16f,0xd8953d);
                _leaf=b.Finish(_front,"Roller shutter",steel).transform;
                _leaf.localPosition=new Vector3(0,1.87f,0);
                b=new ShowcaseBatch();
                b.Rect(-w/2,0,w,1,-.23f,0x353831);
                for(int i=0;i<10;i++)
                {
                    float y=.026f+.1f*i;
                    b.Rect(-w/2,y,w,.029f,-.24f,0x77776b);
                    b.Rect(-w/2,y+.029f,w,.018f,-.241f,0x1f2826);
                }
                for(int i=0;i<2;i++)
                {
                    float x=(i==0 ? -1 : 1)*(w/2-.137f);
                    b.Plate(x-.123f,0,.246f,1,-.27f,0x535851);
                    b.Rect(x-.05f,.036f,.1f,.913f,-.276f,0xe29b43);
                    b.Plate(x-.153f,.884f,.306f,.115f,-.28f,0x898573);
                }
                _apron=b.Finish(hull,"Loading apron",steel).transform;
                _apron.localPosition=_front.localPosition;
                b=new ShowcaseBatch();
                for(int i=0;i<2;i++)
                {
                    float x=(i==0 ? -1 : 1)*(w/2-.303f);
                    b.Rect(x-.125f,1.774f,.25f,.102f,-.252f,0x81dca2);
                    b.Rect(x-.12f,1.827f,.24f,.043f,-.259f,0xd6f4cc);
                }
                _signal=b.Finish(_front,"Exit signal",steel).transform;
            }

            internal void Sample(bool cut,float clearance,float open)
            {
                Visible(_front,!cut);
                Visible(_signal,open>.98f);
                _leaf.localScale=new Vector3(1,Mathf.Max(.035f,1-open*1.35f),1);
                if(Visible(_apron,open>.26f))
                {
                    float reach=Mathf.SmoothStep(0,1,(open-.26f)/.74f)*(_floor+clearance);
                    _apron.localPosition=_front.localPosition-Vector3.up*reach;
                    _apron.localScale=new Vector3(1,reach,1);
                }
            }
        }
    }
}
