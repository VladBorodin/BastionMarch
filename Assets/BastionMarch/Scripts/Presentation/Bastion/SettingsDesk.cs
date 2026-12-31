using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed class SettingsDesk : RangeInstruments
    {
        private const int Rows=8;
        private static readonly string[] Tabs={"controls","interface","game","graphics"};
        private static readonly string[][] Sections={
            Array.Empty<string>(),
            new[]{"language","scale","hints","damage"},
            new[]{"autoPause","speed","zoom","pan"},
            new[]{"effects","quality","fps","mode","resolution"}
        };
        private readonly Text[] _names=new Text[Rows];
        private readonly Text[] _scopes=new Text[Rows];
        private static readonly CommandScope[] Scopes=(CommandScope[])Enum.GetValues(typeof(CommandScope));
        private readonly RectTransform[] _rows=new RectTransform[Rows];
        private readonly Text _footer,_page,_heading,_title,_info,_alternate;
        private readonly CanvasGroup _actions;
        private int _tab,_first;
        private bool _unlockNextFrame;
        private bool _reset;
        private Vector2Int[] _sizes;
        private Vector2Int _before,_size;
        private FullScreenMode _priorMode;
        private bool _full;
        private float _deadline;
        private string _message;
        private int Pages=>(GameInput.Commands.Count+Rows-1)/Rows;

        private static string T(string key,params object[] args)=>BastionTexts.Ui("settings."+key,args);
        private static string Name(GameCommand id)=>BastionTexts.Ui(GameInput.NameKey(id));

        internal SettingsDesk(Transform parent,Camera camera,Action close) : base(parent,camera)
        {
            _canvas.name="Game settings";
            var layer=_canvas.GetComponent<Canvas>();
            if(camera==null) layer.renderMode=RenderMode.ScreenSpaceOverlay;
            layer.sortingOrder=32000;
            _canvas.GetComponent<CanvasScaler>().screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var shade=Block(_canvas.transform,"Modal",0,0,0,0,Ink);
            shade.raycastTarget=true;
            shade.color=new Color32(7,14,16,203);
            shade.rectTransform.anchorMin=Vector2.zero;
            shade.rectTransform.anchorMax=Vector2.one;
            var frame=Block(shade.transform,"Settings panel",0,0,1160,798,Ink).rectTransform;
            frame.anchorMin=frame.anchorMax=frame.pivot=new Vector2(.5f,.5f);
            Block(frame,"Rail",0,0,1160,4,Brass);
            _title=Label(frame,"Settings title",32,15,780,54,30,Letter,true);
            var actions=Slot(frame,"Options",0,0,1160,798);
            _actions=actions.gameObject.AddComponent<CanvasGroup>();
            Add(actions,"closeSettings",924,18,204,44,close);
            for(int i=0;i<Tabs.Length;i++)
            {
                int tab=i;
                Add(actions,Tabs[i],32+i*276,82,268,54,()=>Switch(tab));
            }
            _heading=Label(actions,"Category",48,146,546,38,17,Brass,true);
            _info=Label(actions,"Scope",490,146,306,38,17,Muted,true);
            _alternate=Label(actions,"Bindings",815,146,296,38,17,Muted,true,TextAnchor.MiddleCenter);
            for(int i=0;i<Rows;i++)
            {
                int n=i;
                var row=_rows[i]=Block(actions,"Row "+i,32,188+i*60,1096,57,i%2==0?0x233031:0x202B2C).rectTransform;
                _names[i]=Label(row,"Action "+i,18,2,428,52,21,Letter);
                _scopes[i]=Label(row,"Contexts "+i,458,2,298,52,17,Muted);
                Add(row,"bind"+i,774,6,147,45,()=>Capture(n,0));
                Add(row,"alternate"+i,931,6,147,45,()=>Capture(n,1));
                Add(row,"decrease"+i,565,6,65,45,()=>Adjust(n,-1));
                Add(row,"value"+i,639,6,367,45,()=>Adjust(n,1));
                Add(row,"increase"+i,1014,6,65,45,()=>Adjust(n,1));
            }
            Add(actions,"prevKeys",32,684,62,47,()=>Move(-1));
            _page=Label(actions,"Page",98,684,144,47,19,Letter,true,TextAnchor.MiddleCenter);
            Add(actions,"nextKeys",246,684,62,47,()=>Move(1));
            Add(actions,"resetKeys",812,684,316,47,()=>{
                if(!_reset) { _reset=true; Refresh(); return; }
                GameInput.RestoreDefaults();
                Switch(0);
            });
            Add(frame,"acceptScreen",32,684,248,47,()=>{
                GamePreferences.RememberScreen(_size.x,_size.y,_full);
                _deadline=0;
                Refresh();
            });
            Add(frame,"revertScreen",296,684,248,47,Revert);
            _footer=Label(frame,"Settings help",32,737,1096,52,18,Mint,true);
        }

        internal void Open()
        {
            Visible=true;
            _size=new Vector2Int(Screen.width,Screen.height);
            _sizes=Screen.resolutions.Select(r=>new Vector2Int(r.width,r.height))
                .Where(r=>r.x>=960 && r.y>=540).Append(_size).Distinct().OrderBy(r=>r.x).ThenBy(r=>r.y).ToArray();
            _full=Screen.fullScreen;
            Switch(0);
        }

        internal void Hide()
        {
            Visible=false;
            if(_deadline!=0) Revert();
        }

        private void Switch(int tab)
        {
            _tab=tab;
            _first=0;
            _reset=false;
            _message=null;
            Refresh();
        }

        private void Move(int dir)
        {
            _first=(_first/Rows+dir+Pages)%Pages*Rows;
            _reset=false;
            _message=null;
            Refresh();
        }

        private void Capture(int row,int slot)
        {
            var id=GameInput.Commands[_first+row];
            GameInput.BeginCapture(id,slot);
            _reset=false;
            _message=T("waiting",Name(id));
            Refresh();
        }

        internal bool Poll()
        {
            RefreshTextScale();
            if(_unlockNextFrame)
            {
                _unlockNextFrame=false;
                Refresh();
            }
            if(_deadline!=0)
            {
                if(Time.unscaledTime>=_deadline) Revert();
                else _footer.text=T("countdown",Mathf.CeilToInt(_deadline-Time.unscaledTime));
                return true;
            }
            if(!GameInput.Capturing) return false;
            var result=GameInput.PollCapture(out var conflict);
            if(result==BindResult.Waiting) return true;
            // Do not dispatch the captured press to a button in this frame.
            _unlockNextFrame=true;
            _message=result switch
            {
                BindResult.Applied=>T("saved"),
                BindResult.Conflict=>T("conflict",Name(conflict)),
                BindResult.Invalid=>T("invalid"),
                _=>null
            };
            Refresh();
            return true;
        }

        private void Adjust(int row,int dir)
        {
            string key=Sections[_tab][row];
            if(key=="language")
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en" : "ru");
            else if(key is "mode" or "resolution")
            {
                _before=_size;
                _priorMode=Screen.fullScreenMode;
                if(key=="mode") _full=!_full;
                else _size=_sizes[(Array.IndexOf(_sizes,_size)+dir+_sizes.Length)%_sizes.Length];
                _deadline=Time.unscaledTime+15;
                Screen.SetResolution(_size.x,_size.y,_full);
            }
            else GamePreferences.Adjust(key,dir);
            Refresh();
        }

        private void Revert()
        {
            _deadline=0;
            _size=_before;
            _full=_priorMode!=FullScreenMode.Windowed;
            Screen.SetResolution(_size.x,_size.y,_priorMode);
            Refresh();
        }

        private string Value(string key)
        {
            string On(bool on)=>T(on?"on":"off");
            string Percent(float value)=>Mathf.RoundToInt(value*100)+" %";
            return key switch
            {
                "language"=>T("locale"),
                "scale"=>Percent(GamePreferences.Scale),
                "zoom"=>Percent(GamePreferences.ZoomSpeed),
                "pan"=>Percent(GamePreferences.PanSpeed),
                "hints"=>On(GamePreferences.Hints),
                "damage"=>On(GamePreferences.DamageLabels),
                "speed"=>"× "+GamePreferences.Speed.ToString("0.##"),
                "autoPause"=>On(GamePreferences.AutoPause),
                "effects"=>On(GamePreferences.Effects),
                "quality"=>QualitySettings.names[GamePreferences.Quality],
                "fps"=>GamePreferences.FrameLimit<0 ? T("system") :
                    GamePreferences.FrameLimit==0 ? T("sync") : GamePreferences.FrameLimit+" FPS",
                "mode"=>T(_full ? "fullscreen" : "windowed"),
                "resolution"=>_size.x+" × "+_size.y,
                _=>throw new ArgumentOutOfRangeException(nameof(key))
            };
        }

        private void Refresh()
        {
            void Show(string id,bool visible)=>_buttons[id].button.gameObject.SetActive(visible);
            bool keys=_tab==0;
            bool confirm=_deadline!=0;
            _actions.interactable=!_unlockNextFrame && !GameInput.Capturing && !confirm;
            _actions.blocksRaycasts=_actions.interactable;
            _title.text=T("title");
            Key("closeSettings",T("close"));
            for(int i=0;i<Tabs.Length;i++) Key(Tabs[i],T(Tabs[i]),i==_tab ? Brass : Face);
            _heading.text=T(keys ? "action" : "parameter");
            _info.gameObject.SetActive(keys);
            _info.text=T("where");
            _alternate.text=T(keys ? "binding" : "current");
            var list=Sections[_tab];
            for(int i=0;i<Rows;i++)
            {
                bool active=keys ? _first+i<GameInput.Commands.Count : i<list.Length;
                _rows[i].gameObject.SetActive(active);
                if(!active) continue;
                _scopes[i].gameObject.SetActive(keys);
                Show("bind"+i,keys);
                Show("alternate"+i,false);
                Show("increase"+i,!keys);
                Show("decrease"+i,!keys);
                Show("value"+i,!keys);
                if(keys)
                {
                    var cmd=GameInput.Commands[_first+i];
                    _names[i].text=Name(cmd);
                    var scope=GameBindings.Scope(cmd);
                    var contexts=Scopes.Where(s=>(scope&s)!=0).ToArray();
                    _scopes[i].text=contexts.Length==Scopes.Length ? T("all") :
                        string.Join(", ",contexts.Select(s=>T("scope"+s)));
                    int width=GameInput.Slots(cmd)>1 ? 147 : 304;
                    var (primary,caption)=_buttons["bind"+i];
                    primary.image.rectTransform.sizeDelta=new Vector2(width,45);
                    caption.rectTransform.sizeDelta=new Vector2(width-8,45);
                    Key("bind"+i,GameInput.Label(cmd,0));
                    if(GameInput.Slots(cmd)>1)
                    {
                        Show("alternate"+i,true);
                        Key("alternate"+i,GameInput.Label(cmd,1));
                    }
                }
                else
                {
                    var key=list[i];
                    _names[i].text=T(key);
                    bool enabled=!Application.isEditor || _tab!=3 || key=="effects";
                    if(key=="resolution" && _sizes.Length<2) enabled=false;
                    Key("decrease"+i,"−",Face,enabled);
                    Key("increase"+i,"+",Face,enabled);
                    Key("value"+i,Value(key),Face,enabled);
                }
            }
            _page.gameObject.SetActive(keys);
            _page.text=(_first/Rows+1)+"  /  "+Pages;
            Show("prevKeys",keys); Show("nextKeys",keys); Show("resetKeys",keys);
            Key("prevKeys","‹"); Key("nextKeys","›"); Key("resetKeys",T(_reset ? "confirm" : "reset"),_reset ? Fault : Face);
            Show("acceptScreen",confirm); Show("revertScreen",confirm);
            Key("acceptScreen",T("keep"),Mint); Key("revertScreen",T("revert"));
            _footer.text=_message ?? T(_tab==3 && Application.isEditor ? "editor" : Tabs[_tab]+"Help");
        }
    }
}
