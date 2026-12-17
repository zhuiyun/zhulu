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
        public const string FieldResource = "ZhuluBattle/Field";
        public const string LegacyResource = "ZhuluBattle/Legacy";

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

        private CombatSource _combat;
        internal CombatSource CombatFor(Transform scene)
        {
            if(CombatLibrary==null) return null;
            if(_combat==null || _combat.Root==null || _combat.Root.transform.parent!=scene)
                _combat=new CombatSource(scene,CombatLibrary,ClipsFor(CombatLibrary));
            return _combat;
        }

        private void OnDisable()
        {
            _combat=null;
            _wardrobe?.Release();
            _wardrobe = null;
        }

        public GameObject GetBuildingPrefab(Era era, int side, string kind, string faction = null)
        {
            if (Buildings != null && Buildings.Prefab(kind) is GameObject specific) return specific;
            // The machinery ruleset uses the same Han towns as the base game.
            return kind switch
            {
                "base" => EastBase,
                "camp" => EastCamp,
                "mine" => EastMine,
                "workshop" => EastWorkshop,
                "tower" or "beacon" => EastTower,
                "farm" => Grain,
                "wall" => Wall,
                "gate" => Gate,
                "palisade" => Palisade,
                "stakes" => Stakes,
                "trap" => StoneFence,
                "dock" => Jetty,
                "shipyard" => EastCamp,
                "stable" or "archery" or "drillGround" => EastCamp,
                "quarry" or "ore" or "lumber" or "relayPost" => EastMine,
                "clinic" or "market" or "smith" or "granary" => EastWorkshop,
                _ => EastDecorHouse
            };
        }

        public GameObject SiteProp(string kind) => kind switch
        {
            "shipyard" => Jetty, "archery" => Target, "granary" => Sack, "lumber" => Timber, "quarry" or "ore" => Ore,
            "market" => Barrel, "clinic" => Well, "smith" => Racks, "drillGround" => Tent,
            "farm" => Cart, "camp" => Arrows, "base" or "beacon" => Flag, "workshop" => Chest,
            "stable" => Warhorse, "relayPost" => Flag, "dock" => Barrel, _ => null
        };

        public GameObject GetUnitPrefab(Era era, int side, SimUnit unit, string faction = null)
        {
            var specific = Troops?.Model(era,unit.Kind);
            if(specific!=null) return specific;
            if (unit.Kind == "ram") return Ram;
            if (unit.Kind == "gunboat") return Gunboat;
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
