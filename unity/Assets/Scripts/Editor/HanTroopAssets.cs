using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Zhulu.Simulation;
using Zhulu.Presentation;
using Rig = Zhulu.Presentation.HanRoster.Rig;
using Entry = Zhulu.Presentation.HanRoster.Entry;

namespace Zhulu.Editor
{
    internal static class HanTroopAssets
    {
        const string Root="Assets/Art/HanUnits/";

        static GameObject Read(string key)
        {
            string path=key.Contains("/") ? "Assets/Art/"+key+".glb" : Root+key+".glb";
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(model==null || model.GetComponentInChildren<Renderer>(true)==null)
                throw new InvalidOperationException("Missing troop model "+path);
            return model;
        }

        static Entry Bind(string key, string file, Rig rig, float size, float yaw=0)
        {
            var entry=new Entry { Kind=key,Source=Read(file),Skeleton=rig,Height=size,Yaw=yaw };
            if(file.StartsWith("siege-",StringComparison.Ordinal))
                entry.Wreck=Read(file+"-demolished");
            return entry;
        }

        internal static HanRoster Load()
        {
            var roster=new HanRoster {
                Common=new[] {
                    Bind("guard","Imported/recruits/lamellar",Rig.Lamellar,1.88f),
                    Bind("bow","Imported/recruits/bowman",Rig.Soldier,1.88f),
                    Bind("pike","TasselSpearMaster",Rig.Chibi,2.78f),
                    Bind("breaker","Imported/recruits/trebuchet",Rig.Engine,4.8f),
                    Bind("scout","Scout",Rig.Chibi,1.68f),
                    Bind("guide","sword-master",Rig.Lamellar,1.88f),
                    Bind("courier","PalominoHorse",Rig.Horse,1.68f),
                    Bind("cavalry","Imported/recruits/warhorse",Rig.Horse,2.36f),
                    Bind("medic","QuestGranny",Rig.Chibi,1.69f),
                    Bind("drum","GongOverlord",Rig.Chibi,2.26f),
                    Bind("banner","onna-musha",Rig.Lamellar,1.91f),
                    Bind("porter","medieval-wooden-cart",Rig.Cart,2.82f),
                    Bind("builder","PeasantMilitia",Rig.Chibi,1.83f),
                    Bind("road","Imported/recruits/worker",Rig.Soldier,1.84f),
                    Bind("watch","siege-tower",Rig.Engine,3.84f,90),
                    Bind("wagon","covered-pioneer-wagon",Rig.Cart,3.63f),
                    Bind("crossbow","CourtCrossbowman",Rig.Chibi,1.84f),
                    Bind("lightHorse","arabian-horse",Rig.Horse,2.06f),
                    Bind("ram","FieldKit/medieval-battering-ram",Rig.Engine,3.6f),
                    Bind("gunboat","HanScenery/Resources/HanScenery/wooden-sampan-boat",Rig.Ship,3.45f,180),
                    Bind("palace","Imported/recruits/guard",Rig.Soldier,1.90f),
                    Bind("music","IronFanFighter",Rig.Chibi,1.94f),
                    Bind("mason","ClanSmith",Rig.Chibi,1.87f),
                    Bind("ranger","ShadowKunoichi",Rig.Chibi,1.76f),
                    Bind("tide","samurai-archer",Rig.Lamellar,1.92f),
                    Bind("merchant","horse-cart",Rig.Cart,3.45f),
                    Bind("wind","friesian-horse",Rig.Horse,2.21f),
                    Bind("relay","draft-horse",Rig.Horse,2.13f)
                },
                Firearms=new[] {
                    Bind("cavalry","cartoon-tank",Rig.Cart,3.6f),
                    Bind("bow","FrontlineRifleman",Rig.Chibi,1.89f),
                    Bind("drum","FieldRadioOperator",Rig.Chibi,1.98f),
                    Bind("pike","ashigaru",Rig.Lamellar,2.06f),
                    Bind("breaker","siege-catapult",Rig.Engine,3.9f,90),
                    Bind("scout","ninja",Rig.Lamellar,1.86f),
                    Bind("porter","bullock-cart-with-oxen",Rig.Cart,3.5f),
                    Bind("road","wooden-bullock-cart",Rig.Cart,3.12f),
                    Bind("crossbow","siege-ballista",Rig.Engine,2.94f,90),
                    Bind("ram","siege-ram",Rig.Engine,3.65f,90),
                    Bind("gunboat","FieldKit/chinese-junk-ship",Rig.Ship,3.94f,180),
                    Bind("ranger","kunoichi",Rig.Lamellar,1.83f),
                    Bind("merchant","donkey-cart",Rig.Cart,3.17f),
                    Bind("palace","Imported/recruits/pikeman",Rig.Soldier,1.94f,180)
                }
            };
            foreach(Era era in Enum.GetValues(typeof(Era)))
            {
                var unique=new HashSet<GameObject>();
                foreach(string key in FordEconomySim.Catalog.Keys)
                {
                    var entry=roster.Find(era,key);
                    if(entry?.Source==null || !unique.Add(entry.Source))
                        throw new InvalidOperationException($"Missing or duplicate {era} model for {key}");
                }
            }
            return roster;
        }
    }
}
