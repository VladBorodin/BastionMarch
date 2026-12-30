using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ArtilleryControls
    {
        private RectTransform _history, _arsenal;
        private Text _logName, _logHint, _pageName, _catalog, _shells, _beam, _tip;
        private readonly Text[] _descriptions=new Text[8];
        private const int Rows=8;
        private readonly Text[] _stamps=new Text[Rows], _messages=new Text[Rows];
        private readonly Guid?[] _links=new Guid?[Rows];
        private readonly List<(GunneryReport report,RangeFact fact)> _entries=new();
        private int _page, _filter;
        internal bool LogOpen => _history && _history.gameObject.activeSelf;
        private bool? _chooseBow;
        private bool Picking => _arsenal && _arsenal.gameObject.activeSelf;

        internal void CloseWeapons()
        {
            if (_arsenal) _arsenal.gameObject.SetActive(false);
            if (_board) _board.gameObject.SetActive(false);
        }

        internal void ResetWindows()
        {
            CloseWeapons();
            if (_history) _history.gameObject.SetActive(false);
            _entries.Clear();
            _page=_filter=0;
        }

        internal void Window(BastionArtillery v,bool log,bool? chooseBow=null)
        {
            _chooseBow=chooseBow;
            bool open=log ? !LogOpen : !Picking;
            _board.gameObject.SetActive(false);
            _history.gameObject.SetActive(open && log);
            _arsenal.gameObject.SetActive(open && !log);
            _page=0;
            Windows(v);
        }

        private bool WindowContains(Vector2 p,Camera camera) =>
            StationsOpen && RectTransformUtility.RectangleContainsScreenPoint(_board,p,camera) ||
            LogOpen && RectTransformUtility.RectangleContainsScreenPoint(_history,p,camera) ||
            Picking && RectTransformUtility.RectangleContainsScreenPoint(_arsenal,p,camera);

        private void BuildWindows(BastionArtillery v)
        {
            Add(_low,"wPick",24,336,260,36,()=>Window(v,false));
            Add(_low,"wRange",290,336,156,36,()=>v.Restart(true,null,!v.Battle.ShortStart));
            Add(_low,"wHistory",452,336,149,36,v.ToggleLog);
            Add(_low,"wFx",607,336,154,36,v.ToggleEffects);

            RectTransform Sheet(string title)
            {
                var sheet=Block(_canvas.transform,title,24,88,1030,424,Ink);
                sheet.raycastTarget=true;
                Block(sheet.transform,"Stripe",0,0,6,424,Brass);
                Block(sheet.transform,"Seam",14,44,1000,1,Face);
                return sheet.rectTransform;
            }
            BuildStations(v,Sheet("Station controls"));
            _arsenal=Sheet("Armament desk");
            _catalog=Label(_arsenal,"Armament",20,2,840,40,22,Brass,true);
            Add(_arsenal,"wClose",880,6,135,32,()=>Window(v,false));
            _shells=Label(_arsenal,"Shells",22,51,476,34,18,Mint,true);
            _beam=Label(_arsenal,"Direct",530,51,485,34,18,Mint,true);
            for (int i=0;i<8;i++)
            {
                int n=i,x=i<4 ? 21 : 529,y=89+74*(i%4);
                Add(_arsenal,"wType"+i,x,y,484,35,()=>
                {
                    if (!v.SelectWeapon((RangeWeapon)n,_chooseBow.HasValue)) return;
                    if (_chooseBow.HasValue) ToggleStations(v);
                    else Window(v,false);
                });
                _descriptions[i]=Label(_arsenal,"Profile "+i,x,y+35,484,31,17,Letter);
            }
            _tip=Label(_arsenal,"Gunnery advice",20,383,994,35,17,Brass);

            _history=Sheet("Battle journal");
            _logName=Label(_history,"Entries",18,2,540,40,22,Brass,true);
            _pageName=Label(_history,"Page",646,3,121,38,18,Letter,true,Center);
            Add(_history,"wOlder",772,6,46,32,()=>{_page++; History(v);});
            Add(_history,"wNewer",823,6,46,32,()=>{_page--; History(v);});
            Add(_history,"wDismiss",880,6,135,32,()=>Window(v,true));
            for (int i=0;i<5;i++)
            {
                int index=i;
                Add(_history,"wFilter"+i,19+i*201,54,193,35,()=>
                {
                    _filter=index;
                    _page=0;
                    History(v);
                });
            }
            for (int i=0;i<Rows;i++)
            {
                int row=i,y=98+i*36;
                if (i%2==0) Block(_history,"Row",16,y,1000,35,0x1e2b2c);
                _stamps[i]=Label(_history,"When "+i,24,y,176,35,16,Muted,true);
                _messages[i]=Label(_history,"Notice "+i,208,y,683,35,18,Letter);
                Add(_history,"wInspect"+i,897,y+2,112,31,()=>
                {
                    if (_links[row] is Guid id) v.GoTo(id);
                });
            }
            _logHint=Label(_history,"History advice",22,386,990,32,17,Muted);
            ResetWindows();
        }

        private void Windows(BastionArtillery v)
        {
            var r=v.Battle;
            Key("wPick",T("arsenal",T(v.Order.Weapon.ToString())),Picking ? Mint : Face);
            Key("wRange",T(r.ShortStart ? "longStart" : "bench"),Face,v.Planning);
            Key("wHistory",T("openLog"),LogOpen ? Mint : v.VisibleFires>0 ? Fault : Face);
            Key("wFx",T(v.Effects ? "effectsOn" : "effectsOff"),v.Effects ? Face : Brass);
            if (Picking)
            {
                _catalog.text=T(_chooseBow.HasValue ? _chooseBow.Value ? "bowStation" : "roofStation" : "weaponTitle");
                _tip.text=T("weaponHelp");
                _shells.text=T("roofTitle");
                _beam.text=T("directTitle");
                Key("wClose",T("closePanel"));
                for (int i=0;i<8;i++)
                {
                    var weapon=(RangeWeapon)i;
                    bool bow=RangeArmament.Direct(weapon);
                    var focus=_chooseBow switch { true=>v.BowOrder, false=>v.RoofOrder, _=>v.Order };
                    Key("wType"+i,T(weapon.ToString()),weapon==focus.Weapon ? Brass : Face,
                        v.Planning && (!_chooseBow.HasValue || bow==_chooseBow));
                    _descriptions[i].text=T("desc"+weapon);
                }
            }
            if (LogOpen) History(v);
            Stations(v);
        }

        private static bool Disclosed(BastionArtillery v,GunneryReport report,RangeFact f)
        {
            if (!v.Playing || report!=v.Battle.Last) return true;
            // The phase-end loss must replace the last countdown as soon as the
            // explosion is visible, including when paused during the flash.
            if (f.Notice==RangeNotice.CookOff) return !v.BeforeHit;
            if (v.ShellTime<=0 || v.ShellTime<(float)f.Time) return false;
            return v.Sighting.HasValue || f.Notice!=RangeNotice.Incoming &&
                (f.Notice!=RangeNotice.Contact || !report.Events[f.Index].Friendly);
        }

        private void History(BastionArtillery v)
        {
            _entries.Clear();
            var journal=v.Battle.Journal;
            for (int i=journal.Count-1;i>=0;i--)
            {
                var report=journal[i];
                for (int j=report.Facts.Count-1;j>=0;j--)
                {
                    var f=report.Facts[j];
                    if (_filter>0 && (int)f.Topic!=_filter-1) continue;
                    if (!Disclosed(v,report,f)) continue;
                    _entries.Add((report,f));
                }
            }
            int pages=Math.Max(1,(_entries.Count+Rows-1)/Rows);
            _page=Math.Clamp(_page,0,pages-1);
            _logName.text=T("logTitle",_entries.Count);
            _logHint.text=T(_entries.Count>0 ? "logHelp" : _filter>0 ? "quietLog" : "noReports");
            _pageName.text=T("page",_page+1,pages);
            Key("wOlder","<",Face,_page+1<pages);
            Key("wNewer",">",Face,_page>0);
            Key("wDismiss",T("closePanel"));
            for (int i=0;i<5;i++)
                Key("wFilter"+i,T(i==0 ? "allFacts" : ((RangeTopic)(i-1)).ToString()),_filter==i ? Mint : Face);
            for (int i=0;i<Rows;i++)
            {
                int index=_page*Rows+i;
                var entry=_entries.Count>index ? _entries[index] : default;
                var f=entry.fact;
                _links[i]=f?.ModuleId;
                _stamps[i].gameObject.SetActive(f!=null);
                _messages[i].gameObject.SetActive(f!=null);
                _buttons["wInspect"+i].button.gameObject.SetActive(_links[i].HasValue);
                if (f==null) continue;
                Key("wInspect"+i,T("goPost"));
                _stamps[i].text=T("stamp",f.Turn,f.Phase);
                _messages[i].color=ShowcaseBatch.Paint(f.Topic switch
                {
                    RangeTopic.Damage => Fault, RangeTopic.Crew => Brass, RangeTopic.Recon => Mint, _=>Letter
                });
                _messages[i].text=Message(v,entry.report,f);
            }
        }

        private static string Message(BastionArtillery v,GunneryReport r,RangeFact f)
        {
            string word=f.Notice.ToString();
            string module=f.ModuleId is Guid id && v.Battle.Own.Equipment.Hull.TryGetModule(id,out var m)
                ? Name(m) : T("exterior");
            int i=f.Index;
            switch (f.Notice)
            {
                case RangeNotice.Depart:
                case RangeNotice.Construction: return T(word,T(r.Intel.Mission.ToString()));
                case RangeNotice.Fired:
                case RangeNotice.Stopped:
                    var mount=f.Part==0 ? r.Roof : r.Bow;
                    return T(f.Notice==RangeNotice.Fired ? "mountShot" : "mountBlocked",
                        f.Part==0 ? 9 : 12,T(mount.Weapon.ToString()),Cycle(mount));
                case RangeNotice.Smoke:
                case RangeNotice.Spread:
                case RangeNotice.Wounds:
                case RangeNotice.Blast:
                    var hazard=r.Hazards.Sites[i];
                    return T(word,module,f.Notice==RangeNotice.Smoke ? hazard.Smoke :
                        f.Notice==RangeNotice.Wounds ? hazard.Wounded : hazard.Damage,
                        string.Join(", ",hazard.WoundedTeams));
                case RangeNotice.MedicRoute:
                case RangeNotice.AirClear: return T(word,module);
                case RangeNotice.OpenBreach:
                case RangeNotice.Sealed:
                    var breach=r.Hazards.Breaches[i];
                    return T(word,breach.Face.Cell.X+1,breach.Face.Cell.Deck+1,module);
                case RangeNotice.Fuse: return T(word,r.Hazards.MagazineCountdown,r.Hazards.MagazineProgress);
                case RangeNotice.CookOff: return T(word,r.Hazards.LostPackages);
                case RangeNotice.SealWork: return T(word,r.Hazards.SealProgress);
                case RangeNotice.Aid: return T(word,r.Hazards.AidedTeam);
                case RangeNotice.Emergency: return T(word,T(r.Hazards.Emergency.ToString()));
                case RangeNotice.Miss: return T(word,r.Events[i].Strike.Point.X.ToString("0.#"));
                case RangeNotice.Contact:
                    var e=r.Events[i];
                    return e.Friendly ? T(word,e.Strike.Point.X.ToString("0.#"),T(e.Weapon.ToString())) :
                        T("ownImpact",T(e.Weapon.ToString()));
                case RangeNotice.Plate:
                    var effect=r.Events[i].Strike.Impact;
                    var plate=effect.Plates[f.Part];
                    return T(word,plate.Face.Cell.X+1,plate.Face.Cell.Deck+1,plate.Damage,plate.Remaining,
                        T(f.Part==0 && effect.BurnThrough ? "melted" : plate.Penetrated ? "through" : plate.Remaining==0 ? "broken" : "resisted"))+
                        (f.Part==0 && effect.Heat>0 ? T("plateHeat",effect.Heat) : "");
                case RangeNotice.Compartment:
                    var part=r.Events[i].Strike.Impact.Modules[f.Part];
                    return T(word,module,part.Damage,part.After,part.Ignited ? T("lit") : "");
                case RangeNotice.Team:
                    var hit=r.Repair.Hits[i];
                    return T(word,hit.TeamNumber,module,hit.Morale,
                        T(hit.LostPatch ? "breachAgain" : hit.Critical || hit.Destroyed ? "casualty" : "damageAlarm"));
                case RangeNotice.Burning:
                case RangeNotice.Fighting:
                case RangeNotice.Extinguished:
                    var site=r.Fires.Sites[i];
                    return T(word,module,site.Intensity,site.Damage,site.Pump ? T("foam") : "",site.TeamNumber);
                case RangeNotice.Repair: return T(word,r.Repair.RepairTeamNumber,module,RepairState(r.Repair));
                case RangeNotice.Sound: return r.Intel.Visual ? T("loud") :
                    T(word,r.Intel.MinX.Value.ToString("0"),r.Intel.MaxX.Value.ToString("0"));
                case RangeNotice.Acquired: return T(word,r.Intel.IdentifiedX.Value.ToString("0.#"));
                case RangeNotice.Lost: return T("LostFix");
                default: return T(word);
            }
        }
    }
}
