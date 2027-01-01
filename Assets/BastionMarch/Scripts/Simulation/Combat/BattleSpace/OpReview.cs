using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    // Coordinates are on the original drawing board, even for an invalid
    // drawing. -1 denotes a global issue. Text belongs to the UI tables.
    public readonly struct OpIssue
    {
        public string Code { get; }
        public int Severity { get; }
        public int X { get; }
        public int Y { get; }
        public char Key { get; }

        internal OpIssue(string code,int severity,int x,int y,char key)
        {
            Code=code;
            Severity=severity;
            X=x;
            Y=y;
            Key=key;
        }
    }

    /// <summary>Costed draft, including the valid parts of an incomplete hull.</summary>
    public sealed class OpReview
    {
        private readonly List<OpIssue> _issues=new();
        public bool Valid { get; private set; }=true;
        public IReadOnlyList<OpIssue> Issues { get; }
        public int MassKg { get; private set; }
        public int CapacityKg { get; private set; }
        public int Demand { get; private set; }
        public int Generation { get; private set; }
        public int FuelLimit { get; private set; }
        public int FuelRate { get; private set; }
        public double Cruise { get; private set; }
        public int ShellLimit { get; private set; }
        public int BeltLimit { get; private set; }
        public int KitLimit { get; private set; }
        public int SealLimit { get; private set; }
        public int Beds { get; private set; }
        public int Crew { get; private set; }
        public int DeckLimit { get; }
        public int ArmorKg { get; private set; }
        public int Columns { get; private set; }
        public int Left { get; private set; }
        public int Decks { get; private set; }
        public int DriveCount { get; private set; }
        public int HorsePower { get; private set; }
        public int RangeUnits { get; private set; }
        public bool Modern { get; internal set; }
        public int PatrolCost { get; internal set; }
        public int ReturnCost { get; internal set; }
        public int ManeuverCost { get; internal set; }
        public int Posts { get; internal set; }

        internal OpReview(OpFrame frame)
        {
            DeckLimit=OpBlueprint.MaxDecks(frame);
            Issues=_issues.AsReadOnly();
        }

        internal void Mark(string code,int severity=2,int x=-1,int y=-1,char key='.')
        {
            if(severity==2) Valid=false;
            _issues.Add(new OpIssue(code,severity,x,y,key));
        }

        internal void At(string code,int severity,OpRoom room,int offset) =>
            Mark(code,severity,room.X+offset,room.Y,room.Key);

        internal void Record(OperationHull hull,int people,int drives,int power)
        {
            Columns=hull.Columns;
            Left=hull.DesignLeft;
            Decks=hull.Decks;
            ArmorKg=hull.ArmorKg;
            MassKg=hull.MassKg;
            CapacityKg=hull.CapacityKg;
            Demand=hull.Demand;
            Generation=hull.Generation;
            FuelLimit=hull.FuelLimit;
            FuelRate=hull.FuelRate;
            Cruise=hull.Cruise;
            ShellLimit=hull.ShellLimit;
            BeltLimit=hull.BeltLimit;
            KitLimit=hull.KitLimit;
            SealLimit=hull.SealLimit;
            Beds=hull.Beds;
            Crew=people;
            DriveCount=drives;
            HorsePower=power;
            RangeUnits=drives==0 ? 0 : (int)(FuelLimit*hull.Cruise/FuelRate);
            Modern=hull.Design.Modern;
            if(drives>0) OperationRun.PreviewPatrol(hull,this);
        }
    }
}
