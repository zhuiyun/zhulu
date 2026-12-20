using System;
using System.Collections.Generic;
using UnityEngine;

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

        public Entry[] Common;
        public Entry Find(string kind)
        {
            if(Common!=null)
                foreach(var item in Common) if(item.Kind==kind) return item;
            return null;
        }

        public IEnumerable<GameObject> Animated()
        {
            var unique=new HashSet<GameObject>();
            foreach(var item in Common)
                if(item.Skeleton is Rig.Chibi or Rig.Horse or Rig.Lamellar or Rig.Soldier && unique.Add(item.Source))
                    yield return item.Source;
        }
    }
}
