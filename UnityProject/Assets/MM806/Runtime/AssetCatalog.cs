// Optional third-party assets (CC0) referenced by the scene builder. Created by
// MM806 > 5. Download Open Assets; when absent or empty, every element falls back to primitives.
using UnityEngine;

namespace MM806.Runtime
{
    public class AssetCatalog : ScriptableObject
    {
        [System.Serializable]
        public class ModelEntry
        {
            public string key;
            public GameObject prefab;
            public Material material;   // optional override for every renderer slot
            public Material[] materials = new Material[0];   // all materials built for the model (matched by name)
        }

        public Material floorWood, floorTile, wallInterior, wallExterior, grass, asphalt, paving, fabric;
        // v4 additions (null when not downloaded; every user falls back to a flat colour)
        public Material door, paintedWood, counterStone, carpet, siding, roof, concrete;
        public Texture2D flameSheet, smokeSheet;   // optional 8x8 flipbooks (Texture Sheet Animation)
        public Cubemap skyHdri;                     // optional night/evening HDRI (cubemap) for the skybox
        public ModelEntry[] models = new ModelEntry[0];
        public Texture2D flameSprite, flameSprite2, smokeSprite;

        public ModelEntry Entry(string key)
        {
            if (models == null) return null;
            foreach (var m in models) if (m != null && m.key == key && m.prefab != null) return m;
            return null;
        }

        static AssetCatalog cached;
        static bool looked;

        public static AssetCatalog Load()
        {
            if (!looked) { cached = Resources.Load<AssetCatalog>("MM806_AssetCatalog"); looked = true; }
            return cached;
        }
    }
}
