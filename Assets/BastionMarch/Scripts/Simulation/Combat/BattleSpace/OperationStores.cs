using System;

namespace BastionMarch.Simulation.Combat
{
    // Each compartment owns its stores. Totals remain the operation's public
    // counters; only the methods here change both for a player design.
    public sealed partial class OperationHull
    {
        private sealed class Stock
        {
            internal int Shells, Belts, Kits, Fuel, Foam;
            internal int ShipmentTick=-1, Shipments;
            internal int Fuse, Cooling, CoolTick=-1;
            internal bool Leaking;
        }

        private Stock[] _stock;
        public int AvailablePower
        {
            get
            {
                if(Design==null) return Powered ? Generation : 0;
                if(Fuel<=0) return 0;
                int output=0;
                foreach(var room in Rooms)
                    if(room.Role==OpRole.Generator && Crew.CanWork(room.Id)) output+=OpBlueprint.Power*room.Width;
                return output;
            }
        }

        internal bool AllCircuits => Design==null ? Powered : AvailablePower>=Demand-ShieldDemand;
        internal bool Destroyed(OpRole role) => Design==null ? Find(role).Hp==0 :
            !_rooms.Exists(r=>r.Role==role && r.Hp>0);

        private Stock At(int id) => _stock!=null && id>=0 && id<_stock.Length ? _stock[id] : null;
        private int LegacyStock(int roomId,OpRole role,int total) =>
            _stock==null && Find(role)?.Id==roomId ? total : 0;
        public int ShellsAt(int id) => At(id)?.Shells ?? LegacyStock(id,OpRole.Magazine,Shells);
        public int BeltsAt(int id) => At(id)?.Belts ?? LegacyStock(id,OpRole.Magazine,Belts);
        public int FuseAt(int id) => At(id)?.Fuse ?? LegacyStock(id,OpRole.Magazine,Fuse);
        public int CoolingAt(int id) => At(id)?.Cooling ?? LegacyStock(id,OpRole.Magazine,Cooling);
        public int FuelAt(int id) => At(id)?.Fuel ?? LegacyStock(id,OpRole.Fuel,Fuel);
        public int KitsAt(int id) => At(id)?.Kits ?? LegacyStock(id,OpRole.Workshop,Kits);

        private void InitializeLogistics()
        {
            _stock=new Stock[Rooms.Count];
            int kits=OpBlueprint.SpareKits;
            // Keep emergency kits in separate workshops where possible.
            int shops=_rooms.FindAll(r=>r.Role==OpRole.Workshop).Count;
            int shells=0,belts=0,fuel=0,parts=0;
            foreach(var r in Rooms)
            {
                switch(r.Role)
                {
                    case OpRole.Suppression:
                        _stock[r.Id]=new Stock{Foam=FoamCapacity};
                        break;
                    case OpRole.Magazine:
                        _stock[r.Id]=new Stock{Shells=r.Width*OpBlueprint.Shells,Belts=r.Width*OpBlueprint.Belts};
                        shells+=_stock[r.Id].Shells;
                        belts+=_stock[r.Id].Belts;
                        break;
                    case OpRole.Fuel:
                        _stock[r.Id]=new Stock{Fuel=r.Width*OpBlueprint.Fuel};
                        fuel+=_stock[r.Id].Fuel;
                        break;
                    case OpRole.Workshop:
                        int reserve=(kits+shops-1)/shops;
                        _stock[r.Id]=new Stock{Kits=r.Width+reserve};
                        kits-=reserve;
                        shops--;
                        parts+=_stock[r.Id].Kits;
                        break;
                }
            }
            if(shells!=Shells || belts!=Belts || fuel!=Fuel || parts!=Kits)
                throw new InvalidOperationException("Capacity and local stores disagree.");
        }

        internal void SpendFuel(int amount)
        {
            if(Design==null) {Fuel-=amount; return;}
            if(amount<0 || amount>Fuel) throw new ArgumentOutOfRangeException(nameof(amount));
            // Draw the same share from each tank, assigning rounding by room
            // order. The last non-empty tank always supplies the residual.
            int remaining=Fuel;
            Fuel-=amount;
            foreach(var stock in _stock)
            {
                if(amount==0) break;
                if(stock==null || stock.Fuel==0) continue;
                int draw=(int)(((long)amount*stock.Fuel+remaining-1)/remaining);
                remaining-=stock.Fuel;
                amount-=draw;
                stock.Fuel-=draw;
            }
        }

