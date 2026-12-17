using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private int _worldWorker = -1;
        private bool _worldPanelOpen = true;
        private Rect WorldPanel => new Rect(W - Mathf.Clamp(W * .31f, 320, 370) - 10, 61,
            Mathf.Clamp(W * .31f, 320, 370), H - 110);

        // Preserve user-authored names even when they contain an old faction alias.
        private string MenuText(string text)
        {
            string name = _realm?.Local.CustomName == true ? _realm.Local.Name : null;
            return string.IsNullOrEmpty(name) ? HanStyle.Text(text) :
                HanStyle.Text(text.Replace(name, "\ue000")).Replace("\ue000", name);
        }

        private bool AtlasAccepts(Rect viewport, Vector2 point)
        {
            if (!viewport.Contains(point)) return false;
            if (!_realm.Sandbox) return true;
            return point.x >= 0 && point.x <= W && point.y >= 61 && point.y < H - 84 &&
                (!_worldPanelOpen || !WorldPanel.Contains(point));
        }

        private void SelectWorldWorker(int worker)
        {
            if (worker < 0 || worker >= Math.Min(4, _realm.Local.Workers)) return;
            InspectLand(_realm.Local.Capital);
            _worldWorker = worker;
            _worldPanelOpen = true;
            _notice = $"已选中农民 {worker + 1} · 点资源持续采集，或选择建造主城";
            SelectCue();
        }

        private void DrawWorldWorker(float x, float y, float width)
        {
            Txt(x, y, width, 28, $"农民 {_worldWorker + 1} · 已选中", 18);
            float part = (width - 15) / 4;
            for (int i = 0; i < Math.Min(4, _realm.Local.Workers); i++)
                if (Btn(x + i * (part + 5), y + 34, part, 42, "农民 " + (i + 1), _worldWorker == i)) SelectWorldWorker(i);
            int resource = _realm.WorkerResource(_worldWorker);
            string status = resource < 0 ? "待命 · 请选择采集资源" : "持续" + RealmState.GatherText(resource) +
                " · " + Math.Max(0, _realm.Local.Gathering[_worldWorker].Due - _realm.Time) + "秒后入库";
            Txt(x, y + 81, width, 26, status, 14);
            GatherRow(x, y + 112, width);
            if (!_realm.Local.Founded)
            {
                Txt(x, y + 183, width, 26, _realm.FoundShortage(), 14);
                if (Btn(x, y + 215, width, 47, "建造主城 · 选择位置", true)) BeginSettlement();
            }
            else if (Btn(x, y + 210, width, 47, "管理主城 · 征募军队", true))
            { _worldWorker = -1; InspectLand(_realm.Local.Capital); }
            if (Btn(x, y + 270, width, 42, "停止当前农民采集"))
                Result(_realm.AssignWorker(_worldWorker, -1), "农民已停止采集");
        }

        private void DrawWorldHud()
        {
            var safe = ScreenLayout.Current;
            float scale = ScreenLayout.MenuScale(safe);
            var view = ScreenLayout.WorldViewport(safe, scale, Screen.width, Screen.height);
            ResizeAtlas(view);
            if (_viewingRealm != _realm)
            {
                ReleaseWorldView();
                _viewingRealm = _realm;
                _worldWorker = -1;
                _worldPanelOpen = true;
                _powerPage = _newsPage = _otherSide = 0;
                _confirmRetreat = _historyTab = _choosingTarget = _showGoals = false;
                _declareAgainst = -1;
                WorldHome();
            }
            if (_realm.Cells[_originLand].Owner != _realm.Player) _originLand = _realm.Local.Capital;
            if (!_realm.InBattle) _confirmRetreat = false;
            DrawAtlas(view);
            Box(0, 0, W, 59, new Color32(19, 34, 32, 225));
            if (Btn(9, 8, 69, 43, "菜单")) { ShowMenu(); return; }
            DrawWorldHeader(87, 7, W - 410);
            if (Btn(W - 318, 8, 108, 43, _worldPanelOpen ? "收起面板" : "打开面板"))
            { _worldPanelOpen = !_worldPanelOpen; CancelAtlasInput(); }
            if (_realm.InBattle)
            {
                if (Btn(W - 203, 8, 112, 43, "返回前线", true)) { ViewFront(); return; }
            }
            else if (Btn(W - 203, 8, 112, 43, $"速度 {TimeScale:0.#}×"))
                TimeScale = TimeScale < 2 ? 5 : TimeScale < 10 ? 30 : TimeScale < 60 ? 120 : 1;
            if (Btn(W - 84, 8, 75, 43, Paused ? "继续" : "暂停", Paused)) Paused = !Paused;

            float y = H - 82;
            if (Btn(10, y, 45, 42, "−")) ZoomAtlas(.8f, Vector2.zero);
            if (Btn(60, y, 45, 42, "＋")) ZoomAtlas(1.25f, Vector2.zero);
            if (Btn(110, y, 84, 42, _realm.Local.Founded ? "首府" : "出生地"))
            { _worldWorker = -1; WorldHome(); _worldPanelOpen = true; }
            if (Btn(199, y, 72, 42, _placingCapital ? "回中心" : "全图"))
            {
                if (_placingCapital) BeginSettlement();
                else { _atlasCenter = new Vector2(600, 400); _cellSize = WorldFit; _worldPanelOpen = false; }
            }
            if (Btn(276, y, 84, 42, "选择农民"))
            {
                WorldHome();
                SelectWorldWorker(0);
            }
            if (Btn(365, y, 72, 42, "近看"))
            {
                _atlasCenter = _placingCapital ? WorldAtlasView.Project(_candidate, _realm.Cells[_realm.Local.Capital].Elevation) : AtlasPos(_land);
                _cellSize = Mathf.Max(_cellSize, 105f / _realm.FoundRadius);
            }
            if (_realm.InBattle && Btn(444, y, 116, 42, _confirmRetreat ? "确认撤军" : "撤军"))
            {
                if (_confirmRetreat) { _confirmRetreat = false; WithdrawFront(); return; }
                _confirmRetreat = true;
            }
            else if (!_realm.InBattle && Btn(444, y, 104, 42, "自动分工")) AssignOpeningWorkers();
            if (Btn(565, y, 84, 42, "争夺地"))
            {
                _worldWorker = -1;
                _worldPanelOpen = true;
                _atlasCenter = AtlasPos(_realm.Topic);
                InspectLand(_realm.Topic);
            }
            if (Paused && _realm.Pending.Count > 0 && Btn(W - 230, y, 220, 42, "撤回末条 · " + _realm.Pending.Count))
            { _realm.Pending.RemoveAt(_realm.Pending.Count - 1); _notice = "已撤回"; }
            if (!_worldPanelOpen) return;
            var panel = WorldPanel;
            Plaque(panel, new Color32(28, 47, 42, 240), 10);
            float x = panel.x + 8, width = panel.width - 16;
            float step = (width + 4) / 4;
            for (int i = 0; i < 4; i++)
            {
                string title = i == 0 ? "地区" : i == 1 ? "外交" : i == 2 ? "会盟" : "战报";
                if (Btn(x + i * step, panel.y + 6, step - 4, 42, title, (int)_tab == i))
                {
                    _tab = (RealmTab)i;
                    _declareAgainst = -1;
                    _placingCapital = _pickPower = _choosingTarget = false;
                    _worldWorker = -1;
                }
            }
            float top = panel.y + 57;
            switch (_tab)
            {
                case RealmTab.Land:
                    if (_worldWorker >= 0 && !_placingCapital) DrawWorldWorker(x, top, width);
                    else DrawDistrict(x, top, width);
                    break;
                case RealmTab.Relations: DrawRelations(x, top, width); break;
                case RealmTab.Council: DrawCouncil(x, top, width); break;
                case RealmTab.News: DrawReports(x, top, width); break;
            }
        }
    }
}
