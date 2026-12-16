using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Renders realistic Eastern/Western/Industrial buildings with visible city growth
    /// (Level 1 -> 2 -> 3 decorative outskirts), construction progress rise, and damage smoke.
    /// </summary>
    public sealed class CityGrowthVisuals : MonoBehaviour
    {
        public string BuildingId;
        public int Side;
        public string Kind;

        private Transform _modelRoot;
        private GameObject _level2Decor;
        private GameObject _level3Decor;
        private ParticleSystem _damageSmoke;
        private int _appliedLevel = -1;

        public void Initialize(SimBuilding b, Era era, ArtCatalog catalog, int townLevel)
        {
            BuildingId = b.Id;
            Side = b.Side;
            Kind = b.Kind;

            GameObject prefab = catalog != null ? catalog.GetBuildingPrefab(era, b.Side, b.Kind) : null;
            float targetSize = b.Kind == "base" ? 10.5f : b.Kind == "workshop" ? 7.2f : 6.4f;

            if (prefab != null)
            {
                var inst = Instantiate(prefab, transform);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.Euler(0f, b.Side == 0 ? 90f : -90f, 0f);
                EnvironmentPropPlacer.NormalizeScale(inst, targetSize);
                _modelRoot = inst.transform;
            }
            else
            {
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fallback.transform.SetParent(transform, false);
                fallback.transform.localScale = new Vector3(targetSize * 0.55f, targetSize * 0.5f, targetSize * 0.55f);
                fallback.transform.localPosition = new Vector3(0f, targetSize * 0.25f, 0f);
                fallback.GetComponent<MeshRenderer>().material.color =
                    b.Side == 0 ? new Color(0.28f, 0.56f, 0.85f) : new Color(0.84f, 0.36f, 0.28f);
                _modelRoot = fallback.transform;
            }

            if (b.Kind == "base" && catalog != null)
            {
                GameObject housePrefab = b.Side == 1 ? catalog.EastDecorHouse : catalog.WestDecorHouse;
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

            _damageSmoke = CreateDamageSmoke();
            SyncState(b, townLevel);
        }

        public void SyncState(SimBuilding b, int townLevel)
        {
            if (_modelRoot != null && !b.Ready)
            {
                float p = Mathf.Clamp((float)b.Progress, 0.15f, 1f);
                Vector3 s = _modelRoot.localScale;
                _modelRoot.localScale = new Vector3(s.x, Mathf.Abs(s.x) * p, s.z);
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

        private ParticleSystem CreateDamageSmoke()
        {
            var go = new GameObject("DamageSmoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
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
