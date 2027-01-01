using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ShipyardDesk
    {
        internal OperationDraft Draft { get; private set; }
        private OpBlueprint Current => Draft.Current;
        private OpBlueprint _base, _candidate;
        private OperationHull _built;
        private char _selected='X';
        private int _tool,_shelf,_page,_layer,_feedIndex,_previewLayer;
        private Vector2Int _source=new(-1,-1);
        private bool _showModel, _occupied;
        private string _confirm, _feedback;
        private Vector2 _lastMouse;
        private bool _drag;
        private bool _quickRemove,_crossedCell;
        private OpMount[] _supplied=Array.Empty<OpMount>();
        private string _brushWarning;
        private OpIssue[] _issues=Array.Empty<OpIssue>();
        private bool Dirty=>!OperationDrawing.Same(_base,Current);
        private bool Moving=>_tool is 1 or 2;

        internal void Open(OpBlueprint drawing)
        {
            _base=drawing;
            Draft=new OperationDraft(drawing);
            _shelf=_layer=_feedIndex=_tool=_page=0;
            _selected='X';
            _section=PageKind.Frame;
            _stamp=OpSector.Auto;
            _shieldWidth=2;
            _size=default;
            Resume();
        }

        internal void Resume()
        {
            Visible=true;
            _source=_grid.Hover=_grid.Pin=new Vector2Int(-1,-1);
            _occupied=_game.HasDrawing(_shelf);
            _confirm=_feedback=null;
            _showModel=_painting=false;
            Apply(true);
        }

        private void Apply(bool fit=false)
        {
            _candidate=null;
            _quickRemove=_crossedCell=false;
            _source=new Vector2Int(-1,-1);
            _grid.Plan=Current;
            _section=SectionFor(_selected);
            _built=Current.TacticalReview().Valid ? Current.BuildTactical() : null;
            _grid.Model=_built;
            _supplied=_built?.Posts.Where(p=>p.UsesShells || p.Light).ToArray() ?? Array.Empty<OpMount>();
            if(fit)
            {
                _grid.Hover=new Vector2Int(-1,-1);
                _grid.Fit();
            }
            if(_built==null && _layer!=Sectors) _layer=0;
            _page=0;
            if(_layer==Sectors) SelectMount(_grid.Pin);
            else _grid.Pin=new Vector2Int(-1,-1);
            // All disconnected bays remain marked on the drawing. Keep
            // downstream access failures together after structural errors.
            var problems=Current.TacticalReview().Issues;
            _issues=problems.Where(i=>i.Severity==2 && i.Code!="access")
                .Concat(problems.Where(i=>i.Code=="access").Take(1))
                .Concat(problems.Where(i=>i.Severity<2).OrderByDescending(i=>i.Severity)).ToArray();
            UpdateSheet();
            Refresh();
        }

        private void UpdateSheet()
        {
            _grid.Layer=_layer;
            _grid.Route.Clear();
            if(_layer==2 && _supplied.Length>0)
            {
                _feedIndex%=_supplied.Length;
                var route=_built.FeedRoute(_supplied[_feedIndex]);
                if(route.Available) _grid.Route.AddRange(route.Path);
            }
            _grid.SetVerticesDirty();
        }

        private void Sheet(int layer)
        {
            Cancel();
            if(layer==2) _feedIndex=_layer==2 ? _feedIndex+1 : 0;
            _layer=layer;
            if(layer==Sectors) SelectMount(_grid.Pin);
            UpdateSheet();
            Refresh();
        }

        private void Cancel()
        {
            _confirm=_feedback=null;
            _source=new Vector2Int(-1,-1);
            _grid.Plan=Current;
            _grid.Model=_built;
            _candidate=null;
            _quickRemove=_crossedCell=false;
            _brushWarning=null;
            _grid.SetVerticesDirty();
        }

        private void Step(bool redo)
        {
            Cancel();
            if(redo ? Draft.Redo() : Draft.Undo()) Apply();
            else Refresh();
        }

        private void Change(OpBlueprint next,bool fit=false)
        {
            Cancel();
            if(Draft.Commit(next) || fit) Apply(fit);
            else Refresh();
        }

        private void Tool(int id)
        {
            Cancel();
            _tool=id;
            _layer=0;
            UpdateSheet();
            Refresh();
        }

        private void Select(char k,int width=1,int height=1)
        {
            if(_selected!=k) _stamp=OpSector.Auto;
            _selected=k;
            _size=OpBlueprint.SupportsBlock(k,width,height) ? (width,height) : default;
            _section=SectionFor(k);
            Tool(0);
        }

        private static PageKind SectionFor(char key) => key switch
        {
            'J'=>PageKind.Shields,
            'X'=>PageKind.Frame,
            _=>OpWeapons.For(key)==null ? PageKind.Systems : PageKind.Weapons
        };

        private void NextGun()
        {
            var next=Bow[(Array.IndexOf(Bow,Current.BowWeapon)+1)%Bow.Length];
            Change(Draft.Configure(Current.Armor,next));
        }

        private void Plate(int sign)
        {
            int armor=Math.Clamp(Current.Armor+sign*(Keyboard.current?.shiftKey.isPressed==true ? 1 : 4),
                OpBlueprint.MinArmor,OpBlueprint.MaxArmor);
            Change(Draft.Configure(armor,Current.BowWeapon));
        }

        private void ResetPlan(bool empty)
        {
            if(!Ask(empty ? "blank" : "stock")) return;
            _selected='X';
            _size=default;
            _tool=_layer=0;
            var next=empty ? Draft.Blank() : OpBlueprint.Template(Current.Frame);
            _stamp=OpSector.Auto;
            Change(next.Upgrade(),true);
        }

        private void Page(int direction)
        {
            Cancel();
            _page=Math.Clamp(_page+direction,0,Math.Max(0,(_issues.Length-1)/3));
            Refresh();
        }

        private void Locate(int index)
        {
            var issue=_issues[_page*3+index];
            if(OpBlueprint.Keys.Contains(issue.Key) || OpBlueprint.NewKeys.Contains(issue.Key))
                Select(issue.Key);
            else Tool(0);
            _grid.Pin=new Vector2Int(issue.X,issue.Y);
            _grid.Reveal(issue.X,issue.Y);
            Refresh();
        }

        private bool Ask(string key)
        {
            if(_confirm==key) { Cancel(); return true; }
            Cancel();
            _confirm=key;
            Refresh();
            return false;
        }

        private void NextSlot()
        {
            Cancel();
            _shelf=(_shelf+1)%4;
            _occupied=_game.HasDrawing(_shelf);
            Refresh();
        }

        private void Store()
        {
            if(_occupied && !Ask("store")) return;
            Cancel();
            bool written=_game.StoreDrawing(_shelf);
            if(written) { _base=Current; _occupied=true; }
            _feedback=written ? "saved" : "io";
            Refresh();
        }

        private void Load()
        {
            if(Dirty && !Ask("recall")) return;
            Cancel();
            var plan=_game.ReadDrawing(_shelf);
            if(plan!=null)
            {
                _base=plan.Upgrade();
                _stamp=OpSector.Auto;
                _tool=_layer=0;
                Change(_base,true);
                _feedback=plan.Modern ? "loaded" : "converted";
            }
            else _feedback="io";
            Refresh();
        }

        private void Trial()
        {
            if(_built==null) return;
            LeavePreview();
            _game.TrialRun();
        }

        private void Commission()
        {
            if(_built==null) return;
            if(_game.Run!=null && !Ask("commission")) return;
            if(!_game.Launch(Current)) { _feedback="invalid"; Refresh(); }
        }

        private void Back()
        {
            if(_showModel) { LeavePreview(); return; }
            if(Dirty && !Ask("closeYard")) return;
            _game.ExitWorkshop();
        }

        private void Preview(int layer)
        {
            if(_built==null) return;
            Cancel();
            if(layer!=0) _painting=false;
            _showModel=true;
            _previewLayer=layer;
            _game.FitView(_built,layer);
            Refresh();
        }

        private void LeavePreview()
        {
            Cancel();
            _showModel=_painting=false;
            _game.FitView(null,0);
            Refresh();
        }

        internal void Begin(Vector2Int p)
        {
            if(_showModel || !Inside(p)) return;
            if(_layer==Sectors)
            {
                Cancel();
                SelectMount(p);
                Refresh();
                return;
            }
            if(_layer!=0)
            {
                // Inspection changes the pinned cell only. The brush, sector
                // and shield width remain those selected on the assembly sheet.
                _grid.Pin=p;
                Refresh();
                return;
            }
            Cancel();
            if(Keyboard.current?.altKey.isPressed==true)
            {
                char key=Current.Rows[p.y][p.x];
                if(key=='J')
                {
                    int width=Current.Footprint(p.x,p.y).Width;
                    if(width is 1 or 2 or 4) _shieldWidth=width;
                }
                if(key!='.')
                {
                    _stamp=Current.BearingAt(p.x,p.y);
                    _selected=key;
                    var box=Current.Footprint(p.x,p.y);
                    Select(key,box.Width,box.Height);
                }
                return;
            }
            // Ctrl modifies only a pointer selection. Binding selection itself to
            // a Ctrl keyboard chord must never silently turn it into a removal.
            _quickRemove=Keyboard.current?.ctrlKey.isPressed==true && PointerSelection;
            _source=p;
            Aim(p);
        }

        private static bool PointerSelection=>
            GameInput.Token(GameCommand.Select).StartsWith("Mouse",StringComparison.Ordinal);

        private bool Cutting=>_section==PageKind.Frame;
        private OpBlueprint RemoveAt(Vector2Int point) =>
            Cutting && Current.Rows[point.y][point.x]=='X'
                ? Draft.FrameRect(point.x,point.y,point.x,point.y,true)
                : Draft.Dismantle(point.x,point.y);

        private OpBlueprint Proposal(Vector2Int p)
        {
            if(_quickRemove)
            {
                _crossedCell|=p!=_source;
                return _crossedCell ? null : RemoveAt(p);
            }
            if(!Inside(p)) return null;
            if(Moving) return Draft.Transfer(_source.x,_source.y,p.x,p.y,_tool==2);
            if(Cutting) return Draft.FrameRect(_source.x,_source.y,p.x,p.y,_tool==3);
            if(_tool==3) return _source==p ? RemoveAt(p) : null;
            if(_selected=='J') return Draft.Shield(p.x,p.y,_shieldWidth);
            if(_size.Width>0) return Draft.SystemStroke(_source.x,_source.y,p.x,p.y,_selected,_size.Width,_size.Height);
            return Draft.Stroke(_source.x,_source.y,p.x,p.y,_selected,_stamp);
        }

        private void Brush()
        {
            _grid.Brush=_layer==0 && _tool==0 && !Inside(_source) && !_showModel ? _selected : '.';
            _grid.EmitterWidth=_shieldWidth;
            _grid.BlockSize=_size;
            _grid.FieldPreview=null;
            _grid.Cut=_quickRemove || _tool==3;
            _brushWarning=null;
            var p=_grid.Hover;
            if(_grid.Brush=='J' && Inside(p) && Current.Rows[p.y][p.x]=='X')
            {
                var proposed=Draft.Shield(p.x,p.y,_shieldWidth);
                if(OperationDrawing.Same(proposed,Current)) _brushWarning=T("needsSpace");
                else if(proposed.TacticalReview().Valid) _grid.FieldPreview=proposed.BuildTactical();
                else _brushWarning=Warning(proposed.TacticalReview().Issues.First(e=>e.Severity==2));
            }
            else if(_grid.Brush is not ('.' or 'X') && Inside(p) && Current.Rows[p.y][p.x]=='X' &&
                !Current.CanMount(p.x,p.y,_grid.Brush,_size.Width,_size.Height))
            {
                var proposal=_size.Width>0 ? Draft.SystemBlock(p.x,p.y,_grid.Brush,_size.Width,_size.Height) :
                    Draft.Paint(p.x,p.y,_grid.Brush);
                var fault=proposal.TacticalReview().Issues.FirstOrDefault(e=>e.Severity==2 && e.Key==_grid.Brush &&
                    e.X==p.x && e.Y>=p.y);
                _brushWarning=fault.Severity==2 ? Warning(fault) : T(_grid.Brush=='S' ? "shaftClear" : "needsSpace");
            }
            _grid.SetVerticesDirty();
        }

        internal void Aim(Vector2Int p)
        {
            if(_showModel) return;
            if(Inside(_source))
            {
                _candidate=Proposal(p);
                _grid.Plan=_candidate ?? Current;
                _grid.Model=OperationDrawing.Same(_grid.Plan,Current) ? _built : null;
                if(_selected=='J' && _grid.Model==null && _grid.Plan.TacticalReview().Valid)
                    _grid.Model=_grid.Plan.BuildTactical();
                Balance(_grid.Plan.TacticalReview());
            }
            Brush();
            Tips();
        }

        internal void End(Vector2Int p)
        {
            if(!Inside(_source)) return;
            Aim(p);
            var next=_candidate;
            bool cancelled=_quickRemove && _crossedCell;
            bool failed=!_quickRemove && Moving && Inside(p) && _source!=p && OperationDrawing.Same(Current,next);
            bool clipped=_tool==0 && _selected=='S' && Inside(p) && Current.Rows[p.y][p.x]!='S' &&
                OperationDrawing.Same(Current,next) && !_quickRemove;
            bool denied=_tool==0 && !Cutting && !_quickRemove && Inside(p) &&
                OperationDrawing.Same(Current,next);
            bool occupied=Cutting && _tool==3 && Inside(p) && OperationDrawing.Same(Current,next)
                && Current.Rows[p.y][p.x] is not ('.' or 'X');
            if(next!=null) Change(next);
            else { Cancel(); Refresh(); }
            if(cancelled) { _feedback="cutCancelled"; Refresh(); }
            else if(failed) { _feedback="noSpace"; Refresh(); }
            else if(clipped) { _feedback="shaftClear"; Refresh(); }
            else if(denied || occupied) { _feedback=occupied ? "removeFirst" : "needsSpace"; Refresh(); }
        }

        internal void SuspendInput()
        {
            _drag=false;
            _grid.StopGesture();
            if(Inside(_source)) { Cancel(); Refresh(); }
        }

        internal void UpdateInput()
        {
            RefreshTextScale();
            if(EditingMark(Keyboard.current)) return;
            if(GameInput.Pressed(GameCommand.Cancel))
            {
                if(_painting) PaintPage(false);
                else if(Inside(_source) || _confirm!=null) { Cancel(); Refresh(); }
                else Back();
                return;
            }
            if(_showModel)
                _game.ViewInput(Preview,()=>_game.View.Home(_game));
            else
            {
                if(GameInput.Pressed(GameCommand.Undo)) Step(false);
                if(GameInput.Pressed(GameCommand.Redo)) Step(true);
                if(GameInput.Pressed(GameCommand.Save)) Store();
                if(GameInput.Pressed(GameCommand.Home)) _grid.Fit();
                if(_layer==0 && GameInput.Pressed(GameCommand.Delete) && Mouse.current!=null)
                {
                    _grid.Point(Mouse.current.position.ReadValue());
                    if(Inside(_grid.Hover)) Change(RemoveAt(_grid.Hover));
                }
            }
            var m=Mouse.current;
            if(m==null) return;
            Vector2 point=m.position.ReadValue();
            if(_showModel)
            {
                if(GameCameraInput.KeyboardPan!=Vector2.zero) _game.View.Pan(GameCameraInput.KeyboardPan);
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(_root,point,_game.ViewCamera,out var loc) &&
                    loc.x<467 && loc.y>-345 && loc.y<370)
                {
                    var wheel=GameCameraInput.Wheel;
                    if(wheel!=0) _game.View.ZoomAt(_game,point,GameCameraInput.ZoomMultiplier(wheel,1.19f));
                    if(_drag && GameInput.Held(GameCommand.Pan)) _game.View.Pan(GameCameraInput.Drag(point-_lastMouse));
                }
            }
            else _grid.ReadInput(point,point!=_lastMouse);
            _drag=_showModel && GameInput.Held(GameCommand.Pan);
            _lastMouse=point;
        }
    }
}
