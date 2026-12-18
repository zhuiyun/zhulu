// Copied into the staged Android project for PRs only. Requires an explicit launch extra.
using System.Collections;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        internal string ProbeState => $"ready={_ready} pawns={_pawnHits.Count} actors={_actorsSeen.Count} resources={_resourceHits.Count} props={_art?.VisibleScenery} sites={_siteHits.Count}";
        internal bool ProbeReady => _ready && _art!=null && _art.VisibleScenery>=3 &&
            _actorsSeen.Count>=5 && _resourceHits.Count==3 && _campLabels.Count==1;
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
                float until=Time.realtimeSinceStartup+90;
                while ((_worldView==null || !_worldView.ProbeReady) && Time.realtimeSinceStartup<until)
                    yield return null;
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
                SelectWorldPosition(_worldView.ProbeCamp);
                if(!_placingCapital) { Debug.LogError("MAP_FAIL camp "+i); yield break; }
                ConfirmSettlement();
                if(_placingCapital || !_realm.Buildings.Exists(b=>b.Kind=="base"))
                { Debug.LogError("MAP_FAIL build "+i); yield break; }
                _realm.Advance(31);
                if(!_realm.Local.Founded) { Debug.LogError("MAP_FAIL city "+i); yield break; }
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
            // PR-only test. Use the same battle, presenter and loopback protocol
            // as a real observation. Keep this out of normal release players.
            Leave();
            yield return new WaitForSecondsRealtime(1);
            EnterWatchMenu();
            yield return new WaitForEndOfFrame();
            CaptureWatch("lobby");
            var watch = Config(3);
            watch.Mode = MatchMode.Points;
            watch.Map = MapKind.Guandu;
            watch.InitialArmy = 36;
            watch.Seed = 2718;
            BeginAiWatch(watch,false);
            if (!IsLocalSpectator || !SpectatorOmniscient || Host == null)
            { Debug.LogError("MAP_FAIL spectator startup "+_notice); yield break; }

            float timeout = Time.realtimeSinceStartup+45;
            while (Host.State.Tick < 15 && Time.realtimeSinceStartup < timeout) yield return null;
            Paused = true;
            long tick = Host.State.Tick;
            if (tick < 15 || Issue(new SimCommand {Type=CommandType.Stop}) != "观战期间不能下令")
            { Debug.LogError("MAP_FAIL spectator clock or input"); yield break; }
            foreach (int view in new[] { -1, 0, 1 })
            {
                SetSpectatorPerspective(view);
                yield return null;
                yield return new WaitForEndOfFrame();
                int visible=0;
                foreach (var u in Host.State.Units)
                    if (u.Hp>0 && (view<0 || u.Side==view || Host.IsVisible(view,u.Pos))) ++visible;
                if (tick!=Host.State.Tick || _actors.Count!=visible || visible==0 ||
                    _visualPerspective!=view || _input.PlayerSide!=System.Math.Max(0,view))
                { Debug.LogError($"MAP_FAIL spectator view {view} visible {visible} actors {_actors.Count}"); yield break; }
                CaptureWatch(view<0 ? "all" : view==0 ? "west" : "east");
            }
            SetSpectatorPerspective(-1);
            Paused=false;
            OpenAudience(WatchAll,watch,"127.0.0.1");
            using (var audience = new SpectatorLink(false,"127.0.0.1",_watchPin))
            {
                timeout = Time.realtimeSinceStartup + 45;
                bool received = false;
                while (Time.realtimeSinceStartup < timeout)
                {
                    string message = audience.Latest();
                    if (message != null)
                    {
                        var packet=JsonUtility.FromJson<WatchFrame>(message);
                        if (packet!=null && packet.Count==1 && packet.Started && packet.Playing &&
                            packet.Policy==WatchAll && packet.Session==_watchId &&
                            FordGameHost.ValidSpectatorView(packet.State,watch,tick+1,WatchAll))
                        { received = true; break; }
                    }
                    yield return null;
                }
                if (!received)
                { Debug.LogError("MAP_FAIL spectator loopback "+audience.Status); yield break; }
            }
            Debug.Log($"WATCH_PASS 3 views, read-only controls, paused tick {tick}, TCP live tick {Host.State.Tick}");
            Leave();
            yield return new WaitForSecondsRealtime(1);

            // Sample two deterministic battle instants through the real scene.
            // Step the match in short batches. This measures units, not FPS.
            var siege = Config(3);
            siege.Mode = MatchMode.Siege;
            siege.Map = MapKind.Changban;
            siege.Seed = 2718;
            siege.InitialArmy = 60;
            siege.Difficulty = siege.Defender = 1;
            siege.Personality = 0;
            siege.Era = Era.Kingdom;
            BeginAiWatch(siege, false);
            if (Host == null || !SpectatorOmniscient)
            { Debug.LogError("MAP_FAIL spectator siege "+_notice); yield break; }
            Paused = true;
            foreach (int target in new[] { 240, 326 })
            {
                while (Host.State.Tick < target && Host.State.Winner == -2)
                {
                    for (int step=0; step<10 && Host.State.Tick<target && Host.State.Winner==-2; step++)
                        Host.Step();
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                int alive=0, vehicles=0, engaged=0, engines=0;
                foreach (var u in Host.State.Units)
                {
                    if (u.Hp<=0) continue;
                    bool vehicle = u.Role==UnitRole.Cart || u.Role==UnitRole.Boat;
                    ++alive;
                    if (vehicle) ++vehicles;
                    if (!u.Engaged) continue;
                    ++engaged;
                    if (vehicle) ++engines;
                }
                Debug.Log($"WATCH_SCALE tick {Host.State.Tick} actors {_actors.Count} alive {alive} vehicles {vehicles} engaged {engaged} engagedVehicles {engines}");
                if (Host.State.Tick!=target || _actors.Count!=alive || alive<1 ||
                    (target==240 && alive<120) || (target==326 && engaged==0))
                { Debug.LogError("MAP_FAIL spectator siege at "+target); yield break; }
                CaptureWatch(target==240 ? "crowd" : "fight");
            }
            Leave();
            Debug.Log("MAP_DONE");
        }

        private static void CaptureWatch(string view)
        {
            var image=ReadFrame();
            File.WriteAllBytes(Path.Combine(Application.persistentDataPath,"watch-"+view+".png"),image.EncodeToPNG());
            Destroy(image);
        }
    }
}
