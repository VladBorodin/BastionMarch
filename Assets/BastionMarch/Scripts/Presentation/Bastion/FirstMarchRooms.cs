using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseRooms
    {
        internal static void March(Transform parent, FirstMarchScenario state, ShowcaseInterior kit,
            ShowcaseCrew people, Material plating, Material sprites, bool power, ShaftDisplay shaft,
            ConvoyWatch watch = null,
            bool exclusive = false, System.Guid? repairTeam = null)
        {
            var ship = state.Battery;
            var frame = new ShowcaseBatch();
            foreach (var m in ship.Hull.Modules)
            {
                float x = 3*m.Position.X, y = 2*m.Position.Deck;
                float width = 3*m.Definition.Size.Width;
                if (m == ship.Shaft)
                {
                    shaft.Bind(parent, m, plating, power && !state.Crew.IsFailed(m));
                    continue;
                }

                bool failed = state.Crew.IsFailed(m);
                bool lit = !failed && (power || exclusive && (m == ship.Generator || ship.Drives.Contains(m)));
                Wall(frame, x, y, width, lit, false);
                var art = kit.MarchEquipment(m.Definition.Id, m.Definition.Size.Width, lit);
                if (art != null)
                    Picture(parent, m.Definition.Id, x+width*.5f, y+1, .02f, art, sprites,
                        failed ? new Color(1,.54f,.38f) : lit ? Color.white : new Color(.65f,.67f,.66f));
                kit.AddMarchMotion(parent, m.Definition.Id, new Vector2(x,y), sprites, lit);
                if (failed || state.Crew.IsPatched(m))
                {
                    int color = failed ? 0xff532c : 0xe9a745;
                    for (float j = .2f; j < width-.2f; j += .29f)
                        frame.Line(x+j,y+1.79f,x+j+.12f,y+1.92f,.093f,-1.17f,color);
                }
                if ((watch != null || repairTeam.HasValue) && !ship.RemoteTurret && m == ship.TurretPost)
                    Ladder(frame,x+1.5f,y+.1f,2.4f,-.23f);
                if (watch != null)
                {
                    watch.Post(parent, m, people, sprites, lit);
                    continue;
                }
                // Visible representatives share a deck with the actual team.
                // The roster, not the sprite count, determines effective work.
                int jTeam = 0;
                foreach (var id in m.OccupyingBrigadeIds)
                {
                    if (id == repairTeam || !ship.Hull.TryGetBrigade(id, out var crew)) continue;
                    float lane = width / m.OccupyingBrigadeIds.Count;
                    float middle = x+lane*(jTeam++ + .5f);
                    int count = Mathf.Min(crew.CurrentPersonnel, Mathf.Clamp((int)(lane/.8f),1,3));
                    for (int j = 0; j < count; j++)
                    {
                        float u = middle+(j-(count-1)*.5f)*Mathf.Min(.99f,lane/count);
                        bool shelter = repairTeam.HasValue && failed;
                        Picture(parent, (shelter ? "In cover " : "Watch ") + crew.Number, u, y+.55f, -.44f,
                            shelter ? people.Cover() : people.Get(crew.Type), sprites,
                            lit ? Color.white : new Color(.87f,.74f,.64f));
                    }
                }
            }
            Structure(frame, ship.Hull, ship.Shaft, ship.Gun, power);
            frame.Finish(parent, "March bulkheads", plating);
        }

        // A breakdown is internal. Clip a warning tag to the shell over the
        // affected station without inventing penetration or armour damage.
        internal static void ServiceMarkers(Transform parent, FirstMarchScenario state, Material material)
        {
            ShowcaseBatch tags = null;
            foreach (var m in state.Battery.Hull.Modules)
            {
                bool failed = state.Crew.IsFailed(m);
                if (!failed && !state.Crew.IsPatched(m)) continue;
                tags ??= new ShowcaseBatch();
                float x = 3*m.Position.X + .52f, y = 2*m.Position.Deck + .46f;
                int color = failed ? 0xf05a2f : 0xe9a745;
                tags.Plate(x-.34f,y-.28f,.68f,.61f,-3.9f,0x151d1a,.041f);
                tags.Plate(x-.27f,y-.21f,.54f,.47f,-4,color,.033f);
                for (int j = -1; j <= 1; j++)
                    tags.Line(x+j*.15f-.07f,y-.13f,x+j*.15f+.07f,y+.17f,.067f,-4.08f,0x292522);
            }
            tags?.Finish(parent, "Service tags", material);
        }

        internal static void HighlightPost(Transform parent, ModuleInstance target, Material flat)
        {
            var b = new ShowcaseBatch();
            float x = target.Position.X*3, y = target.Position.Deck*2;
            float w = target.Definition.Size.Width*3, h = target.Definition.Size.Height*2;
            for (int i = 0; i < 4; i++)
            {
                float sx = i%2 == 0 ? 1 : -1, sy = i < 2 ? 1 : -1;
                float u = x+(sx>0 ? .08f : w-.08f), v = y+(sy>0 ? .08f : h-.08f);
                b.Line(u,v,u+sx*.51f,v,.072f,-2,0xffcb70);
                b.Line(u,v,u,v+sy*.33f,.072f,-2,0xffcb70);
            }
            b.Finish(parent, "Inspection brackets", flat);
        }
    }
}
