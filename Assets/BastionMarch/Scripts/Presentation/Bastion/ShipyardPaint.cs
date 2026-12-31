using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk
    {
        private RectTransform _paintBar,_namePanel;
        private bool _painting;
        private Keyboard _keyboard;
        private string _stencil;
        private bool _replace;

        private void BuildPainter()
        {
            _paintBar=Block(_root,"Paint rack",14,714,1246,80,Slate).rectTransform;
            int[] swatches={0x677957,0xb3935e,0x637787,0x9d5838,0x40513b,0xb29868};
            for(int i=0;i<OpBlueprint.Finishes;i++)
            {
                int n=i;
                string key="coat"+i;
                Add(_paintBar,key,14+139*i,14,132,52,()=>ApplyPaint(n,Current.Marking));
                var transform=_buttons[key].button.transform;
                _buttons[key].label.resizeTextMaxSize=16;
                Block(transform,"Sample",0,46,132,6,swatches[i]);
                if(i>=4)
                    for(int j=0;j<4;j++) Block(transform,"Stripe",8+j*32,46,14,6,i==4 ? 0x9c9b64 : 0x6b4529);
            }
            Add(_paintBar,"nameplate",853,14,378,52,BeginMark);

            _namePanel=Block(_root,"Lettering",0,0,1600,900,Ink).rectTransform;
            var shade=_namePanel.GetComponent<Image>();
            shade.raycastTarget=true;
            shade.color=new Color(0,0,0,.62f);
            var card=Block(_namePanel,"Stencil kit",481,292,638,316,Slate).rectTransform;
            Block(card,"Rule",0,0,638,4,Brass);
            Field(card,"markTitle",24,15,591,42,23,Brass,true);
            Field(card,"markHelp",24,59,590,59,18,Letter);
            Block(card,"Card",24,126,590,78,Ink);
            Field(card,"letters",37,132,562,65,33,Mint,true,TextAnchor.MiddleCenter);
            Add(card,"clearName",24,233,165,55,()=>{ _stencil=""; _replace=false; Echo(); });
            Add(card,"discardName",247,233,164,55,CancelMark);
            Add(card,"acceptName",422,233,193,55,AcceptMark);
            _namePanel.gameObject.SetActive(false);
        }

        private void UpdatePainter(bool valid)
        {
            _paintBar.gameObject.SetActive(_painting && _showModel);
            Key("paint",T("paint"),Face,valid);
            Key("paintView",T("paint"),_painting ? Mint : Face,valid);
            for(int i=0;i<OpBlueprint.Finishes;i++)
                Key("coat"+i,T("coat"+i),Current.Paint==i ? Brass : Face);
            Key("nameplate",T("nameplate",Current.Marking.Length>0 ? Current.Marking : "—"));
        }

        private void PaintPage(bool show)
        {
            _painting=show;
            if(show) Preview(0);
            else Refresh();
        }

        private void ApplyPaint(int finish,string label)
        {
            Change(Current.WithLivery(finish,label));
            Preview(0);
        }

        private void BeginMark()
        {
            _stencil=Current.Marking;
            _replace=true;
            _namePanel.gameObject.SetActive(true);
            Set("markTitle",T("markTitle"));
            Set("markHelp",T("markHelp",OpBlueprint.MarkingLimit));
            Key("clearName",T("clearName"));
            Key("acceptName",T("applyName"),Mint);
            Key("discardName",T("cancelName"));
            Bind(Keyboard.current);
            Echo();
        }

        private void Bind(Keyboard next)
        {
            if(_keyboard==next) return;
            if(_keyboard!=null) _keyboard.onTextInput-=LetterInput;
            _keyboard=next;
            if(next!=null) next.onTextInput+=LetterInput;
        }

        internal void CancelMark()
        {
            Bind(null);
            if(_namePanel) _namePanel.gameObject.SetActive(false);
        }

        private void AcceptMark()
        {
            CancelMark();
            ApplyPaint(Current.Paint,_stencil);
        }

        private void Echo()=>Set("letters",_stencil+(_replace && _stencil.Length>0 ? "" : "_"),_replace ? Brass : Mint);

        private void LetterInput(char c)
        {
            if(GameInput.Blocked) return;
            c=char.ToUpperInvariant(c);
            if(!OpBlueprint.Letter(c)) return;
            if(_replace) _stencil="";
            _replace=false;
            if(_stencil.Length<OpBlueprint.MarkingLimit) _stencil+=c;
            Echo();
        }

        private bool EditingMark(Keyboard kb)
        {
            if(!_namePanel.gameObject.activeSelf) return false;
            Bind(kb);
            if(kb==null) return true;
            if(kb.escapeKey.wasPressedThisFrame) CancelMark();
            else if(kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) AcceptMark();
            else if(kb.backspaceKey.wasPressedThisFrame)
            {
                if(_stencil.Length>0) _stencil=_stencil.Substring(0,_stencil.Length-1);
                _replace=false;
                Echo();
            }
            else if(kb.ctrlKey.isPressed && kb.vKey.wasPressedThisFrame)
            {
                foreach(char c in (GUIUtility.systemCopyBuffer ?? "").Take(96)) LetterInput(c);
            }
            return true;
        }
    }
}
