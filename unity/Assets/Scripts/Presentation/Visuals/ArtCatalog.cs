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
        [Header("URP Materials")]
        public Material TerrainMaterial;
        public Material WaterMaterial;
        public Material Markers;
        public Material Dust;
        public Material UnitInk;
        [System.NonSerialized] private UnitWardrobe _wardrobe;

        [Header("Han architecture · both eras")]
        public GameObject EastBase;
        public GameObject EastCamp;
        public GameObject EastMine;
        public GameObject EastWorkshop;
        public GameObject EastTower;
        public GameObject EastDecorHouse;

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

        public GameObject GetBuildingPrefab(Era era, int side, string kind, string faction = null)
        {
            // The machinery ruleset uses the same Han towns as the base game.
            return kind switch
            {
                "base" => EastBase,
                "camp" => EastCamp,
                "mine" => EastMine,
                "workshop" => EastWorkshop,
                "tower" => EastTower,
                _ => EastDecorHouse
            };
        }

        public GameObject GetUnitPrefab(Era era, int side, SimUnit unit, string faction = null)
        {
            if (unit.Kind == "breaker")
                return Trebuchet;
            if (unit.Role == UnitRole.Cavalry || unit.Role == UnitRole.Cart)
                return Warhorse;
            if (unit.Role == UnitRole.Bow)
                return Bowman;
            if (unit.Kind == "pike")
                return Pikeman;
            if (unit.Role == UnitRole.Builder)
                return Worker;

            return EastGuard;
        }

        // In the machinery ruleset these kinds use vehicle movement/costs.
        // Keep their mounted silhouette distinct from unmanned pack horses.
        internal static bool HasRider(SimUnit unit) => unit.Role == UnitRole.Cavalry ||
            (unit.Role == UnitRole.Cart && unit.Kind is "cavalry" or "courier" or "relay");
    }
}
