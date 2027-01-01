using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Scene-owned equipment sprites. A cutaway contains scenery, not simulation
    /// obstacles. Doors, ladders, people, floor and bulkheads are separate layers.
    /// </summary>
    internal sealed partial class ShowcaseInterior : IDisposable
    {
        private readonly Dictionary<(string id, int cells, bool powered, bool loaded), (Sprite sprite, Texture2D texture)> _images = new();

        internal Sprite Get(string definitionId, int cellWidth, bool powered, bool loaded = false)
        {
            if (cellWidth < 1 || cellWidth > 2)
                throw new ArgumentOutOfRangeException(nameof(cellWidth));

            if (definitionId != ModuleDefinitionIds.ProjectileWeaponPlatform &&
                definitionId != ModuleDefinitionIds.StandardAmmoStorage)
                loaded = false;

            var key = (definitionId, cellWidth, powered, loaded);
            if (_images.TryGetValue(key, out var cached))
                return cached.sprite;

            var art = new Art(cellWidth, powered);
            switch (definitionId)
            {
                case ModuleDefinitionIds.ProjectileWeaponPlatform: art.Gun(loaded); break;
                case ModuleDefinitionIds.BeamWeaponPlatform: art.Emitter(); break;
                case ModuleDefinitionIds.StandardAmmoStorage: art.OrdnanceRack(loaded); break;
                case ModuleDefinitionIds.StandardGeneratorRoom: art.Generator(); break;
                case ModuleDefinitionIds.TrackedMachineRoom: art.Transmission(); break;
                case ModuleDefinitionIds.StandardVentilation: art.Ventilation(); break;
                case ModuleDefinitionIds.StandardRepairBay: art.MachineShop(); break;
                case ModuleDefinitionIds.StandardCrewQuarters: art.Bunks(); break;
                default: return null;
            }

            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private Sprite CacheSprite((string id, int cells, bool powered, bool loaded) key, Art art, Vector2 pivot)
        {
            var texture = new Texture2D(art.Width, art.Height, TextureFormat.RGBA32, true)
            {
                name = "Cutaway • " + key.id,
                filterMode = FilterMode.Bilinear,
                mipMapBias = -0.3f,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            Sprite sprite = null;
            try
            {
                texture.SetPixels32(art.Finish());
                texture.Apply(true, true);
                sprite = Sprite.Create(texture, new Rect(0, 0, art.Width, art.Height),
                    pivot, Art.PixelsPerUnit, 0, SpriteMeshType.FullRect, Vector4.zero, false);
                if (sprite == null)
                    throw new InvalidOperationException("Failed to build cutaway equipment.");
                sprite.name = texture.name;
                sprite.hideFlags = HideFlags.DontSave;
                _images.Add(key, (sprite, texture));
                return sprite;
            }
            catch
            {
                Release(sprite);
                Release(texture);
                throw;
            }
        }

        public void Dispose()
        {
            BeginLayout();
            foreach (var image in _images.Values)
            {
                Release(image.sprite);
                Release(image.texture);
            }
            _images.Clear();
            foreach (var panel in _panels.Values) Release(panel);
            _panels.Clear();
            Release(_enamel);
        }

        private static void Release(Object item)
        {
            if (item == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(item);
            else
                Object.DestroyImmediate(item);
        }
    }
}
