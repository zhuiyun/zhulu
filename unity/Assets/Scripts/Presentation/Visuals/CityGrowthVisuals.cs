using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Three Kingdoms settlements with visible city growth
    /// (Level 1 -> 2 -> 3 decorative outskirts), construction progress rise, and damage smoke.
    /// </summary>
    public sealed class CityGrowthVisuals : MonoBehaviour
    {
        public string BuildingId;
        public int Side;
        public string Kind;

        private Transform _modelRoot;
        private Vector3 _finishedScale, _finishedOffset;
        private GameObject _scaffold;
        private GameObject _ornament;
        private GameObject _level2Decor;
        private GameObject _level3Decor;
        private ParticleSystem _damageSmoke;
        private int _appliedLevel = -1;

        public static void PlaceModel(GameObject inst,string kind,int side)
        {
            inst.transform.localPosition=Vector3.zero;
            inst.transform.localRotation=Quaternion.Euler(0f,side==0 ? 90f : -90f,0f);
            float size=(float)FordEconomySim.BuildRadius(kind)*TerrainMeshBuilder.CellScale*1.93f;
            inst.transform.localScale=Vector3.Scale(inst.transform.localScale,new Vector3(1.09f,kind=="tower" ? .94f : .84f,1.09f));
            EnvironmentPropPlacer.NormalizeScale(inst,size);
        }

        public void Initialize(SimBuilding b, Era era, ArtCatalog catalog, int townLevel, string faction = null)
        {
            BuildingId = b.Id;
            Side = b.Side;
            Kind = b.Kind;

            GameObject prefab = catalog != null ? catalog.GetBuildingPrefab(era, b.Side, b.Kind, faction) : null;

            if (prefab != null)
            {
                var inst = Instantiate(prefab, transform);
                PlaceModel(inst,b.Kind,b.Side);
                _modelRoot = inst.transform;
                _finishedScale = _modelRoot.localScale;
                _finishedOffset = _modelRoot.localPosition;
            }
            else
            {
                Debug.LogWarning("[Zhulu] Missing building art: " + b.Kind);
            }

            // All meshes come from imported assets. Props identify workshops sharing the same Han roof.
            if (catalog != null)
            {
                GameObject prop=catalog.Buildings==null ? catalog.SiteProp(b.Kind) : null;
                if (prop!=null)
                {
                    _ornament=Instantiate(prop,transform,false);
                    _ornament.transform.localPosition=new Vector3((b.Side==0 ? 1 : -1)*
                        (float)FordEconomySim.BuildRadius(b.Kind)*1.52f,0,-.72f);
                    EnvironmentPropPlacer.NormalizeScale(_ornament,b.Kind=="stable" ? 2.4f : 1.62f);
                }
                if (!b.Ready && catalog.Scaffold!=null)
                {
                    _scaffold=Instantiate(catalog.Scaffold,transform,false);
                    EnvironmentPropPlacer.NormalizeScale(_scaffold,(float)FordEconomySim.BuildRadius(b.Kind)*3.6f);
                }
            }

            if (b.Kind == "base" && catalog != null)
            {
                GameObject housePrefab = catalog.EastDecorHouse;
                if (housePrefab != null)
                {
                    _level2Decor = BuildOutskirtRing("TownOutskirts_Lv2", housePrefab, new[]
                    {
                        new Vector3(-5.8f, 0f, -4.6f), new Vector3(5.6f, 0f, 4.8f)
                    }, 4.0f);
                    _level3Decor = BuildOutskirtRing("TownOutskirts_Lv3", housePrefab, new[]
                    {
                        new Vector3(-6.2f, 0f, 4.9f), new Vector3(6.0f, 0f, -4.7f), new Vector3(0f, 0f, 6.8f)
                    }, 4.4f);
                }
            }

            if (catalog != null && catalog.Dust != null) _damageSmoke = CreateDamageSmoke(catalog.Dust);
            SyncState(b, townLevel);
        }

        public void SyncState(SimBuilding b, int townLevel)
        {
            if(_scaffold!=null && b.Ready) { Destroy(_scaffold); _scaffold=null; }
            if(_ornament!=null && _ornament.activeSelf!=b.Ready) _ornament.SetActive(b.Ready);
            if (_modelRoot != null)
            {
                float p = b.Ready ? 1+.10f*Mathf.Clamp(b.Level-1,0,2) : Mathf.Clamp((float)b.Progress, 0.15f, 1f);
                _modelRoot.localScale = new Vector3(_finishedScale.x, _finishedScale.y * p, _finishedScale.z);
                _modelRoot.localPosition = new Vector3(_finishedOffset.x, _finishedOffset.y * p, _finishedOffset.z);
            }

            if (townLevel != _appliedLevel)
            {
                _appliedLevel = townLevel;
                if (_level2Decor != null) _level2Decor.SetActive(townLevel >= 2);
                if (_level3Decor != null) _level3Decor.SetActive(townLevel >= 3);
            }

            if (_damageSmoke != null)
            {
                bool damaged = b.Ready && b.Hp < b.MaxHp * 0.65;
                if (damaged && !_damageSmoke.isPlaying) _damageSmoke.Play();
                else if (!damaged && _damageSmoke.isPlaying) _damageSmoke.Stop();
            }
        }

        private GameObject BuildOutskirtRing(string groupName, GameObject prefab, Vector3[] offsets, float size)
        {
            var group = new GameObject(groupName);
            group.transform.SetParent(transform, false);
            for (int i = 0; i < offsets.Length; i++)
            {
                var h = Instantiate(prefab, group.transform);
                h.transform.localPosition = offsets[i];
                h.transform.localRotation = Quaternion.Euler(0f, i * 95f + 25f, 0f);
                EnvironmentPropPlacer.NormalizeScale(h, size);
            }
            return group;
        }

        private ParticleSystem CreateDamageSmoke(Material dust)
        {
            var go = new GameObject("DamageSmoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = dust;
            var main = ps.main;
            main.playOnAwake = false;
            main.startLifetime = 2.4f;
            main.startSpeed = 1.2f;
            main.startSize = 1.6f;
            main.startColor = new Color(0.18f, 0.17f, 0.16f, 0.55f);
            var emission = ps.emission;
            emission.rateOverTime = 8f;
            ps.Stop();
            return ps;
        }
    }
}
