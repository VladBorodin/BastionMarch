using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // Rows read left to right, from the top of each sheet. Every panel is
    // drawn for its actual footprint. Narrow side cabinets are crops of a
    // continuous bank of relays at the same scale as the rest of the room.
    internal enum DeckPanel
    {
        None,
        Helm, Chart, Radio, Ward, Lathe, Tank, Dynamo, Fan, Arms,
        Bunks, Tools, Scope, Cells, Pumps, Switches, Diesel, Axle, Radar,
        Conveyor, Access, Field, Lens, Resolver, Stock, Empty, Cannon, Beam,
        Garage, Door, Duct, Relay, Foam, Cabinet, Lockers, Heads, Kitchen,
        Cistern, Plant, Clinic, Shop, Bridge, Staff, Barracks, Arsenal,
        Wireless, Ducts, Bank, Manifold, Truss, Survey, Hydraulic, Induction,
        Filters, Turbine, Theatre, Forge, Outfit, Drawing, Cabin, Photo,
        Shells, Racks, Store, Shelves, Hangar, Passage, Engine, Console
    }

    internal sealed partial class ShowcaseInterior
    {
        private static readonly string[] Sheets =
        {
            "Dispatch", "Service", "Ordnance", "Utilities",
            "Manufacture", "Works", "Gallery", "Stores"
        };

        // This cache owns the short-lived Sprite views, never the imported
        // textures. A second hull and the editor can be using the same atlas.
        private readonly Dictionary<(DeckPanel panel, float cells, string id), Sprite> _panels = new();
        private readonly Texture2D[] _sheets = new Texture2D[Sheets.Length];
        private Material _enamel;
        private MaterialPropertyBlock _settings;
        private static readonly int ClockId = Shader.PropertyToID("_Playback");
        private static readonly int DistressId = Shader.PropertyToID("_Distress");

        internal static DeckPanel PanelFor(string id, float cells, bool upper)
        {
            bool wide = cells == 2;
            return id switch
            {
                null => DeckPanel.Cabinet,
                FirstMarchCatalog.HeadquartersId => wide ? DeckPanel.Staff : DeckPanel.Chart,
                FirstMarchCatalog.HelmId => wide ? DeckPanel.Bridge : DeckPanel.Helm,
                FirstMarchCatalog.RadioId => wide ? DeckPanel.Wireless : DeckPanel.Radio,
                FirstMarchCatalog.FuelId => !wide ? DeckPanel.Tank : upper ? DeckPanel.Filters : DeckPanel.Cistern,
                FirstMarchCatalog.GeneratorId => !wide ? DeckPanel.Dynamo : upper ? DeckPanel.Turbine : DeckPanel.Plant,
                FirstMarchCatalog.VentId => wide ? DeckPanel.Ducts : DeckPanel.Fan,
                FirstMarchCatalog.HospitalId => !wide ? DeckPanel.Ward : upper ? DeckPanel.Theatre : DeckPanel.Clinic,
                FirstMarchCatalog.AutomationId => DeckPanel.Switches,
                FirstMarchCatalog.AccessId => wide ? DeckPanel.Passage : upper ? DeckPanel.Duct : DeckPanel.Door,
                ModuleDefinitionIds.TrackedMachineRoom => wide ? DeckPanel.Engine : DeckPanel.Diesel,
                ModuleDefinitionIds.WheeledMachineRoom => DeckPanel.Axle,
                ModuleDefinitionIds.WalkingMachineRoom => DeckPanel.Hydraulic,
                ModuleDefinitionIds.GravityMachineRoom => DeckPanel.Induction,
                ModuleDefinitionIds.StandardCrewQuarters => !wide ? DeckPanel.Bunks : upper ? DeckPanel.Cabin : DeckPanel.Barracks,
                ModuleDefinitionIds.StandardRepairBay => !wide ? DeckPanel.Lathe : upper ? DeckPanel.Forge : DeckPanel.Shop,
                ModuleDefinitionIds.StandardAmmoStorage or LockerId =>
                    !wide ? DeckPanel.Stock : upper ? DeckPanel.Store : DeckPanel.Shells,
                ModuleDefinitionIds.CrewedTurretStation => DeckPanel.Access,
                ModuleDefinitionIds.ProjectileWeaponPlatform => DeckPanel.Cannon,
                ModuleDefinitionIds.BeamWeaponPlatform => DeckPanel.Beam,
                ConvoyEquipment.PumpId => wide ? DeckPanel.Manifold : DeckPanel.Pumps,
                ConvoyEquipment.BankId => wide ? DeckPanel.Bank : DeckPanel.Cells,
                ConvoyEquipment.RelayId => cells == 1 ? DeckPanel.Relay : DeckPanel.Console,
                ArmouryId => !wide ? DeckPanel.Arms : upper ? DeckPanel.Outfit : DeckPanel.Arsenal,
                ForgeId => !wide ? DeckPanel.Tools : upper ? DeckPanel.Drawing : DeckPanel.Truss,
                ScoutId => !wide ? DeckPanel.Scope : upper ? DeckPanel.Photo : DeckPanel.Survey,
                CollectorId => DeckPanel.Lens,
                ResolverId => DeckPanel.Resolver,
                RadarId => DeckPanel.Radar,
                HoistId => DeckPanel.Conveyor,
                ShieldId => DeckPanel.Field,
                ShutterId => wide ? DeckPanel.Hangar : DeckPanel.Garage,
                _ => DeckPanel.None // Dynamic stocks, shaft and silo use their sectional kit.
            };
        }

        internal const string ShutterId = "yard.shutter";

        private static (int sheet, int index) Address(DeckPanel panel)
        {
            int k = (int)panel - 1;
            return k < 36 ? (k / 9, k % 9) : (4 + (k - 36) / 8, (k - 36) % 8);
        }

        internal Sprite Print(DeckPanel panel, float cells, string id)
        {
            var key = (panel, cells, id);
            if (_panels.TryGetValue(key, out var saved)) return saved;
            var (sheet, index) = Address(panel);
            var texture = _sheets[sheet];
            if (!texture)
            {
                texture = Resources.Load<Texture2D>("Cutaway/" + Sheets[sheet]);
                if (!texture || texture.width != 1536 || texture.height != 1024)
                    throw new InvalidOperationException("Unexpected cutaway sheet " + Sheets[sheet]);
                _sheets[sheet] = texture;
            }
            bool wide = sheet >= 4;
            int columns = wide ? 2 : 3;
            // Keep the outside of each tile out of the bilinear footprint.
            // One metre is exactly the same distance vertically and horizontally.
            int ppm = wide ? 125 : 168;
            int w = Mathf.RoundToInt(cells * 3 * ppm);
            int x = (index % columns * 2 + 1) * (768 / columns) - w / 2;
            int y = Mathf.RoundToInt(1024 - (index / columns + .5f) * 1024 / (wide ? 4 : 3)) - ppm;
            if (w > texture.width / columns)
                throw new InvalidOperationException($"Oversized panel {panel} in {id}");
            var sprite = Sprite.Create(texture, new Rect(x, y, w, 2 * ppm),
                Vector2.one * .5f, ppm, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            sprite.name = "Cutaway • " + id;
            sprite.hideFlags = HideFlags.DontSave;
            _panels.Add(key, sprite);
            return sprite;
        }

        internal void MovingPanel(Transform root, Material material, Material sprites, DeckPanel panel, float cells, string id)
        {
            AddConvoyMotion(root, id, Vector2.zero, sprites, true, panel);
            void Spin(int x, int y, int radius, bool fan)
            {
                var print = Print(panel, cells, id);
                var rect = print.rect;
                float ppm = print.pixelsPerUnit;
                var pivot = new Vector2((x - rect.x) / ppm, (1024 - y - rect.y) / ppm);
                var part = ShowcaseExterior.Rotor(root, material, fan, radius / ppm, pivot);
                _moving.Add((part, fan));
            }

            switch (panel)
            {
                case DeckPanel.Dynamo: Spin(162, 871, 108, false); break;
                case DeckPanel.Plant: Spin(914, 142, 91, false); break;
                case DeckPanel.Turbine: Spin(1172, 157, 75, false); break;
                case DeckPanel.Fan: Spin(719, 843, 122, true); break;
                case DeckPanel.Ducts:
                    Spin(1055, 130, 92, true);
                    Spin(1295, 130, 92, true);
                    break;
            }
        }

        internal void Expose(float time, bool effects)
        {
            if (!_enamel)
            {
                var shader = Resources.Load<Shader>("Cutaway/Enamel");
                _enamel = new Material(shader) { hideFlags = HideFlags.DontSave, name = "Operation enamel" };
                _settings = new MaterialPropertyBlock();
            }
            _enamel.SetVector(ClockId, new Vector4(time, effects ? 1 : 0, 0, 0));
        }

        internal void DisplayPanel(SpriteRenderer art, DeckPanel panel, float cells, string id,
            bool live, bool stocked, int condition, int heat, int room)
        {
            if (!stocked)
                panel = panel switch
                {
                    DeckPanel.Stock => DeckPanel.Empty,
                    DeckPanel.Shells => DeckPanel.Racks,
                    DeckPanel.Store => DeckPanel.Shelves,
                    _ => panel
                };
            art.sprite = Print(panel, cells, id);
            art.sharedMaterial = _enamel;
            // Opaque panels use the sprite's alpha byte as a vertex attribute.
            // Healthy, full-width fittings on a sheet can share a batch. Only
            // damage, heat and trimmed cabinets need per-renderer overrides.
            bool wide = panel >= DeckPanel.Cistern;
            int flags = 128 | (int)Effect(panel) | (wide ? 16 : 0) | (live ? 32 : 0) | (stocked ? 64 : 0);
            art.color = new Color32(255, 255, 255, (byte)flags);
            float trim = (wide ? 2f : 1f) / cells - 1f;
            if (condition == 100 && heat == 0 && trim == 0)
            {
                art.SetPropertyBlock(null);
                return;
            }
            _settings.Clear();
            _settings.SetVector(DistressId, new Vector4(heat / 15f, (room * 37 % 103) / 103f,
                (100 - condition) * .01f, trim));
            art.SetPropertyBlock(_settings);
        }

        // Values are consumed only by Enamel.shader. They never drive the simulation.
        private enum Signal
        {
            None, Sweep, Field, Trace, Hydraulic, Induction, Ward, Clinic, Beam, Switches, Lamps
        }

        private static Signal Effect(DeckPanel panel) => panel switch
        {
            DeckPanel.Radar => Signal.Sweep,
            DeckPanel.Field => Signal.Field,
            DeckPanel.Lens or DeckPanel.Resolver => Signal.Trace,
            DeckPanel.Hydraulic => Signal.Hydraulic,
            DeckPanel.Induction => Signal.Induction,
            DeckPanel.Ward => Signal.Ward,
            DeckPanel.Clinic => Signal.Clinic,
            DeckPanel.Beam => Signal.Beam,
            DeckPanel.Wireless or DeckPanel.Radio or DeckPanel.Console or DeckPanel.Relay => Signal.Switches,
            DeckPanel.Cells or DeckPanel.Bank or DeckPanel.Conveyor => Signal.Lamps,
            _ => Signal.None
        };
    }
}
