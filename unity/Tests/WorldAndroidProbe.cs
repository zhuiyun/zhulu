// Copied into the staged Android project for PRs only. Requires an explicit launch extra.
using System.Collections;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        internal string ProbeState => $"ready={_ready} pawns={_pawnHits.Count} actors={_actorsSeen.Count} resources={_resourceHits.Count} props={_art?.VisibleScenery} meshFaces={_art?.DetailFaces} sites={_siteHits.Count}";
        internal bool ProbeReady => _ready && _art!=null && _art.VisibleScenery>=3 && _art.DetailFaces>0 &&
            _actorsSeen.Count>=5 && _resourceHits.Count==3 && _campLabels.Count==1;
        internal bool ProbeBone(int id,string clip,string bone,out Vector3 localPose)
        {
            localPose=Vector3.zero;
            if(!_actorsSeen.Contains(id) || !_actors.TryGetValue(id,out var a) || a.Clip!=clip ||
                !a.Model.Has(clip) || a.Model.Bone(bone)==null) return false;
            localPose=a.Model.Root.transform.InverseTransformPoint(a.Model.Bone(bone).position);
            return true;
        }
        internal bool ProbeCombat()
        {
            var rig=HanModelInstance.Create("K_guard",_root.transform,_actorMaterial);
            if(rig==null) return false;
            try
            {
                rig.Root.SetActive(false);
                var unit=new SimUnit {Id=5,Kind="guard",Engaged=true};
                var motion=new HanUnitMotion(rig,unit,0);
                var foot=rig.Bone("Foot_L");
                var hand=rig.Bone("Hand_R");
                if(foot==null || hand==null) return false;
                float travel=0,attack=0;
                Vector3 start=Vector3.zero;
                for(int j=0;j<40;j++)
                {
                    bool moving=j<20;
                    motion.Advance(unit,moving,moving?.05f:0,.05f,100+j);
                    motion.Sample(unit,moving,j*.05f,moving?10:(j-20)*.04f,120,10,10,100+j);
                    var pose=rig.Root.transform.InverseTransformPoint((moving?foot:hand).position);
                    if(j==0 || j==20) start=pose;
                    if(moving) travel=Mathf.Max(travel,Vector3.Distance(start,pose));
                    else attack=Mathf.Max(attack,Vector3.Distance(start,pose));
                }
                Debug.Log($"MAP_COMBAT guard foot={travel} hand={attack}");
                return travel>.1f && attack>.1f;
            }
            finally { Object.Destroy(rig.Root); }
        }

        internal Vector2 ProbeFarmer => _pawnHits.Find(h=>h.Id==0).Body.center;
        internal Vector2 ProbeCamp => _campLabels[0].Bounds.center;
    }

    public sealed partial class BattleBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CheckMapTestIntent()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent=activity.Call<AndroidJavaObject>("getIntent");
            if (!intent.Call<bool>("getBooleanExtra","worldProbe",false)) return;
            var app=UnityEngine.Object.FindFirstObjectByType<BattleBootstrap>();
            if(app!=null) app.StartCoroutine(app.TestWorlds());
