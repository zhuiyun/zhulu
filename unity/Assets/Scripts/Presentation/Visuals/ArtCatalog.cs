using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Central ScriptableObject mapping every era, culture, building, unit and biome prop
    /// to realistic 3D GLB prefabs. Swap in newly sculpted Blender/AI GLBs directly here.
    /// </summary>
    [CreateAssetMenu(fileName = "ArtCatalog", menuName = "Zhulu/Art Catalog")]
    public sealed class ArtCatalog : ScriptableObject
    {
        [Header("URP Materials")]
        public Material TerrainMaterial;
        public Material WaterMaterial;
        public Material Markers;
        public Material Dust;

        [Header("Kingdom · Eastern Architecture (Tang/Song)")]
        public GameObject EastBase;
        public GameObject EastCamp;
        public GameObject EastMine;
        public GameObject EastWorkshop;
        public GameObject EastTower;
        public GameObject EastDecorHouse;

        [Header("Kingdom · Western Architecture (Medieval Stone)")]
        public GameObject WestBase;
        public GameObject WestCamp;
        public GameObject WestMine;
        public GameObject WestWorkshop;
        public GameObject WestTower;
        public GameObject WestDecorHouse;

        [Header("Industry Architecture")]
        public GameObject IndustryBase;
        public GameObject IndustryCamp;
        public GameObject IndustryWorkshop;
        public GameObject IndustryChimney;

        [Header("Realistic Units (Swap with sculpted Blender GLBs)")]
        public GameObject WestGuard;
        public GameObject EastGuard;
        public GameObject Pikeman;
        public GameObject Bowman;
        public GameObject Worker;
        public GameObject Warhorse;
        public GameObject Trebuchet;
        public GameObject IndustrialSoldier;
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

        public static bool IsEastern(int side, string faction) => string.IsNullOrEmpty(faction)
            ? side == 1 : faction == "长原" || faction == "雾港" || faction == "临川";

        public GameObject GetBuildingPrefab(Era era, int side, string kind, string faction = null)
        {
            if (era == Era.Industry)
            {
                return kind switch
                {
                    "base" => IndustryBase != null ? IndustryBase : WestBase,
                    "workshop" => IndustryWorkshop != null ? IndustryWorkshop : IndustryBase,
                    "tower" => IndustryChimney != null ? IndustryChimney : WestTower,
                    _ => IndustryCamp != null ? IndustryCamp : IndustryBase
                };
            }

            bool east = IsEastern(side, faction);
            return kind switch
            {
                "base" => east ? EastBase : WestBase,
                "camp" => east ? EastCamp : WestCamp,
                "mine" => east ? EastMine : WestMine,
                "workshop" => east ? EastWorkshop : WestWorkshop,
                "tower" => east ? EastTower : WestTower,
                _ => east ? EastDecorHouse : WestDecorHouse
            };
        }

        public GameObject GetUnitPrefab(Era era, int side, SimUnit unit, string faction = null)
        {
            bool east = IsEastern(side, faction);
            if (era == Era.Industry)
                return IndustrialSoldier != null ? IndustrialSoldier : (east ? EastGuard : WestGuard);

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

            return east ? EastGuard : WestGuard;
        }
    }
}
