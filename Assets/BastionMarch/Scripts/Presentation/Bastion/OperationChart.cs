using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private Texture2D _terrain;
        private RawImage _sheet;
        private readonly Image[] _routes=new Image[6];
        private readonly Vector2[] _places={new(163,502),new(486,212),new(893,355)};
        private static Image Stroke(Transform parent,string title,Vector2 a,Vector2 b,float width,int color)
        {
            var v=b-a;
            var img=Block(parent,title,a.x,a.y-width*.5f,v.magnitude,width,color);
            var rt=img.rectTransform;
            rt.pivot=new Vector2(0,.5f);
            rt.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
            return img;
        }

        // Static relief is sampled once. Isohypses follow the same height
        // samples as the hill shading, with a separate surveyed river bed.
        private static Texture2D Relief()
        {
            const int w=1050,h=782;
            var pixels=new Color32[w*h];
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false)
                { name="District 04",hideFlags=HideFlags.DontSave,wrapMode=TextureWrapMode.Clamp };
            float Elevation(int x,int y)=>Mathf.PerlinNoise(x*.004f+3.1f,y*.004f+2.7f)+
                .31f*Mathf.PerlinNoise(x*.01f+5,y*.01f)+.065f*Mathf.PerlinNoise(x*.04f,y*.04f);
            var row=new float[w];
            for(int y=0;y<h;y++)
            {
                float river=607+54*Mathf.Sin(y*.019f)+83*Mathf.Sin(y*.006f)+7*Mathf.Sin(y*.043f);
                float left=Elevation(0,y);
                for(int x=0;x<w;x++)
                {
                    float v=Elevation(x,y);
                    float d=Mathf.Abs(x-river);
                    float light=(v-left+v-row[x])*1100;
                    bool contour=(int)(v*19)!=(int)(left*19) || (int)(v*19)!=(int)(row[x]*19);
                    float tone=light+v*34+(contour ? 14 : 0)+(x%100==25 || y%100==32 ? 16 : 0);
                    if(d<13) tone=d<10 ? -14 : 29;
                    tone=Mathf.Clamp(tone,-15,85);
                    pixels[x+(h-y-1)*w]=new Color32((byte)(25+tone),(byte)(46+tone),(byte)(47+tone*.72f),255);
                    left=row[x]=v;
                }
            }
            tex.SetPixels32(pixels); tex.Apply(false,true);
            return tex;
        }

        private void BuildMap()
        {
            Block(_chart,"Table",0,0,1600,808,Deep);
            var map=Slot(_chart,"District",12,13,1050,782);
            _sheet=map.gameObject.AddComponent<RawImage>();
            _sheet.raycastTarget=false;
            var bend=new[]{new Vector2(371,644),new Vector2(693,652),new Vector2(818,520)};
            Vector2[] chain={_places[0],_places[1],_places[2],bend[2],bend[1],bend[0],_places[0]};
            for(int i=0;i<6;i++)
            {
                var a=chain[i]; var b=chain[i+1];
                Stroke(map,"Path",a,b,9,Deep);
                _routes[i]=Stroke(map,"Track",a,b,3,Brass);
                int n=(int)((a-b).magnitude/28);
                for(int k=1;k<n;k++)
                {
                    var c=Vector2.Lerp(a,b,(float)k/n);
                    Block(map,"Tie",c.x-3,c.y-3,6,6,Muted);
                }
            }
            for(int i=0;i<3;i++)
            {
                var site=(OpPlace)i;
                var c=_places[i];
                var plate=Block(map,"Site",c.x-18,c.y-18,36,36,Ink);
                plate.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                Block(map,"Signal",c.x-9,c.y-9,18,18,i==0 ? Mint : Fault);
                Add(map,"point"+i,c.x-128,c.y-83,256,49,()=>SelectSite(site));
                Block(map,"Status",c.x-108,c.y+29,216,34,Deep);
                Field(map,"state"+i,c.x-107,c.y+29,214,34,16,Letter,true,TextAnchor.MiddleCenter);
            }
            Block(map,"Margin",18,16,1014,63,Ink);
            Field(map,"sector",38,17,720,60,22,Letter,true);
            Field(map,"time",760,17,247,60,18,Brass,true,TextAnchor.MiddleRight);
            Add(map,"refit",38,105,259,50,_game.OpenWorkshop);
            BuildMotorPool(map);
            Add(map,"opposition",635,105,374,50,()=>
            {
                if(Run.SetGarrison((OpGarrison)(((int)Run.Garrison+1)%3))) _game.Refresh();
            });
            Field(map,"bypass",401,657,273,38,19,Letter,true,TextAnchor.MiddleCenter);
            Block(map,"Orders",18,703,1014,62,Ink);
            Field(map,"objective",32,703,982,62,20,Letter,true,TextAnchor.MiddleCenter);
            var side=Block(_chart,"Orders",1074,13,514,782,Ink).rectTransform;
            Field(side,"target",22,13,466,54,27,Brass,true);
            Field(side,"help",22,68,470,91,20);
            Add(side,"terrain",22,165,470,51,()=>
            {
                _game.Road=(ConvoyRoute)(((int)_game.Road+1)%4);
                _game.Refresh();
            });
            Field(side,"distance",22,225,467,45,19,Muted);
            Field(side,"fuel",22,270,467,44,20,Letter,true);
            Field(side,"reserve",22,313,467,48,18,Letter);
            Block(side,"Rule",22,369,470,2,Face);
            Add(side,"ai",22,390,228,55,()=>{ _game.EnemyAi=!_game.EnemyAi; _game.Refresh(); });
            Add(side,"weather",260,390,232,55,()=>
            {
                _game.Weather=(RangeWeather)(((int)_game.Weather+1)%4);
                _game.Refresh();
            });
            Field(side,"status",22,458,470,70,19);
            Field(side,"garrison",22,541,470,66,18,Muted);
            Field(side,"clearance",22,606,470,60,20,Brass,true);
            Add(side,"depart",22,677,470,78,()=>
            {
                if(Run.Stranded && !Run.Survey(_game.Destination,_game.Road).Allowed) _game.Abandon();
                else _game.Depart();
            });
        }

        private void SelectSite(OpPlace p)
        {
            _game.Destination=p;
            _game.Notice=null;
            _game.Confirm=false;
            _game.Road=p==OpPlace.Redoubt && Run.Place==OpPlace.Home ||
                p==OpPlace.Home && Run.Place==OpPlace.Redoubt && !Run.PatrolGone ?
                ConvoyMobility.Limit(Run.Player.Chassis) : ConvoyRoute.Road;
            _game.Refresh();
        }

        private void UpdateMap()
        {
            if(!_terrain) _sheet.texture=_terrain=Relief();
            var to=_game.Destination;
            var route=Run.Survey(to,_game.Road);
            bool direct=Run.Place==OpPlace.Home && to==OpPlace.Redoubt ||
                Run.Place==OpPlace.Redoubt && to==OpPlace.Home;
            bool via=direct && Run.PatrolGone && route.Terrain==ConvoyRoute.Road;
            for(int i=0;i<6;i++)
            {
                bool active=i<2 ? via || !direct && (Run.Place==(OpPlace)(i*2) || to==(OpPlace)(i*2)) : direct && !via;
                _routes[i].color=ShowcaseBatch.Paint(active ? route.Allowed ? Brass : Fault : 0x7d8f81);
                _routes[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,active ? 6 : 2);
            }
            for(int i=0;i<3;i++)
            {
                var p=(OpPlace)i;
                bool here=p==Run.Place;
                bool gone=p==OpPlace.Patrol && Run.PatrolGone || p==OpPlace.Redoubt && Run.BaseGone;
                Key("point"+i,T(p.ToString()),here ? Mint : p==to ? Brass : Face,!here && !gone);
                Write("state"+i,T(here ? "here" : gone ? "gone" : i==0 ? "friendly" : "hostile"),here ? Mint : gone || i==0 ? Muted : Fault);
            }
            bool refit=Run.CanRefit && !_game.Trial;
            _buttons["refit"].button.gameObject.SetActive(refit);
            Key("refit",T("yardRefit"),Mint,refit);
            UpdateMotorPool();
            bool garrison=Run.Player.Tactical && to==OpPlace.Redoubt && !Run.BaseGone;
            _buttons["opposition"].button.gameObject.SetActive(garrison);
            if(garrison) Key("opposition",T("force"+Run.Garrison)+(Run.CanSetGarrison ? "   ›" : ""),Brass,Run.CanSetGarrison);
            Write("sector",T("sector"));
            Write("time",T("time",Run.Elapsed,Run.ServiceDays));
            Write("bypass",T("bypass"));
            Write("objective",T(Run.BaseGone ? "returnGoal" : "goal"));
            Write("target",T(to.ToString()));
            Write("help",T(garrison && Run.Garrison!=OpGarrison.Redoubt ? "brief"+Run.Garrison :
                Run.IsFront && to==OpPlace.Redoubt ? "helpFort" : "help"+to));
            Key("terrain",T("route"+route.Terrain)+(direct ? "   ›" : ""),Face,direct);
            Write("distance",T("length",route.Distance,route.Time));
            Write("fuel",T("fuel",route.Cost,Run.Player.Fuel));
            bool risk=route.Cost+route.Reserve>Run.Player.Fuel;
            Write("reserve",T("reserve",route.Reserve),risk ? Fault : Muted);
            Key("ai",T(_game.EnemyAi ? "enabled" : "disabled"),_game.EnemyAi ? Brass : Face,to!=OpPlace.Home);
            Key("weather",T(_game.Weather.ToString())+"   ›",Face,to!=OpPlace.Home);
            Write("status",T(to==OpPlace.Home ? "serviceHome" : _game.EnemyAi ? "resistance" : "practice"));
            Write("garrison",T("depot",Run.Player.Kits,Run.Player.Seals,Run.Player.Charge,Run.Player.Crew.Dead));
            Write("clearance",T(risk && route.Allowed ? "risk" : "block"+route.Block),risk || !route.Allowed ? Fault : Mint);
            bool lost=!route.Allowed && Run.Stranded;
            Key("depart",T(lost ? _game.Confirm ? "yes" : "abandon" : "move"),lost ? Fault : Brass,lost || route.Allowed);
        }
    }
}
