using System;
using UnityEditor;
using UnityEngine;
using Zhulu.Simulation;
using Zhulu.Presentation;

namespace Zhulu.Editor
{
    // The portable tests cannot exercise Unity's serializer. Check it again
    // in the actual editor before a player is published by the build job.
    internal static class SaveRoundTrip
    {
        // Editor only. These objects must never become dependencies of the scene.
        private static void VerifyWorldArchive(string id,string magic)
        {
            var source=ZhuluArtSetupMenu.WorldAsset<TextAsset>("Stream/"+id+".bytes");
            if(source==null) throw new InvalidOperationException("未绑定地形或模型资源 "+magic);
            using var bytes=new System.IO.MemoryStream(source.bytes,false);
            using var gzip=new System.IO.Compression.GZipStream(bytes,System.IO.Compression.CompressionMode.Decompress);
            using var input=new System.IO.BinaryReader(gzip);
            if(System.Text.Encoding.ASCII.GetString(input.ReadBytes(4))!=magic)
                throw new InvalidOperationException("地图资源格式无效 "+source.name);
        }

        private static void CheckWorldMaps()
        {
            var icons=Resources.Load<TextAsset>("UI/ChibiIcons");
            var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                if(icons==null || !ImageConversion.LoadImage(atlas,icons.bytes,false) || atlas.width<1024 || atlas.height<1024)
                    throw new InvalidOperationException("主界面图标解码失败");
                for(int i=0;i<12;i++)
                {
                    float y=1-((i/4==0?120:i/4==1?460:830)+340)/1280f;
                    int opaque=0;
                    for(int v=0;v<30;v++) for(int u=0;u<30;u++)
                        if(atlas.GetPixelBilinear((i%4+(u+.5f)/30)/4,y+(v+.5f)/30*340/1280).a>.1f) opaque++;
                    if(opaque<40) throw new InvalidOperationException("主界面图标为空 "+i);
                }
            }
            finally {UnityEngine.Object.DestroyImmediate(atlas);if(icons!=null) Resources.UnloadAsset(icons);}
            var catalog=AssetDatabase.LoadAssetAtPath<ArtCatalog>(ZhuluArtSetupMenu.CatalogPath);
            if(catalog==null || catalog.WorldShader==null)
                throw new InvalidOperationException("请先生成山河沙盘资源目录");
            var models=System.IO.Directory.GetFiles(System.IO.Path.Combine(Application.dataPath,"Resources/ZhuluWorld/Stream"),"Model_*.bytes");
            if(models.Length!=68) throw new InvalidOperationException("沙盘模型数量异常 "+models.Length);
            foreach(string model in models)
                VerifyWorldArchive(System.IO.Path.GetFileNameWithoutExtension(model),"ZWM2");
            CheckCampaignMap();
        }

