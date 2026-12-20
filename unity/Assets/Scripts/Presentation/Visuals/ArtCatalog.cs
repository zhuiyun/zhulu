using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Prefabs, authored clips and shared materials used by the battlefield.
    /// </summary>
    [CreateAssetMenu(fileName = "ArtCatalog", menuName = "Zhulu/Art Catalog")]
    public sealed class ArtCatalog : ScriptableObject
    {
        public const string FieldResource = "ZhuluCampaign/Field";
        public const string LegacyResource = "ZhuluCampaign/Legacy";

        // Keep the editor's older models available without a serialized dependency
        // from the boot scene or the normal Han3D battle. Custom catalogs still work.
        public bool LegacyOnDemand;
        internal ArtCatalog Fallback()
        {
            if (!LegacyOnDemand) return this;
            var legacy = Resources.Load<ArtCatalog>(LegacyResource);
            if (legacy != null) return legacy;
            Debug.LogError("[Zhulu] Missing backup art catalog");
            return this;
        }

        [Header("URP Materials")]
        public Material TerrainMaterial;
        public Material WaterMaterial;
        public Material Markers;
        public Material Dust;
        public Material UnitInk;
        public Material HanModelMaterial;
        [System.NonSerialized] private UnitWardrobe _wardrobe;

        [Header("World atlas")]
        public Shader WorldShader;

        [Header("Han architecture · both eras")]
        public HanBuildings Buildings;
        public string[] Landmarks;
        public GameObject[] LandTiles;
        public GameObject CombatLibrary;
        public HanRoster Troops;
        public GameObject EastBase;
        public GameObject EastCamp;
        public GameObject EastMine;
        public GameObject EastWorkshop;
        public GameObject EastTower;
        public GameObject EastDecorHouse;

        [Header("Field supplies and fortifications")]
        public GameObject Ram, Gunboat;
        public GameObject Arrow, Crossbow, Wall, Gate, Palisade, Stakes, Grain, Scaffold, RockShot, Target, Barrel, Flag, Racks, Sack, Ore, Timber, Cart, Arrows, Chest, Well, Tent, StoneFence, Jetty;

        [Header("Rigged units")]
        public GameObject EastGuard;
        public GameObject Pikeman;
        public GameObject Bowman;
        public GameObject Worker;
        public GameObject Warhorse;
        public GameObject Trebuchet;
        public GameObject MeleeReference;

        [System.Serializable]
        public sealed class MotionSet
        {
            public GameObject Model;
            public AnimationClip[] Clips;
        }
        public MotionSet[] Motions;

        public AnimationClip[] ClipsFor(GameObject model)
        {
            if (Motions != null)
                foreach (var set in Motions)
                    if (set.Model == model && set.Clips != null) return set.Clips;
            return System.Array.Empty<AnimationClip>();
        }

        [Header("Nature & Landmarks")]
        public GameObject StoneArchBridge;
        public GameObject[] Trees;
        public GameObject[] Cliffs;
        public GameObject[] Boulders;
        public GameObject MountainPeak;

        internal void Dress(GameObject model, Color color)
        {
            if (UnitInk == null || model == null) return;
            _wardrobe ??= new UnitWardrobe(UnitInk);
            _wardrobe.Apply(model, color);
        }

        private void OnDisable()
        {
            _wardrobe?.Release();
            _wardrobe = null;
        }
    }
}