#endif
        }

        static Texture2D ReadFrame()
        {
            var old=RenderTexture.active;
            try
            {
                RenderTexture.active=null;
                var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
                image.Apply(false,false);
                return image;
            }
            finally { RenderTexture.active=old; }
        }

        IEnumerator TestWorlds()
        {
            yield return null;
            for(int i=0;i<5;i++)
            {
                _worldIndex=i; Seed=2718; _worldName="云";
                if(!StartWorld()) { Debug.LogError("MAP_FAIL start "+_notice); yield break; }
                _page=Page.World; PlayerSide=0;
                yield return new WaitForEndOfFrame();
                // SwiftShader may compile the first Vulkan pipeline synchronously.
                // Report cold startup separately from subsequent map switches.
                float started=Time.realtimeSinceStartup;
                float until=started+(i==0 && SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Vulkan ? 300 : 90);
                while ((_worldView==null || !_worldView.ProbeReady) && Time.realtimeSinceStartup<until)
                    yield return null;
                Debug.Log($"MAP_LOAD {i} api={SystemInfo.graphicsDeviceType} elapsed={Time.realtimeSinceStartup-started:F2}s");
                if(_worldView==null || !_worldView.ProbeReady)
                { Debug.LogError($"MAP_FAIL {i} {_worldView?.ProbeState}"); yield break; }
                yield return new WaitForSecondsRealtime(1);
                yield return new WaitForEndOfFrame();
                var tex=ReadFrame();
                var path=Path.Combine(Application.persistentDataPath,$"world-{i}.png");
                File.WriteAllBytes(path,tex.EncodeToPNG());
                Destroy(tex);
                Debug.Log($"MAP_VIEW {i} {_worldView.ProbeState}");
                SelectWorldPosition(_worldView.ProbeFarmer);
                if(_worldPawn!=0) { Debug.LogError("MAP_FAIL farmer "+i); yield break; }
                SelectWorldPosition(GatherPoint(_realm.Cells[_realm.Local.Capital],2));
                if(_realm.WorkerResource(0)!=2) { Debug.LogError("MAP_FAIL mine "+i+" "+_notice); yield break; }
                if(i==0)
                {
                    if(!_worldView.ProbeCombat()) { Debug.LogError("MAP_FAIL combat"); yield break; }
                    var farmer=_realm.Pawn(0);
                    var iron=_realm.Local.Metal;
                    var food=_realm.Local.Food;
                    var wood=_realm.Local.Wood;
                    SelectWorldPawn(1); GatherResource(0);
                    SelectWorldPawn(2); GatherResource(1);
                    if(_realm.WorkerResource(1)!=0 || _realm.WorkerResource(2)!=1)
                    { Debug.LogError("MAP_FAIL field or timber "+_notice); yield break; }
                    SelectWorldPawn(0);
                    for(int step=0;step<2;step++)
                    {
                        string clip=step==0?"Walk":"Build";
                        string bone=step==0?"Foot_L":"Blade";
                        if(step==1 && farmer.Arrives>_realm.Time) _realm.Advance(farmer.Arrives-_realm.Time);
                        float change=0;
                        Vector3 first=Vector3.zero;
                        int frames=0;
                        until=Time.realtimeSinceStartup+10;
                        while(Time.realtimeSinceStartup<until && change<.18f)
                        {
                            yield return new WaitForEndOfFrame();
                            if(!_worldView.ProbeBone(0,clip,bone,out var pos)) continue;
                            if(frames==0) first=pos;
                            change=Mathf.Max(change,Vector3.Distance(first,pos));
                            if(frames==0 || change>=.18f)
                            {
                                tex=ReadFrame();
                                int shot=step*2+(frames==0?0:1);
                                File.WriteAllBytes(Path.Combine(Application.persistentDataPath,$"motion-{shot}.png"),tex.EncodeToPNG());
                                Destroy(tex);
                            }
                            frames++;
                        }
                        Debug.Log($"MAP_MOTION {clip} {bone} displacement={change} frames={frames}");
                        if(change<.18f) { Debug.LogError("MAP_FAIL frozen "+clip); yield break; }
                    }
                    long due=_realm.Local.Gathering[0].Due;
                    if(_realm.Time<due && _realm.Local.Metal==iron) _realm.Advance(due-_realm.Time);
                    if(_realm.Local.Metal<=iron) { Debug.LogError("MAP_FAIL unpaid mining"); yield break; }
                    Debug.Log($"MAP_MINING iron={iron}->{_realm.Local.Metal}");
                    long finish=System.Math.Max(_realm.Pawn(1).Arrives,_realm.Pawn(2).Arrives)+RealmState.WorkerSeconds;
                    if(finish>_realm.Time) _realm.Advance(finish-_realm.Time);
                    float foodMotion=0,woodMotion=0;
                    Vector3 firstFood=Vector3.zero,firstWood=Vector3.zero;
                    bool sampled=false;
                    until=Time.realtimeSinceStartup+9;
                    while(Time.realtimeSinceStartup<until && (foodMotion<.14f || woodMotion<.14f))
                    {
                        yield return new WaitForEndOfFrame();
                        if(!_worldView.ProbeBone(1,"HoeHarvest","Blade",out var f) ||
                           !_worldView.ProbeBone(2,"Attack","Blade",out var w)) continue;
                        if(!sampled) {firstFood=f;firstWood=w;sampled=true;}
                        foodMotion=Mathf.Max(foodMotion,Vector3.Distance(firstFood,f));
                        woodMotion=Mathf.Max(woodMotion,Vector3.Distance(firstWood,w));
                    }
                    Debug.Log($"MAP_WORK food={food}->{_realm.Local.Food} wood={wood}->{_realm.Local.Wood} motion={foodMotion},{woodMotion}");
                    if(foodMotion<.14f || woodMotion<.14f || food>=_realm.Local.Food || wood>=_realm.Local.Wood)
                    { Debug.LogError("MAP_FAIL harvesting"); yield break; }
                    _realm.StopPawn(0);
                    yield return new WaitForSecondsRealtime(.5f);
                    yield return new WaitForEndOfFrame();
                    if(!_worldView.ProbeBone(0,"Idle","Foot_L",out _))
                    { Debug.LogError("MAP_FAIL stop"); yield break; }
                }
                SelectWorldPosition(_worldView.ProbeCamp);
                if(!_placingCapital) { Debug.LogError("MAP_FAIL camp "+i); yield break; }
                yield return new WaitForSecondsRealtime(1);
                yield return new WaitForEndOfFrame();
                var original=_candidate;
                var center=_atlasCenter;
                Vector2 Pixel(Vector2 v) => _worldViewport.center+(_worldView.PreviewFoot(v)-center)*_cellSize;
                var start=Pixel(original);
                BeginAtlasDrag(_worldViewport,start);
                if(!_dragPreview) { Debug.LogError("MAP_FAIL grab "+i); yield break; }
                // Moving across the boundary must not place a building or pan the map.
                float sign=start.x>_worldViewport.center.x?-1:1;
                var outside=original+Vector2.right*(sign*(_realm.FoundRadius+2));
                ContinueAtlasDrag(_worldViewport,Pixel(outside));
                if(_realm.CanBuildWorld("base",(int)_candidate.x,(int)_candidate.y)=="")
                { Debug.LogError("MAP_FAIL invalid cell "+i); yield break; }
                var target=original;
                for(int d=3;d>=1 && target==original;d--)
                    foreach(int side in new[]{-1,1})
                    {
                        var next=original+Vector2.right*(d*side);
                        if(_realm.CanBuildWorld("base",(int)next.x,(int)next.y)=="") { target=next; break; }
                    }
                ContinueAtlasDrag(_worldViewport,Pixel(target));
                if(_atlasCenter!=center || target==original || _candidate!=target || _realm.Buildings.Count!=0)
                { Debug.LogError("MAP_FAIL preview "+i); yield break; }
                CancelAtlasInput();
                yield return new WaitForSecondsRealtime(1);
                yield return new WaitForEndOfFrame();
                tex=ReadFrame();
                File.WriteAllBytes(Path.Combine(Application.persistentDataPath,$"preview-{i}.png"),tex.EncodeToPNG());
                Destroy(tex);
                ConfirmSettlement();
                if(_placingCapital || !_realm.Buildings.Exists(b=>b.Kind=="base"))
                { Debug.LogError("MAP_FAIL build "+i); yield break; }
                _realm.Advance(31);
                if(!_realm.Local.Founded) { Debug.LogError("MAP_FAIL city "+i); yield break; }
                var city=Pixel(target);
                BeginAtlasDrag(_worldViewport,city);
                ContinueAtlasDrag(_worldViewport,city+Vector2.right*45);
                if(_dragPreview || _atlasCenter==center || _realm.Local.HomeX!=(int)target.x || _realm.Local.HomeY!=(int)target.y)
                { Debug.LogError("MAP_FAIL locked "+i); yield break; }
                CancelAtlasInput();
                _cellSize*=.7f;
                yield return new WaitForSecondsRealtime(2);
                WorldHome();
                yield return new WaitForSecondsRealtime(2);
                yield return new WaitForEndOfFrame();
                tex=ReadFrame();
                File.WriteAllBytes(Path.Combine(Application.persistentDataPath,$"city-{i}.png"),tex.EncodeToPNG());
                Destroy(tex);
                Debug.Log($"MAP_PASS {i} {_worldView.ProbeState}");
            }
            Debug.Log("MAP_DONE");
        }
    }
}