        // Android packages only the campaign. The legacy world names remain
        // in the simulation for reading old saves, not as a resource manifest.
        private static void CheckCampaignMap()
        {
            const int map=RealmState.CampaignWorld;
            var data=ZhuluArtSetupMenu.WorldAsset<TextAsset>($"Map{map}.bytes");
            var card=ZhuluArtSetupMenu.WorldAsset<TextAsset>($"Card{map}.bytes");
            var image=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                if(!ImageConversion.LoadImage(image,card.bytes,true) || image.width<160 || image.height<80)
                    throw new InvalidOperationException($"地图预览解码失败 Card{map}.bytes");
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
            VerifyWorldArchive($"Overview{map}","ZWO2");
            VerifyWorldArchive($"Roads{map}","ZWR1");
            var overview=ZhuluArtSetupMenu.WorldAsset<TextAsset>("Stream/CampaignOverview.bytes");
            var full=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                if(!ImageConversion.LoadImage(full,overview.bytes,true) || full.width!=RealmState.CampaignWidth ||
                    full.height!=RealmState.CampaignHeight) throw new InvalidOperationException("万里山河全图尺寸错误");
            }
            finally { UnityEngine.Object.DestroyImmediate(full); }
            foreach(string pack in new[]{"base","Avenue","Village","Canopy","Ridges","Bridges","Herbs"})
                VerifyWorldArchive("CampaignModel_"+pack,"ZCM1");
            for(int tile=0;tile<16;tile++)
            {
                VerifyWorldArchive($"Tile{map}_{tile}","ZWT2");
                VerifyWorldArchive($"Relief{map}_{tile}","ZBL1");
                VerifyWorldArchive($"CampaignProps{map}_{tile}","ZCP1");
                var colors=ZhuluArtSetupMenu.WorldAsset<TextAsset>($"Stream/CampaignGround{map}_{tile}.bytes");
                if(colors.bytes.Length!=241*161*3)
                    throw new InvalidOperationException($"地表颜色数据不完整 {tile}");
            }
            var r=RealmState.CreateWorld((uint)(731+map),map,0,Era.Kingdom,1,data.bytes);
            r.InstallCampaignPlots(ZhuluArtSetupMenu.WorldAsset<TextAsset>("CampaignPlots.bytes").bytes);
            for(int i=0;i<6;i++) if(r.Gather(i%3)!="") throw new InvalidOperationException("无法采集");
            r=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(r));
            var home=r.Cells[r.Local.Capital];
            if(!r.ValidWorld() || !r.HasCampaignPlots || r.Cells.Exists(c=>!c.Known || !c.Visible))
                throw new InvalidOperationException("沙盘读档结构或全图可见性错误 "+map);
            for(int resource=0;resource<3;resource++)
            {
                int expected=RealmState.GatherLimit-2, actual=r.GatherLeft(resource);
                if(actual!=expected)
                    throw new InvalidOperationException($"采集余量读档错误 map={map} resource={resource} expected={expected} actual={actual}");
            }
            if(r.Local.Food!=1280 || r.Local.Wood!=960 || r.Local.Metal!=430)
                throw new InvalidOperationException($"库存读档错误 map={map} food={r.Local.Food} wood={r.Local.Wood} iron={r.Local.Metal}");
            r.EnableDirectControl();
            if(r.AssignWorker(0,2)!="") throw new InvalidOperationException("直接采矿任务异常");
            var direct=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(r));
            if(!direct.ValidWorld() || !direct.DirectControl || direct.Pawns.Count!=5 || direct.WorkerResource(0)!=2)
                throw new InvalidOperationException("单位位置或直接操作任务读档异常");
            r.StopPawn(r.Pawns.Find(p=>p.Kind==WorldPawnKind.Farmer && p.Worker==0).Id);
            string found=r.PlaceWorldBuilding("base",home.X,home.Y);
            if(found!="") throw new InvalidOperationException($"读档后无法建城 map={map}: {found}");
            r=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(r));
            if(!r.ValidWorld() || !r.Buildings[0].Automatic || r.Buildings[0].Worker!=-1)
                throw new InvalidOperationException("自动施工读档异常");
            r.Advance(30);
            if(!r.Local.Founded || r.Buildings.Count!=0) throw new InvalidOperationException("主城未自动完成");
            int target=Array.Find(home.Links,id=>r.Cells[id].Site!=WorldSite.Clearing);
            if(r.TakeOver(home.Id,target,4,out var battle)!="")
                throw new InvalidOperationException("无法接管相邻据点 "+map);
            var army=new FordGameHost();
            army.CreateMatch(battle);
            var front=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(r));
            if(!front.ValidWorld() || !front.InBattle) throw new InvalidOperationException("前线读档错误 "+map);
            front.ResolveFront(army.State,true);
            if(front.InBattle || front.Cells[home.Id].Garrison!=6 || !front.ValidWorld())
                throw new InvalidOperationException("沙盘撤军错误 "+map);
            Debug.Log($"[Zhulu] Map {map} loaded, founded, saved and withdrew successfully.");
        }

        // The on-device serializer differs from System.Text.Json around empty
        // arrays and default-initialized fields. Exercise both spectator sources.
        private static void CheckSpectatorViews()
        {
            foreach (int aiMask in new[] { 0, 3 })
            {
                var server = new FordGameHost();
                server.CreateMatch(new MatchConfig { Mode=MatchMode.Points, Seed=7903, AiMask=aiMask });
                for (int i=0; i<80; ++i) server.Step();
                foreach (int side in new[] { -1, 0, 1 })
                {
                    string json = JsonUtility.ToJson(server.SpectatorView(side));
                    var view = JsonUtility.FromJson<SimState>(json);
                    if (!FordGameHost.ValidSpectatorView(view,server.State.Config,0,side))
                        throw new InvalidOperationException($"观战快照校验失败 AI={aiMask} 视野={side}");
                    var display = new FordGameHost();
                    display.Restore(view);
                    if (display.State.Tick!=server.State.Tick || view.PendingOrders.Count!=0 ||
                        side>=0 && view.Units.Exists(u=>u.Side!=side && !server.IsVisible(side,u.Pos)))
                        throw new InvalidOperationException("观战快照泄露指令或未侦察的单位");
                }
            }
        }

        [MenuItem("逐鹿 (Zhulu)/3. 检查战局存档与访客快照")]
        internal static void Check()
        {
            CheckWorldMaps();
            CheckSpectatorViews();
            var world=RealmState.Create(731,36,0,Era.Industry,8);
            int from=world.Local.Capital;
            var target=world.Cells.Find(c=>c.Name=="南田");
            if(world.TakeOver(from,target.Id,8,out var config)!="") throw new InvalidOperationException("全境开局异常");
            var host=new FordGameHost();
            host.CreateMatch(config);
            int id=host.State.Units[0].Id;
            var group=new SimCommand{Type=CommandType.Group,Slot=1,UnitIds=new[]{id}};
            if(host.Submit(0,group)!="") throw new InvalidOperationException("编队命令异常");
            var restored=new FordGameHost();
            var state=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State));
            restored.Restore(state);
            if(state.PendingOrders.Count!=1 || state.Config.FrontAttack!=8 ||
                !restored.IsExplored(0,state.Units[0].Pos)) throw new InvalidOperationException("待执行命令或视野丢失");
            restored.Step();
            if(!state.Groups.Exists(g=>g.Side==0 && g.Slot==1 && g.Ids[0]==id))
                throw new InvalidOperationException("读档后编队丢失");
            var copy=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(world));
            copy.ResolveFront(state,true);
            if(copy.InBattle || copy.Cells[from].Garrison!=24) throw new InvalidOperationException("前线撤军数量不符");
            var guest=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(restored.GuestView()));
            if(guest.Groups.Count!=0 || guest.Units.Exists(u=>u.Side==0 && !restored.IsVisible(1,u.Pos)))
                throw new InvalidOperationException("访客视角异常");
            host.CreateMatch(new MatchConfig {Mode=MatchMode.Lords,Seed=7041,AiMask=0});
            host.State.Players[0].Food=500;
            var hall=host.State.Buildings.Find(b=>b.Kind=="base" && b.Side==0);
            var gate = new SimBuilding { Id="ci-gate", Side=0, Kind="gate", Ready=true, Level=2,
                Pos=new Vec2(7,7), QuarterTurns=3, Hp=180, MaxHp=937.5 };
            host.State.Buildings.Add(gate);
            if (host.Submit(0, new SimCommand { Type=CommandType.SetGate, BuildingId=gate.Id, GateLocked=true })!="")
                throw new InvalidOperationException("城门锁闭下令异常");
            host.State.Ruins.Add(new SimRuin { Id="ci-fall", Side=0, Kind="house", Level=2, QuarterTurns=3,
                Pos=new Vec2(2,2), Tick=host.State.Tick });
            var recruit=new SimCommand{Type=CommandType.Train,BuildingId=hall.Id,Kind="builder",Count=4};
            if(host.Submit(0,recruit)!="") throw new InvalidOperationException("农民批量招募异常");
            restored.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State)));
            restored.Step();
            host.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(restored.State)));
            var saved=host.State.Buildings.Find(b=>b.Id==hall.Id);
            var savedGate=host.State.Buildings.Find(b=>b.Id==gate.Id);
            if(savedGate==null || !savedGate.GateLocked || savedGate.QuarterTurns!=3 || savedGate.Level!=2 ||
               savedGate.Hp!=gate.Hp || savedGate.MaxHp!=gate.MaxHp)
                throw new InvalidOperationException("城门方向、锁闭或受损状态读档异常");
            var ruin=host.State.Ruins.Find(r=>r.Id=="ci-fall");
            if(ruin==null || ruin.Kind!="house" || ruin.Level!=2 || ruin.QuarterTurns!=3 ||
                ruin.Pos.X!=2 || ruin.Pos.Y!=2 || ruin.Tick!=host.State.Tick-1)
                throw new InvalidOperationException("废墟位置、等级或计时读档异常");
            if(saved.Queue.Count!=4 || saved.Queue[0].Id==saved.Queue[3].Id ||
                saved.Pos.X!=host.Home(0).X || saved.Pos.Y!=host.Home(0).Y)
                throw new InvalidOperationException("出生点或招募队列读档异常");
            host.CreateMatch(new MatchConfig {Mode=MatchMode.Siege, Map=MapKind.Qishan,
                Seed=119, Defender=0, AiMask=2, InitialArmy=36});
            host.State.Players[0].SupplyDebt=19;
            host.State.Players[0].SupplyTicks=404;
            host.State.Points[1].FlagSide=0;
            host.State.Points[1].FlagUntil=150;
            var resumed=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State));
            restored.Restore(resumed);
            if(resumed.Config.LayoutVersion!=2 || resumed.Players[0].SupplyDebt!=19 ||
               resumed.Players[0].SupplyTicks!=404 || resumed.Points[1].FlagUntil!=150 ||
               restored.Map.CrossingFor(1)!=host.Map.CrossingFor(1) ||
               !restored.Map.Objective(1).Equals(resumed.Points[1].Pos))
                throw new InvalidOperationException("地图、军需或立旗读档异常");
            Debug.Log("[Zhulu] Unity JSON, supply, map topology, recruitment, fronts and guest view passed.");
        }
    }
}
