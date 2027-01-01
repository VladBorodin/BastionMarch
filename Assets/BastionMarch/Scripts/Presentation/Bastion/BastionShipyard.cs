using System;
using System.IO;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    public sealed partial class BastionOperation
    {
        private ShipyardDesk _dock;
        private OperationHull _fitting;
        private OperationRun _parkedRun;
        private RangeWeather _parkedWeather;
        private bool _parkedAi;
        private OpPlace _parkedDestination;
        private ConvoyRoute _parkedRoad;
        internal bool DemonstrateLift { get; set; }
        public bool Designing { get; private set; }
        public bool Trial { get; private set; }
        public OpBlueprint Drawing => Designing ? _dock.Draft.Current : null;

        internal void OpenWorkshop()
        {
            if(Designing || Playing || Personnel || Trial || Run!=null && !Run.CanRefit) return;
            _dock??=new ShipyardDesk(this,_runtime);
            Designing=true;
            _drag=false;
            _desk.Visible=false;
            _dock.Open((Hull.Design ?? OpBlueprint.Template(Hull.Frame)).Upgrade());
        }

        internal void FitView(OperationHull model,int layer)
        {
            if(layer==0 || model==null) DemonstrateLift=false;
            if(_fitting!=model)
            {
                _fitting=model;
                Inspected=-1;
                Zoom=1;
                _field.Home(this);
            }
            Cutaway=layer!=0;
            Domestic=layer==2;
            if(_fitting!=null) _field.Display(this,_time);
        }

        private void LeaveWorkshop()
        {
            DemonstrateLift=false;
            Designing=false;
            _fitting=null;
            if(_dock!=null) _dock.Visible=false;
            _desk.Visible=true;
        }

        internal void ExitWorkshop()
        {
            LeaveWorkshop();
            var road=Road;
            var dest=Destination;
            ResetView();
            Road=road;
            Destination=dest;
            Refresh();
        }

        // Every launch rebuilds from the accepted drawing, not the inspection
        // model. Temporary trials never write to the campaign save slot.
        public bool Launch(OpBlueprint design)
        {
            if(design==null || Playing || Trial || Personnel || !design.TacticalReview().Valid) return false;
            if(Run!=null)
            {
                if(!Run.RefitTactical(design)) return false;
            }
            else Run=OperationRun.FieldSortie(design);
            LeaveWorkshop();
            ResetView();
            return true;
        }

        internal void TrialRun()
        {
            if(!Designing || Trial || !Drawing.TacticalReview().Valid) return;
            var trial=OperationRun.FieldSortie(Drawing,training:true);
            _parkedRun=Run;
            _parkedAi=EnemyAi;
            _parkedWeather=Weather;
            _parkedDestination=Destination;
            _parkedRoad=Road;
            LeaveWorkshop();
            Trial=true;
            EnemyAi=false;
            Weather=RangeWeather.Calm;
            Run=trial;
            ResetView();
        }

        internal void ReturnFromTrial()
        {
            if(!Trial) return;
            Trial=false;
            Run=_parkedRun;
            _parkedRun=null;
            EnemyAi=_parkedAi;
            Weather=_parkedWeather;
            ResetView();
            Road=_parkedRoad;
            Destination=_parkedDestination;
            Designing=true;
            _desk.Visible=false;
            _dock.Resume();
        }

        // Each chassis has its own rack. UseTestSlot also redirects this rack.
        private string DrawingPath(int shelf) => SavePath+".hull-"+(int)Drawing.Frame+"-"+shelf;
        internal bool HasDrawing(int shelf)=>File.Exists(DrawingPath(shelf));
        internal bool StoreDrawing(int shelf)
        {
            if(!Designing || shelf<0 || shelf>=4) return false;
            var path=DrawingPath(shelf);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
            try
            {
                string body=OperationDrawing.Write(Drawing);
                if(!OperationDrawing.Read(body,out _)) return false;
                File.WriteAllText(temp,body);
                if(File.Exists(path)) File.Replace(temp,path,path+".prev");
                else File.Move(temp,path);
                return true;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { return false; }
        }

        internal OpBlueprint ReadDrawing(int shelf)
        {
            if(!Designing || shelf<0 || shelf>=4) return null;
            try
            {
                string path=DrawingPath(shelf);
                var file=new FileInfo(path);
                if(file.Exists && file.Length<=OperationDrawing.MaxBytes && OperationDrawing.Read(File.ReadAllText(path),out var plan)
                    && plan.Frame==Drawing.Frame) return plan;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) {}
            return null;
        }
    }
}
