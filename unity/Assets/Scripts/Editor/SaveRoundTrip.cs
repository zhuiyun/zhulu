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
                // The overview is rendered at higher resolution than the simulation grid.
                const int OverviewWidth=3840, OverviewHeight=2560;
                if(!ImageConversion.LoadImage(full,overview.bytes,true))
                    throw new InvalidOperationException("万里山河全图解码失败");
                if(full.width!=OverviewWidth || full.height!=OverviewHeight ||
                    full.width*RealmState.CampaignHeight!=full.height*RealmState.CampaignWidth)
                    throw new InvalidOperationException($"万里山河全图尺寸错误 {full.width}×{full.height}，应为 {OverviewWidth}×{OverviewHeight}");
            }
            finally { UnityEngine.Object.DestroyImmediate(full); }
            foreach(string pack in new[]{"base","Avenue","Village","Distant","Canopy","Ridges","Bridges","Herbs"})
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
            r.EnableEmpire();
            var restored=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(r));
            if(!restored.ValidWorld() || restored.HasLegacyFront || restored.Population!=r.Population)
                throw new InvalidOperationException("万里山河存档不一致");
        }
        internal static void Check() => CheckWorldMaps();
    }
}
