using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private readonly Dictionary<string, CityGrowthVisuals> _ruins = new Dictionary<string, CityGrowthVisuals>();
        private readonly HashSet<string> _visibleRuins = new HashSet<string>();

        private void SyncRuins(SimState state)
        {
            _visibleRuins.Clear();
            foreach (var ruin in state.Ruins)
            {
                if (!SpectatorOmniscient && (IsSpectating || ruin.Side != PlayerSide) &&
                    !Host.IsVisible(PlayerSide, ruin.Pos)) continue;
                _visibleRuins.Add(ruin.Id);
                long age = state.Tick - ruin.Tick;
                if (!_ruins.TryGetValue(ruin.Id, out var item))
                {
                    // Only show a fall for an actual kill witnessed by this viewer.
                    // Old rubble must be static on load and on re-entering vision.
                    bool witnessed = _visualTick >= 0 && ruin.Tick > _visualTick && age < 4;
                    if (_towns.TryGetValue(ruin.Id, out item))
                    {
                        _towns.Remove(ruin.Id);
                    }
                    else
                    {
                        witnessed = false;
                        var go = new GameObject("废墟_" + ruin.Id);
                        go.transform.SetParent(_scene.transform, false);
                        go.transform.position = TerrainMeshBuilder.SimToWorld(Host.Map, ruin.Pos, state.Tick);
                        item = go.AddComponent<CityGrowthVisuals>();
                        var site = new SimBuilding {
                            Id = ruin.Id, Kind = ruin.Kind, Level = ruin.Level, Ready = true, Side = ruin.Side,
                            Pos = ruin.Pos, QuarterTurns = ruin.QuarterTurns, Progress = 1
                        };
                        item.Initialize(site, state.Config.Era, Catalog, ruin.Level, state.Players[ruin.Side].Faction);
                    }
                    item.Collapse(!witnessed);
                    _ruins.Add(ruin.Id, item);
                }
                if (item.WitnessedFall && age < 30)
                {
                    float size = (float)FordEconomySim.BuildRadius(ruin.Kind) * TerrainMeshBuilder.CellScale;
                    _damageEffects?.ObserveImpact(item.transform.position, size, age * .1f - item.ImpactDelay);
                }
            }

            _removeTowns.Clear();
            foreach (var pair in _ruins)
                if (!_visibleRuins.Contains(pair.Key)) _removeTowns.Add(pair.Key);
            foreach (string id in _removeTowns)
            {
                var old = _ruins[id];
                _ruins.Remove(id);
                old.gameObject.SetActive(false);
                Destroy(old.gameObject);
            }
        }
    }
}
