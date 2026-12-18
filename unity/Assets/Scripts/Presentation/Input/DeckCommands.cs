using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // The roster lives on the host. A temporary selection never changes membership.
        private enum DeckPage { Main, Teams, Save, Vacant, Auto, Rejoin, Candidates, Volley }
        private DeckPage _deckPage;
        private readonly HashSet<int> _deckAway = new HashSet<int>();
        private readonly Dictionary<int,int> _teamById = new Dictionary<int,int>();
        private readonly List<int> _dragMembers = new List<int>();
        private readonly List<int> _deckIds = new List<int>();
        private readonly List<int>[] _draftGroups = { new List<int>(), new List<int>(), new List<int>() };
        private readonly string[] _groupNames = { "1 队", "2 队", "3 队" };
        private int _saveSlot;
        private bool _deckMerge, _deckWheel, _deckExpanded;
        private long _deckTick, _volleyTick = -1;
        private int _volleyReady;
        private Vec2 _retreat;
        private SimCommand _pathTarget;

        private bool ShowDeck => _deckMerge || _deckExpanded || _teamById.Count != 0 ||
            HasRoster(0) || HasRoster(1) || HasRoster(2);
        private void ResetDeck()
        {
            _deckExpanded = _deckMerge = _deckWheel = false;
            _deckAway.Clear();
            _teamById.Clear();
            _deckIds.Clear();
            _deckTick = -1;
            _pathTarget = null;
            ResetDeckFronts();
            ResetTactics();
            ResetSupply();
        }

        private void RefreshDetachments()
        {
            if (Bootstrap.IsNetworked && _deckTick == State.Tick) return;
            _deckTick = State.Tick;
            _teamById.Clear();
            for (int i = 0; i < _groups.Length; i++)
                foreach (int id in _groups[i]) _teamById[id] = i;
            _deckAway.Clear();
            foreach (int id in _teamById.Keys) if (Find(id)?.Detached == true) _deckAway.Add(id);
            foreach (var order in State.PendingOrders)
            {
                var cmd = order.Command;
                if (order.Side != PlayerSide || cmd.UnitIds == null || (!cmd.Detach && !cmd.Rejoin)) continue;
                foreach (int id in cmd.UnitIds)
                    if (cmd.Rejoin) _deckAway.Remove(id);
                    else if (_teamById.ContainsKey(id)) _deckAway.Add(id);
            }
        }

        private int DeckSlot()
        {
            if (_selected.Count == 0 || !_teamById.TryGetValue(_selected[0],out var slot)) return -1;
            foreach (int id in _selected)
                if (!_teamById.TryGetValue(id,out var owner) || owner != slot) return -1;
            return slot;
        }

        private bool HasRoster(int slot)
        {
            if (_groups[slot].Count != 0) return true;
            foreach (var g in State.Groups)
                if (g.Slot == slot && g.Side == PlayerSide && g.Roster?.Count > 0) return true;
            return false;
        }

        private void DeckOpen(DeckPage page) { Open(Panel.Deck); _deckPage = page; }

        private void SaveTeam(int slot, List<int> members, bool append = false)
        {
            if (members.Count == 0 || members.Exists(id => Find(id) == null))
            { Notice("成员已变化，重新选队"); return; }
            if (!Send(new SimCommand { Type = CommandType.Group, Slot = slot, UnitIds = members.ToArray(), Append = append },
                $"已保存 {slot+1} 队 · {members.Count} 人")) return;
            var incoming = new HashSet<int>(members);
            foreach (var team in _groups) team.RemoveAll(incoming.Contains);
            foreach (int id in _groups[slot]) _teamById.Remove(id);
            foreach (int id in members) _teamById[id] = slot;
            _groups[slot].Clear();
            _groups[slot].AddRange(members);
            EndPlan();
        }

        private void RequestGroup(int slot)
        {
            if (_selected.Count == 0) { Notice("先选择要编入的部队"); return; }
            if (!HasRoster(slot) && !_selected.Exists(_teamById.ContainsKey))
            { SaveTeam(slot, _selected); return; }
            _saveSlot = slot;
            _deckIds.Clear();
            _deckIds.AddRange(_selected);
            DeckOpen(DeckPage.Save);
        }

        private void RecallGroup(int slot)
        {
            var team = _groups[slot];
            if (team.Count == 0)
            {
                if (HasRoster(slot)) { _saveSlot = slot; DeckOpen(DeckPage.Vacant); }
                else Notice("先选兵，长按空队卡保存");
                return;
            }
            int first = -1;
            bool included = true;
            foreach (int id in team)
            {
                if (_deckAway.Contains(id) || Find(id) == null) continue;
                if (first < 0) first = id;
                if (!_selected.Contains(id)) included = false;
            }
            if (first < 0) { _saveSlot = slot; DeckOpen(DeckPage.Rejoin); return; }
            bool merge = _deckMerge;
            EndPlan();
            _deckMerge = merge;
            if (!merge) _selected.Clear();
            foreach (int id in team)
            {
                if (_deckAway.Contains(id) || Find(id) == null) continue;
                if (merge && included) _selected.Remove(id);
                else if (!_selected.Contains(id)) _selected.Add(id);
            }
            if (_selected.Count > 0) SelectedCue();
            if (!merge && _lastGroup == slot && Time.unscaledTime - _recallTime < .35f)
                Rig.Focus(World(Find(first).Pos));
            _lastGroup = merge ? -1 : slot;
            _recallTime = Time.unscaledTime;
            _noticeUntil = 0;
        }

        private void DraftTeams()
        {
            // Role order is independent of occupied slots. Never reuse a slot with vacancies.
            var buckets = new[] { new List<int>(), new List<int>(), new List<int>() };
            foreach (var team in _draftGroups) team.Clear();
            foreach (var u in State.Units)
            {
                if (!Friendly(u) || Worker(u) || _teamById.ContainsKey(u.Id) || u.Detached || u.ReliefGroup != 0 ||
                    u.Order != CommandType.Stop || !string.IsNullOrEmpty(u.Work) || u.EnemyId >= 0) continue;
                int bucket = u.Role == UnitRole.Guard ? 0 : u.Role == UnitRole.Bow ? 1 : 2;
                buckets[bucket].Add(u.Id);
            }
            int role = 0;
            for (int slot = 0; slot < _draftGroups.Length; slot++)
            {
                if (HasRoster(slot)) continue;
                while (role < buckets.Length && buckets[role].Count == 0) role++;
                if (role == buckets.Length) break;
                _draftGroups[slot].AddRange(buckets[role++]);
            }
            DeckOpen(DeckPage.Auto);
        }

        private void ApplyDraft()
        {
            int teams = 0;
            for (int i=0; i<3; i++)
            {
                var ids = _draftGroups[i];
                if (ids.Count == 0) continue;
                if (HasRoster(i)) { Notice("队伍已变化，请重新预览"); return; }
                if (ids.Exists(id => _teamById.ContainsKey(id) || !(Find(id) is SimUnit u) ||
                    u.Detached || u.Order != CommandType.Stop || !string.IsNullOrEmpty(u.Work) || u.EnemyId >= 0 || u.ReliefGroup != 0))
                { Notice("部队状态已变，请重新预览"); return; }
                teams++;
            }
            if (teams == 0 || State.PendingOrders.Count + teams > 40) { Notice("空槽或待命兵力不足"); return; }
            for (int i=0; i<3; i++) if (_draftGroups[i].Count > 0 && !HasRoster(i)) SaveTeam(i,_draftGroups[i]);
            Notice("已申请编入 " + teams + " 队 · 原令保留");
        }

        private void Rejoin(int slot)
        {
            var ids = _groups[slot].FindAll(_deckAway.Contains);
            if (ids.Count == 0) { Notice("没有暂离成员"); return; }
            int leader = _groups[slot].Find(id => !_deckAway.Contains(id) && Find(id) != null);
            var target = Find(leader);
            var cmd = new SimCommand { UnitIds = ids.ToArray(), Rejoin = true, Type = CommandType.Guard };
            if (target != null && !_deckAway.Contains(target.Id))
            {
                cmd.Type = CommandType.Move;
                cmd.Points = new[] { target.Pos };
            }
            if (!Send(cmd, $"已召回 {ids.Count} 人")) return;
            foreach (int id in ids) _deckAway.Remove(id);
            EndPlan();
            RecallGroup(slot);
        }

        private string DeckOptions()
        {
            switch (_deckPage)
            {
                case DeckPage.Teams:
                    Item("deck/auto", "按兵种分队", "只用空槽");
                    for (int k=0;k<3;k++)
                    {
                        Item("deck/set/"+k,"存到 "+_groupNames[k],HasRoster(k)?"追加或替换":"空队");
                        if (_groups[k].Exists(_deckAway.Contains))
                            Item("deck/recall/"+k,_groupNames[k]+" 归队","核对暂离人数");
                    }
                    Item("deck/pick", "混战挑人");
                    return "编队 · 保存前不调兵";
                case DeckPage.Auto:
                    int count=0;
                    for (int k=0;k<3;k++)
                    {
                        var m=_draftGroups[k];
                        if (m.Count==0) continue;
                        Item("-",_groupNames[k]+" · "+m.Count+" 人",Find(m[0])?.Name+"等",true);
                        count+=m.Count;
                    }
                    if (count!=0) Item("deck/saveauto","保存分队",count+" 人");
                    else Item("deck/teams","管理编队","无空槽或闲兵");
                    return "自动分队 · 只编待命军队";
                case DeckPage.Save:
                    Item("deck/append","追加到本队","跨队成员转入");
                    Item("deck/replace","替换本队","重设编制");
                    Item("deck/teams","返回");
                    return _groupNames[_saveSlot]+" · 本次编入 "+_deckIds.Count+" 人";
                case DeckPage.Vacant:
                    Item("supply/fill/"+_saveSlot,"预备队补位");
                    if (!State.Config.Front) { Item("supply/train/"+_saveSlot,"补兵"); Item("supply/receive/"+_saveSlot,"接应"); }
                    Item("deck/teams","管理编队");
                    return _groupNames[_saveSlot]+" · 原编制保留";
                case DeckPage.Rejoin:
                    int away=0;
                    foreach (int id in _groups[_saveSlot]) if (_deckAway.Contains(id)) away++;
                    Item("deck/join","确认召回",away+" 人结束外派");
                    return _groupNames[_saveSlot]+" · 无留守时原地待命";
                case DeckPage.Candidates:
                    for(int i=0;i<_deckIds.Count;i++) {
                        int id=_deckIds[i];
                        var u=Find(id);
                        Item("deck/id/"+id, (i+1)+" "+(u?.Name??"已阵亡"),u==null?"原位置保留":Health(u)+"% 血量",u==null);
                    }
                    return "挑人 · 选头像后再下令";
                case DeckPage.Volley:
                    int live=0;
                    foreach(int id in _deckIds) if (Find(id)!=null) live++;
                    if (_volleyTick!=State.Tick)
                    {
                        _volleyReady=Host.PreviewVolley(PlayerSide,_deckIds);
                        _volleyTick=State.Tick;
                    }
                    int ready=_volleyReady;
                    Item("deck/shoot","射一轮再撤",ready+" 人可出手");
                    Item("deck/leave","直接后撤",live+" 人");
                    return $"弓手 {live} · {live-ready} 人直接撤";
                default:
                    Item("deck/teams","管理编队","保存 · 分队");
                    Item("deck/pick","挑人","从人堆选一人");
                    Item("front/split","分兵","半队或全队");
                    Item("front/aid","增援警报");
                    Item("front/save","收藏视角");
                    if (_deckAway.Count != 0) Item("deck/teams","召回暂离","选择编队");
                    if (_selected.Count==0) { Item("troops","全选部队"); return "指挥 · 先选编队"; }
                    Item("supply/fill","局部补位");
                    if (!State.Config.Front) {Item("supply/train","两营补兵"); Item("supply/receive","接应新兵");}
                    Item("deck/wound","撤伤兵","生命低于35%");
                    Item("tactics/shift","横移阵型");
                    Item("tactics/sync","协同进攻");
                    Item("line","过桥列阵");
                    if (_deckBows>0) {Item("deck/pin","定点射击");Item("deck/volley","射后退");}
                    if (_deckRam) Item("tactics/clear","冲车开道");
                    if (SelectedBoats()>0) Item("tactics/water","水陆分令");
                    Item("orders","常规军令");
                    return "指挥 · 当前选中 "+_selected.Count;
            }
        }

        private bool DeckButton(string key, bool held)
        {
            if (FrontButton(key,held)) return true;
            if (key.StartsWith("supply/",StringComparison.Ordinal)) return SupplyButton(key);
            if (key.StartsWith("tactics/",StringComparison.Ordinal)) return TacticsButton(key);
            if (key.Length==2 && key[0]=='g' && key[1]>='1' && key[1]<='3')
            {
                int slot=key[1]-'1';
                if (held && HasRoster(slot)) { DeckOpen(DeckPage.Teams); return true; }
                UseGroup(slot,held);
                return true;
            }
            if (!key.StartsWith("deck/",StringComparison.Ordinal)) return false;
            switch (key)
            {
                case "deck/expand": _deckExpanded=!_deckExpanded; return true;
                case "deck/merge":
                    bool was=_deckMerge; EndPlan();_deckMerge=!was;
                    Notice(was?"合选完成":"依次点队卡增减 · 再点完成");
                    return true;
                case "deck/menu": DeckOpen(DeckPage.Main); return true;
                case "deck/teams": DeckOpen(DeckPage.Teams); return true;
                case "deck/auto": DraftTeams(); return true;
                case "deck/saveauto": ApplyDraft(); return true;
                case "deck/replace": SaveTeam(_saveSlot,_deckIds); return true;
                case "deck/append":
                    var append=new List<int>(_groups[_saveSlot]);
                    foreach(int id in _deckIds) if(!append.Contains(id)) append.Add(id);
                    SaveTeam(_saveSlot,append,true);return true;
                case "deck/join": Rejoin(_saveSlot);return true;
                case "deck/pick": SetPlan(Plan.PickOne);return true;
                case "deck/pin": BeginSubset(Plan.PinFire);return true;
                case "deck/wound": BeginSubset(Plan.Wounded);return true;
                case "deck/volley": BeginSubset(Plan.Volley);return true;
                case "deck/leave": case "deck/shoot":
                    _deckIds.RemoveAll(id => Find(id)?.Role != UnitRole.Bow || _deckAway.Contains(id));
                    if (_deckIds.Count==0) { EndPlan(); Notice("弓手已离场"); return true; }
                    var cmd = new SimCommand { Type = key=="deck/leave"?CommandType.Move:CommandType.VolleyRetreat,
                        Points = new[]{_retreat},UnitIds=_deckIds.ToArray(),Formation=_formation };
                    if (Send(cmd,"弓手开始撤退")) EndPlan();
                    return true;
            }
            string[] token=key.Split('/');
            if (token.Length!=3 || !int.TryParse(token[2],out var n)) return true;
            if (token[1]=="id" && _deckIds.Contains(n) && Find(n) is SimUnit u) Choose(u,false,false);
            else if (token[1]=="set" && n>=0 && n<3) RequestGroup(n);
            else if (token[1]=="recall" && n>=0 && n<3) { _saveSlot=n; DeckOpen(DeckPage.Rejoin); }
            return true;
        }
    }
}
