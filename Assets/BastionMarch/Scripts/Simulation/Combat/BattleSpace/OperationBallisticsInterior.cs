using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public static partial class OperationBallistics
    {
        private sealed partial class Impact
        {
            // Trace along the actual incoming vector, not the normal of a
            // stair-step in the grid. A sloping plate may enclose empty space.
            private bool NextPanel(OpPoint origin,OpPoint direction,bool entering,
                out OpPoint at,out int id)
            {
                double nearest=double.PositiveInfinity;
                id=-1;
                at=default;
                foreach (var panel in _hull.Panels)
                {
                    double dot=OpPoint.Dot(direction,panel.Normal);
                    if (entering ? dot>=-Epsilon : dot<=Epsilon) continue;
                    double distance=OpPoint.Dot(panel.Start-origin,panel.Normal)/dot;
                    if (distance<-Epsilon || distance>=nearest-Epsilon) continue;
                    var point=origin+direction*distance;
                    if ((Closest(panel,point)-point).Length>Epsilon) continue;
                    nearest=distance;
                    id=panel.Id;
                    at=point;
                }
                return id>=0;
            }

            private readonly struct Span
            {
                internal readonly OpRoom Room;
                internal readonly double In,Out;
                internal Span(OpRoom room,double enter,double exit) { Room=room; In=enter; Out=exit; }
            }

            private List<Span> Route(OpPoint start,OpPoint direction,double limit)
            {
                var route=new List<Span>(6);
                foreach (var room in _hull.Rooms)
                {
                    if (!Clip(start,direction,room.Min,room.Max,out double enter,out double exit)) continue;
                    enter=Math.Max(0,enter);
                    exit=Math.Min(limit,exit);
                    if (exit-enter<Epsilon) continue;
                    var mid=start+direction*((enter+exit)*.5);
                    // Boundaries are half-open just like OperationHull.RoomAt.
                    if (mid.X>=room.Max.X || mid.Y>=room.Max.Y) continue;
                    route.Add(new Span(room,enter,exit));
                }
                route.Sort((a,b)=>a.In.CompareTo(b.In));
                return route;
            }

            private void Interior(OpPoint start,OpPoint direction,int units,bool primary,bool spall)
            {
                if (!NextPanel(start,direction,false,out var exit,out int outside)) return;
                double length=(exit-start).Length;
                var route=Route(start,direction,length);
                OpRoom before=null;
                foreach (var span in route)
                {
                    var room=span.Room;
                    var entry=start+direction*span.In;
                    if (before!=null)
                    {
                        if (primary) _end=entry;
                        var boundary=Between(before,room,entry);
                        // Touching only at a diagonal corner gives no access.
                        if (boundary==null) return;
                        units=Partition(boundary,before,entry,direction,units);
                        if (units<=0) return;
                    }
                    else if (primary) _room=room.Id;

                    if (spall && span.In>1) return;
                    double path=span.Out-span.In;
                    var at=entry+direction*Math.Min(.58,path*.5);
                    if (primary) _end=at;
                    if (spall)
                    {
                        int spent=Reserve(room,units,0);
                        if (spent>0)
                        {
                            _hull.Note("op.spall",room.Id,spent);
                            Scar(-1,room.Id,at,direction,OpMark.Spall,18,.19,false);
                        }
                        return;
                    }

                    // A grazed corner exposes only a small fraction of a
                    // module. The remainder can reach the next real boundary.
                    double fraction=_weapon switch
                    {
                        RangeWeapon.Piercing => .38,
                        RangeWeapon.Laser or RangeWeapon.ContinuousLaser => .66,
                        RangeWeapon.HighExplosive => .65,
                        _ => 1
                    };
                    double exposure=Math.Clamp(path/1.2,.08,1);
                    int share=(int)Math.Ceiling(units*fraction*exposure);
                    int fire=_weapon switch
                    {
                        RangeWeapon.Incendiary => 6,
                        RangeWeapon.Plasma => 4,
                        RangeWeapon.Laser or RangeWeapon.ContinuousLaser when share>=6 => 3,
                        _ => 0
                    };
                    int damage=Reserve(room,share,fire);
                    if (damage>0)
                    {
                        var mark=_thermal ? OpMark.Scorch :
                            _weapon==RangeWeapon.HighExplosive ? OpMark.Blast : OpMark.Spall;
                        Scar(-1,room.Id,at,direction,mark,Heat(0),Radius(),false);
                        units-=damage;
                    }
                    if (units<=0) return;
                    if (_weapon==RangeWeapon.HighExplosive)
                    {
                        Pressure(room,at,units);
                        return;
                    }
                    before=room;
                }
                // A shot through a destroyed compartment can reach the
                // inside of the far skin. No free new projectile is created.
                if (primary) _end=exit;
                if (!spall && length>Epsilon)
                    Plate(_hull.Panels[outside],exit,direction,units,false,false,out _);
            }

            private OpWall Between(OpRoom a,OpRoom b,OpPoint at)
            {
                foreach (var wall in _hull.Walls)
                    if ((wall.A==a.Id && wall.B==b.Id || wall.A==b.Id && wall.B==a.Id) &&
                        Distance(at,wall.Start,wall.End)<Epsilon) return wall;
                return null;
            }

            private int Partition(OpWall wall,OpRoom source,OpPoint point,OpPoint direction,int units)
            {
                if (wall.Hp<=0) return units;
                var middle=(wall.Start+wall.End)*.5;
                // An open door admits smoke through the whole connection,
                // but a directed projectile must cross the actual aperture.
                if (wall.Passage && !wall.Closed && (point-middle).Length<=.43) return units;
                var tangent=(wall.End-wall.Start).Unit;
                double cosine=Math.Abs(OpPoint.Cross(tangent,direction));
                double efficiency=_weapon==RangeWeapon.HighExplosive ? 1 :
                    _thermal ? .75+.25*cosine : Math.Max(.25,cosine);
                int price=(int)Math.Ceiling(wall.Hp/efficiency);
                int lost=Math.Min(wall.Hp,Math.Max(1,(int)Math.Floor(units*efficiency)));
                wall.Hp-=lost;
                _wall+=lost;
                _hull.Note("op.wall",source.Id,lost);
                Scar(-1,source.Id,point,direction,_thermal ? OpMark.Melt : OpMark.Scratch,
                    Heat(0),Radius(),false);
                return Math.Max(0,units-price);
            }

            // After a burst inside a room, the remaining pressure goes to
            // the two nearest reachable boundaries. A closed panel absorbs
            // its own share. No share is copied to every neighbour.
            private void Pressure(OpRoom source,OpPoint origin,int units)
            {
                var fronts=new List<(OpWall wall,OpPoint point,double distance)>();
                foreach (var wall in _hull.Walls)
                {
                    if (wall.A!=source.Id && wall.B!=source.Id) continue;
                    var edge=wall.End-wall.Start;
                    var point=wall.Passage && !wall.Closed ? (wall.Start+wall.End)*.5 :
                        wall.Start+edge*Math.Clamp(OpPoint.Dot(origin-wall.Start,edge)/OpPoint.Dot(edge,edge),0,1);
                    double distance=(point-origin).Length;
                    if (distance<=4) fronts.Add((wall,point,distance));
                }
                fronts.Sort((a,b)=>
                {
                    int order=a.distance.CompareTo(b.distance);
                    if (order!=0) return order;
                    return (a.wall.A+a.wall.B).CompareTo(b.wall.A+b.wall.B);
                });
                int count=Math.Min(fronts.Count,2);
                for (int i=0;i<count;i++)
                {
                    var (wall,at,distance)=fronts[i];
                    int share=units/count-(int)Math.Ceiling(distance);
                    if (share<=0) continue;
                    var direction=(at-origin).Unit;
                    int left=Partition(wall,source,at,direction,share);
                    if (left<=0) continue;
                    var room=_hull.Rooms[wall.A==source.Id ? wall.B : wall.A];
                    int spent=Reserve(room,left,0);
                    if (spent>0)
                        Scar(-1,room.Id,at+(room.Center-at).Unit*.23,direction,OpMark.Spall,29,.22,false);
                }
            }
        }
    }
}
