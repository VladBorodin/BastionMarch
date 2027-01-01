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
                b.Rect(-w/2+.14f,1.74f,w-.28f,.05f,-.06f,0xd18d42);
                for(int i=0;i<2;i++)
                {
                    float x=(i==0 ? -1 : 1)*(w/2-.07f);
                    b.Plate(x-.076f,-.01f,.152f,1.94f,-.18f,0x636654);
                    for(int j=0;j<5;j++) b.Disc(x,.16f+.39f*j,.03f,.03f,-.22f,0xa0a080);
                }
                b.Finish(_front,"Bay tracks",steel);
                b=new ShowcaseBatch();
                for(int i=0;i<8;i++)
                {
                    float y=-1.85f+.231f*i;
                    b.Plate(-w/2+.14f,y,w-.28f,.224f,-.125f,i%2==0 ? 0x4c5546 : 0x555f4c);
                    b.Rect(-w/2+.17f,y+.17f,w-.34f,.018f,-.14f,0x899083);
                }
                b.Rect(-w/2+.14f,-1.85f,w-.28f,.23f,-.15f,0x272d2a);
                for(float x=.25f-w/2;x<w/2-.43f;x+=.38f)
                    b.Line(x,-1.83f,x+.134f,-1.64f,.129f,-.16f,0xd8953d);
                _leaf=b.Finish(_front,"Roller shutter",steel).transform;
                _leaf.localPosition=new Vector3(0,1.87f,0);
                b=new ShowcaseBatch();
                b.Rect(-w/2,0,w,1,-.23f,0x353831);
                for(int i=0;i<10;i++) b.Rect(-w/2,.03f+.1f*i,w,.029f,-.24f,0x77776b);
                for(int i=0;i<2;i++) b.Rect((i==0 ? -1 : 1)*(w/2-.14f)-.055f,0,.11f,1,-.25f,0xe39c42);
                _apron=b.Finish(hull,"Loading apron",steel).transform;
                _apron.localPosition=_front.localPosition;
                b=new ShowcaseBatch();
                for(int i=0;i<2;i++) b.Rect((i==0 ? -1 : 1)*(w/2-.23f)-.09f,1.85f,.18f,.077f,-.2f,0xb6f38d);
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
