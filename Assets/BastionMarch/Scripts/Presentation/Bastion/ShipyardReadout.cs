using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk
    {
        private void ActionKey(string key,string label,int fill=Face,bool enabled=true)
        {
            bool yes=_confirm==key;
            Key(key,yes ? T("yes") : label,yes ? Fault : fill,enabled);
        }

        internal void Refresh()
        {
            bool valid=_built!=null;
            bool edit=!_showModel;
            bool refit=_game.Run!=null;
            Set("head",T("modern"));
            Set("unit",(Dirty ? "*  " : "")+O("id"+Current.Frame));
            _editor.gameObject.SetActive(edit);
            _preview.gameObject.SetActive(!edit);
            ActionKey("undo",T("undo"),Face,edit && Draft.CanUndo);
            ActionKey("redo",T("redo"),Face,edit && Draft.CanRedo);
            ActionKey("stock",T("stock"),Face,edit);
            ActionKey("blank",T("blank"),Face,edit);
            ActionKey("shelf",T("shelf",_shelf+1)+(_occupied ? "  •" : "  –"),_occupied ? Mint : Face);
            ActionKey("store",T("store"));
            ActionKey("recall",T("recall"),Face,edit && _occupied);
            Key("locale",BastionTexts.CurrentLanguageCode=="ru" ? "EN" : "RU");
            Key("yardSettings",BastionTexts.Ui("settings.title"));
            ActionKey("closeYard",T(edit ? refit ? "backMap" : "backHall" : "toPlan"));
            Catalogue();
            for(int i=0;i<4;i++)
                Key("tool"+i,ToolCaption(i),_tool==i && _layer==0 ? i==3 ? Fault : Brass : Face);
            for(int i=0;i<=Sectors;i++)
                Key("sheet"+i,T("sheet"+i),_layer==i ? Mint : Face,i==0 || valid || i==Sectors);
            _specification.gameObject.SetActive(_layer!=Sectors);
            _sectorCard.gameObject.SetActive(_layer==Sectors);
            if(_layer==Sectors) SectorCard();
            Key("fitGrid",T("center"));
            Key("larger","+"); Key("smaller","−");
            Key("inspectHull",T("view"),Mint,valid);
            UpdatePainter(valid);
            Set("balance",T("balance"));
            Set("plating",T("armor"));
            Set("thickness",T("mm",Current.Armor));
            Key("steelPlus","+",Face,edit && Current.Armor<OpBlueprint.MaxArmor);
            Key("steelMinus","−",Face,edit && Current.Armor>OpBlueprint.MinArmor);
            Set("mount",T("standardGun"));
            Key("bowType",Gun(Current.BowWeapon),Face,edit && (_selected=='N' ||
                Current.Rows.Any(row=>row.Contains('N'))));
            Balance(Current.TacticalReview());
            Key("trial",T("trial"),Mint,valid);
            ActionKey("commission",T(refit ? "apply" : "launch"),Brass,valid &&
                (!refit || !_game.Run.Player.Tactical || !OperationDrawing.Same(_game.Run.Player.Design,Current)));
            for(int j=0;j<3;j++)
                Key("sample"+j,O("layer"+j),_previewLayer==j ? Mint : Face);
            Key("backToPlan",T("toPlan"),Brass);
            _text["viewHelp"].enabled=GamePreferences.Hints;
            _buttons["yardLiftView"].button.gameObject.SetActive(!edit && _game.CanInspectLift);
            Key("yardLiftView",O(_game.ShaftCutaway ? "liftDoors" : "liftShaft"),_game.ShaftCutaway ? Mint : Face);
            Set("viewHelp",T("viewHelp"));
            Key("liftTest",T(_game.DemonstrateLift ? "liftStop" : "liftTest"),_game.DemonstrateLift ? Brass : Face,valid);
            Issues();
            Brush();
            Tips();
        }

        private void Balance(OpReview review)
        {
            void Meter(int i,int current,int maximum,string value,int alert)
            {
                Set("meter"+i,T("meter"+i));
                int tint=current>maximum ? alert : Mint;
                Set("read"+i,value,tint);
                _gauges[i].color=ShowcaseBatch.Paint(tint);
                _gauges[i].rectTransform.sizeDelta=new Vector2(282*Mathf.Clamp01((float)current/Math.Max(1,maximum)),6);
            }
            Meter(0,review.MassKg,review.CapacityKg,T("tons",review.MassKg/1000f,review.CapacityKg/1000f),Fault);
            Meter(1,review.Demand,review.Generation,review.Demand+" / "+review.Generation,Fault);
            int watch=(review.Crew+1)/2;
            Meter(2,watch,review.Beds,review.Crew+" · "+watch+" / "+review.Beds,Brass);
            string[] figures={
                review.Columns+" × "+review.Decks+"  /  "+review.DeckLimit,
                T("mass",review.ArmorKg/1000f),
                review.DriveCount+"  /  "+review.HorsePower,
                review.FuelLimit+"  /  "+review.FuelRate,
                T("roadSpeed",review.RangeUnits,review.Cruise),
                review.ShellLimit+"  /  "+review.BeltLimit,
                review.KitLimit+"  /  "+review.SealLimit,
                T("margin",(review.CapacityKg-review.MassKg)/1000f),
                _grid.Model!=null ? _grid.Model.ShieldSlots+" / "+BastionGrid.ShieldInstallationLimit : "—",
                review.Posts.ToString(),
                review.PatrolCost>0 ? review.PatrolCost+" / "+review.ReturnCost : "—",
                review.ManeuverCost>0 ? review.ManeuverCost.ToString() : "—"
            };
            for(int i=0;i<figures.Length;i++)
            {
                Set("metric"+i,T("metric"+i));
                bool alert=i==7 && review.CapacityKg<review.MassKg ||
                    i>=10 && review.Issues.Any(j=>j.Code=="reserveFuel");
                Set("amount"+i,figures[i],alert ? Fault : Letter);
            }
            int count=review.Issues.Count(i=>i.Severity==2 && i.Code!="access")+
                (review.Issues.Any(i=>i.Code=="access") ? 1 : 0);
            bool migrating=_confirm=="commission" && _game.Run?.Player.Tactical==false;
            string text=migrating ? T("askMigration") : _confirm!=null ? T("ask"+_confirm) : _feedback!=null ? T(_feedback) :
                count>0 ? T("blocked",count) : T("valid");
            Set("verdictShort",text,_confirm!=null || _feedback=="io" || count>0 ? Fault : Mint);
        }

        private static string Warning(OpIssue issue) => T("warn"+issue.Code,
            OpBlueprint.Keys.Contains(issue.Key) || OpBlueprint.NewKeys.Contains(issue.Key) ? X(issue.Key) : "");

        private void Issues()
        {
            int pages=Math.Max(1,(_issues.Length+2)/3);
            int errors=_issues.Count(i=>i.Severity==2), risks=_issues.Count(i=>i.Severity==1);
            Set("verdict",T("diagnostic",errors,risks,_issues.Length-errors-risks),errors>0 ? Fault : Letter);
            Set("page",(_page+1)+" / "+pages);
            Key("prevIssue","‹",Face,_page>0);
            Key("nextIssue","›",Face,_page+1<pages);
            for(int i=0;i<3;i++)
            {
                int n=i+3*_page;
                bool active=n<_issues.Length;
                string button="issue"+i;
                _buttons[button].button.gameObject.SetActive(active);
                if(!active) continue;
                var issue=_issues[n];
                string loc=OperationDraft.Inside(issue.X,issue.Y) ? Pos(new Vector2Int(issue.X,issue.Y))+"   " : "";
                if(issue.Code=="access") loc+="×"+Current.TacticalReview().Issues.Count(j=>j.Code=="access")+"    ";
                Key(button,"   "+T("level"+issue.Severity)+"    "+loc+Warning(issue));
                _buttons[button].label.color=ShowcaseBatch.Paint(issue.Severity==2 ? Fault : issue.Severity==1 ? Brass : Muted);
            }
        }

        private void Tips()
        {
            var point=_grid.Hover;
            bool inside=Inside(point);
            char here=inside ? Current.Rows[point.y][point.x] : '.';
            var part=Current.Part(_selected,_size.Width,_size.Height);
            _text["hint"].enabled=GamePreferences.Hints || Inside(_source);
            if(inside)
            {
                var box=Current.Footprint(point.x,point.y);
                string size=box.Width>1 || box.Height>1 ? "  "+T("blockSize",box.Width,box.Height) : "";
                Set("pointer",Pos(point)+"   /   "+(here=='.' ? T("void") : X(here))+size);
            }
            else Set("pointer",T("grid",OpBlueprint.Width,OpBlueprint.MaxDecks(Current.Frame)));
            if(_layer==Sectors) return;
            if(_layer==2 && _built!=null)
            {
                if(_supplied.Length==0)
                {
                    Set("item",T("sheet2"));
                    Set("partData","—");
                    Set("use",T("noSupply"));
                    Set("hint",T("inspectHint"));
                    return;
                }
                var post=_supplied[_feedIndex];
                var trip=_built.FeedRoute(post);
                Set("item",T("trip",post.Id+1,post.Spec==null ? Gun(post.Weapon) : X(post.Spec.Key)));
                Set("partData",trip.Available ? T(trip.Automatic ? "auto" : "manual",trip.Phases) : O("yardCut"));
                Set("use",trip.Available ? T("line",trip.Depot,trip.Path.Count-1,post.RoomId) : O("yardCut"));
                Set("hint",T("feedHint"));
            }
            else if(_layer==1 || _layer==3)
            {
                var room=!inside ? null : _built?.RoomAt(new OpPoint((point.x-_built.DesignLeft+.5)*3,(point.y+.5)*2));
                Set("item",T(_layer==1 ? "passages" : "living"));
                Set("partData",room==null ? "—" : _layer==1 ?
                    T("links",room.Id,_built.Neighbors(room.Id).Count()) : room.Habitat.HasValue ?
                    BastionTexts.Ui("showcase.room"+(room.IsCabin ? "Cabin" : room.Habitat.Value.ToString())) : T("noBeds"));
                Set("use",T(_layer==1 ? "pathsHint" : "livingHint"));
                Set("hint",T("inspectHint"));
            }
            else FittingTips(part,here);
        }

        private void FittingTips(OpPart part,char here)
        {
            bool remove=_quickRemove || _tool==3 && !Cutting;
            bool trim=remove && Cutting && here=='X';
            bool install=_tool==0 && !remove;
            bool lift=_selected=='S';
            int height=lift ? Math.Max(1,Current.TacticalReview().Decks) : part.Height;
            int units=_selected=='J' ? _shieldWidth : 1;
            var title=lift ? T("shaftFoot",height) : X(_selected);
            Set("item",remove ? T(trim ? "frameRemove" : "removeModule") : !install ? ToolCaption(_tool) :
                Cutting ? T("frameFloor") : title+"    /    "+T(Current.Mandatory(_selected) ? "must" : "optional"));
            Set("partData",!install ? "—" : T("partSize",part.Width*units,height,
                part.MassKg*units*(lift ? height : 1),(part.Generation-part.Demand)*units,part.Crew));
            Set("use",T(Usage(remove,trim)));
            string warning=_brushWarning;
            if(Inside(_source) && _candidate!=null && !_candidate.TacticalReview().Valid)
                warning=Warning(_candidate.TacticalReview().Issues.First(e=>e.Severity==2));
            if(remove && _crossedCell) warning=T("cutCancelled");
            string hint=warning;
            if(hint==null && install && OpWeapons.For(_selected,Current.BowWeapon) is { } gun)
                hint=WeaponData(gun);
            if(hint==null && install && _size.Width>1) hint=BlockData(part);
            _text["hint"].enabled|=hint!=null;
            Set("hint",hint ?? T(PointerSelection ? "pointerHelp" : "keyHelp"),warning!=null ? Fault : Muted);
        }

        private static string BlockData(OpPart part)
        {
            string capacity=part.Role switch
            {
                OpRole.Fuel=>T("blockFuel",part.Fuel),
                OpRole.Generator=>T("blockPower",part.Generation),
                OpRole.Magazine=>T("blockAmmo",part.Shells,part.Belts),
                OpRole.Quarters=>T("blockBerths",part.Berths),
                OpRole.Workshop=>T("blockKits",part.RepairKits),
                _=>null
            };
            string detail=part.Height>1 ? T("blockLevels") : T("blockSingle");
            return capacity==null ? detail : capacity+"    /    "+detail;
        }

        private string Usage(bool remove,bool trim)
        {
            if(trim) return "cutHelp";
            if(remove) return "detachHelp";
            if(_tool==1) return "systemSwap";
            if(_tool==2) return "systemCopy";
            if(Cutting) return _tool==3 ? "cutHelp" : "framePaint";
            if(OpBlueprint.NewKeys.Contains(_selected)) return "armInfo"+_selected;
            if("STYNUQA".Contains(_selected)) return "modernUse"+_selected;
            return "use"+_selected;
        }

        private static string WeaponData(OpWeaponSpec gun)
        {
            var modes=gun.Options;
            var primary=modes[0];
            int reach=gun.ReachFor(primary),heat=RangeArmament.Heat(primary),delay=gun.ReloadDelay(primary);
            string data=!gun.Energy ? T("weaponSolid",reach,gun.Capacity,gun.Burst,heat,delay) :
                modes.Length==1 ? T("weaponEnergy",reach,gun.Cost(primary),heat,delay) :
                T("weaponDual",reach,gun.Cost(primary),gun.Cost(modes[1]),heat,RangeArmament.Heat(modes[1]),
                    delay,gun.ReloadDelay(modes[1]));
            if(gun.Heavy) return data+"    /    "+T("weaponDeploy",OpMount.DeploymentPhases);
            return GamePreferences.Hints && PointerSelection ? data+"    /    "+T("fastDetach") : data;
        }

        private string ToolCaption(int id)=>T(id==3 ? Cutting ? "trim" : "removeModule" :
            id==0 && Cutting ? "extend" : "tool"+id);
    }
}
