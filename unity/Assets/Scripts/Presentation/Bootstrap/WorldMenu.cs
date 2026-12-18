using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private bool _placingCapital, _pickPower;
        private int _worldIndex = 2, _powerPage;
        private Vector2 _candidate;
        private WorldAtlasView _worldView;
        private Rect _worldViewport;
        private const float MaxWorldScale = 120f;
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
            if (_worldPreviews == null || (!force && _page == Page.WorldSetup)) return;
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
                ChibiTheme.Surface(card, selected);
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
            int n = RealmState.Starts[_worldIndex];
            string layout = uint.TryParse(_seedField, out uint seed) ? $"开局 {seed % 12 + 1:00} / 12" : "种子待填写";
            Label(new Rect(x, y + 204, 835, 27),
                $"{layout}     中立据点 {6 * n}    土匪营 {n / 2}    山贼寨 {n / 2}      {WorldBriefs[_worldIndex]}",
                16, Gold, TextAnchor.MiddleLeft);
            _worldName ??= PlayerPrefs.GetString("zhulu.world.name", "云");
            Txt(x, y + 151, 84, 40, "名称", 17);
            _worldName = Field(x + 69, y + 148, 220, _worldName, 16);
            Label(new Rect(x + 302, y + 148, 533, 23), "主城：" + RealmState.CapitalTitle(_worldName.Trim()) + "   旗号：" + _worldName.Trim(),
                15, Gold, TextAnchor.MiddleLeft, true);
            Txt(x + 302, y + 177, 533, 22, "1–8 字 · 开局粮 1200 / 木 900 / 铁 400，附近保留资源点", 13);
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
                    _notice = "未找到这张地图的数据，请切换地图";
                    return false;
                }
                RealmState world;
                try { world = RealmState.CreateWorld(Seed, _worldIndex, 0, Era, _difficulty, bytes.bytes); }
                finally { Resources.UnloadAsset(bytes); }
                if (world == null || !world.ValidWorld())
                {
                    _notice = "这张地图的数据不完整，请切换地图";
                    return false;
                }
                nameError = world.SetOpeningName(_worldName);
                if (nameError != "") { _notice = nameError; return false; }
                PlayerPrefs.SetString("zhulu.world.name", world.Local.Name);
                _realm = world;
                world.EnableDirectControl();
                _worldWorker = -1;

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

        private float WorldFit => Mathf.Max(_worldViewport.width / 1200, _worldViewport.height / 800);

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
            _placingCapital=_choosingTarget=false;
            int home=_realm.Local.Capital;
            InspectLand(home);
            _worldView ??= new WorldAtlasView(_realm,Catalog);
            var c=_realm.Cells[home];
            var center=WorldPoint(c);
            // Fit the actual deposits. Their coordinates are independent of travel speed.
            float r=_realm.FoundRadius;
            var lo=center-Vector2.one*(1.55f*r);
            var hi=center+Vector2.one*(1.55f*r);
            for(int j=0;j<3;j++)
            {
                var point=GatherPoint(c,j);
                lo=Vector2.Min(lo,point-Vector2.one*(.77f*r));
                hi=Vector2.Max(hi,point+Vector2.one*(.55f*r));
            }
            float top=96, bottom=32;
            var span=hi-lo;
            _cellSize=Mathf.Clamp(Mathf.Min((_worldViewport.width-80)/span.x,
                (_worldViewport.height-top-bottom)/span.y),WorldFit,MaxWorldScale);
            _atlasCenter=(lo+hi)*.5f-Vector2.up*((top-bottom)*.5f/_cellSize);
            ClampAtlas();
        }

        private void BeginSettlement()
        {
            ChooseWorldBlueprint("base");
        }

        private void SelectWorldPosition(Vector2 point)
        {
            var home=_realm.Cells[_realm.Local.Capital];
            var raw=_worldView?.GroundPoint(point) ?? point-WorldAtlasView.Project(Vector2.zero,home.Elevation);
            if (_placingCapital)
            {
                SetPreviewCell(raw);
                return;
            }
            int hit=_worldView?.PickPawn(point) ?? -1;
            if (hit>=0) { SelectWorldPawn(hit); return; }
            var pawn=_realm.Pawn(_worldPawn);
            int resource=_worldView?.PickResource(point) ?? -1;
            if (resource>=0)
            {
                if (pawn?.Kind==WorldPawnKind.Farmer) GatherResource(resource);
                else _notice="先点选农民，再点击资源点";
                return;
            }
            int building=_worldView?.PickBuilding(point) ?? -1;
            if (building>=0)
            {
                bool all=DoubleWorldTap(building,1);
                var selected=_realm.Buildings.Find(b=>b.Id==building);
                _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
                if (selected!=null) foreach (var b in _realm.Buildings)
                    if (b.Id==building || (all && b.Kind==selected.Kind && (b.X-selected.X)*(b.X-selected.X)+(b.Y-selected.Y)*(b.Y-selected.Y)<=1600 &&
                        (_worldView?.BuildingVisible(b.Id)??false))) _worldSelectedBuildings.Add(b.Id);
                _worldBuilding=building; _worldPawn=_worldWorker=-1; _worldSiteSelected=false;
                return;
            }
            int site=_worldView?.PickSite(point) ?? -1;
            if(site>=0 && _realm.Cells[site].Owner==_realm.Player)
            {
                if(site==home.Id && !_realm.Local.Founded && !_realm.Buildings.Exists(b=>b.Kind=="base"))
                {
                    ChooseWorldBlueprint("base");
                    return;
                }
                InspectLand(site); _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
                _worldPawn=_worldWorker=_worldBuilding=-1; _worldSiteSelected=true; _worldBuildOpen=false;
                SelectCue(); return;
            }
            if (pawn!=null)
            {
                if (site>=0 && pawn.Kind==WorldPawnKind.Army)
                {
                    var target=_realm.Cells[site];
                    foreach (int id in _worldSelectedPawns) MoveWorldPawn(id,new Vector2(target.X,target.Y),site);
                }
                else
                {
                    for (int i=0;i<_worldSelectedPawns.Count;i++)
                    {
                        float offset=_worldSelectedPawns.Count>1?(i%4-1.5f)*1.8f*_realm.WorldUnit:0;
                        MoveWorldPawn(_worldSelectedPawns[i],new Vector2(Mathf.Clamp(raw.x+offset,0,1199.9f),Mathf.Clamp(raw.y+i/4*1.8f*_realm.WorldUnit,0,799.9f)));
                    }
                }
                return;
            }
            if (site>=0)
            {
                InspectLand(site); _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear(); _worldBuilding=-1; _worldSiteSelected=true;
                _notice=""; return;
            }
            ClearWorldSelection();
        }

        private void MoveWorldPawn(int id,Vector2 target,int site=-1)
        {
            var p=_realm.Pawn(id);
            if (p==null) return;
            var route=_worldView?.Route(p,target);
            if (route==null) { _notice="此处没有可通行路线，请避开水面、陡坡和建筑"; return; }
            string error=_realm.MovePawn(id,target.x,target.y,site);
            if (error=="") error=_realm.SetPawnRoute(id,route);
            _notice=error==""?"已下达移动命令":error;
        }

        private void GatherResource(int resource)
        {
            var pawn=_realm.Pawn(_worldPawn);
            if (pawn==null || pawn.Kind!=WorldPawnKind.Farmer) { _notice="请先点选农民"; return; }
            string error="";
            foreach (int id in _worldSelectedPawns)
            {
                var selected=_realm.Pawn(id);
                if (selected?.Kind==WorldPawnKind.Farmer)
                {
                    if (_realm.WorkerResource(selected.Worker)==resource && selected.Order==WorldPawnOrder.Gather) continue;
                    _realm.GatherTarget(selected.Worker,resource,out float gx,out float gy);
                    var target=new Vector2(gx,gy);
                    var route=_worldView?.Route(selected,target);
                    if (route==null) { error="农民找不到通往资源的路线"; continue; }
                    string issue=_realm.AssignWorker(selected.Worker,resource);
                    if (issue=="") issue=_realm.SetPawnRoute(id,route);
                    if (issue!="") error=issue;
                }
            }
            _notice=error!="" ? error : "所选农民前往"+RealmState.GatherText(resource).Substring(0,2)+" · 抵达后持续采集";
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
            if (!_placingCapital) return;
            string error=_realm.PlaceWorldBuilding(_worldBlueprint,(int)_candidate.x,(int)_candidate.y);
            if (error!="") { _notice=error; return; }
            _placingCapital=false;
            CancelAtlasInput();
            _notice=RealmState.WorldBuildName(_worldBlueprint)+"已开始自动建设";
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
