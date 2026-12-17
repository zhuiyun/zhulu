using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    [Serializable]
    public sealed class HanRoster
    {
        public enum Rig { Soldier, Chibi, Lamellar, Horse, Cart, Ship, Engine }
        [Serializable]
        public sealed class Entry
        {
            public string Kind;
            public GameObject Source, Wreck;
            public Rig Skeleton;
            public float Height, Yaw;
        }

        public Entry[] Common, Firearms;
        public Entry Find(Era era,string kind)
        {
            if(era==Era.Industry && Firearms!=null)
                foreach(var item in Firearms) if(item.Kind==kind) return item;
            if(Common!=null)
                foreach(var item in Common) if(item.Kind==kind) return item;
            return null;
        }
        public GameObject Model(Era era,string kind) => Find(era,kind)?.Source;
        public IEnumerable<GameObject> Animated()
        {
            var unique=new HashSet<GameObject>();
            foreach(var list in new[]{Common,Firearms})
                foreach(var item in list)
                    if(item.Skeleton is Rig.Chibi or Rig.Horse or Rig.Lamellar or Rig.Soldier && unique.Add(item.Source))
                        yield return item.Source;
        }
    }
}
