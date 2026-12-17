using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zhulu.Presentation
{
    // Static imported meshes share one material. Wind runs in the vertex shader;
    // hundreds of decorative plants never allocate rigs or sample CPU animations.
    internal sealed class HanVegetation : MonoBehaviour
    {
        private sealed class Entry
        {
            internal HanModelAsset Asset;
            internal int Users;
        }
        private static readonly Dictionary<string,Entry> Meshes = new Dictionary<string,Entry>();
        private string _key, _species;
        private MeshFilter _filter;
        private int _lod = -1;
        private float _extent;
        private Vector3 _ground;
        internal int Lod => _lod;

        internal static GameObject Create(string species,int lod,Transform parent,Vector3 position,
            float yaw,float extent,Material material)
        {
            if (material==null) return null;
            var root=new GameObject(species);
            root.transform.SetParent(parent,false);
            root.transform.position=position;
            root.transform.localRotation=Quaternion.Euler(0,yaw,0);
            var plant=root.AddComponent<HanVegetation>();
            plant._species=species;
            plant._extent=extent;
            plant._ground=position;
            plant._filter=root.AddComponent<MeshFilter>();
            var renderer=root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=true;
            if (!plant.SetLod(lod)) { Destroy(root); return null; }
            return root;
        }

        internal bool SetLod(int lod)
        {
            if (_lod==lod) return true;
            string key=_species+"_L"+lod;
            if (!Meshes.TryGetValue(key,out var entry))
            {
                var asset=Resources.Load<HanModelAsset>("HanVegetation/"+key);
                if (asset==null || asset.Geometry==null) return false;
                entry=new Entry {Asset=asset};
                Meshes.Add(key,entry);
            }
            ++entry.Users;
            _filter.sharedMesh=entry.Asset.Geometry;
            Release();
            _key=key;
            _lod=lod;
            var bounds=entry.Asset.Geometry.bounds;
            transform.localScale=Vector3.one*(_extent/Mathf.Max(.001f,
                Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z))));
            transform.position=_ground-Vector3.up*(bounds.min.y*transform.localScale.y);
            return true;
        }

        private void Release()
        {
            if (_key==null) return;
            var entry=Meshes[_key];
            if (--entry.Users==0)
            {
                Meshes.Remove(_key);
                Resources.UnloadAsset(entry.Asset.Geometry);
                Resources.UnloadAsset(entry.Asset);
            }
            _key=null;
        }
        private void OnDestroy() => Release();

        internal static string Landmark(string model)
        {
            return model switch {
                "HanScenery/cartoon-pine-tree" or "HanScenery/low-poly-snowy-pine-tree" => "Pine",
                "HanScenery/cartoon-willow-tree" => "Willow",
                "HanScenery/bamboo-grove-cluster" => "Bamboo",
                "HanScenery/cartoon-autumn-tree" or "HanScenery/low-poly-maple-tree" => "Broadleaf_2",
                "HanScenery/cartoon-cherry-blossom-tree" => "Broadleaf_3",
                "HanScenery/cattail-reeds-clump" => "Reed",
                _ => null
            };
        }
    }
}
