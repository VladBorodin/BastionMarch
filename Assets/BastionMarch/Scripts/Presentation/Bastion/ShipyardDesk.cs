using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk : RangeInstruments
    {
        private const int Base=0x101c20, Slate=0x1a292c, Panel=0x203337, Faint=0x465d60;

        private readonly BastionOperation _game;
        private readonly RectTransform _root,_editor,_preview;
        private readonly ShipyardGrid _grid;
        private readonly Dictionary<string,Text> _text=new();
        private readonly Image[] _gauges=new Image[3];
        private readonly string[] _groups={"XSDGFB","CORAKJ","TNYUML","WHPVQ","IEZ"};
        private static readonly RangeWeapon[] Bow={RangeWeapon.Laser,RangeWeapon.Plasma,RangeWeapon.MachineGun};
        private static string T(string key,params object[] args)=>BastionTexts.Ui("yard."+key,args);
        private static string O(string key,params object[] args)=>BastionTexts.Ui("op."+key,args);
        private static string X(char key)=>T((OpBlueprint.NewKeys.Contains(key) ? "arm" : "part")+key);
        private static string Gun(RangeWeapon weapon)=>BastionTexts.Ui("arty."+weapon);
        private static string Pos(Vector2Int p)=>$"{(char)('A'+p.y)} {p.x+1:00}";
        private static bool Inside(Vector2Int p)=>OperationDraft.Inside(p.x,p.y);

        private Text Field(Transform root,string key,float x,float y,float w,float h,int size=18,int color=Letter,
            bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            var label=Label(root,key,x,y,w,h,size,color,bold,anchor);
            _text.Add(key,label);
            return label;
        }

        private void Set(string key,string content,int color=-1)
        {
            _text[key].text=content;
            if(color>=0) _text[key].color=ShowcaseBatch.Paint(color);
        }

        internal ShipyardDesk(BastionOperation game,Transform runtime) : base(runtime,game.ViewCamera)
        {
            _game=game;
            _canvas.name="Shipyard";
            _canvas.GetComponent<Canvas>().sortingOrder=40;
            _canvas.GetComponent<CanvasScaler>().screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            _root=Slot(_canvas.transform,"Design office",0,0,1600,900);
            _root.anchorMin=_root.anchorMax=_root.pivot=new Vector2(.5f,.5f);
            _editor=Block(_root,"Drawing floor",0,74,1600,826,Base).rectTransform;
            var top=Block(_root,"Shipyard head",0,0,1600,74,Ink).rectTransform;
            Block(top,"Rail",0,72,1600,2,0x896e45);
            for(int i=0;i<3;i++) Block(top,"Mark",17+i*10,24-i*4,6,30+i*4,Brass);
            Field(top,"head",62,6,268,34,23,Letter,true);
            Field(top,"unit",62,39,267,26,16,Brass,true);
            Add(top,"undo",334,14,100,44,()=>Step(false));
            Add(top,"redo",440,14,100,44,()=>Step(true));
            Add(top,"stock",562,14,120,44,()=>ResetPlan(false));
            Add(top,"blank",688,14,124,44,()=>ResetPlan(true));
            Add(top,"shelf",842,14,162,44,NextSlot);
            Add(top,"store",1010,14,138,44,Store);
            Add(top,"recall",1154,14,117,44,Load);
            Add(top,"locale",1290,14,70,44,()=>
            {
                if(BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en" : "ru")) _game.Refresh();
            });
            Add(top,"yardSettings",1368,14,92,44,_game.Settings.Show);
            Add(top,"closeYard",1468,14,116,44,Back);

            var left=Block(_editor,"Tool chest",14,14,263,798,Slate).rectTransform;
            var classic=_classic=Slot(left,"Original catalogue",0,0,263,798);
            Add(classic,"upgradeYard",11,10,240,41,Upgrade);
            int yy=58;
            for(int i=0;i<_groups.Length;i++)
            {
                Field(classic,"grp"+i,13,yy,238,25,15,Brass,true);
                yy+=27;
                int j=0;
                foreach(char k in _groups[i])
                {
                    int x=11+j%2*124,y=yy+39*(j/2);
                    string name="part"+k;
                    AddPart(classic,name,k,x,y,116,34);
                    j++;
                }
                yy+=39*((j+1)/2)+3;
            }
            Field(classic,"required",14,753,233,40,15,Muted);
            BuildCatalogue(left);

            var bench=Block(_editor,"Draft",289,14,971,798,Slate).rectTransform;
            int[] sizes={128,126,133,126};
            int leftEdge=10;
            for(int i=0;i<4;i++)
            {
                int n=i;
                Add(bench,"tool"+i,leftEdge,10,sizes[i],40,()=>Tool(n));
                leftEdge+=sizes[i]+6;
            }
            Add(bench,"paint",550,10,96,40,()=>PaintPage(true));
            Add(bench,"smaller",653,10,46,40,()=>_grid.Zoom(.8f));
            Add(bench,"fitGrid",705,10,114,40,()=>_grid.Fit());
            Add(bench,"larger",825,10,46,40,()=>_grid.Zoom(1.25f));
            Add(bench,"inspectHull",879,10,82,40,()=>Preview(0));
            var area=Block(bench,"Millimetre paper",10,59,951,393,0x102126).rectTransform;
            area.gameObject.AddComponent<RectMask2D>();
            _grid=Slot(area,"Construction grid",0,0,951,393).gameObject.AddComponent<ShipyardGrid>();
            _grid.Desk=this;
            _grid.raycastTarget=true;
            _grid.ColumnLabels=new Text[OpBlueprint.Width];
            _grid.DeckLabels=new Text[OpBlueprint.Height];
            for(int i=0;i<_grid.ColumnLabels.Length;i++)
            {
                var axis=Label(area,"Column",0,0,26,20,14,Muted,false,TextAnchor.MiddleCenter);
                axis.text=(i+1).ToString("00");
                _grid.ColumnLabels[i]=axis;
            }
            for(int i=0;i<_grid.DeckLabels.Length;i++)
            {
                var axis=Label(area,"Deck",0,0,22,22,15,Brass,true,TextAnchor.MiddleCenter);
                axis.text=((char)('A'+i)).ToString();
                _grid.DeckLabels[i]=axis;
            }
            var layers=new[]{170,165,169,135};
            int edge=10;
            for(int j=0;j<4;j++)
            {
                int layer=j;
                Add(bench,"sheet"+j,edge,461,layers[j],37,()=>Sheet(layer));
                edge+=layers[j]+5;
            }
            Field(bench,"pointer",edge+5,460,954-edge,39,16,Mint,true,TextAnchor.MiddleRight);
            var info=Block(bench,"Specification",10,507,951,112,Panel).rectTransform;
            Field(info,"item",13,3,436,37,21,Brass,true);
            Field(info,"partData",448,4,488,35,17,Letter,true,TextAnchor.MiddleRight);
            Field(info,"use",13,39,922,34,18,Letter);
            Field(info,"hint",13,74,922,31,16,Muted);
            Field(bench,"verdict",12,627,739,32,18,Letter,true);
            Add(bench,"prevIssue",768,625,49,32,()=>Page(-1));
            Field(bench,"page",819,625,87,32,16,Muted,true,TextAnchor.MiddleCenter);
            Add(bench,"nextIssue",908,625,49,32,()=>Page(1));
            for(int i=0;i<3;i++)
            {
                int n=i;
                Add(bench,"issue"+i,11,665+42*i,948,37,()=>Locate(n));
                _buttons["issue"+i].label.alignment=TextAnchor.MiddleLeft;
            }

            var side=Block(_root,"Balance",1272,88,314,798,Slate).rectTransform;
            Block(side,"Rail",0,0,314,3,Brass);
            Field(side,"balance",16,10,282,37,20,Brass,true);
            for(int i=0;i<3;i++)
            {
                int y=45+49*i;
                Field(side,"meter"+i,16,y,128,31,16,Muted,true);
                Field(side,"read"+i,139,y,159,31,17,Letter,true,TextAnchor.MiddleRight);
                Block(side,"Empty",16,y+34,282,6,Faint);
                _gauges[i]=Block(side,"Level",16,y+34,0,6,Mint);
            }
            for(int i=0;i<12;i++)
            {
                int y=193+26*i;
                Block(side,"Line",16,y,282,1,Face);
                Field(side,"metric"+i,16,y+1,145,25,16,Muted);
                Field(side,"amount"+i,161,y+1,137,25,17,Letter,true,TextAnchor.MiddleRight);
            }
            Field(side,"plating",16,513,128,31,16,Muted,true);
            Add(side,"steelMinus",145,513,40,35,()=>Plate(-1));
            Field(side,"thickness",186,512,73,35,17,Letter,true,TextAnchor.MiddleCenter);
            Add(side,"steelPlus",259,513,39,35,()=>Plate(1));
            Field(side,"mount",16,558,108,39,16,Muted,true);
            Add(side,"bowType",125,555,173,42,NextGun);
            Field(side,"verdictShort",16,605,284,50,17,Mint,true,TextAnchor.MiddleCenter);
            Add(side,"trial",15,662,284,51,Trial);
            Add(side,"commission",15,723,284,60,Commission);

            _preview=Block(_root,"Inspection",14,802,1246,84,Slate).rectTransform;
            for(int i=0;i<3;i++)
            {
                int n=i;
                Add(_preview,"sample"+i,14+i*160,17,152,50,()=>Preview(n));
            }
            Field(_preview,"viewHelp",496,6,160,72,15,Letter);
            Add(_preview,"liftTest",661,17,141,50,()=>{
                _game.StartLiftPreview();
                Preview(1);
            });
            Add(_preview,"paintView",811,17,165,50,()=>PaintPage(!_painting));
            BuildPainter();
            Add(_preview,"yardLiftView",984,17,126,50,_game.ToggleLiftView);
            Add(_preview,"backToPlan",1118,17,114,50,LeavePreview);
            Visible=false;
        }
    }
}
