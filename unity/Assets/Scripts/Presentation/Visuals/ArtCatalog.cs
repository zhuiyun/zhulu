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

        [Header("Nature & Landmarks")]
        public GameObject StoneArchBridge;
        public GameObject[] Trees;
        public GameObject[] Cliffs;
        public GameObject[] Boulders;
        public GameObject MountainPeak;

        public GameObject GetBuildingPrefab(Era era, int side, string kind)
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

            bool east = side == 1;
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

        public GameObject GetUnitPrefab(Era era, int side, SimUnit unit)
        {
            if (era == Era.Industry && unit.Role != UnitRole.Cart)
                return IndustrialSoldier != null ? IndustrialSoldier : (side == 1 ? EastGuard : WestGuard);

            if (unit.Kind == "breaker" || unit.Role == UnitRole.Cart)
                return Trebuchet;
            if (unit.Role == UnitRole.Cavalry)
                return Warhorse;
            if (unit.Role == UnitRole.Bow)
                return Bowman;
            if (unit.Kind == "pike")
                return Pikeman;
            if (unit.Role == UnitRole.Builder)
                return Worker;

            return side == 1 ? EastGuard : WestGuard;
        }
    }
}
