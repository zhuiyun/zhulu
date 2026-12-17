using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private bool _classicRealm, _placingCapital, _pickPower;
        private int _worldIndex = 2, _powerPage;
        private Vector2 _candidate;
        private WorldAtlasView _worldView;
        private Rect _worldViewport;
        private const float MaxWorldScale = 40f;
        private Texture2D[] _worldPreviews;
        private string _worldName;

        private static readonly string[] WorldBriefs =
        {
            "守剑门，绕阴平，穿行山谷争夺关隘。",
            "沿绿洲夺商埠，翻越祁连山直取马场。",
            "诸侯逐鹿中原，北争官渡，南下江夏。",
            "夺取湖心双岛，控制渡口，迂回南岸。",
            "草原、平原与江海相接，多线扩张守粮道。"
        };

        private void RerollWorld()
        {
            // A seed also determines the set of clearings. Ensure reroll changes the player's location.
            if (!uint.TryParse(_seedField, out uint previous)) previous = Seed;
            uint next = (uint)UnityEngine.Random.Range(1, int.MaxValue);
            if (next % 12 == previous % 12) next++;
            _seedField = next.ToString();
            _notice = "";
        }

        private int _loadedCards, _lastCardFrame = -1;

        partial void ClearWorldCards(bool force)
        {
            if (_worldPreviews == null || (!force && _page == Page.WorldSetup && !_classicRealm)) return;
            foreach (var image in _worldPreviews) if (image != null) Destroy(image);
            _worldPreviews = null;
            _loadedCards = 0;
        }

        private void LoadNextCard()
        {
            _worldPreviews ??= new Texture2D[RealmState.WorldNames.Length];
            if (Event.current.type != EventType.Repaint || _lastCardFrame == Time.frameCount ||
                _loadedCards >= _worldPreviews.Length) return;
            _lastCardFrame = Time.frameCount;
            int index = _loadedCards++;
            var source = Resources.Load<TextAsset>("ZhuluWorld/Card" + index);
            if (source == null) return;
            var image = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            try
            {
                if (ImageConversion.LoadImage(image, source.bytes, true)) _worldPreviews[index] = image;
            }
            finally
            {
                Resources.UnloadAsset(source);
                if (_worldPreviews[index] == null) Destroy(image);
            }
        }

        private void DrawWorldChoices(float x, float y)
        {
            LoadNextCard();
            for (int i = 0; i < _worldPreviews.Length; i++)
            {
                bool selected = _worldIndex == i;
                var card = new Rect(x + i * 168, y, 162, 133);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none))
                {
                    _worldIndex = i;
                    _notice = "";
                    SelectCue();
                }
                Plaque(card, selected ? Gold : new Color32(135, 119, 83, 255));
                Plaque(Inset(card, 2), selected ? Teal : PanelColor, 6);
                var image = new Rect(card.x + 4, y + 4, 154, 78);
                if (_worldPreviews[i] != null)
                    GUI.DrawTexture(image, _worldPreviews[i], ScaleMode.ScaleAndCrop);
                else Label(image, RealmState.WorldNames[i].Substring(0, 1), 36, Paper, TextAnchor.MiddleCenter);
                if (!selected) Box(image.x, image.y, image.width, image.height, new Color32(12, 26, 27, 50));
                Label(new Rect(card.x, y + 82, 162, 26), RealmState.WorldNames[i], 18,
                    selected ? Gold : Paper, TextAnchor.MiddleCenter);
                Label(new Rect(card.x, y + 106, 162, 23),
                    $"{RealmState.Starts[i]} 家开局  ·  上限 {RealmState.Limits[i]}", 13, Paper, TextAnchor.MiddleCenter);
            }
            for (int i = 0; i < 4; i++)
                if (Btn(x + 210 * i, y + 141, 204, 44, RealmState.Nations[i], _west == i))
                {
                    _west = i;
                    if (_west == _east) _east = (_west + 1) % 4;
                }

            int n = RealmState.Starts[_worldIndex];
            string layout = uint.TryParse(_seedField, out uint seed) ? $"开局 {seed % 12 + 1:00} / 12" : "种子待填写";
            Label(new Rect(x, y + 190, 835, 27),
                $"{layout}     中立据点 {6 * n}    土匪营 {n / 2}    山贼寨 {n / 2}      {WorldBriefs[_worldIndex]}",
                16, Gold, TextAnchor.MiddleLeft);
            _worldName ??= PlayerPrefs.GetString("zhulu.world.name", HanStyle.Text(RealmState.Nations[_west]));
            Txt(x, y + 222, 84, 40, "名称", 17);
            _worldName = Field(x + 69, y + 219, 220, _worldName, 16);
            Label(new Rect(x + 302, y + 219, 533, 23), "主城：" + RealmState.CapitalTitle(_worldName.Trim()) + "   旗号：" + _worldName.Trim(),
                15, Gold, TextAnchor.MiddleLeft, true);
            Txt(x + 302, y + 243, 533, 22, "1–8 字 · 出生地粮 2400 / 木 1800 / 铁 900", 13);
        }

        private bool StartWorld()
        {
            string nameError = RealmState.NameProblem(_worldName);
            if (nameError != "") { _notice = nameError; return false; }
            try
            {
                var bytes = Resources.Load<TextAsset>("ZhuluWorld/Map" + _worldIndex);
                if (bytes == null)
                {
                    _notice = "未找到这张地图的数据，请切换地图或使用经典分区";
                    return false;
                }
                RealmState world;
                try { world = RealmState.CreateWorld(Seed, _worldIndex, _west, Era, _difficulty, bytes.bytes); }
                finally { Resources.UnloadAsset(bytes); }
                if (world == null || !world.ValidWorld())
                {
                    _notice = "这张地图的数据不完整，请切换地图或使用经典分区";
                    return false;
                }
                nameError = world.SetOpeningName(_worldName);
                if (nameError != "") { _notice = nameError; return false; }
                PlayerPrefs.SetString("zhulu.world.name", world.Local.Name);
                _realm = world;
                _worldWorker = -1;
                _worldPanelOpen = true;
                Paused = false;
                TimeScale = 1;
                return true;
            }
            catch (Exception e)
            {
                _notice = "载入地图失败 · " + e.Message;
                return false;
            }
        }

        private void ReleaseWorldView()
        {
            _worldView?.Dispose();
            _worldView = null;
            CancelAtlasInput();
        }

        private void ResizeAtlas(Rect viewport)
        {
            if (_worldViewport == viewport) return;
            var previous = _worldViewport;
            bool sameWorld = _viewingRealm == _realm && _realm.Sandbox;
            bool overview = _cellSize <= WorldFit + .001f;
            _worldViewport = viewport;
            if (!sameWorld || previous.width <= 0 || previous.height <= 0) return;

            // Keep the zoom mode and unconfirmed location when folding the device
            // or opening a taskbar. Do not restart the map or reset the candidate.
            float ratio = Mathf.Min(viewport.width, viewport.height) / Mathf.Min(previous.width, previous.height);
            _cellSize = overview ? WorldFit : Mathf.Clamp(_cellSize * ratio, WorldFit, MaxWorldScale);
        }

        private float WorldFit => Mathf.Min(_worldViewport.width / 1200, _worldViewport.height / 800);

        private Vector2 WorldPoint(Province c)
        {
            if (_worldView != null) return _worldView.SitePoint(c);
            var point = new Vector2(c.X, c.Y);
            if (c.Visible && c.Capital && c.Owner >= 0)
            {
                var f = _realm.Powers[c.Owner];
                if (f.Founded && f.Capital == c.Id) point = new Vector2(f.HomeX, f.HomeY);
            }
            return WorldAtlasView.Project(point, c.Elevation);
        }

        private Vector2 GatherPoint(Province c, int index)
        {
            if (_worldView != null) return _worldView.ResourcePoint(c, index);
            return WorldAtlasView.Project(new Vector2(c.ResourceXY[index * 2], c.ResourceXY[index * 2 + 1]), c.Elevation);
        }

        private void WorldHome()
        {
            _placingCapital = _choosingTarget = false;
            int home = _realm.Local.Capital;
            InspectLand(home);
            _atlasCenter = AtlasPos(home);
            // In the opening, show all three resources and the workers at a tappable scale.
            if (!_realm.Local.Founded)
            {
                _cellSize = Mathf.Clamp(Mathf.Min(_worldViewport.width, _worldViewport.height) /
                    (5 * _realm.FoundRadius + 10), WorldFit, MaxWorldScale);
                return;
            }
            // Frame the actual first routes, including on denser maps and after loading a save.
            float dx = 1, dy = 1;
            foreach (int i in _realm.Neighbors(home))
            {
                Vector2 delta = AtlasPos(i) - _atlasCenter;
                dx = Mathf.Max(dx, Mathf.Abs(delta.x));
                dy = Mathf.Max(dy, Mathf.Abs(delta.y));
            }
            _cellSize = Mathf.Clamp(Mathf.Min((_worldViewport.width * .5f - 35) / dx,
                (_worldViewport.height * .5f - 35) / dy), WorldFit, MaxWorldScale);
        }

        private void BeginSettlement()
        {
            if (_realm.Local.Founded) { _notice = "首府已经建成"; return; }
            WorldHome();
            _worldPanelOpen = true;
            _placingCapital = true;
            var c = _realm.Cells[_land];
            _candidate = new Vector2(c.X, c.Y);
            _atlasCenter = WorldAtlasView.Project(_candidate, c.Elevation);
            float diameter = 2 * _realm.FoundRadius + 4;
            _cellSize = Mathf.Clamp(.9f * Mathf.Min(_worldViewport.width, _worldViewport.height) / diameter,
                WorldFit, MaxWorldScale);
            _notice = "点选绿色空地，确认后才扣物资 · " + _realm.FoundShortage();
        }

        private void SelectWorldPosition(Vector2 point)
        {
            var home = _realm.Cells[_realm.Local.Capital];
            if (_placingCapital)
            {
                var raw = point - WorldAtlasView.Project(Vector2.zero, home.Elevation);
                _candidate = new Vector2(Mathf.RoundToInt(raw.x), Mathf.RoundToInt(raw.y));
                _notice = "";
                return;
            }
            int worker = _choosingTarget ? -1 : _worldView?.PickWorker(point, _cellSize) ?? -1;
            if (worker >= 0)
            {
                SelectWorldWorker(worker);
                return;
            }
            // Match the visible pin and its slightly lower caption. An unseen point must
            // never intercept a tap on a visible neighbour when the map is zoomed out.
            float best = 24, fogDistance = 14;
            int selected = -1, harvest = -1, fog = -1;
            foreach (var c in _realm.Cells)
            {
                Vector2 delta = (point - WorldPoint(c)) * _cellSize;
                if (!c.Known && !c.Visible)
                {
                    if (delta.magnitude < fogDistance) { fogDistance = delta.magnitude; fog = c.Id; }
                    continue;
                }
                float distance = Mathf.Min(delta.magnitude, (delta - new Vector2(0, 14)).magnitude + 4);
                if (distance >= best) continue;
                best = distance;
                selected = c.Id;
            }
            if (!_choosingTarget && _cellSize > WorldFit * 1.5f && home.ResourceXY != null && home.ResourceXY.Length == 6)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (_realm.GatherLeft(i) <= 0) continue;
                    Vector2 delta = (point - GatherPoint(home, i)) * _cellSize;
                    if (delta.magnitude >= Mathf.Min(17, best)) continue;
                    best = delta.magnitude;
                    harvest = i;
                }
            }
            if (harvest >= 0)
            {
                InspectLand(home.Id);
                SelectCue();
                GatherResource(harvest);
            }
            else if (selected >= 0 || fog >= 0)
            {
                _worldWorker = -1;
                _worldPanelOpen = true;
                InspectLand(selected >= 0 ? selected : fog);
                _notice = "";
            }
        }

        private void GatherResource(int resource)
        {
            int worker = _worldWorker;
            if (worker < 0)
            {
                for (int i = 0; i < Math.Min(4, _realm.Local.Workers); i++)
                    if (_realm.WorkerResource(i) < 0) { worker = i; break; }
                if (worker < 0) worker = 0;
            }
            string error = _realm.AssignWorker(worker, resource);
            if (error != "") { _notice = error; return; }
            _worldWorker = worker;
            _worldPanelOpen = true;
            _notice = $"农民 {worker + 1} 持续{RealmState.GatherText(resource)} · 每 {RealmState.WorkerSeconds} 秒入库";
        }

        private void GatherRow(float x, float y, float width)
        {
            float part = (width - 10) / 3;
            for (int i = 0; i < 3; i++)
            {
                var f = _realm.Local;
                int left = _realm.GatherLeft(i);
                string title = RealmState.GatherText(i);
                if (left <= 0) title = title.Substring(0, 2) + " · 已采尽";
                bool needed = i == 0 ? f.Food < RealmState.FoundFood : i == 1 ? f.Wood < RealmState.FoundWood :
                    f.Metal < RealmState.FoundIron;
                if (Btn(x + (part + 5) * i, y, part, 42, title, !f.Founded && needed && left > 0))
                    GatherResource(i);
                Label(new Rect(x + (part + 5) * i, y + 42, part, 23),
                    "剩余 " + left * (i == 0 ? 40 : i == 1 ? 30 : 15), 13, Paper, TextAnchor.MiddleCenter);
            }
        }

        private void DrawWorldStart(float x, float y, float width)
        {
            var f = _realm.Local;
            if (_land != f.Capital && !_placingCapital)
            {
                var c = _realm.Cells[_land];
                Txt(x, y, width, 36, c.Known ? c.Name + " · " + (c.Visible && c.Capital ? "首府" : RealmState.SiteName(c.LastSite)) : "这片区域还未探索", 18);
                if (c.Known)
                {
                    Txt(x, y + 40, width, 28, (c.LastOwner < 0 ? "中立" : _realm.Powers[c.LastOwner].Name)
                        + "    驻军 " + c.LastGarrison + (c.Visible ? "" : "    上次侦察"), 16);
                    DrawSiteBenefits(c, x, y + 78, width);
                }
                Txt(x, y + 164, width, 34, "建城后可以招募军队、争夺据点。", 16);
                if (Btn(x, y + 209, width, 46, "返回出生地 · 采集建城", true)) WorldHome();
                return;
            }

            Txt(x, y, width, 30, $"出生空地    农民 {f.Workers}    斥候 {f.Scouts}", 18);
            Label(new Rect(x, y + 31, width, 27), "建城所需    " + RealmState.FoundCost, 16, Gold, TextAnchor.MiddleLeft);
            GatherRow(x, y + 65, width);
            if (!_placingCapital)
            {
                bool enough = f.Food >= RealmState.FoundFood && f.Wood >= RealmState.FoundWood && f.Metal >= RealmState.FoundIron;
                if (Btn(x, y + 137, width, 36, "自动分工 · 同时采集粮、木、铁")) AssignOpeningWorkers();
                Txt(x, y + 176, width, 26, _realm.FoundShortage(), 14);
                if (Btn(x, y + 207, width, 46, enough ? "建造主城 · 选择位置" : "预览主城位置", true)) BeginSettlement();
                Txt(x, y + 258, width, 28, "也可点选农民，单独安排采集。", 14);
                return;
            }

            int cx = (int)_candidate.x, cy = (int)_candidate.y;
            string reason = _realm.CanFound(cx, cy);
            bool allowed = string.IsNullOrEmpty(reason);
            Txt(x, y + 135, width, 28, $"城址  ({cx}, {cy})     可建半径 {_realm.FoundRadius}", 15);
            Label(new Rect(x, y + 163, width, 29), allowed ? "位置可用 · 确认后建城" : reason, 14,
                allowed ? Gold : new Color32(255, 182, 135, 255), TextAnchor.MiddleLeft);
            float part = (width - 15) / 4;
            for (int i = 0; i < 4; i++)
            {
                string direction = i == 0 ? "向西" : i == 1 ? "向东" : i == 2 ? "向北" : "向南";
                if (!Btn(x + (part + 5) * i, y + 198, part, 40, direction)) continue;
                _candidate += new Vector2(i == 0 ? -1 : i == 1 ? 1 : 0, i == 2 ? -1 : i == 3 ? 1 : 0);
                _notice = "";
            }
            if (Btn(x, y + 247, width * .31f, 47, "取消"))
            {
                _notice = "";
                WorldHome();
                _worldWorker = -1;
            }
            if (Btn(x + width * .31f + 6, y + 247, width * .69f - 6, 47, "确认建城", allowed))
            {
                ConfirmSettlement();
            }
        }

        private void ConfirmSettlement()
        {
            string error = _realm.Found((int)_candidate.x, (int)_candidate.y);
            if (error != "") { _notice = error; return; }
            WorldHome();
            _worldWorker = -1;
            _notice = "首府已建成 · 可征募军队，农民继续采集";
            AutoSave();
        }

        private void AssignOpeningWorkers()
        {
            bool assigned = false;
            for (int i = 0; i < Math.Min(4, _realm.Local.Workers); i++)
            {
                int resource = i % 3;
                if (_realm.GatherLeft(resource) <= 0) continue;
                string error = _realm.AssignWorker(i, resource);
                if (error != "") { _notice = error; return; }
                assigned = true;
            }
            _notice = assigned ? "已按粮、木、铁分工 · 点选农民可调整" : "出生地资源已采尽，请争夺周边资源据点";
        }

        private void DrawWorldHeader(float x, float y, float width)
        {
            var f = _realm.Local;
            long t = _realm.Time;
            int alive = 0;
            foreach (var p in _realm.Powers) if (p.Active) alive++;
            Label(new Rect(x, y, width, 23),
                $"{RealmState.WorldNames[_realm.WorldIndex]}   {f.Name}   第 {t / 86400 + 1} 日 {t / 3600 % 24:00}:{t / 60 % 60:00}   势力 {alive} / {_realm.PowerLimit}",
                16, Gold, TextAnchor.MiddleLeft);
            Txt(x, y + 23, width, 23,
                $"粮 {f.Food}    木 {f.Wood}    铁 {f.Metal}    马 {f.Horses}    钱 {f.Coins}    图纸 {f.Plans}", 15);
        }

        private void DrawSiteBenefits(Province c, float x, float y, float width)
        {
            if (!c.Known) return;
            if (!c.Visible)
            {
                Txt(x, y, width, 28, "上次侦察结果，派兵接近可获得最新情报。", 14);
                return;
            }
            if (c.Capital || (c.Owner >= 0 && !_realm.Powers[c.Owner].Founded && _realm.Powers[c.Owner].Capital == c.Id))
            {
                Txt(x, y, width, 28, "出生地和首府受保护，可争夺周边据点。", 14);
                return;
            }
            if (c.Site == WorldSite.Clearing)
            {
                Txt(x, y, width, 28, "空地无首夺奖励。", 14);
                return;
            }
            string reward = c.Looted ? "本处首夺奖励已领取" : "首夺    " + CompactStock(RealmState.RewardText(c.Site));
            Label(new Rect(x, y, width, 25), reward, 14, Gold, TextAnchor.MiddleLeft);
            Txt(x, y + 26, width, 25, WorldIncome(c), 14);
        }

        private static string CompactStock(string stock) => stock.Replace(" · ", " ").Replace("粮 ", "粮")
            .Replace("木 ", "木").Replace("铁 ", "铁").Replace("战马 ", "马").Replace("铜钱 ", "钱").Replace("图纸 ", "图");

        private static string WorldIncome(Province c)
        {
            if (c.Capital) return "继续采集或调兵，攻占邻近据点可获取资源";
            if (c.Site == WorldSite.Mine)
                return c.Harvest >= RealmState.MineLimit ? "铁矿已采尽" :
                    $"每五分钟铁 +6，剩余 {RealmState.MineLimit - c.Harvest} 轮";
            return RealmState.SiteIncome(c.Site);
        }

        private string ProjectLabel(string label, string kind, string legacy)
        {
            if (!_realm.Sandbox) return label + "  ·  " + legacy;
            string cost = _realm.BuildCostText(_realm.Player, kind);
            return label + "  " + CompactStock(cost);
        }

        private void DrawWorldPowers(float x, float y, float width)
        {
            // Keep the list usable when dozens of new factions have joined.
            int total = 0;
            for (int i = 0; i < _realm.Powers.Count; i++)
                if (i != _realm.Player && _realm.Powers[i].Active) total++;
            const int pageSize = 10;
            int pages = Math.Max(1, (total + pageSize - 1) / pageSize);
            _powerPage = Mathf.Clamp(_powerPage, 0, pages - 1);
            Txt(x, y, width, 32, $"其他势力  {total}      第 {_powerPage + 1} / {pages} 页", 16);
            int n = 0;
            for (int i = 0; i < _realm.Powers.Count; i++)
            {
                var power = _realm.Powers[i];
                if (!power.Active || i == _realm.Player) continue;
                int slot = n++ - _powerPage * pageSize;
                if (slot < 0 || slot >= pageSize) continue;
                float col = (width - 6) * .5f;
                string label = power.Name + " · " + RealmState.PersonalityName(power.Personality);
                if (!Btn(x + slot % 2 * (col + 6), y + 35 + slot / 2 * 45, col, 41, label, i == _otherSide)) continue;
                _otherSide = i;
                _pickPower = false;
                _declareAgainst = -1;
                return;
            }
            float step = (width - 12) / 3;
            if (Btn(x, y + 265, step, 42, "上一页")) _powerPage = (_powerPage + pages - 1) % pages;
            if (Btn(x + step + 6, y + 265, step, 42, "下一页")) _powerPage = (_powerPage + 1) % pages;
            if (Btn(x + 2 * (step + 6), y + 265, step, 42, "返回")) _pickPower = false;
        }
    }
}
