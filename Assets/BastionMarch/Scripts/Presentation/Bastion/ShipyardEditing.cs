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
        private OpIssue[] _issues=Array.Empty<OpIssue>();
        private bool Dirty=>!OperationDrawing.Same(_base,Current);
        private bool Moving=>_tool is 1 or 2;

        internal void Open(OpBlueprint drawing)
        {
            _base=drawing;
            Draft=new OperationDraft(drawing);
            _shelf=_layer=_feedIndex=_tool=_page=0;
            _selected='X';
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
            _source=new Vector2Int(-1,-1);
            _grid.Plan=Current;
            _built=Current.Review().Valid ? Current.Build() : null;
            _grid.Model=_built;
            if(fit) _grid.Fit();
            if(_built==null) _layer=0;
            _page=0;
            _grid.Pin=new Vector2Int(-1,-1);
            // All disconnected bays remain marked on the drawing. Keep
            // downstream access failures together after structural errors.
            var problems=Current.Review().Issues;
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
            if(_built!=null && _layer==2)
            {
                var mounts=_built.Posts.Where(p=>p.Artillery || p.Light).ToArray();
                _feedIndex%=mounts.Length;
                var route=_built.FeedRoute(mounts[_feedIndex]);
                if(route.Available) _grid.Route.AddRange(route.Path);
            }
            _grid.SetVerticesDirty();
        }

        private void Sheet(int layer)
        {
            Cancel();
            if(layer==2) _feedIndex=_layer==2 ? _feedIndex+1 : 0;
            _layer=layer;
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
            if(Draft.Commit(next)) Apply(fit);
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

        private void Select(char k)
        {
            _selected=k;
            Tool(0);
        }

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
            Tool(0);
            Change(empty ? Draft.Blank() : OpBlueprint.Template(Current.Frame),true);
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
            if(OpBlueprint.Keys.Contains(issue.Key)) Select(issue.Key);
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
                _base=plan;
                Change(plan,true);
                _feedback="loaded";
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
            if(_layer!=0)
            {
                char k=Current.Rows[p.y][p.x];
                if(k!='.') _selected=k;
                _grid.Pin=p;
                Refresh();
                return;
            }
            Cancel();
            if(Keyboard.current?.altKey.isPressed==true)
            {
                char key=Current.Rows[p.y][p.x];
                if(key!='.') Select(key);
                return;
            }
            _source=p;
            Aim(p);
        }

        internal void Aim(Vector2Int p)
        {
            if(_showModel) return;
            if(Inside(_source))
            {
                _candidate=!Inside(p) ? null : Moving
                    ? Draft.Transfer(_source.x,_source.y,p.x,p.y,_tool==2)
                    : Draft.Stroke(_source.x,_source.y,p.x,p.y,_tool==3 ? '.' : _selected);
                _grid.Plan=_candidate ?? Current;
                _grid.Model=OperationDrawing.Same(_grid.Plan,Current) ? _built : null;
                _grid.SetVerticesDirty();
                Balance(_grid.Plan.Review());
            }
            Tips();
        }

        internal void End(Vector2Int p)
        {
            if(!Inside(_source)) return;
            Aim(p);
            var next=_candidate;
            bool failed=Moving && Inside(p) && _source!=p && OperationDrawing.Same(Current,next);
            bool clipped=_tool==0 && _selected=='S' && Inside(p) && Current.Rows[p.y][p.x]!='S' &&
                OperationDrawing.Same(Current,next);
            if(next!=null) Change(next);
            else { Cancel(); Refresh(); }
            if(failed) { _feedback="noSpace"; Refresh(); }
            if(clipped) { _feedback="shaftSpace"; Refresh(); }
        }

        internal void UpdateInput()
        {
            RefreshTextScale();
            var kb=Keyboard.current;
            if(EditingMark(kb)) return;
            if(kb!=null)
            {
                if(kb.escapeKey.wasPressedThisFrame)
                {
                    if(_painting) PaintPage(false);
                    else if(Inside(_source) || _confirm!=null) { Cancel(); Refresh(); }
                    else Back();
                    return;
                }
                if(_showModel)
                {
                    if(kb.homeKey.wasPressedThisFrame) _game.View.Home(_game);
                    if(kb.tabKey.wasPressedThisFrame) Preview((_previewLayer+1)%3);
                    if(kb.digit1Key.wasPressedThisFrame) Preview(0);
                    if(kb.digit2Key.wasPressedThisFrame) Preview(1);
                    if(kb.digit3Key.wasPressedThisFrame) Preview(2);
                }
                else if(kb.ctrlKey.isPressed)
                {
                    if(kb.zKey.wasPressedThisFrame) Step(kb.shiftKey.isPressed);
                    if(kb.yKey.wasPressedThisFrame) Step(true);
                    if(kb.sKey.wasPressedThisFrame) Store();
                }
                else
                {
                    if(kb.homeKey.wasPressedThisFrame) _grid.Fit();
                    if(_layer==0 && kb.deleteKey.wasPressedThisFrame && Mouse.current!=null)
                    {
                        _grid.Point(Mouse.current.position.ReadValue());
                        if(Inside(_grid.Hover)) Change(Draft.Paint(_grid.Hover.x,_grid.Hover.y,'.'));
                    }
                }
            }
            var m=Mouse.current;
            if(m==null) return;
            Vector2 point=m.position.ReadValue();
            if(_showModel)
            {
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(_root,point,_game.ViewCamera,out var loc) &&
                    loc.x<467 && loc.y>-345 && loc.y<370)
                {
                    var wheel=m.scroll.ReadValue().y;
                    if(wheel!=0) _game.View.ZoomAt(_game,point,wheel>0 ? 1.2f : 1/1.2f);
                    if(_drag && m.rightButton.isPressed) _game.View.Pan(point-_lastMouse);
                }
            }
            else if(point!=_lastMouse) _grid.Point(point);
            _drag=_showModel && m.rightButton.isPressed;
            _lastMouse=point;
        }
    }
}