        private void Leak(OpRoom tank)
        {
            var stock=At(tank.Id);
            int local=stock?.Fuel ?? Fuel;
            if(tank.Hp*2>=tank.MaxHp || local<=0)
            {
                if(stock==null) _leak=0;
                else stock.Leaking=false;
                return;
            }
            int loss=Math.Min(local,Math.Min(180,FuelLimit/100));
            if(stock==null ? _leak==0 : !stock.Leaking) Note("leak",tank.Id,loss);
            if(stock==null) _leak+=loss;
            else stock.Leaking=true;
            if(tank.Fire>0 && local>loss)
            {
                int burned=Math.Min(local-loss,900);
                loss+=burned;
                if(burned>=500) tank.Fire=Math.Min(6,tank.Fire+1);
            }
            if(stock!=null) stock.Fuel-=loss;
            Fuel-=loss;
        }

        internal bool IssueKit(OpTeam team)
        {
            var store=At(team.Room);
            var room=Rooms[team.Room];
            if(store==null || store.Kits==0 || team.HasKit || room.Hp==0 || room.Fire>0) return false;
            store.Kits--;
            team.HasKit=true;
            return true;
        }

        internal void ReturnKit(OpTeam team)
        {
            var room=Rooms[team.Room];
            if(!Tactical || !team.HasKit || room.Role!=OpRole.Workshop || room.Hp<=0 || room.Fire>0) return;
            _stock[room.Id].Kits++;
            team.HasKit=false; // Kits already includes equipment in transit.
        }

        private void AdvanceStores()
        {
            foreach(var r in Rooms)
            {
                var store=_stock[r.Id];
                if(r.Role==OpRole.Fuel) Leak(r);
                if(r.Role==OpRole.Workshop && r.Hp==0 && store.Kits>0)
                {
                    Kits-=store.Kits;
                    store.Kits=0;
                }
                if(r.Role==OpRole.Magazine && store.Fuse>0 && store.Shells>0)
                    r.Fire=Math.Max(1,r.Fire);
            }
            Crew.Advance();
            // The final cooling watch precedes the decrement. Resolve all
            // existing fuses before arming any new sympathetically lit stores.
            foreach(var r in Rooms)
            {
                var store=_stock[r.Id];
                if(r.Role!=OpRole.Magazine || store.Fuse<=0 || --store.Fuse!=0) continue;
                int amount=store.Shells;
                Shells-=amount;
                Belts-=store.Belts;
                store.Shells=store.Belts=store.Cooling=0;
                Detonate(r,amount);
            }
            foreach(var r in Rooms)
            {
                if(r.Role!=OpRole.Magazine) continue;
                var store=_stock[r.Id];
                if(store.CoolTick!=Tick) store.Cooling=0;
                if(store.Fuse==0 && store.Shells>0 && (r.Fire>0 || r.Hp==0))
                {
                    store.Fuse=4;
                    Note("fuse",r.Id,store.Fuse);
                }
            }
            var alarm=UrgentMagazine();
            Fuse=alarm==null ? 0 : _stock[alarm.Id].Fuse;
            Cooling=alarm==null ? 0 : _stock[alarm.Id].Cooling;
        }

        internal OpRoom UrgentMagazine(int priority=-1,bool saveable=false)
        {
            if(Design==null) return Find(OpRole.Magazine);
            OpRoom first=null;
            foreach(var r in Rooms)
            {
                if(r.Role!=OpRole.Magazine || FuseAt(r.Id)==0 || saveable &&
                    (r.Hp<=0 || Tactical && _stock[r.Id].CoolTick==Tick)) continue;
                if(priority==r.Id) return r;
                if(first==null || FuseAt(r.Id)<FuseAt(first.Id)) first=r;
            }
            return first;
        }

        internal int Pump(OpRoom r)
        {
            var store=_stock[r.Id];
            store.Cooling=store.CoolTick==Tick-1 ? store.Cooling+1 : 1;
            store.CoolTick=Tick;
            if(store.Cooling>=2) store.Fuse=0;
            return store.Cooling;
        }
    }
}
