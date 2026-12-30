using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Owner-only drill controls. Route hints always come from the current assessment.</summary>
    internal sealed partial class ShowcaseControls
    {
        private const int Ink=0x171f20, Face=0x314042, Letter=0xf3ebd7, Muted=0xb3beb4;
        private const int Brass=0xf3b65b, Mint=0x85e0c3, Fault=0xff805f;
        private static readonly string[] Profiles={"square","compact","balanced","extended"};
        private readonly BastionShowcase _owner;
        private readonly GameObject _canvas;
        private readonly Font _font;
        private readonly Dictionary<string,(Button button,Text label)> _buttons = new();
        private readonly Text _title, _subtitle, _status, _hint, _detail, _inventory, _keys;
        private readonly Image _led;

        internal bool Visible { set => _canvas.SetActive(value); }

        internal ShowcaseControls(BastionShowcase owner,Transform runtime)
        {
            _owner=owner;
            _font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _canvas=new GameObject("Showcase instruments",typeof(RectTransform),typeof(Canvas),
                typeof(CanvasScaler),typeof(GraphicRaycaster));
            _canvas.transform.SetParent(runtime,false);
            var view=_canvas.GetComponent<Canvas>();
            view.renderMode=RenderMode.ScreenSpaceCamera;
            view.worldCamera=owner.ViewCamera;
            view.planeDistance=2;
            view.sortingOrder=30;
            var scale=_canvas.GetComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1600,900);
            scale.matchWidthOrHeight=0;

            var top=Band(true,84);
            var bottom=Band(false,150);
            Block(top,"Datum",28,16,5,50,Brass);
            _title=Label(top,"Hull number",49,10,210,36,26,Letter,true);
            _subtitle=Label(top,"Range",50,46,210,24,15,Muted);
            Add(top,"exterior",265,19,116,46,()=>owner.SetView(false));
            Add(top,"interior",384,19,116,46,()=>owner.SetView(true));
            Add(top,"living",503,19,116,46,owner.ShowLiving);
            Add(top,"slope",636,19,208,46,()=>owner.SetProfile(
                (ArmorSlopeProfile)(((int)owner.Profile+1)%Profiles.Length)));
            Add(top,"detail",854,19,156,46,()=>
            {
                if(owner.Magnification>1.01f) owner.Fit();
                else if(owner.Living) owner.InspectLiving();
                else owner.InspectGun();
            });
            _led=Block(top,"Ready lamp",1046,35,13,13,Mint);
            _status=Label(top,"Clearance",1071,18,229,47,17,Mint,true);
            Add(top,"language",1304,20,69,44,()=>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en":"ru"));
            Add(top,"hide",1383,20,187,44,owner.ToggleControls);

            _detail=Label(bottom,"Inspection",28,6,666,31,20,Brass,true);
            _inventory=Label(bottom,"Readouts",680,7,890,30,17,Letter,true,TextAnchor.MiddleRight);
            _hint=Label(bottom,"Guidance",29,39,1542,29,18,Letter);
            Add(bottom,"crew",28,76,182,45,()=>Switch(ShowcaseRoute.Crew));
            Add(bottom,"feed",216,76,182,45,()=>Switch(ShowcaseRoute.Feed));
            Add(bottom,"ladder",420,76,190,45,owner.ToggleLadder);
            Add(bottom,"door",616,76,190,45,owner.ToggleDoor);
            Add(bottom,"charge",812,76,211,45,()=>owner.DeliverPackage());
            Add(bottom,"power",1047,76,206,45,owner.ToggleGenerator);
            Add(bottom,"preview",1259,76,129,45,owner.TogglePreview);
            Add(bottom,"reset",1394,76,177,45,owner.ResetDrill);
            _keys=Label(bottom,"Keys",29,123,1542,25,14,Muted,false,TextAnchor.MiddleLeft);
            BuildLivingControls(bottom);
        }

        internal bool Contains(Vector2 point)
        {
            var c=_owner.ViewCamera;
            float px=c.pixelWidth/1600f;
            return point.y < 150*px || point.y > c.pixelHeight-84*px ||
                (_owner.JournalOpen && RectTransformUtility.RectangleContainsScreenPoint(_journal,point,c));
        }

        private void Switch(ShowcaseRoute route) =>
            _owner.ShowRoute(_owner.Cutaway && _owner.Highlight==route ? ShowcaseRoute.None : route);

        private RectTransform Band(bool top,float height)
        {
            var bar=Block(_canvas.transform,top?"Command":"Diagnostics",0,0,1600,height,Ink);
            bar.color=new Color32(20,29,30,246);
            var t=bar.rectTransform;
            if(!top)
            {
                t.anchorMin=t.anchorMax=new Vector2(0,0);
                t.pivot=new Vector2(0,0);
                t.anchoredPosition=Vector2.zero;
            }
            Block(t,"Edge",0,top ? height-2:0,1600,2,0x73705b);
            return t;
        }

        private static RectTransform Slot(Transform parent,string name,float x,float y,float w,float h)
        {
            var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
            t.anchoredPosition=new Vector2(x,-y);
            t.sizeDelta=new Vector2(w,h);
            return t;
        }

        private static Image Block(Transform parent,string name,float x,float y,float w,float h,int color)
        {
            var image=Slot(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            image.color=ShowcaseBatch.Paint(color);
            image.raycastTarget=false;
            return image;
        }

        private Text Label(Transform parent,string name,float x,float y,float w,float h,int size,int color,
            bool bold=false,TextAnchor align=TextAnchor.MiddleLeft)
        {
            var label=Slot(parent,name,x,y,w,h).gameObject.AddComponent<Text>();
            label.raycastTarget=false;
            label.font=_font;
            label.alignment=align;
            label.fontSize=size;
            label.fontStyle=bold ? FontStyle.Bold:FontStyle.Normal;
            label.color=ShowcaseBatch.Paint(color);
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=Math.Max(12,size-4);
            label.resizeTextMaxSize=size;
            return label;
        }

        private void Add(Transform band,string key,float x,float y,float w,float h,Action action)
        {
            var image=Block(band,"Command "+key,x,y,w,h,Face);
            image.raycastTarget=true;
            var button=image.gameObject.AddComponent<Button>();
            var colors=button.colors;
            colors.highlightedColor=new Color(1.23f,1.22f,1.1f,1);
            colors.pressedColor=new Color(.73f,.78f,.76f,1);
            colors.selectedColor=Color.white;
            colors.fadeDuration=.075f;
            button.colors=colors;
            button.targetGraphic=image;
            button.navigation=new Navigation { mode=Navigation.Mode.None };
            button.onClick.AddListener(()=>action());
            _buttons.Add(key,(button,Label(image.transform,"Text",4,0,w-8,h,18,Letter,true,TextAnchor.MiddleCenter)));
        }

        private static string T(string key) => BastionTexts.Ui("showcase."+key);
        private void Key(string key,string label,int fill=Face,bool enabled=true)
        {
            var p=_buttons[key];
            p.label.text=label;
            p.label.color=ShowcaseBatch.Paint(fill==Face ? Letter : Ink);
            p.button.image.color=ShowcaseBatch.Paint(fill);
            p.button.interactable=enabled;
        }

        internal void Refresh()
        {
            var s=_owner.Scenario;
            bool cut=_owner.Cutaway;
            _title.text=T("title");
            _subtitle.text=T("subtitle");
            _status.text=T(s.Report.CanDeploy?"ready":"caution");
            _led.color=_status.color=ShowcaseBatch.Paint(s.Report.CanDeploy?Mint:Fault);
            Key("exterior",T("exterior"),!cut && !_owner.Living?Brass:Face);
            Key("interior",T("interior"),cut?Brass:Face);
            Key("living",T("living"),_owner.Living?Brass:s.Alarm?Fault:Face);
            Key("slope",T(Profiles[(int)_owner.Profile]));
            Key("detail",T(_owner.Magnification>1.01f?"fit":_owner.Living?"inspect":"focus"));
            Key("language",BastionTexts.CurrentLanguageCode=="ru"?"EN":"RU");
            Key("hide",T("sky"));
            Key("power",T(s.GeneratorOnline?"powerOff":"powerOn"),!s.GeneratorOnline?Fault:Face);
            Key("reset",T("reset"));
            RefreshJournal();
            foreach(var key in DrillKeys) _buttons[key].button.gameObject.SetActive(!_owner.Living);
            foreach(var key in LivingKeys) _buttons[key].button.gameObject.SetActive(_owner.Living);
            if(_owner.Living)
            {
                RefreshLiving();
                return;
            }
            Key("crew",T("route"),cut && _owner.Highlight==ShowcaseRoute.Crew?Brass:Face);
            Key("feed",T("supply"),cut && _owner.Highlight==ShowcaseRoute.Feed?Mint:Face);
            Key("ladder",T(s.LadderBlocked?"unblock":"block"),s.LadderBlocked?Fault:Face);
            Key("door",T(s.StoreDoorOpen?"close":"open"),s.StoreDoorOpen?Mint:Face);
            Key("charge",T(s.FeedCompleted?"loaded":"load"),s.FeedCompleted?Mint:Face,s.FeedAvailable);
            string action = _owner.PreviewRunning ? "pause" : _owner.PreviewComplete ? "replay" :
                _owner.PreviewPhase>0 ? "resume" : "preview";
            Key("preview",T(action),_owner.PreviewRunning?Brass:Face,s.HasCrewRoute);

            string route=s.HasCrewRoute ? s.TravelPhases+" "+T("phases") : T("blocked");
            _inventory.text=$"{T("power")}  {s.Report.Propulsion.AvailableHorsePower:0} {T("hp")}      "+
                $"{T("crew")}  {s.Hull.CalculateCrewRosterSummary().TotalPersonnel}      "+
                $"{T("store")}  {s.StoredPackages}      {T("magazine")}  {s.LoadedRounds}      {T("passage")}  {route}";
            _keys.text=T("hintKey")+"     /     "+T("journalKey");
            _detail.text=T("title")+"    /    "+T(cut?"interior":"exterior");
            string hint=cut?"insideHint":"defaultHint";
            string inspection=string.Empty;
            if(cut && _owner.Selected.HasValue)
            {
                var cell=_owner.Selected.Value;
                string room=T("reserve");
                if(s.Hull.TryGetModuleAt(cell,out var m))
                {
                    room=m==s.Shaft?T("shaft"):BastionTexts.ModuleName(m.Definition.NameLocalizationKey);
                    inspection=BastionTexts.Ui("showcase.stats",BastionTexts.EnumLabel(m.EffectivePowerMode),
                        m.CurrentDurability,m.Definition.MaxDurability,m.OccupyingBrigadeIds.Count,m.CurrentContinuousPowerDemand);
                    hint=null;
                    if(m==s.Quarters && s.Report.Issues.Any(i=>i.Code==BastionDesignIssueCode.UnsafeQuarters && i.ModuleId==m.Id))
                        hint="insulate";
                    if(m.EffectivePowerMode==BastionMarch.Simulation.Power.ModulePowerMode.Standby && m.Definition.Type==s.Shops.Definition.Type)
                        hint="standby";
                }
                else hint="vacant";
                _detail.text=room+"     /     "+BastionTexts.Ui("showcase.roomInfo",cell.Deck+1,cell.X+1);
            }
            if (cut && _owner.Highlight==ShowcaseRoute.Crew)
            {
                bool throughStore=s.CrewRoute.Any(p=>p.Deck==s.Store.Position.Deck && p.X==s.Gun.Position.X-1);
                hint=!s.HasCrewRoute?"blockedHint":throughStore?"detourHint":"crewHint";
            }
            if (!s.GeneratorOnline && (inspection.Length==0 || _owner.Highlight!=ShowcaseRoute.None)) hint="powerHint";
            if (cut && _owner.Highlight==ShowcaseRoute.Feed) hint=s.FeedCompleted?"ldHint":"feedHint";
            if(cut && _owner.PreviewPhase > 0)
                _hint.text=BastionTexts.Ui("showcase.phase",_owner.PreviewPhase,s.TravelPhases);
            else if (hint==null) _hint.text=inspection;
            else if (hint=="insulate" || hint=="standby") _hint.text=inspection+"     ·     "+T(hint);
            else _hint.text=T(hint);
        }
    }
}
