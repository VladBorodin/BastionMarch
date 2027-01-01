using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        // A printable room is a run on one deck. Drives, individual service
        // stations and shaft addresses have their own fixed footprints.
        private void AssembleDesign(OpReview report)
        {
            Events=_events.AsReadOnly();
            Chassis=OpBlueprint.Chassis(Frame);
            if(Design.Malformed || report.DeckLimit==0 ||
                Design.BowWeapon is not (RangeWeapon.Laser or RangeWeapon.Plasma or RangeWeapon.MachineGun))
                report.Mark("invalid");
            if(Design.Armor<OpBlueprint.MinArmor || Design.Armor>OpBlueprint.MaxArmor)
                report.Mark("armor");
            var left=new int[OpBlueprint.Height];
            var right=new int[left.Length];
            DesignLeft=OpBlueprint.Width;
            int edge=0;
            for(int y=0;y<left.Length;y++)
            {
                left[y]=OpBlueprint.Width;
                for(int x=0;x<OpBlueprint.Width;x++)
                {
                    char key=Design.Rows[y][x];
                    if(key=='.') continue;
                    if(!Design.Accepts(key))
                    {
                        report.Mark("invalid",2,x,y);
                        continue;
                    }
                    left[y]=Math.Min(left[y],x);
                    right[y]=x+1;
                    Decks=y+1;
                }
                DesignLeft=Math.Min(DesignLeft,left[y]);
                edge=Math.Max(edge,right[y]);
            }
            if(Decks==0)
            {
                DesignLeft=0;
                report.Mark("empty");
                return;
            }
            Columns=edge-DesignLeft;
            for(int y=0;y<Decks;y++)
            {
                if(left[y]>=right[y])
                {
                    report.Mark("gap",2,DesignLeft,y);
                    continue;
                }
                if(y>=report.DeckLimit) report.Mark("decks",2,left[y],y);
                for(int x=left[y];x<right[y];)
                {
                    var key=Design.Rows[y][x];
                    if(!Design.Accepts(key))
                    {
                        report.Mark("gap",2,x,y);
                        x++;
                        continue;
                    }
                    int w=RoomSpan(report,x,y,key,right[y]);
                    var room=PlaceBay(key,x-DesignLeft,y,w);
                    if(y>0 && (x<left[y-1] || x+w>right[y-1]))
                        report.At("support",2,room,DesignLeft);
                    if(!Design.Modern && Design.Armor>=OpBlueprint.MinArmor && Design.Armor<=OpBlueprint.MaxArmor)
                        Clad(room,left,right);
                    x+=w;
                }
            }

            if(Design.Modern)
            {
                LinkInstallations(report);
                if(Design.Armor>=OpBlueprint.MinArmor && Design.Armor<=OpBlueprint.MaxArmor)
                    CladLandings(left,right);
            }
            ConnectRooms();
            CheckOutfit(report);
            CheckAccess(report);
            Weigh(report);
            FitShields(report);
            if(report.Valid && !Design.Modern) PositionWeapons();
        }

        private int RoomSpan(OpReview report,int x,int y,char key,int end)
        {
            if(Design.TryBlock(x,y,out var block)) return block.Width;
            int limit=Design.SpanLimit(key);
            int width=1;
            while(width<limit && x+width<end && Design.Rows[y][x+width]==key &&
                (Design.Dividers[y]&(1u<<(x+width)))==0) width++;
            if(key=='D' && (width!=limit || y!=0)) report.Mark("drive",2,x,y,key);
            if(key=='x' && width!=Design.Part(key).Width) report.Mark("footprint",2,x,y,key);
            return width;
        }

        private OpRoom PlaceBay(char key,int x,int y,int width)
        {
            var role=OpBlueprint.Role(key);
            int hp=role==OpRole.Hull ? 90 : 85+width*10+(Stationary ? 20 : 0);
            var room=new OpRoom
            {
                Id=_rooms.Count,Key=key,Role=role,X=x,Y=y,Width=width,Height=1,Hp=hp,MaxHp=hp
            };
            _rooms.Add(room);
            return room;
        }

        private void Clad(OpRoom room,int[] left,int[] right)
        {
            int y=room.Y;
            if(y==0) Plate(room,new OpPoint(room.Min.X,0),new OpPoint(room.Max.X,0));
            if(y==Decks-1) Plate(room,room.Max,new OpPoint(room.Min.X,Height));
            // Each shoulder joins the actual corner of the deck beneath it.
            // Independent edges also handle asymmetric and translated plans.
            int prev=y==0 || left[y-1]>=right[y-1] ? y : y-1;
            if(room.X+DesignLeft==left[y])
                Plate(room,new OpPoint(room.Min.X,room.Max.Y),
                    new OpPoint(3*(left[prev]-DesignLeft),room.Min.Y));
            if(room.X+DesignLeft+room.Width==right[y])
                Plate(room,new OpPoint(3*(right[prev]-DesignLeft),room.Min.Y),room.Max);
        }

        private void Weigh(OpReview report)
        {
            var motor=OpBlueprint.Motor(Frame);
            // Common fittings and base services carry a fixed allowance.
            MassKg=10000;
            Demand=8;
            double moment=MassKg*Width/2;
            int people=0,drives=0;
            double minDrive=Width,maxDrive=0;
            foreach(var room in Rooms)
            {
                var part=Design.Part(room.Key);
                bool extension=room.Instance>=0 && room.Instance!=room.Id;
                bool unit=room.Width>=part.Width;
                var fitted=new OpPart(part,room.Width,1);
                int mass=fitted.MassKg;
                if(part.Height>1)
                {
                    int section=mass/part.Height;
                    mass=extension ? section : mass-section*(part.Height-1);
                }
                var kit=Design.TraverseKit(room.X+DesignLeft,room.Y);
                mass+=kit.MassKg;
                Demand+=kit.Demand;
                MassKg+=mass;
                moment+=mass*room.Center.X;
                if(extension) continue;
                Demand+=fitted.Demand;
                Generation+=fitted.Generation;
                if(unit && (room.Role!=OpRole.Shaft || room.Y==0)) people+=OpTeam.Staff(room);
                switch(room.Role)
                {
                    case OpRole.Engine:
                        if(room.Y!=0 || !unit) break;
                        drives++;
                        minDrive=Math.Min(minDrive,room.Center.X);
                        maxDrive=Math.Max(maxDrive,room.Center.X);
                        break;
                    case OpRole.Magazine:
                        ShellLimit+=fitted.Shells;
                        BeltLimit+=fitted.Belts;
                        break;
                    case OpRole.Workshop:
                        KitLimit+=fitted.RepairKits;
                        break;
                    case OpRole.Fuel:
                        FuelLimit+=fitted.Fuel;
                        break;
                }
            }
            // Plates contribute their own midpoint and mass instead of being
            // approximated as a single load at the centre of the base.
            foreach(var panel in Panels)
                moment+=PlateMass(panel)*(panel.Start.X+panel.End.X)/2;
            MassKg+=ArmorKg;
            double centre=moment/MassKg;
            if(drives>0 && (centre<=minDrive || centre>=maxDrive)) report.Mark("balance",key:'D');
            CapacityKg=motor.HorsePower*drives*FirstMarchBattery.KilogramsPerHorsePower;
            FuelRate=Design.Modern ? DriveDemand(drives,motor.FuelConsumptionPerTurn) :
                30+drives*motor.FuelConsumptionPerTurn;
            if(KitLimit>0) KitLimit+=OpBlueprint.SpareKits;
            SealLimit=KitLimit==0 ? 0 : Frame==OpFrame.Tracked ? 4 : 2;
            if(drives>0 && MassKg>CapacityKg) report.Mark("mass",key:'D');
            if(Generation>0 && Demand>Generation) report.Mark("power",key:'G');
            PlanHabitation(report,people);
            if(2*Beds<people) report.Mark("berths",0,key:'Q');
            report.Record(this,people,drives,motor.HorsePower*drives);
            if(!report.Valid) return;
            Fuel=FuelLimit;
            Shells=ShellLimit;
            Belts=BeltLimit;
            Kits=KitLimit;
            Seals=SealLimit;
        }
    }
}
