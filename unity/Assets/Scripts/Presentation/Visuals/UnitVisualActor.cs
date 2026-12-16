using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Actor roots remain at simulation ground level. Models and their authored
    // animation tracks are children so the clips cannot overwrite path movement.
    public sealed class UnitVisualActor : MonoBehaviour
    {
        public int UnitId;
        public int Side;

        private GameObject _modelRoot;
        private LineRenderer _ring, _counter;
        private ParticleSystem _dust;
        private SoldierMotion _motion;
        private MountedRig _mount;
        private ArmTransfer _arms;
        private ArtCatalog _catalog;
        private bool _armoured, _strategic, _fighting;
        private float _distance, _elapsed, _swingTime;
        private long _lastAttack = -1;

        public void Initialize(SimUnit unit, Era era, ArtCatalog catalog, string faction = null)
        {
            UnitId = unit.Id;
            Side = unit.Side;
            _catalog = catalog;
            _elapsed = UnitId * 0.137f;
            GameObject prefab = catalog != null ? catalog.GetUnitPrefab(era, unit.Side, unit, faction) : null;
            if (prefab != null)
            {
                _modelRoot = Instantiate(prefab, transform, false);
                _modelRoot.name = "Model3D";
                _modelRoot.transform.localPosition = Vector3.zero;
                bool horse = prefab == catalog.Warhorse;
                bool siege = prefab == catalog.Trebuchet;
                if (prefab == catalog.Pikeman) _modelRoot.transform.localRotation = Quaternion.Euler(0,180,0);
                _motion = new SoldierMotion(_modelRoot, catalog.ClipsFor(prefab), horse, prefab == catalog.IndustrialSoldier);
                _motion.Sample(false, false, false, _elapsed, 0, 0);
                if (siege) EnvironmentPropPlacer.NormalizeScale(_modelRoot, 4.8f);
                else EnvironmentPropPlacer.NormalizeHeight(_modelRoot, horse ? 2.36f : 1.88f);
                _armoured = prefab == catalog.EastGuard || prefab == catalog.WestGuard;
                if (horse && unit.Role == UnitRole.Cavalry)
                {
                    GameObject soldier = ArtCatalog.IsEastern(unit.Side, faction) ? catalog.EastGuard : catalog.WestGuard;
                    if (soldier != null) _mount = new MountedRig(_modelRoot, soldier, catalog.ClipsFor(soldier));
                }
            }
            else Debug.LogWarning("[Zhulu] Missing unit art: " + unit.Kind);
            transform.rotation = Heading(unit.Facing);
            if (catalog == null) return;

            Color tint = SideColor(unit.Side);
            _ring = MakeOutline("Selection", tint, 0.08f, 28);
            float radius = unit.Role == UnitRole.Cavalry || unit.Role == UnitRole.Cart ? 1.28f : 0.86f;
            for (int i = 0; i < 28; i++)
            {
                float phase = i * (Mathf.PI * 2f / 28f);
                _ring.SetPosition(i, new Vector3(Mathf.Sin(phase) * radius, 0.11f, Mathf.Cos(phase) * radius));
            }
            _counter = MakeOutline("Direction", tint, 0.44f, 4);
            _counter.SetPositions(new[] {
                new Vector3(0,1.35f,1.6f), new Vector3(-1.25f,1.35f,-1),
                new Vector3(0,1.35f,-0.5f), new Vector3(1.25f,1.35f,-1)
            });
            _counter.enabled = _modelRoot == null;
            _ring.enabled = false;
        }

        public void UpdateVisual(Vector3 targetPos, bool moving, bool selected, bool strategicZoom, float lerpFactor, SimUnit state = null)
        {
            Vector3 delta = targetPos - transform.position;
            delta.y = 0;
            Quaternion heading = state != null ? Heading(state.Facing) :
                delta.sqrMagnitude > 0.0005f ? Quaternion.LookRotation(delta) : transform.rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, heading, lerpFactor);
            transform.position = Vector3.Lerp(transform.position, targetPos, lerpFactor);
            if (_ring != null) _ring.enabled = selected;
            if (_modelRoot == null) return;
            if (_strategic != strategicZoom)
            {
                _strategic = strategicZoom;
                _modelRoot.SetActive(!strategicZoom);
                _counter.enabled = strategicZoom;
                if (_mount != null) _mount.Rider.SetActive(!strategicZoom);
            }
            _fighting = state?.Engaged == true;
            bool walking = moving && !_fighting && !strategicZoom && delta.sqrMagnitude > 0.00001f;
            if (walking && _dust == null && _catalog.Dust != null) _dust = CreateMarchDust();
            if (_dust != null)
            {
                if (walking && !_dust.isPlaying) _dust.Play();
                else if (!walking && _dust.isPlaying) _dust.Stop();
            }
            if (strategicZoom) return;
            _elapsed += Time.deltaTime;
            if (walking) _distance += delta.magnitude * Mathf.Clamp01(lerpFactor);
            if (_fighting && _lastAttack != state.NextAttackTick)
            {
                _lastAttack = state.NextAttackTick;
                _swingTime = 0;
            }
            _swingTime += Time.deltaTime;
            _motion.Sample(walking, _fighting, !string.IsNullOrEmpty(state?.Work), _elapsed, _distance, _swingTime);
            _mount?.Sync();
            if (_fighting && (_armoured || _mount != null) && _catalog.MeleeReference != null)
            {
                if (_arms == null)
                    _arms = new ArmTransfer(_mount != null ? _mount.Rider : _modelRoot, _catalog.MeleeReference,
                        _catalog.ClipsFor(_catalog.MeleeReference));
                _arms.Sample(_swingTime);
            }
        }

        private static Quaternion Heading(double radians) =>
            Quaternion.Euler(0, 90f - (float)radians * Mathf.Rad2Deg, 0);

        private LineRenderer MakeOutline(string label, Color color, float width, int count)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _catalog.Markers;
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = count;
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            line.numCornerVertices = 2;
            return line;
        }

        private ParticleSystem CreateMarchDust()
        {
            var go = new GameObject("MarchDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.15f, -0.35f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _catalog.Dust;
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.75f;
            main.startSpeed = 0.5f;
            main.startSize = 0.7f;
            main.maxParticles = 8;
            main.startColor = new Color(0.76f, 0.70f, 0.56f, 0.36f);
            var emission = ps.emission;
            emission.rateOverTime = 7f;
            return ps;
        }

        private static Color SideColor(int side) => side == 0 ? new Color(0.24f, 0.76f, 1f)
            : side == 1 ? new Color(1f, 0.35f, 0.25f) : new Color(0.95f, 0.76f, 0.35f);
    }
}
