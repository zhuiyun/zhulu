using UnityEngine;

namespace Zhulu.Presentation
{
    // One independent source mesh per construction kind, shared between the two rulesets.
    // Only existing ArtCatalog references are serialized. New buildings are loaded when
    // first previewed or placed so a battle need not instantiate every model at startup.
    [System.Serializable]
    public sealed class HanBuildings
    {
        public GameObject Hall, Barracks, Depot, Pagoda, Residence, Fields;

        public GameObject Prefab(string kind)
        {
            switch (kind)
            {
                case "base": return Hall;
                case "camp": return Barracks;
                case "mine": return Depot;
                case "tower": return Pagoda;
                case "house": return Residence;
                case "farm": return Fields;
            }
            string path = ResourcePath(kind);
            return path == null ? null : Resources.Load<GameObject>(path);
        }

        public static string ResourcePath(string kind) => kind switch
        {
            "workshop" => "ZhuluStructures/carpenter-shop",
            "granary" => "ZhuluStructures/granary-raised",
            "market" => "ZhuluStructures/medieval-market-stand",
            "lumber" => "ZhuluStructures/medieval-sawmill",
            "quarry" => "ZhuluStructures/mine-shaft-entrance",
            "ore" => "ZhuluStructures/medieval-gold-mine",
            "dock" => "ZhuluStructures/medieval-harbor-port",
            "archery" => "ZhuluStructures/medieval-archery-range",
            "stable" => "ZhuluStructures/town-stable",
            "smith" => "ZhuluStructures/blacksmith-workshop",
            "drillGround" => "ZhuluStructures/low-poly-chinese-temple",
            "clinic" => "ZhuluStructures/herbalist-shop",
            "relayPost" => "ZhuluStructures/roadside-inn",
            "beacon" => "ZhuluStructures/town-watchtower",
            "palisade" => "ZhuluStructures/wooden-fence",
            "wall" => "ZhuluStructures/wall-walk-straight",
            "gate" => "ZhuluStructures/forbidden-city-gate",
            "stakes" => "ZhuluStructures/cheval-de-frise",
            "trap" => "ZhuluStructures/bear-trap",
            "shipyard" => "ZhuluStructures/river-warehouse",
            _ => null
        };
    }
}
