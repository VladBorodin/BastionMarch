using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Features;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk
    {
        private enum PageKind { Frame, Systems, Weapons, Shields }
        private PageKind _section;
        private int _shieldWidth=2;
        private OperationHull _forecastHull;
        private (int First,int All) _forecast;
        private readonly RectTransform _classic;
        private RectTransform _modern;
        private readonly RectTransform[] _sections=new RectTransform[4];

        // Grouping is a workshop convention. Shapes, prices, eligibility and
        // actual installed posts come from the same drawing the operation uses.
        private static readonly (string title,string keys)[] Systems={
            ("grp0","SDGFB"),("grp1","CORaAK"),("supplyGroup","ML"),
            ("grp3","WHPVQ"),("grp4","IEZ")
        };
        private static readonly (string title,string keys)[] Weapons={
            ("turrets","TYbcdefg"),("defence","Uhij"),("fore","Nklmno"),
            ("siege","pqrst"),("launchers","uvw")
        };
        private static readonly int[] ShieldWidths={1,2,4};

        private void AddPart(Transform parent,string name,char key,int x,int y,int width,int height)
        {
            Add(parent,name,x,y,width,height,()=>Select(key));
            var (button,caption)=_buttons[name];
            Block(button.transform,"Material",0,0,4,height,ShipyardGrid.Tint(key));
            caption.resizeTextMaxSize=16;
        }

        private void BuildCatalogue(Transform left)
        {
            _modern=Slot(left,"Fitting office",0,0,263,798);
            Add(_modern,"exhibition",11,10,240,41,Exhibit);
            for(int i=0;i<4;i++)
            {
                var section=(PageKind)i;
                Add(_modern,"bench"+i,11+i%2*124,62+i/2*42,116,36,()=>Browse(section));
                _sections[i]=Slot(_modern,section.ToString(),11,149,240,640);
            }
            BuildFrame(_sections[(int)PageKind.Frame]);
            BuildGroups(_sections[(int)PageKind.Systems],Systems,36);
            BuildGroups(_sections[(int)PageKind.Weapons],Weapons,36);
            BuildProtection(_sections[(int)PageKind.Shields]);
        }

        private void BuildGroups(RectTransform page,(string title,string keys)[] groups,int height)
        {
            int y=0;
            foreach(var group in groups)
            {
                Field(page,"group"+group.title,2,y,237,25,15,Brass,true);
                y+=26;
                int j=0;
                foreach(char k in group.keys)
                {
                    AddPart(page,"fit"+k,k,j%2*124,y+j/2*height,116,height-4);
                    j++;
                }
                y+=height*((j+1)/2)+1;
            }
            if(page==_sections[(int)PageKind.Systems])
                Field(page,"needs",2,y+5,236,64,16,Muted);
        }

        private void BuildFrame(RectTransform page)
        {
            Field(page,"frameTitle",2,0,236,30,17,Brass,true);
            Add(page,"layFrame",0,40,240,45,()=>Select('X'));
            Add(page,"trimFrame",0,92,240,45,()=>Tool(3));
            Field(page,"frameHelp",2,146,236,95,16,Letter);
            Block(page,"Divider",2,254,236,1,Faint);
            for(int i=0;i<3;i++)
            {
                int y=267+i*101;
                Field(page,"guideHead"+i,2,y,236,28,16,Brass,true);
                Field(page,"guideHelp"+i,2,y+28,236,66,16,Muted);
            }
            Add(page,"fitSystems",0,582,240,48,()=>Browse(PageKind.Systems));
        }

        private void BuildProtection(RectTransform page)
        {
            Field(page,"fieldTitle",2,0,236,29,17,Brass,true);
            for(int i=0;i<ShieldWidths.Length;i++)
            {
                int width=ShieldWidths[i];
                Add(page,"emitter"+width,0,37+i*83,240,42,()=>ShieldStamp(width));
                Field(page,"beam"+width,3,80+i*83,234,27,15,Muted);
            }
            Block(page,"Divider",2,292,236,1,Faint);
            Field(page,"fieldInfo",2,306,236,92,16,Letter);
            Field(page,"fieldStatus",2,411,236,30,16,Brass,true);
            Field(page,"fieldCount",2,446,236,39,18,Mint,true);
            Field(page,"fieldNet",2,485,236,54,16,Muted);
            Field(page,"fieldWarm",2,546,236,87,16,Letter);
        }

        private void Upgrade()
        {
            if(Current.Modern) return;
            _section=PageKind.Frame;
            _selected='X';
            _tool=_layer=0;
            Change(Current.Upgrade());
        }

        private void Exhibit()
        {
            if(!Ask("exhibition")) return;
            _section=PageKind.Weapons;
            _selected='b';
            _tool=_layer=0;
            Change(OpBlueprint.Exhibition(Current.Frame),true);
        }

        private void Browse(PageKind section)
        {
            _section=section;
            Select(section switch {PageKind.Frame=>'X',PageKind.Systems=>'S',PageKind.Weapons=>'b',_=>'J'});
        }

        private void ShieldStamp(int width)
        {
            _shieldWidth=width;
            Select('J');
        }

        private void Catalogue()
        {
            _classic.gameObject.SetActive(!Current.Modern);
            _modern.gameObject.SetActive(Current.Modern);
            if(!Current.Modern)
            {
                Key("upgradeYard",T("upgradeYard"),Mint);
                for(int i=0;i<_groups.Length;i++)
                {
                    Set("grp"+i,T("grp"+i));
                    foreach(var k in _groups[i]) PartButton("part",k);
                }
                Set("required",T("required"));
                return;
            }
            ActionKey("exhibition",T("exhibition"),Brass);
            for(int i=0;i<4;i++)
            {
                bool visible=(int)_section==i;
                _sections[i].gameObject.SetActive(visible);
                Key("bench"+i,T("bench"+i),visible ? Mint : Face);
            }
            switch(_section)
            {
                case PageKind.Frame:
                    Set("frameTitle",T("frameTitle"));
                    Key("layFrame",T("layFrame"),_tool==0 ? Mint : Face);
                    Key("trimFrame",T("trimFrame"),_tool==3 ? Fault : Face);
                    Set("frameHelp",T("frameHelp"));
                    for(int i=0;i<3;i++)
                    {
                        Set("guideHead"+i,T("guideHead"+i));
                        Set("guideHelp"+i,T("guideHelp"+i));
                    }
                    Key("fitSystems",T("fitSystems"),Brass);
                    break;
                case PageKind.Shields:
                    Protection(_built);
                    break;
                default:
                    foreach(var group in _section==PageKind.Systems ? Systems : Weapons)
                    {
                        Set("group"+group.title,T(group.title));
                        foreach(char k in group.keys) PartButton("fit",k);
                    }
                    if(_section==PageKind.Systems) Set("needs",T("needs"));
                    break;
            }
        }

        private void PartButton(string id,char key)
        {
            bool chosen=_selected==key && _tool==0 && _layer==0;
            Key(id+key,X(key)+(Current.Mandatory(key) ? " *" : ""),chosen ? Mint : Face);
        }

        private void Protection(OperationHull model)
        {
            Set("fieldTitle",T("fieldTitle"));
            foreach(int width in ShieldWidths)
            {
                bool chosen=_shieldWidth==width && _tool==0 && _layer==0;
                Key("emitter"+width,T(width==1 ? "fieldLocal" : "fieldGlobal",width),chosen ? Mint : Face);
                Set("beam"+width,T("fieldDraw",OpShield.Configuration(width).Field.MaxCharge,
                    ShieldModuleFeatureDefinition.InstallationCost(width),Current.Part('J').Demand*width));
            }
            Set("fieldInfo",T(_shieldWidth==1 ? "fieldAim" : "fieldShell"));
            Set("fieldStatus",T("fieldStatus"));
            Set("fieldCount",model==null ? "—" : T("fieldCount",model.Shields.Count,model.ShieldCapacity));
            Set("fieldNet",model==null ? T("fieldInvalid") : T("fieldNet",model.ShieldDemand,model.Generation-model.Demand));
            if(model==null || model.Shields.Count==0)
            {
                Set("fieldWarm",T("fieldWarm"),Letter);
                return;
            }
            if(_forecastHull!=model)
            {
                _forecastHull=model;
                _forecast=model.PredictShieldLaunch();
            }
            Set("fieldWarm",_forecast.All>0 ? T("fieldLaunch",_forecast.First,_forecast.All) : T("fieldSupply"),
                _forecast.All>0 ? Letter : Fault);
        }
    }
}
