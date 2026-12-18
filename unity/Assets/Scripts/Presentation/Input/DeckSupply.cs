using System;
using System.Collections.Generic;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private int _supplySlot = -1;
        private long _supplyTick = -1;
        private bool _supplyFill;
        private List<ReinforcementBalance> _supplyRows;
        private SimCommand _supplyOffer;

        private void ResetSupply()
        {
            _supplySlot = -1;
            _supplyTick = -1;
            _supplyRows = null;
            _supplyOffer = null;
            _supplyFill = false;
        }

        private void RefreshSupply()
        {
            if (_supplyRows != null && _supplyTick == State.Tick) return;
            _supplyRows = Host.PreviewReinforcements(PlayerSide, _supplySlot);
            _supplyTick = State.Tick;
        }

        private void OfferTransfer(int source)
        {
            _supplyOffer = Host.PreviewTransfer(PlayerSide, _supplySlot, source, _deckAway);
            if (_supplyOffer == null)
                Notice(source == -1 ? "暂无到营且可接应的新兵" : "暂无可到达缺口的同兵种空闲预备兵");
        }

        private void OfferTraining(string kind, int count)
        {
            string error = Host.PreviewReplenish(PlayerSide, _supplySlot, kind, count, out _supplyOffer);
            if (error != "") Notice(error);
        }

        private bool SupplyButton(string key)
        {
            if (!key.StartsWith("supply/", StringComparison.Ordinal)) return false;
            if (Bootstrap.IsSpectating) return true;
            string[] parts = key.Split('/');
            string action = parts[1];
            if (action == "train" || action == "fill" || action == "receive")
            {
                // A wiped group can still be restaffed from its numbered card.
                int slot = DeckSlot();
                if (parts.Length > 2 && !int.TryParse(parts[2], out slot)) slot = -1;
                if (slot < 0 || slot >= _groups.Length || !State.Groups.Exists(g =>
                    g.Side == PlayerSide && g.Slot == slot && g.Roster?.Count > 0))
                {
                    Notice("先选一支已保存的编队");
                    return true;
                }
                Open(Panel.Supply);
                ResetSupply();
                _supplySlot = slot;
                _supplyFill = action == "fill";
                if (action == "receive") OfferTransfer(-1);
                return true;
            }
            if (_panel != Panel.Supply || _supplySlot < 0) return true;
            RefreshSupply();
            _page = 0;
            switch (action)
            {
                case "source":
                    if (parts.Length > 2 && int.TryParse(parts[2], out int source) &&
                        source >= 0 && source < _groups.Length) OfferTransfer(source);
                    break;
                case "kind":
                    if (parts.Length > 2)
                    {
                        var row = _supplyRows.Find(r => r.Kind == parts[2]);
                        if (row == null || row.Needed == 0) { Notice("暂无缺额"); break; }
                        var card = GetCard(State, row.Kind);
                        if (card == null) break;
                        int limit = Math.Min(row.Needed, BatchSize);
                        if (card.FoodCost > 0) limit = (int)Math.Min(limit, Local.Food / card.FoodCost);
                        if (card.MetalCost > 0) limit = (int)Math.Min(limit, Local.Metal / card.MetalCost);
                        OfferTraining(row.Kind, Math.Max(1, limit));
                    }
                    break;
                case "single":
                    if (_supplyOffer?.Type == CommandType.Replenish) OfferTraining(_supplyOffer.Kind, 1);
                    break;
                case "back": _supplyOffer = null; break;
                case "confirm":
                    var offered = _supplyOffer;
                    if (offered == null) break;
                    _supplyOffer = null;
                    if (offered.UnitIds != null && Array.Exists(offered.UnitIds, _deckAway.Contains))
                    {
                        Notice("人员已外派，请重新选择");
                        break;
                    }
                    bool train = offered.Type == CommandType.Replenish;
                    if (Send(offered, train ? $"已申请补兵 {offered.Count} 人" :
                        $"已申请补位 {offered.UnitIds.Length} 人")) EndPlan();
                    break;
            }
            return true;
        }

        private string SupplyOptions()
        {
            RefreshSupply();
            string team = (_supplySlot + 1) + " 队";
            var offer = _supplyOffer;
            if (offer != null)
            {
                bool train = offer.Type == CommandType.Replenish;
                bool receive = offer.Type == CommandType.Receive;
                int n = train ? offer.Count : offer.UnitIds.Length;
                if (train)
                {
                    var card = GetCard(State, offer.Kind);
                    var row = _supplyRows.Find(r => r.Kind == offer.Kind);
                    Item("supply/confirm", $"确认训练 {n}", $"物{card.FoodCost * n} 金{card.MetalCost * n}", selected: true);
                    Item("supply/back", "重选兵种", "新兵出营后接应");
                    if (n > 1) Item("supply/single", "只练 1 人", "查看费用");
                    if (row != null)
                    {
                        Item("-", NameOf(row.Kind), $"在册{row.Active} / 编制{row.Establishment}");
                        Item("-", $"在训 {row.Training}", $"待接应 {row.Waiting}");
                    }
                    var counts = new Dictionary<string, int>();
                    foreach (string id in offer.SupplyBuildings)
                        counts[id] = counts.TryGetValue(id, out int old) ? old + 1 : 1;
                    foreach (var allocation in counts)
                    {
                        var b = State.Buildings.Find(site => site.Id == allocation.Key);
                        Item("-", (b == null ? "已失效" : SiteName(b.Kind)) + " +" + allocation.Value, allocation.Key);
                    }
                    return team + " · 补兵确认";
                }
                Item("supply/confirm", (receive ? "接应 " : "补上 ") + n + " 人",
                    receive ? "只调新兵" : "从 " + (offer.SourceGroup + 1) + " 队转入", selected: true);
                Item("supply/back", "返回", "原队伍不动");
                var kinds = new Dictionary<string, int>();
                foreach (int id in offer.UnitIds)
                {
                    var u = Find(id);
                    if (u != null) kinds[u.Kind] = kinds.TryGetValue(u.Kind, out int old) ? old + 1 : 1;
                }
                foreach (var entry in kinds) Item("-", NameOf(entry.Key), "调入 " + entry.Value + " 人");
                return team + " · " + (receive ? "接应新兵" : "确认转编");
            }
            int active = 0, cap = 0, waiting = 0, training = 0, needed = 0;
            foreach (var r in _supplyRows)
            {
                active += r.Active;
                cap += r.Establishment;
                waiting += r.Waiting;
                training += r.Training;
                needed += r.Needed;
            }
            string prefix = "supply/";
            if (waiting > 0) Item(prefix + "receive/" + _supplySlot, $"接应 {waiting}", "出营后待接应");
            if (_supplyFill)
            {
                for (int i = 0; i < _groups.Length; i++)
                    if (i != _supplySlot && _groups[i].Count > 0)
                        Item(prefix + "source/" + i, $"从 {i + 1} 队调", "仅空闲同兵种");
                if (!State.Config.Front) Item(prefix + "train/" + _supplySlot, "两营补兵", $"待补 {needed}");
            }
            else
            {
                if (!State.Config.Front)
                    foreach (var row in _supplyRows)
                        if (row.Needed > 0)
                            Item(prefix + "kind/" + row.Kind, NameOf(row.Kind), $"缺 {row.Needed} · 查费用");
                Item(prefix + "fill/" + _supplySlot, "预备队补位", "只调空闲人员");
            }
            Item("-", $"在册 {active}/{cap}", "含伤兵与外派");
            Item("-", $"在训 {training}", $"待补 {needed}");
            return team + " · " + (_supplyFill ? "选择预备队" : "补兵与接应");
        }
    }
}
