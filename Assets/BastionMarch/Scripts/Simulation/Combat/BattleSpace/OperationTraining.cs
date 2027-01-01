namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        internal bool ShieldsFirst;
    }

    public sealed partial class OperationRun
    {
        public bool Exercise { get; private set; }

        public static OperationRun Training(OpBlueprint design)
        {
            var run=Front(design);
            run.Exercise=true;
            return run;
        }

        // Trials have a fresh hull and are never saved over a campaign. The
        // instructor can change or cancel the incident until the next order.
        public bool FireDrill(int roomId)
        {
            if(!Exercise || Stage!=OpStage.Battle || Battle.Active || Battle.Stopped ||
                roomId<0 || roomId>=Player.Rooms.Count || !Player.Rooms[roomId].Active) return false;
            Battle.ExerciseRoom=Battle.ExerciseRoom==roomId ? -1 : roomId;
            return true;
        }
    }

    public sealed partial class OperationEngagement
    {
        public int ExerciseRoom { get; internal set; }=-1;

        private void ApplyExerciseFire()
        {
            if(ExerciseRoom<0) return;
            var target=Own.Rooms[ExerciseRoom];
            ExerciseRoom=-1;
            Own.Damage(target,12,4);
            Own.Note("op.drillFire",target.Id);
        }
    }
}
