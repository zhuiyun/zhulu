using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private bool RequiresMine => !Lords && _blueprint == "mine";

        // Freeze the chosen worker IDs for the entire placement. A lost worker
        // must not silently turn an explicit order into automatic assignment.
        private void OpenSites(Vec2? hint = null)
        {
            var assigned = _builders;
            Open(Panel.Site);
            _siteHint = hint;
            if (assigned != null) { _builders = assigned; return; }
            var workers = new List<int>();
            foreach (var u in State.Units)
                if (Friendly(u) && Worker(u) && _selected.Contains(u.Id)) workers.Add(u.Id);
            _builders = workers.ToArray();
        }

        private void StartSite(string kind)
        {
            if (_panel != Panel.Site || State.Config.Front || !Cost.ContainsKey(kind)) return;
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
            if (_hasPlot && pos.Equals(_plot)) return;
            _plot = pos;
            _hasPlot = true;
            _noticeUntil = 0;
            ValidateSite();
        }

        private void ValidateSite()
        {
            _siteError = Host.PreviewBuild(PlayerSide, _blueprint, _plot, _builders);
            _validatedTick = State.Tick;
        }

        private void ConfirmBuild()
        {
            if (_plan != Plan.Build || !_hasPlot) { Notice("请先选址"); return; }
            ValidateSite();
            if (!PreviewValid) { Notice(_siteError); return; }
            var command = new SimCommand {
                Type = CommandType.Build, Kind = _blueprint,
                Points = new[] { _plot }, UnitIds = _builders
            };
            if (Send(command, "已下令建造" + SiteName(_blueprint))) EndPlan();
        }

        private int MetalFor(string kind)
        {
            int credit = Local.CreditKind == kind && State.Tick < Local.CreditUntil ? Local.CreditMetal : 0;
            return Math.Max(0, Cost[kind].MetalCost - credit);
        }

        private string SiteRequirement(UnitCard site)
        {
            if (Local.Level < site.RequiredLevel) return $"主城 {site.RequiredLevel} 级解锁";
            if (Local.Food < site.FoodCost) return $"缺 {Math.Ceiling(site.FoodCost - Local.Food)} 物资";
            if (Local.Metal < MetalFor(site.Kind)) return $"缺 {Math.Ceiling(MetalFor(site.Kind) - Local.Metal)} 金属";
            return "";
        }

        private void InspectBuilding(SimBuilding b)
        {
            _building = b;
            _batch = 1;
            Open(Panel.Facility);
        }

        private bool Production(SimBuilding b) => b != null && b.Ready &&
            (b.Kind == "camp" || b.Kind == "workshop" || (b.Kind == "base" && GetCard(State, "builder").Building == "base"));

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
