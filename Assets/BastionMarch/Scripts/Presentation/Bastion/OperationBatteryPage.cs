using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private const int Batteries=-5,PageSize=4;
        private RectTransform _groups;
        private int _pageStart;
        private OpBatteryGroup _batteryGroup;

        private static string Payload(OpMount gun,RangeWeapon weapon)
        {
            if(gun.Spec?.Solid==true) return T("solidShot");
            if(gun.Spec?.Rocket==true) return T("rocketShot");
            return Weapon(weapon);
        }

        private void BuildBatteryPage(RectTransform deck,RectTransform group)
        {
            _groups=group;
            Block(group,"Backing",0,0,1073,164,Slate).transform.SetAsFirstSibling();
            Block(group,"Detail",0,0,3,164,Brass);
            Add(deck,"previousPosts",886,13,39,62,()=>PageGuns(-1));
            Add(deck,"nextPosts",1017,13,39,62,()=>PageGuns(1));
            Add(deck,"groups",928,13,86,62,()=>Choose(Batteries));
            foreach(OpBatteryGroup battery in Enum.GetValues(typeof(OpBatteryGroup)))
            {
                Add(group,"battery"+battery,18+260*(int)battery,10,252,42,()=>
                {
                    _batteryGroup=battery;
                    _game.Refresh();
                });
            }
            Field(group,"batteryInfo",18,52,1035,48,18,Letter);
            void Order(string key,int x,OpMode mode)=>
                Add(group,key,x,105,338,45,()=>Edit(()=>_game.Plan.SetGroup(Run.Player,_batteryGroup,mode)));
            Order("batteryCrew",18,OpMode.Crew);
            Order("batteryHold",366,OpMode.Hold);
            Order("batteryPatrol",714,OpMode.Patrol);
        }

        private void PageGuns(int delta)
        {
            int first=_pageStart+PageSize*delta;
            if(first<0 || first>=Run.Player.Posts.Count) return;
            _pageStart=first;
            Choose(first);
        }

        private void UpdateBatteryPage(OperationHull h,bool planning)
        {
            bool modern=h.Design?.Modern==true;
            if(_station>=h.Posts.Count) _station=Pilot;
            if(!modern || _pageStart>=h.Posts.Count) _pageStart=0;
            if(modern && Gun) _pageStart=_station/PageSize*PageSize;
            Show(_groups,modern && _station==Batteries);
            bool more=modern && h.Posts.Count>PageSize;
            _buttons["previousPosts"].button.gameObject.SetActive(more);
            _buttons["nextPosts"].button.gameObject.SetActive(more);
            _buttons["groups"].button.gameObject.SetActive(modern && h.Posts.Count>0);
            if(!modern) return;
            Key("previousPosts","‹",Face,_pageStart>0);
            Key("nextPosts","›",Face,_pageStart+PageSize<h.Posts.Count);
            Key("groups",T("batteryList")+(more ? "\n"+(_pageStart/PageSize+1)+" / "+
                ((h.Posts.Count+PageSize-1)/PageSize) : ""),_station==Batteries ? Brass : Face);
            if(_station!=Batteries) return;
            foreach(OpBatteryGroup battery in Enum.GetValues(typeof(OpBatteryGroup)))
            {
                int count=h.Posts.Count(p=>p.InGroup(battery));
                string key="battery"+battery;
                Key(key,T(key)+"  "+count,battery==_batteryGroup ? Brass : Face,count>0);
            }
            var cmd=_game.Plan;
            int total=0,held=0,personal=0,guards=0,ready=0;
            foreach(var gun in h.Posts.Where(p=>p.InGroup(_batteryGroup)))
            {
                total++;
                if(h.FieldOps || gun.Intercepts) guards++;
                var order=cmd.GetPost(gun.Id);
                if(order.Mode==OpMode.Hold) held++;
                if(order.Mode==OpMode.Player) personal++;
                if(h.InstallationReady(gun.RoomId) && gun.Hp>0) ready++;
            }
            Write("batteryInfo",T("batteryInfo",ready,total,held,personal,T("fire"+cmd.Fire)));
            Key("batteryCrew",T("batteryCrew"),Face,planning && total>0);
            Key("batteryHold",T("batteryHold"),Face,planning && total>0);
            Key("batteryPatrol",T(h.FieldOps ? "smallMode" : "protect"),Face,planning && guards>0);
        }
    }
}
