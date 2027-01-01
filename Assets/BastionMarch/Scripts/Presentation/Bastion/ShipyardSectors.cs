using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk
    {
        internal const int Sectors=4;
        private RectTransform _specification,_sectorCard;
        private OpSector _stamp;

        private void NextSector()
        {
            if(OpWeapons.For(_selected)?.Turret!=true) return;
            _stamp=(OpSector)(((int)_stamp+1)%4);
            Tool(0);
        }

        private void BuildSectorCard(Transform bench)
        {
            _sectorCard=Block(bench,"Bearing plate",10,507,951,112,Panel).rectTransform;
            Field(_sectorCard,"mountName",13,3,378,35,19,Brass,true);
            Field(_sectorCard,"mountArcs",13,37,378,34,17,Mint,true);
            Field(_sectorCard,"mountKit",13,71,378,34,16,Letter);
            foreach(OpSector sector in Enum.GetValues(typeof(OpSector)))
            {
                Add(_sectorCard,"face"+sector,400+135*(int)sector,9,130,39,()=>
                {
                    var p=_grid.Pin;
                    Change(Draft.Bearing(p.x,p.y,sector));
                });
            }
            Field(_sectorCard,"arcHint",402,51,530,55,16,Letter);
        }

        private void SelectMount(Vector2Int p)
        {
            bool Installed(Vector2Int cell)=>Inside(cell) && OpWeapons.For(Current.Rows[cell.y][cell.x])!=null;
            if(Installed(p)) _grid.Pin=p;
            else if(!Installed(_grid.Pin))
            {
                _grid.Pin=new Vector2Int(-1,-1);
                for(int y=OpBlueprint.Height-1;y>=0 && !Inside(_grid.Pin);y--)
                for(int x=0;x<OpBlueprint.Width;x++)
                {
                    var candidate=new Vector2Int(x,y);
                    if(!Installed(candidate)) continue;
                    _grid.Pin=candidate;
                    break;
                }
            }
            if(Inside(_grid.Pin)) _grid.Reveal(_grid.Pin.x,_grid.Pin.y);
        }

        private void SectorCard()
        {
            var p=_grid.Pin;
            var spec=Inside(p) ? OpWeapons.For(Current.Rows[p.y][p.x]) : null;
            var choice=Current.BearingAt(p.x,p.y);
            var fixedArc=Current.SectorAt(p.x,p.y);
            bool selectable=spec?.Turret==true;
            foreach(OpSector sector in Enum.GetValues(typeof(OpSector)))
            {
                bool active=spec!=null && sector==(selectable ? choice : fixedArc);
                Key("face"+sector,T("sector"+sector),active ? Mint : Face,selectable);
            }
            var gun=_built?.Posts.FirstOrDefault(g=>
            {
                var room=_built.Rooms[g.RoomId];
                var box=Current.Footprint(p.x,p.y);
                return room.X+_built.DesignLeft==box.X && room.Y==box.Y+box.Height-1;
            });
            if(gun!=_grid.Sight?.Gun)
                _grid.Sight=gun==null ? null : new ShipyardSight(_built,gun);
            _grid.SetVerticesDirty();
            if(spec==null)
            {
                Set("mountName",T("noWeapons"));
                Set("mountArcs","—",Muted);
                Set("mountKit","—");
                Set("arcHint",T("sectorEmpty"));
                return;
            }
            var full=Draft.Bearing(p.x,p.y,OpSector.Both).TraverseKit(p.x,p.y);
            string kit=!selectable ? T("sectorFixed") : full.MassKg==0 ? T("nativeKit") :
                T(choice==OpSector.Both ? "installedKit" : "traverseKit",full.MassKg,full.Demand);
            Set("mountName",Pos(p)+"   /   "+X(spec.Key)+"   /   "+T("sector"+fixedArc));
            Set("mountKit",kit);
            Set("arcHint",T("sectorHint"));
            var view=_grid.Sight;
            Set("mountArcs",view==null ? T("arcIncomplete") :
                T("arcReadout",Limits(view,true),Limits(view,false)),
                view==null ? Muted : view.Masked ? Fault : Mint);
        }

        private static string Limits(ShipyardSight view,bool rear)
        {
            if(!view.Gun.Covers(rear)) return "—";
            var windows=new List<string>();
            int high=view.Gun.MaxElevation;
            for(int i=view.Gun.MinElevation;i<=high;i++)
            {
                if(!view.Open(rear,i)) continue;
                int start=i;
                while(i<high && view.Open(rear,i+1)) i++;
                windows.Add((start==i ? i.ToString() : start+"…"+i)+"°");
            }
            return windows.Count==0 ? T("masked") : string.Join(", ",windows);
        }
    }

    // One immutable projection per inspected post. Both the text and the
    // drawing consume the exact same samples from the simulation.
    internal sealed class ShipyardSight
    {
        internal readonly OpMount Gun;
        private readonly bool[,] _clear;
        internal readonly bool Masked=true;

        internal ShipyardSight(OperationHull hull,OpMount gun)
        {
            Gun=gun;
            _clear=new bool[2,gun.MaxElevation-gun.MinElevation+1];
            for(int side=0;side<2;side++)
            for(int angle=gun.MinElevation;angle<=gun.MaxElevation;angle++)
            {
                bool clear=OperationBallistics.ClearBearing(hull,gun,side==1,angle);
                _clear[side,angle-gun.MinElevation]=clear;
                if(clear) Masked=false;
            }
        }

        internal bool Open(bool rear,int angle)=>_clear[rear ? 1 : 0,angle-Gun.MinElevation];
    }
}
