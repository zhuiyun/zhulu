using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private readonly HashSet<string> _selectedFacilities=new HashSet<string>();
        private string _lastFacility;
        private float _facilityTapTime=-100;
        private bool RequiresMine => !Lords && _blueprint == "mine";
        private bool DryMap(string kind) => (kind == "shipyard" || kind == "dock") && !Host.Map.HasWater;
        private bool LinearSite => _blueprint is "wall" or "palisade";
        private int _quarterTurns;
        private Vec2? _lineStart;
        private Vec2[] _previewSites;
        private int[] _previewTurns;
        private bool _enclosesFort;
        private long _enclosureTick = -1;

        public int PreviewCount => HasBuildPreview ? _previewSites?.Length ?? 0 : 0;
        public Vec2 PreviewPoint(int i) => _previewSites[i];
        public int PreviewTurns(int i) => _previewTurns[i];

        // Freeze the chosen worker IDs for the entire placement. A lost worker
        // must not silently turn an explicit order into automatic assignment.
        private void OpenSites(Vec2? hint = null)
        {
            var assigned = _builders;
            Open(Panel.Site);
            _siteHint = hint;
            if (assigned != null) { _builders = assigned; return; }
            var workers = new List<int>();
            foreach (int id in _selected)
                if (Find(id) is SimUnit u && Worker(u)) workers.Add(id);
            _builders = workers.ToArray();
        }

        private void StartSite(string kind)
        {
            if (_panel != Panel.Site || State.Config.Front || !Cost.ContainsKey(kind)) return;
            if (DryMap(kind)) { Notice("本图没有通航水域"); return; }
            Vec2? hint = _siteHint;
            var assigned = _builders;
            SetPlan(Plan.Build);
            _blueprint = kind;
            _builders = assigned;
            if (hint.HasValue) PositionSite(hint.Value);
            else if (RequiresMine)
            {
                foreach (var deposit in Host.Plots(PlayerSide, true))
                {
                    if (!Visible(deposit)) continue;
                    PositionSite(deposit);
                    if (PreviewValid) break;
                }
                if (_hasPlot) Rig.Focus(World(_plot));
            }
            else if (Ground(new Vector2(_width / 2, _height / 2), out var focus))
                PositionSite(focus);
        }

        private void PositionSite(Vec2 at)
        {
            if (_plan != Plan.Build) return;
            Vec2 pos = SnapSite(at);
            if (RequiresMine)
            {
                foreach (var deposit in Host.Plots(PlayerSide, true))
                    if (Vec2.Distance(deposit, at) <= 2) { pos = deposit; break; }
            }
            SetPlot(pos, null);
        }

        private void PositionLine(Vec2 start, Vec2 end)
        {
            if (_plan != Plan.Build || !LinearSite) return;
            var a = SnapSite(start);
            var b = SnapSite(end);
            SetPlot(b, a.Equals(b) ? (Vec2?)null : a);
        }

        private void SetPlot(Vec2 pos, Vec2? start)
        {
            if (_hasPlot && pos.Equals(_plot) && Nullable.Equals(start, _lineStart)) return;
            _plot = pos;
            _lineStart = start;
            _hasPlot = true;
            _noticeUntil = 0;
            ValidateSite(true);
        }

        private void ClearPlot()
        {
            _hasPlot = false;
            _lineStart = null;
            _previewSites = null;
            _previewTurns = null;
            _enclosesFort = false;
            _siteError = null;
            _validatedTick = _enclosureTick = -1;
        }

        private void RotateSite()
        {
            if (_plan != Plan.Build) return;
            // Swapping the two legs twice must leave the original facing intact.
            _quarterTurns = _lineStart.HasValue ? _quarterTurns ^ 1 : (_quarterTurns + 1) % 4;
            if (_hasPlot) ValidateSite(true);
        }

        // Preserve the requested endpoints. Only the host expands these into
        // buildable segments, skipping existing joins for both preview and cost.
        private SimCommand BuildOrder() => new SimCommand {
            Type = CommandType.Build, Kind = _blueprint, QuarterTurns = _quarterTurns,
            Points = _lineStart.HasValue ? new[] { _lineStart.Value, _plot } : new[] { _plot },
            UnitIds = _builders, Append = _builders?.Length > 0
        };

        private void ValidateSite(bool moved = false)
        {
            _siteError = Host.PreviewConstruction(PlayerSide, BuildOrder(), out _previewSites, out _previewTurns);
            _validatedTick = State.Tick;
            // Recheck a stationary route occasionally in case another wall was finished.
            if (!LinearSite || !PreviewValid)
            {
                _enclosesFort = false;
                _enclosureTick = -1;
            }
            else if (moved || _enclosureTick < 0 || State.Tick - _enclosureTick >= 10)
            {
                _enclosesFort = Host.EnclosesFort(PlayerSide, _blueprint, _previewSites);
                _enclosureTick = State.Tick;
            }
        }

        private void ConfirmBuild(bool repeat)
        {
            if (_plan != Plan.Build || !_hasPlot) { Notice("请先选址"); return; }
            ValidateSite();
            if (!PreviewValid) { Notice(_siteError); return; }
            string label = "已下令建造" + SiteName(_blueprint) + (PreviewCount > 1 ? $" ×{PreviewCount}" : "");
            if (!Send(BuildOrder(), label)) return;
            if (!repeat) EndPlan();
            else
            {
                ClearPlot();
                Notice(LinearSite ? "已下令建造 · 拖动继续铺墙" : "已下令建造 · 点下一处地块继续");
            }
        }

        private int MetalFor(string kind)
        {
            int credit = Local.CreditKind == kind && State.Tick < Local.CreditUntil ? Local.CreditMetal : 0;
            return Math.Max(0, Cost[kind].MetalCost - credit);
        }

        private string SiteRequirement(UnitCard site)
        {
            if (DryMap(site.Kind)) return "本图没有通航水域";
            if (Local.Level < site.RequiredLevel) return $"主城 {site.RequiredLevel} 级解锁";
            if (Local.Food < site.FoodCost) return $"缺 {Math.Ceiling(site.FoodCost - Local.Food)} 物资";
            if (Local.Metal < MetalFor(site.Kind)) return $"缺 {Math.Ceiling(MetalFor(site.Kind) - Local.Metal)} 金属";
            return "";
        }

        private void InspectBuilding(SimBuilding b)
        {
            bool twice=_lastFacility==b.Id && Time.unscaledTime-_facilityTapTime<.32f;
            _facilityTapTime=Time.unscaledTime;
            _lastFacility=twice?null:b.Id;
            _building = b;
            _batch = 1;
            _selected.Clear();
            Open(Panel.Facility);
            _selectedFacilities.Add(b.Id);
            if (twice) foreach (var other in State.Buildings)
                if (other.Side==PlayerSide && other.Hp>0 && other.Kind==b.Kind && Vec2.Distance(other.Pos,b.Pos)<=18 &&
                    Project(other.Pos,out _)) _selectedFacilities.Add(other.Id);
        }

        private void SetGate(bool locked)
        {
            var b = _building;
            if (_panel != Panel.Facility || b == null || b.Kind != "gate" || !b.Ready ||
                b.Side != PlayerSide || b.GateLocked == locked) return;
            Send(new SimCommand { Type = CommandType.SetGate, BuildingId = b.Id, GateLocked = locked },
                locked ? "已下令锁闭城门" : "已下令允许己方通行");
        }

        private void Demolish(bool confirm)
        {
            var b = _building;
            if (_panel != (confirm ? Panel.Demolish : Panel.Facility) ||
                b == null || b.Side != PlayerSide || !b.Ready || b.Kind == "base") return;
            if (b.Queue.Count > 0) { Notice("请先清空生产队列"); return; }
            if (!confirm) { Open(Panel.Demolish); return; }
            if (Send(new SimCommand { Type = CommandType.Demolish, BuildingId = b.Id },
                "已下令拆除" + SiteName(b.Kind))) EndPlan();
        }

        private bool Production(SimBuilding b)
        {
            if (b == null || !b.Ready) return false;
            foreach (string kind in Catalog.Keys)
            {
                var card = GetCard(State, kind);
                if (Available(State, PlayerSide, card) && CanTrain(b.Kind, card)) return true;
            }
            return false;
        }

        private void ChangeBatch(int value)
        {
            _batch = Mathf.Clamp(value, 1, BatchSize);
            _noticeUntil = 0;
        }

        private void Recruit(string kind)
        {
            if (!Production(_building)) return;
            string error = Host.PreviewTrain(PlayerSide, _building.Id, kind, _batch);
            if (!string.IsNullOrEmpty(error)) { Notice(error); return; }
            Send(new SimCommand { Type = CommandType.Train, Kind = kind, BuildingId = _building.Id, Count = _batch },
                NameOf(kind) + " ×" + _batch + " 已加入队列");
        }
    }
}
