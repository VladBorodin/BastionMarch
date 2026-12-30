using System;

namespace BastionMarch.Simulation.Combat
{
    public static partial class OperationBallistics
    {
        private sealed partial class Impact
        {
            private OpPoint _reflection;

            private void Surface(OpPanel panel,OpPoint point,OpPoint direction,int units,bool primary)
            {
                int left=Plate(panel,point,direction,units,primary,true,out int spall);
                if (left>0)
                {
                    if (primary) _penetrated=true;
                    Interior(point,direction,left,primary,false);
                }
                else if (spall>0)
                {
                    // A shallow cone of fragments from the inner face can
                    // reach adjacent equipment. It cannot cross a bulkhead.
                    var cone=(direction-panel.Normal).Unit;
                    Interior(point,cone,spall,primary,true);
                }
            }

            private int Plate(OpPanel panel,OpPoint point,OpPoint direction,int units,
                bool primary,bool incoming,out int spall)
            {
                spall=0;
                int id=panel.RoomId;
                double incidence=Math.Clamp(Math.Abs(OpPoint.Dot(direction,panel.Normal)),0,1);
                var hole=AtPoint(panel,point,out double previous);
                if (hole!=null || panel.Hp==0)
                {
                    bool open=hole==null || hole.Open;
                    if (hole!=null)
                    {
                        int spent=Math.Min(hole.Seal,units);
                        hole.Seal-=spent;
                        units-=spent;
                        _seal+=spent;
                        hole.Heat=Heat(hole.Heat);
                        if (spent>0) _hull.Note("op.plate",id,spent);
                    }
                    if (primary)
                    {
                        _through=open;
                        _mark=units>0 ? OpMark.Hole : OpMark.Patch;
                    }
                    if (units>0) _hull.Note("op.through",id,units);
                    return units;
                }

                bool kinetic=_weapon is RangeWeapon.Standard or RangeWeapon.Piercing or RangeWeapon.MachineGun;
                double health=(double)panel.Hp/panel.MaxHp;
                double hot=Heat(previous);
                panel.Heat=Math.Max(panel.Heat,hot);
                if (incoming && kinetic && incidence<(_weapon==RangeWeapon.Piercing ? .27 : .39) &&
                    health>.24 && previous<72)
                {
                    // The projectile leaves outward. Only the scrape and
                    // the energy spent deforming the plate remain here.
                    int debit=Math.Clamp((int)(units*incidence*.4),1,panel.Hp);
                    Wear(panel,debit);
                    Scar(panel.Id,id,point,direction,OpMark.Ricochet,hot,Radius()*.62,true);
                    _hull.Note("op.ricochet",id,debit);
                    if (primary)
                    {
                        _mark=OpMark.Ricochet;
                        _reflection=direction-2*OpPoint.Dot(direction,panel.Normal)*panel.Normal;
                    }
                    return 0;
                }

                var seam=Joint(panel,point);
                int resistance=Resistance(panel,incidence,health,previous,seam!=null);
                int stop=Math.Min(units,resistance);
                int left=units-stop;
                if (incoming && left==0 && !_thermal && units>=20)
                {
                    double stress=(double)units/resistance;
                    if (stress>.25) spall=Math.Min(18,(int)(units*stress*.28));
                }
                int wear=stop-spall;
                if (_weapon==RangeWeapon.MachineGun) wear=Math.Min(2,wear);
                if (seam!=null && wear>=4)
                {
                    int shared=Math.Min(seam.Hp,wear/4);
                    wear-=shared;
                    Wear(seam,shared);
                    seam.Heat=Math.Max(seam.Heat,hot*.6);
                    _hull.Note("op.seam",seam.RoomId,shared);
                    Scar(seam.Id,seam.RoomId,Closest(seam,point),direction,
                        seam.Hp==0 ? OpMark.Hole : OpMark.Scratch,hot*.6,Radius()*.7,true);
                }
                int loss=Math.Min(panel.Hp,wear);
                Wear(panel,loss);
                _hull.Note("op.plate",id,loss);
                bool broken=left>0 || panel.Hp==0;
                var mark=broken ? OpMark.Hole :
                    _thermal ? hot>=75 ? OpMark.Melt : OpMark.Scorch :
                    _weapon==RangeWeapon.HighExplosive ? OpMark.Blast :
                    _weapon==RangeWeapon.MachineGun || incidence<.59 ? OpMark.Scratch : OpMark.Dent;
                if (primary) _mark=mark;
                if (broken)
                {
                    _hull.Note("op.hole",id,left);
                    if (_thermal)
                        Scar(panel.Id,id,point,direction,OpMark.Melt,hot,Radius()*1.45,true);
                }
                double size=panel.Hp==0 ? .8 : Radius();
                Scar(panel.Id,id,point,direction,mark,hot,size,true);
                return left;
            }

            private void Wear(OpPanel panel,int loss)
            {
                panel.Hp-=loss;
                _armor+=loss;
            }

            // Temperature and holes have separate domains of influence.
            // A hot edge may soften the next hit without becoming an opening.
            private OpScar AtPoint(OpPanel panel,OpPoint point,out double previous)
            {
                previous=0;
                OpScar nearest=null;
                double best=double.MaxValue;
                foreach (var scar in _hull.Scars)
                {
                    if (!scar.External || scar.PanelId!=panel.Id) continue;
                    double distance=(scar.Point-point).Length;
                    if (distance<scar.Size+.45)
                    {
                        double share=1-Math.Max(0,distance-scar.Size)/.45;
                        previous=Math.Max(previous,scar.Heat*share);
                    }
                    if (scar.Mark!=OpMark.Hole || distance>scar.Size+Epsilon) continue;
                    if (nearest!=null && (nearest.Open && !scar.Open ||
                        nearest.Open==scar.Open && distance>=best)) continue;
                    nearest=scar;
                    best=distance;
                }
                return nearest;
            }

            private int Resistance(OpPanel panel,double cosine,double health,double heat,bool seam)
            {
                // Scenario coefficients, in abstract game units. Thickness
                // is geometric, whereas integrity and local heating evolve.
                double material=panel.Material switch
                {
                    OpPlate.Hardened=>_thermal ? .92 : 1.17,
                    OpPlate.Composite=>_thermal ? 1.32 : .87,
                    _=>1
                };
                double slope=_thermal ? 1+.43*(1-cosine) :
                    _weapon==RangeWeapon.HighExplosive ? 1 :
                    1/Math.Max(.34,cosine);
                double softening=1-heat*(_thermal ? .008 : .0035);
                double remaining=.32+.68*health;
                double cost=panel.Thickness*material*slope*remaining*softening*(seam ? .76 : 1);
                return Math.Max(1,Math.Min(panel.Hp,(int)Math.Ceiling(cost)));
            }

            private static OpPoint Closest(OpPanel panel,OpPoint point)
            {
                var edge=panel.End-panel.Start;
                double t=Math.Clamp(OpPoint.Dot(point-panel.Start,edge)/OpPoint.Dot(edge,edge),0,1);
                return panel.Start+edge*t;
            }

            private OpPanel Joint(OpPanel panel,OpPoint point)
            {
                double width=Math.Clamp(Radius()*.75,.07,.22);
                if ((point-panel.Start).Length>width && (point-panel.End).Length>width) return null;
                foreach (var other in _hull.Panels)
                    if (other!=panel && other.Hp>0 &&
                        ((other.Start-point).Length<=width || (other.End-point).Length<=width))
                        return other;
                return null;
            }
        }
    }
}
