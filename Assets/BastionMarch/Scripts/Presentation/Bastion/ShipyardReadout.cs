using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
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

        private bool Mandatory(char key)=>key=='I' ? !Current.Rows.Any(row=>row.Contains('K')) :
            OpBlueprint.Part(key,Current.Frame).Required &&
            (key!='K' || !Current.Rows.Any(row=>row.Contains('I')));

        internal void Refresh()
        {
            bool valid=_built!=null;
            bool edit=!_showModel;
            bool refit=_game.Run!=null;
            Set("head",O("yardTitle"));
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
            Set("catalog",T("catalog"));
            for(int i=0;i<_groups.Length;i++)
            {
                Set("grp"+i,T("grp"+i));
                foreach(var k in _groups[i])
                {
                    bool required=Mandatory(k);
                    bool chosen=_selected==k && _tool==0 && _layer==0;
                    Key("part"+k,X(k)+(required ? " *" : ""),chosen ? Mint : Face);
                }
            }
            Set("required",T("required"));
            for(int i=0;i<4;i++)
            {
                Key("tool"+i,T("tool"+i),_tool==i && _layer==0 ? i==3 ? Fault : Brass : Face);
                Key("sheet"+i,T("sheet"+i),_layer==i ? Mint : Face,i==0 || valid);
            }
            Key("fitGrid",T("center"));
            Key("larger","+"); Key("smaller","−");
            Key("inspectHull",T("view"),Mint,valid);
            UpdatePainter(valid);
            Set("balance",T("balance"));
            Set("plating",T("armor"));
            Set("thickness",T("mm",Current.Armor));
            Key("steelPlus","+",Face,edit && Current.Armor<OpBlueprint.MaxArmor);
            Key("steelMinus","−",Face,edit && Current.Armor>OpBlueprint.MinArmor);
            Set("mount",T("bow"));
            Key("bowType",Gun(Current.BowWeapon),Face,edit);
            Balance(Current.Review());
            Key("trial",T("trial"),Mint,valid);
            ActionKey("commission",T(refit ? "apply" : "launch"),Brass,valid &&
                (!refit || !OperationDrawing.Same(_game.Run.Player.Design,Current)));
            for(int j=0;j<3;j++)
                Key("sample"+j,O("layer"+j),_previewLayer==j ? Mint : Face);
            Key("backToPlan",T("toPlan"),Brass);
            _text["viewHelp"].enabled=GamePreferences.Hints;
            _text["hint"].enabled=GamePreferences.Hints || Inside(_source);
            _buttons["yardLiftView"].button.gameObject.SetActive(!edit && _game.CanInspectLift);
            Key("yardLiftView",O(_game.ShaftCutaway ? "liftDoors" : "liftShaft"),_game.ShaftCutaway ? Mint : Face);
            Set("viewHelp",T("viewHelp"));
            Key("liftTest",T(_game.DemonstrateLift ? "liftStop" : "liftTest"),_game.DemonstrateLift ? Brass : Face,valid);
            Issues();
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
                T("range",review.RangeUnits),
                review.ShellLimit+"  /  "+review.BeltLimit,
                review.KitLimit+"  /  "+review.SealLimit,
                T("margin",(review.CapacityKg-review.MassKg)/1000f),
                (_grid.Model!=null ? _grid.Model.ShieldSlots+" / 12" : "—")
            };
            for(int i=0;i<figures.Length;i++)
            {
                Set("metric"+i,T("metric"+i));
                Set("amount"+i,figures[i],i==7 && review.CapacityKg<review.MassKg ? Fault : Letter);
            }
            int count=review.Issues.Count(i=>i.Severity==2 && i.Code!="access")+
                (review.Issues.Any(i=>i.Code=="access") ? 1 : 0);
            string text=_confirm!=null ? T("ask"+_confirm) : _feedback!=null ? T(_feedback) :
                count>0 ? T("blocked",count) : T("valid");
            Set("verdictShort",text,_confirm!=null || _feedback=="io" || count>0 ? Fault : Mint);
        }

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
                string part=OpBlueprint.Keys.Contains(issue.Key) ? X(issue.Key) : "";
                if(issue.Code=="access") loc+="×"+Current.Review().Issues.Count(j=>j.Code=="access")+"    ";
                Key(button,"   "+T("level"+issue.Severity)+"    "+loc+T("warn"+issue.Code,part));
                _buttons[button].label.color=ShowcaseBatch.Paint(issue.Severity==2 ? Fault : issue.Severity==1 ? Brass : Muted);
            }
        }

        private void Tips()
        {
            var point=_grid.Hover;
            bool inside=Inside(point);
            char here=inside ? Current.Rows[point.y][point.x] : '.';
            var part=OpBlueprint.Part(_selected,Current.Frame);
            Set("pointer",inside ? Pos(point)+"   /   "+(here=='.' ? T("void") : X(here)) :
                T("grid",OpBlueprint.Width,OpBlueprint.MaxDecks(Current.Frame)));
            if(_layer==2 && _built!=null)
            {
                var post=_built.Posts.Where(p=>p.Artillery || p.Light).ElementAt(_feedIndex);
                var trip=_built.FeedRoute(post);
                Set("item",T("trip",post.Id+1,Gun(post.Weapon)));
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
            else
            {
                Set("item",_tool==0 ? X(_selected)+"    /    "+T(Mandatory(_selected) ? "must" : "optional") : T("tool"+_tool));
                Set("partData",_tool==0 ? T("stats",part.Width,part.MassKg,part.Generation-part.Demand,part.Crew) : "—");
                Set("use",T(_tool==0 ? "use"+_selected : "toolHelp"+_tool));
                Set("hint",Inside(_source) && _candidate!=null && !_candidate.Review().Valid ?
                    T("warn"+_candidate.Review().Issues.First(e=>e.Severity==2).Code,"") : T("hint"));
            }
        }
    }
}
