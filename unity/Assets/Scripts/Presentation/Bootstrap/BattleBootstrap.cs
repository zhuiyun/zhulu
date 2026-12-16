using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Entry point for the Unity URP 3D battlefield scene. Drives the 10 Hz deterministic
    /// FordGameHost, configures biome lighting/shaders, places realistic 3D props/cities,
    /// and updates UnitVisualActors with distance-based LOD and strategic zoom counters.
    /// </summary>
    public sealed class BattleBootstrap : MonoBehaviour
    {
        [Header("Match Setup")]
        public MapKind Map = MapKind.Valley;
        public Era Era = Era.Kingdom;
        public MatchMode Mode = MatchMode.Points;
        public uint Seed = 2718;
        public int InitialArmy = 12;
        public float TimeScale = 1f;
        public bool Paused;

        [Header("Art & Camera References")]
        public ArtCatalog Catalog;
        public RtsCameraController CameraController;
        public ZhuluAtmosphereRig AtmosphereRig;

        public FordGameHost Host { get; private set; }

        private readonly Dictionary<int, UnitVisualActor> _unitActors = new Dictionary<int, UnitVisualActor>();
        private readonly Dictionary<string, CityGrowthVisuals> _buildingVisuals = new Dictionary<string, CityGrowthVisuals>();
        private RtsInputController _input;
        private double _accumulator;

        private void Start()
        {
            if (CameraController == null) CameraController = FindFirstObjectByType<RtsCameraController>();
            if (AtmosphereRig == null) AtmosphereRig = GetComponent<ZhuluAtmosphereRig>() ?? gameObject.AddComponent<ZhuluAtmosphereRig>();

            Host = new FordGameHost();
            Host.CreateMatch(new MatchConfig
            {
                Map = Map,
                Era = Era,
                Mode = Mode,
                Seed = Seed,
                InitialArmy = InitialArmy
            });

            AtmosphereRig.ApplyBiome(Map, Era);

            Material terrainMat = Catalog != null ? Catalog.TerrainMaterial : null;
            Material waterMat = Catalog != null ? Catalog.WaterMaterial : null;
            TerrainMeshBuilder.CreateTerrainObject(Host.Map, Host.State.Tick, terrainMat, waterMat);
            EnvironmentPropPlacer.Populate(Host.Map, Catalog, Seed, Host.State.Tick);

            SpawnBuildings();
            SyncUnits(1f);

            _input = GetComponent<RtsInputController>() ?? gameObject.AddComponent<RtsInputController>();
            _input.Bootstrap = this;
            _input.SelectAllArmy();
        }

        private void Update()
        {
            if (Host == null || Paused) return;

            _accumulator += Time.deltaTime * TimeScale;
            while (_accumulator >= FordGameHost.StepSeconds)
            {
                Host.Step();
                _accumulator -= FordGameHost.StepSeconds;
            }

            SyncBuildings();
            SyncUnits(Mathf.Clamp01(Time.deltaTime * 12f));
        }

        private void SpawnBuildings()
        {
            var root = new GameObject("Buildings");
            foreach (SimBuilding b in Host.State.Buildings)
            {
                var go = new GameObject($"{b.Kind}_{b.Id}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = TerrainMeshBuilder.SimToWorld(Host.Map, b.Pos, Host.State.Tick);
                var visuals = go.AddComponent<CityGrowthVisuals>();
                visuals.Initialize(b, Era, Catalog, Host.State.Players[b.Side].Level);
                _buildingVisuals[b.Id] = visuals;
            }
        }

        private void SyncBuildings()
        {
            foreach (SimBuilding b in Host.State.Buildings)
            {
                if (_buildingVisuals.TryGetValue(b.Id, out CityGrowthVisuals visuals))
                {
                    visuals.SyncState(b, Host.State.Players[b.Side].Level);
                }
            }
        }

        private void SyncUnits(float lerpFactor)
        {
            bool strategic = CameraController != null && CameraController.IsStrategicZoom;
            var selected = _input != null ? _input.SelectedIds : null;

            foreach (SimUnit u in Host.State.Units)
            {
                if (!_unitActors.TryGetValue(u.Id, out UnitVisualActor actor))
                {
                    var go = new GameObject($"Unit_{u.Id}_{u.Kind}");
                    go.transform.position = TerrainMeshBuilder.SimToWorld(Host.Map, u.Pos, Host.State.Tick);
                    actor = go.AddComponent<UnitVisualActor>();
                    actor.Initialize(u, Era, Catalog);
                    _unitActors[u.Id] = actor;
                }

                bool isSelected = false;
                if (selected != null)
                {
                    for (int i = 0; i < selected.Count; i++)
                    {
                        if (selected[i] == u.Id) { isSelected = true; break; }
                    }
                }

                Vector3 targetPos = TerrainMeshBuilder.SimToWorld(Host.Map, u.Pos, Host.State.Tick);
                actor.UpdateVisual(targetPos, u.Route.Count > 0, isSelected, strategic, lerpFactor);
            }
        }
    }
}
