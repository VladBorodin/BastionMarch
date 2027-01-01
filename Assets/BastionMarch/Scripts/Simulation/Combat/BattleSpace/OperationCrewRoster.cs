using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum OpHealth { Fit, Light, Severe, Stable, Patient, Dead }
    public enum OpDuty { Watch, Move, FightFire, Cool, Repair, Seal, Aid, Carry, Treat, Evacuate, Blocked, Recover, Lost, Sortie }
    public enum OpService { Enlisted, Departed, Returned, Light, Severe, Stabilized, Admitted,
        Killed, Bled, Combat, Rescue, Repair, Seal, Extinguish, Magazine }

    // Only the recipient owns this log. A rescue links the patient's and
    // helper's records without referring to a mutable room or another crew.
    public readonly struct OpServiceEntry
    {
        public OpService Service { get; }
        public int Sortie { get; }
        public int Tick { get; }
        public int Room { get; }
        public int Merits { get; }
        public int OtherPerson { get; }

        public OpRole? PreviousRoom { get; }
        internal OpServiceEntry(OpService service,int sortie,int tick,int room,int merits,int other,OpRole? previousRoom=null)
        {
            PreviousRoom=previousRoom;
            Service=service;
            Sortie=sortie;
            Tick=tick;
            Room=room;
            Merits=merits;
            OtherPerson=other;
        }
    }

    /// <summary>A roster entry, never an independently ordered game unit.
    /// The ID is permanent within this hull, including after replacement.</summary>
    public sealed partial class OpPerson
    {
        private readonly List<OpServiceEntry> _history=new();
        public IReadOnlyList<OpServiceEntry> History { get; }
        public int Id { get; }
        public int Team { get; }
        public int Joined { get; }
        public string Name { get; }
        public string NameEn { get; }
        public int Room { get; internal set; }
        public int From { get; internal set; }
        public OpHealth Health { get; internal set; }
        public bool Alive => Health!=OpHealth.Dead;
        public bool Ready => Health==OpHealth.Fit || Health==OpHealth.Light;
        public int Sorties { get; internal set; }
        public int Merits { get; private set; }
        public int Wounds { get; internal set; }
        public int Saved { get; internal set; }
        public int DeathTick { get; internal set; }=-1;
        public int DeathSortie { get; internal set; }=-1;
        public int Deadline { get; internal set; }=-1;
        internal int Exposure;

        internal OpPerson(int id,OpTeam team,int tick,int sortie,OpFrame frame)
        {
            Id=id;
            Team=team.Number;
            From=Room=team.Home;
            Joined=tick;
            (Name,NameEn)=OperationNames.For(id,frame);
            History=_history.AsReadOnly();
            Record(OpService.Enlisted,sortie,tick);
        }

        internal void Record(OpService service,int sortie,int tick,int merit=0,int other=-1)
        {
            Merits+=merit;
            _history.Add(new OpServiceEntry(service,sortie,tick,Room,merit,other));
        }
    }

    /// <summary>The permanent brigade and all its successive crews. Every
    /// headcount is a projection of the same records as the memorial.</summary>
    public sealed partial class OpTeam
    {
        private readonly List<OpPerson> _people=new();
        public IReadOnlyList<OpPerson> People { get; }
        public int Number { get; }
        public int Home { get; }
        public OpRole Role { get; }
        public int Capacity { get; }
        public int Room { get; internal set; }
        public int From { get; internal set; }
        public int Target { get; internal set; }=-1;
        public int Carrying { get; internal set; }=-1;
        public OpDuty Duty { get; internal set; }
        public OpOrder Order { get; internal set; }
        public int Priority { get; internal set; }=-1;
        public bool Ordered => Order!=OpOrder.Auto;
        public int Alive => _people.Count(p=>p.Alive);
        public int Ready => _people.Count(p=>p.Ready && p.Room==Room);
        public int Morale { get; internal set; }=100;
        public int Merits => _people.Sum(p=>p.Merits);
        public int Wounds => _people.Sum(p=>p.Wounds);
        public int Losses => _people.Count-Alive;
        public int Sorties { get; internal set; }
        public bool Legendary { get; internal set; }
        public int Progress { get; internal set; }
        public OpScar SealSite => Duty==OpDuty.Seal ? LastScar : null;
        public int Assisted => Duty==OpDuty.Aid ? Patient : -1;

        internal int CreditTick=-1;
        internal int LastWork=-1;
        internal int LastRoom=-1;
        internal OpDuty LastDuty;
        internal OpScar LastScar;
        internal int Patient=-1;

        internal OpTeam(int number,OpRoom home)
        {
            People=_people.AsReadOnly();
            Number=number;
            From=Room=Home=home.Id;
            Role=home.Role;
            Capacity=Staff(home);
        }

        internal static int Staff(OpRoom room) =>
            room.Instance==room.Id ? Staff(room.Role,room.Key) : Staff(room.Role);

        internal static int Staff(OpRole role,char key) =>
            key=='t' ? 8 : OpWeapons.For(key)?.Heavy==true ? 6 : Staff(role);

        public static int Staff(OpRole role) => role switch
        {
            OpRole.Hull or OpRole.Quarters or OpRole.Suppression => 0,
            OpRole.Assault => 6,
            OpRole.Workshop or OpRole.Hospital or OpRole.Generator or OpRole.Engineers => 4,
            OpRole.Pump or OpRole.Battery or OpRole.Vent or OpRole.Shaft or OpRole.Fuel or OpRole.Feed => 2,
            _ => 3
        };

        // A detail can collect one kit from a workshop before setting out.
        // It stays with the same detail if a later order interrupts the trip.
        public bool HasKit { get; internal set; }

        internal void Enlist(OpPerson member) => _people.Add(member);
    }

    internal static class OperationNames
    {
        // Original roster names. Stable callsigns distinguish later cycles
        // without drawing from the combat RNG or changing a veteran's name.
        private static readonly string[] Given =
        {
            "Ада","Борис","Вера","Глеб","Дана","Егор","Жанна","Захар",
            "Инга","Кир","Лада","Марк","Нина","Олег","Пелагея","Роман",
            "Софья","Тимур","Ульяна","Фёдор","Хельга","Юрий","Яна","Лев"
        };
        private static readonly string[] GivenEn =
        {
            "Ada","Boris","Vera","Gleb","Dana","Yegor","Zhanna","Zakhar",
            "Inga","Kir","Lada","Mark","Nina","Oleg","Pelageya","Roman",
            "Sofya","Timur","Ulyana","Fyodor","Helga","Yuri","Yana","Lev"
        };
        private static readonly string[] Family =
        {
            "Ворон","Коваль","Марен","Лин","Гром","Эстер","Вольт","Мельник",
            "Грин","Рудник","Край","Райс","Рей","Соболь","Лан","Галь","Лис",
            "Арден","Рубин","Лоран","Штейн","Фальк","Таль","Ким","Седых",
            "Старк","Берег","Даль","Лем","Норт","Ветровых","Север"
        };
        private static readonly string[] FamilyEn =
        {
            "Voron","Koval","Maren","Lin","Grom","Ester","Volt","Melnik",
            "Green","Rudnik","Kray","Rice","Ray","Sobol","Lan","Gal","Lis",
            "Arden","Rubin","Laurent","Stein","Falk","Tal","Kim","Sedykh",
            "Stark","Bereg","Dal","Lem","North","Vetrovykh","Sever"
        };

        internal static (string,string) For(int id,OpFrame frame)
        {
            int index=id-1;
            int first=(index*7+5*(int)frame)%Given.Length;
            int family=(first*13+index/Given.Length+9*(int)frame)%Family.Length;
            int cycle=index/(Given.Length*Family.Length);
            string suffix=cycle==0 ? "" : " "+(cycle+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return (Given[first]+" "+Family[family]+suffix,GivenEn[first]+" "+FamilyEn[family]+suffix);
        }
    }
}
