using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal abstract class RangeInstruments
    {
        protected const int Ink=0x171f20, Face=0x314042, Letter=0xf3ebd7, Muted=0xb3beb4;
        protected const int Brass=0xf3b65b, Mint=0x85e0c3, Fault=0xff805f;
        protected readonly GameObject _canvas;
        private readonly Canvas _view;
        private float _labelScale=-1;
        private int _input=-1,_pref=-1;
        private readonly CanvasScaler _scaler;

        internal bool PreferencesChanged()
        {
            if(_input==GameInput.Revision && _pref==GamePreferences.Revision) return false;
            _input=GameInput.Revision;
            _pref=GamePreferences.Revision;
            return true;
        }
        protected readonly Font _font;
        protected readonly Dictionary<string,(Button button,Text label)> _buttons = new();

        internal bool Visible { set => _canvas.SetActive(value); }

        protected RangeInstruments(Transform runtime, Camera camera)
        {
            _font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _canvas=new GameObject("Showcase instruments",typeof(RectTransform),typeof(Canvas),
                typeof(CanvasScaler),typeof(GraphicRaycaster));
            _canvas.transform.SetParent(runtime,false);
            var view=_view=_canvas.GetComponent<Canvas>();
            view.renderMode=RenderMode.ScreenSpaceCamera;
            view.worldCamera=camera;
            view.planeDistance=2;
            view.sortingOrder=30;
            var scale=_scaler=_canvas.GetComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1600,900);
            scale.matchWidthOrHeight=0;
        }

        // A display or capture target can change scale without changing the
        // layout. Refresh the glyph cache only when the raster size changes,
        // including hidden pages that might reopen at a different scale.
        internal void RefreshTextScale()
        {
            if(_scaler.screenMatchMode==CanvasScaler.ScreenMatchMode.Expand)
                _scaler.referenceResolution=new Vector2(1600,900)/GamePreferences.Scale;
            float scale=_view.scaleFactor;
            if(Mathf.Approximately(scale,_labelScale)) return;
            _labelScale=scale;
            foreach(var field in _canvas.GetComponentsInChildren<Text>(true))
            {
                field.cachedTextGenerator.Invalidate();
                field.SetVerticesDirty();
            }
        }

        protected RectTransform Band(bool top,float height)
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

        protected static RectTransform Slot(Transform parent,string name,float x,float y,float w,float h)
        {
            var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
            t.anchoredPosition=new Vector2(x,-y);
            t.sizeDelta=new Vector2(w,h);
            return t;
        }

        protected static Image Block(Transform parent,string name,float x,float y,float w,float h,int color)
        {
            var image=Slot(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            image.color=ShowcaseBatch.Paint(color);
            image.raycastTarget=false;
            return image;
        }

        protected Text Label(Transform parent,string name,float x,float y,float w,float h,int size,int color,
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

        protected void Add(Transform band,string key,float x,float y,float w,float h,Action action)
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

        protected void Key(string key,string label,int fill=Face,bool enabled=true)
        {
            var p=_buttons[key];
            p.label.text=label;
            p.label.color=ShowcaseBatch.Paint(fill==Face ? Letter : Ink);
            p.button.image.color=ShowcaseBatch.Paint(fill);
            p.button.interactable=enabled;
        }
    }
}
