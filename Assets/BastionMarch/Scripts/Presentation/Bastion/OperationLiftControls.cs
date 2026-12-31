using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private RectTransform _freight;
        private bool _liftPanel;
        private int _shaft;

        private void BuildLiftControls(RectTransform deck)
        {
            Add(_service,"openLift",829,107,224,45,()=>{ _liftPanel=true; _shaft=0; _game.Refresh(); });
            _freight=Slot(deck,"Vertical transport",22,88,1073,166);
            Block(_freight,"Deck",0,0,1073,164,Slate);
            Block(_freight,"Detail",0,0,3,164,Brass);
            Field(_freight,"liftState",18,4,1035,41,18,Letter,true);
            Add(_freight,"nextLift",18,53,133,45,()=>{ _shaft++; _game.Refresh(); });
            Add(_freight,"toRoof",158,53,251,45,()=>Freight(OpFreight.Tripod));
            Add(_freight,"toKeel",416,53,260,45,()=>Freight(OpFreight.Assault));
            Add(_freight,"stow",683,53,180,45,()=>Freight(OpFreight.Recall));
            Add(_freight,"closeLift",870,53,183,45,()=>{ _liftPanel=false; _game.Refresh(); });
            Field(_freight,"cargoNote",18,102,1037,54,17,Muted);
        }

        private void Freight(OpFreight cargo)
        {
            if(!_game.Planning || !Run.LiftOrder(_shaft,cargo)) return;
            if(cargo==OpFreight.Assault) _game.Plan.Course=0;
            _game.Notice=null;
            _game.Refresh();
        }

        private void UpdateLifts(bool plan)
        {
            var h=Run.Player;
            _buttons["openLift"].button.gameObject.SetActive(h.Lifts.Count>0);
            if(h.Lifts.Count==0) return;
            Key("openLift",T("cargo"),Brass);
            if(!_liftPanel) return;
            _shaft%=h.Lifts.Count;
            var lift=h.Lifts[_shaft];
            bool idle=lift.Stage==OpLiftStage.Idle;
            bool stalled=lift.Stalled || idle && !lift.Operable;
            var status=T(stalled ? "liftStopped" : "lift"+lift.Stage);
            Write("liftState",T("freight",_shaft+1,lift.Deck+1,h.Decks,status)+
                (h.Tripod!=null ? "     "+T("stand",h.Tripod.Loaded) : ""),stalled ? Fault : Letter);
            Key("nextLift",T("liftNo",_shaft+1),Face,h.Lifts.Count>1);
            Key("toRoof",T("toRoof"),lift.Load==OpFreight.Tripod ? Mint : Face,plan && lift.CanSend(OpFreight.Tripod));
            Key("toKeel",T("toKeel"),lift.Load==OpFreight.Assault ? Mint : Face,plan && lift.CanSend(OpFreight.Assault));
            Key("stow",T("liftRecall"),Face,plan && lift.CanSend(OpFreight.Recall));
            Key("closeLift",T("damageControl"),Brass);
            string hint=stalled ? "liftHelp" : !idle ? lift.OnGround ? "outsideHelp" : "cargoHelp" :
                h.Tripod!=null ? "standHelp" : lift.TripodCell<0 ? "roofHelp" :
                h.Find(OpRole.Assault)==null ? "footHelp" : "readyHelp";
            Write("cargoNote",T(hint));
        }
    }
}
