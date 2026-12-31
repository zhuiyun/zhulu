using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldArt
    {
        // Sample the same streamed triangles used by walking and road rendering.
        internal string StepMaterial(float x,float y,int weather)
        {
            if(ReadyAt(x,y) && Campaign)
            {
                var r=_tiles[Cell(x,y)].Relief;
                if(r.Decks!=null && r.Decks.Sample(x,-y,-100)>-99)
                    return weather==7?"ice":"stone";
                if(r.Road.Sample(x,-y,-100)>-99 ||
                   AvenueVisible && Math.Abs(x-_capitalX)<1.36f && y-_capitalY>=5.29f && y-_capitalY<=_avenueLength ||
                   FootHeight(x,y,0)>Height(x,y,0)+.02f) return "stone";
            }
            if(weather==7)return "ice";
            if(weather>=3 && weather<=5)return "mud";
            float h=Height(x,y,1);
            return h<.3f?"mud":h>8?"gravel":h>5?"dirt":"grass";
        }
    }

    internal sealed partial class WorldAtlasView
    {
        internal WorldSounds Sounds;
        internal double SoundTime => _clock;
        internal bool SoundOverview => Overview;
        internal string StepAt(float x,float y,int weather)
        {
            string floor=_art?.StepMaterial(x,y,weather)??"grass";
            if(floor=="grass" || floor=="dirt")
            {
                int key=_realm.PickObstacle(x,y);
                if(key>=0)return _realm.ObjectSize(key)>0?"leaves":_realm.ObjectSize(key)<0?"gravel":floor;
            }
            return floor;
        }
        internal float Audible(float x,float y,out float pan,bool detail=false)
        {
            pan=0;
            if(Overview || _middle.x<=0 || _middle.y<=0)return 0;
            var pos=Bearing.Forward(new Vector2(x,y))-_center;
            // Cull before querying terrain. Pan follows the projected ground even after rotation.
            if(Math.Abs(pos.x)*_scale>1.45f*_middle.x || Math.Abs(pos.y)>64+1.45f*_middle.y/AtlasBearing.VerticalScale(_scale))return 0;
            pos.y-=Slope*Height(x,y,0);
            var p=AtlasBearing.Pixels(pos,_scale);
            float nx=p.x/_middle.x,ny=p.y/_middle.y;
            pan=Mathf.Clamp(nx,-1,1)*.85f;
            float edge=Mathf.Clamp01(1.2f-.69f*(nx*nx+ny*ny));
            return edge*Mathf.Clamp01(_scale/(detail?16f:5f));
        }

        internal string Surroundings(out float pan)
        {
            pan=0;
            if(Overview || _art==null)return "plain";
            var focus=GroundPoint(_center);
            float radius=Mathf.Min(24,Mathf.Max(4,_middle.y/_scale));
            float best=0;
            string ambient="plain";
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                float x=focus.x+radius*i,y=focus.y+radius*j;
                if(x<0||y<0||x>=_realm.Width||y>=_realm.WorldHeight)continue;
                int key=_realm.PickObstacle(x,y);
                if(key>=0&&_realm.ObjectSize(key)>0)
                {
                    float wood=Audible(x,y,out float direction);
                    if(wood>best){best=wood;pan=direction;ambient="forest";}
                }
                if(_realm.Flooded(x,y) || Height(x,y,0)<.05f)
                {
                    float gain=Audible(x,y,out float side);
                    if(gain>best){best=gain;pan=side;ambient="river";}
                }
            }
            foreach(var c in _window)
            {
                var f=Founder(c);
                float gain=Audible(f?.HomeX??c.X,f?.HomeY??c.Y,out float side);
                if(gain<=best)continue;
                string sound=f!=null?"town":c.Site switch{
                    WorldSite.Farm=>"farm",WorldSite.Lumber=>"forest",WorldSite.Mountain=>"mountain",
                    WorldSite.Ferry=>"stream",WorldSite.Ruins=>"ruin",WorldSite.Stronghold or WorldSite.Bandits or WorldSite.Pirates=>"bandit",
                    WorldSite.Pass=>"camp",WorldSite.City or WorldSite.Village or WorldSite.Market=>"town",_=>null
                };
                if(sound==null)continue;
                best=gain;pan=side;ambient=sound;
            }
            return ambient;
        }
    }

    // One instance follows one active map. No playback state is part of the simulation or a save.
    internal sealed class WorldSounds
    {
        RealmState world;
        WorldAtlasView view;
        bool observer;
        long tick,alert;
        int session;
        readonly int[] remaining=new int[3];
        float lastSync,nextReport,nextBark,nextWork,nextStep,nextAttack,siegeUntil;
        int weather,moving,fighting,winning,priorScore,firstRecruit;
        float marchVolume,marchPan,battleVolume,battlePan;
        string ambient;
        const string ReportRole="announcer";

        struct SiteState
        {
            public bool ready,clearing;
            public int health,kind;
            public float next;
        }
        struct OrderState { public int count;public long next; }
        struct Column { public int number; public long contact; }
        readonly Dictionary<WorldBuilding,SiteState> buildings=new();
        readonly List<WorldBuilding> retired=new();
        readonly Dictionary<Production,OrderState> orders=new();
        readonly List<Production> completed=new();
        readonly Dictionary<RealmJob,Column> columns=new();
        readonly List<RealmJob> ended=new();
        readonly HashSet<WorldBuilding> active=new();
        readonly HashSet<Production> training=new();
        readonly HashSet<RealmJob> advancing=new();

        public void Reset()
        {
            if(view!=null && view.Sounds==this)view.Sounds=null;
            world=null;view=null;session++;
            buildings.Clear();orders.Clear();columns.Clear();
            active.Clear();training.Clear();advancing.Clear();
            siegeUntil=nextReport=nextBark=nextWork=nextStep=nextAttack=lastSync=0;
            priorScore=winning=0;
        }

        public void Sync(RealmState realm,WorldAtlasView atlas)
        {
            if(realm==null||atlas==null||realm.Paused){Reset();return;}
            float now=Time.unscaledTime;
            bool watch=realm.WatchWorld||realm.AllAI;
            bool fresh=realm!=world || atlas!=view || observer!=watch || realm.Time<tick || realm.Time-tick>5;
            if(fresh)
            {
                Reset();
                world=realm;view=atlas;view.Sounds=this;observer=watch;
                alert=realm.AlertUntil;
                tick=realm.Time;firstRecruit=realm.NextPawnId;
                nextBark=now+1;
            }
            else if(now-lastSync<.115f)return;
            lastSync=now;
            weather=world.LivingWorld?world.WeatherAt(world.Time):0;
            int hour=(int)(world.CalendarSeconds/3600%24);
            moving=fighting=0;
            marchVolume=battleVolume=0;
            if(world.DirectControl && world.Local.Founded && !observer)
            {
                for(int i=0;i<3;i++)
                {
                    int left=world.GatherLeft(i);
                    if(!fresh && remaining[i]>left)
                    {
                        var xy=world.Cells[world.Local.Capital].ResourceXY;
                        if(xy!=null && xy.Length>=6)
                        {
                            float vol=view.Audible(xy[2*i],xy[2*i+1],out float side,true);
                            if(vol>.05f)Soundscape.Fx(i==0?"grain":"haul",vol*.42f,side,"work");
                            if(left==0 && vol>.21f)
                                foreach(var pawn in world.Pawns)
                                {
                                    if(pawn.Kind!=WorldPawnKind.Farmer)continue;
                                    world.PawnPosition(pawn,view.SoundTime,out float x,out float y);
                                    if(Math.Abs(x-xy[2*i])+Math.Abs(y-xy[2*i+1])>10)continue;
                                    Bark("farmer",pawn.Id,"empty",side,vol);break;
                                }
                        }
                    }
                    remaining[i]=left;
                }
            }
            Environment(hour);
            Settlements(now,fresh);
            ProductionSounds(fresh);
            Columns(now,fresh);
            if(!fresh && realm.AlertUntil>alert && realm.AlertUntil>realm.Time)Report("incoming",true);
            alert=realm.AlertUntil;
            Score(hour,now,fresh);
            tick=realm.Time;firstRecruit=realm.NextPawnId;
        }

        void Report(string evt,bool urgent=false)
        {
            if(observer || !urgent && lastSync<nextReport)return;
            nextReport=lastSync+(urgent?4:2.5f);
            Soundscape.Say(ReportRole,0,evt);
        }

        void Environment(int hour)
        {
            float bed=view.SoundOverview?.14f:.32f;
            float pan;
            ambient=view.Surroundings(out pan);
            bool night=hour>=20||hour<5;
            if(night || hour<8)Soundscape.Loop(night?"night":"dawn",bed*.8f);
            if(!night || ambient!="plain")Soundscape.Loop(ambient,bed*(night?.58f:1),pan);
            string sky=weather switch{3=>"drizzle",4=>"rain",5=>"storm",6=>"fog",7=>"snow",_=>"wind"};
            Soundscape.Loop(sky,weather<=2?.08f+.035f*weather:bed,0,"weather");
            if(weather>=3&&weather<=5 && !view.SoundOverview)
            {
                string hit=ambient switch{"town" or "camp"=>"roof","forest"=>"leafrain",_=>"puddle"};
                Soundscape.Loop(hit,bed*.44f,pan,"weather");
                if(weather==5 && world.Time/16!=tick/16)Soundscape.Fx("thunder",.38f,pan,"weather");
            }
        }

        void Score(int hour,float now,bool fresh)
        {
            int ending=0;
            if(!observer && world.Empire && world.Local.Founded)
            {
                if(!world.Local.Active)ending=-1;
                else
                {
                    int contenders=0;
                    foreach(var power in world.Powers)if(power.Active&&!power.Minor)contenders++;
                    if(contenders==1)ending=1;
                }
            }
            if(!fresh && ending<0 && winning==0)Soundscape.Sting(14);
            winning=ending;
            if(!fresh && world.CalendarSeconds/3600%24==18 && (world.CalendarSeconds-60*(world.Time-tick))/3600%24!=18)Soundscape.Sting(3);
            int score=ending>0?12:ending<0?6:now<siegeUntil?11:fighting>=30?10:fighting>0?9:
                view.SoundOverview?2:moving>=10?8:hour>=20||hour<5?6:weather>=2&&weather<=5?7:
                hour<8?3:ambient=="farm" || (world.CalendarSeconds/14400)%2==0?5:4;
            if(!fresh && score==8 && priorScore!=8 && moving>=31)Soundscape.Sting(6);
            if(!fresh && score!=priorScore)
            {
                if(score==8)Bark("group",0,moving>=31?"rally":"march",marchPan,marchVolume);
                if(score==9||score==10||score==11)Bark("group",0,score==9?"fight":"attack",battlePan,battleVolume);
            }
            priorScore=score;
            Soundscape.Score(score);
        }

        void Settlements(float now,bool fresh)
        {
            active.Clear();
            if(world.DirectControl && world.Buildings!=null)foreach(var b in world.Buildings)TrackSite(b,true,now,fresh);
            for(int i=0;i<world.Powers.Count;i++)
            {
                var p=world.Powers[i];
                if(!p.Active || p.Town==null || i==world.Player && world.DirectControl)continue;
                foreach(var b in p.Town)TrackSite(b,false,now,fresh);
            }
            retired.Clear();
            foreach(var pair in buildings)
            {
                var b=pair.Key;
                if(active.Contains(b))continue;
                retired.Add(b);
                if(fresh||pair.Value.ready)continue;
                float gain=view.Audible(b.X,b.Y,out float side);
                // Single-worker clearance is removed in the same simulation tick as completion.
                if(RealmState.IsClearing(b.Kind)&&b.ClearDue==0 && pair.Value.clearing)
                {
                    if(gain>0)
                    {
                        Soundscape.Fx(pair.Value.kind==1?"fell":pair.Value.kind==2?"rubble":"workdone",gain*.74f,side,"work");
                        if(b.Worker>=0)Bark("farmer",b.Worker,"done",side,gain);
                    }
                }
                else if(b.Kind=="base"&&world.Local.Founded&&b.Due<=world.Time)
                {
                    if(gain>0)Soundscape.Fx("built",gain*.83f,side,"build");
                    Report("built");
                }
                else if(gain>0&&b.Due>world.Time)Soundscape.Fx("cancelbuild",gain*.55f,side,"build");
            }
            foreach(var b in retired)buildings.Remove(b);
        }

        void TrackSite(WorldBuilding b,bool local,float now,bool fresh)
        {
            active.Add(b);
            bool seen=buildings.TryGetValue(b,out var old);
            var state=old;
            float gain=view.Audible(b.X,b.Y,out float side);
            if(!seen && b.ClearDue>0 && b.Objects!=null && b.Objects.Count>0)
            {
                float size=world.ObjectSize(b.Objects[0]);
                state.kind=size>0?1:size<0?2:0;
            }
            if(!fresh && seen)
            {
                if(!old.ready&&b.Ready)
                {
                    if(gain>0)Soundscape.Fx("built",gain*.8f,side,"build");
                    if(local)Report("built");
                }
                if(old.health>b.Health)
                {
                    if(gain>0)
                    {
                        string hit=b.Health<=0?"collapse":b.Health<=50?"crack":b.Kind=="wall"?"stonehit":"woodhit";
                        Soundscape.Fx(hit,gain*.82f,side);
                    if(b.Health<60) Soundscape.Fx("crack",gain*.52f,side,"build");
                    }
                    if(local||gain>.15f)siegeUntil=now+1;
                    if(local)Report(b.Health<=0?"lost":"fight");
                }
            }
            if(gain>.03f && b.Health>0)
            {
                if(b.Health<=30)Soundscape.Loop("fire",gain*.37f,side,"build");
                if(!b.Ready)
                {
                    bool preparing=b.ClearDue>0;
                    if(!preparing && (!seen&&!fresh || old.clearing))
                        Soundscape.Fx("foundation",gain*.7f,side,"build");
                    if(now>=state.next && b.Kind!="single" && b.Automatic)
                    {
                        state.next=now+.75f+Math.Abs(b.Id%9)*.083f;
                        long remaining=b.Due-world.Time;
                        string tool=preparing?(state.kind==1?"chop":state.kind==2?"mine":"weed"):
                            remaining<=3?"tile":remaining<=7?"beam":remaining>=16?"foundation":
                            (world.Time+b.Id)%2==0?"hammer":"saw";
                        if(seen && (remaining<16||preparing))Soundscape.Fx(tool,gain*.45f,side,preparing?"work":"build");
                    }
                }
                else
                {
                    if(b.Kind=="farm")Soundscape.Loop("farm",gain*.23f,side,"build");
                    if(b.Kind=="house")Soundscape.Loop("town",gain*.17f,side,"build");
                    if(b.Kind=="camp")Soundscape.Loop("camp",gain*.21f,side,"build");
                    if(now>=state.next)
                    {
                        state.next=now+6+Math.Abs(b.Id%11);
                        string sound=b.Kind switch{"market"=>"coin","clinic"=>"mortar","farm"=>"mill","tower"=>"rig","gate"=>"beam",_=>null};
                        if(seen && sound!=null)Soundscape.Fx(sound,gain*.17f,side,"build");
                    }
                }
            }
            state.ready=b.Ready;state.health=b.Health;state.clearing=b.ClearDue>0;
            buildings[b]=state;
        }

        void ProductionSounds(bool fresh)
        {
            training.Clear();
            if(world.Orders!=null)foreach(var order in world.Orders)training.Add(order);
            completed.Clear();
            foreach(var pair in orders)
            {
                var o=pair.Key;
                var old=pair.Value;
                bool queued=training.Contains(o);
                if(!queued)completed.Add(o);
                bool done=old.count>o.Count && old.next<=world.Time && old.next>tick;
                if(fresh||!world.Powers[o.Side].Active || !queued&&!done)continue;
                bool local=o.Side==world.Player && !observer;
                var realmPower=world.Powers[o.Side];
                int x=realmPower.HomeX,y=realmPower.HomeY;
                var list=o.Side==world.Player && world.DirectControl?world.Buildings:realmPower.Town;
                if(o.Facility>=0 && list!=null)
                    foreach(var b in list)if(b.Id==o.Facility){x=b.X;y=b.Y;break;}
                float gain=view.Audible(x,y,out float side);
                if(done)
                {
                    if(local)Report("trained");
                    if(gain>.02f)
                    {
                        Soundscape.Fx(o.Unit==3?"rider":o.Unit==4?"gear":o.Unit==RealmState.FarmerUnit?"deploy":"trained",gain*.69f,side,"build");
                        if(o.Unit<RealmState.FarmerUnit)
                        {
                            int id=o.Facility;
                            string role=RealmState.Units[o.Unit];
                            if(o.Side==world.Player&&world.DirectControl)
                                foreach(var newPawn in world.Pawns)
                                    if(newPawn.Id>=firstRecruit && newPawn.Troop==role){id=newPawn.Id;break;}
                            Bark(role,id,"train",side,gain);
                        }
                    }
                }
                if(!queued||gain<=.04f||o.Next-world.Time>o.Duration)continue;
                if(o.Unit<4)Soundscape.Loop("drill",gain*.27f,side,"build");
                else if(tick!=world.Time && world.Time%3==1)
                    Soundscape.Fx(o.Unit==5?"mortar":o.Unit==RealmState.FarmerUnit?"haul":"forge",gain*.38f,side,"build");
            }
            foreach(var o in completed)orders.Remove(o);
            foreach(var o in training)orders[o]=new OrderState{count=o.Count,next=o.Next};
        }

        void Columns(float now,bool fresh)
        {
            advancing.Clear();
            if(world.Pawns!=null&&!view.SoundOverview)
                foreach(var p in world.Pawns)
                {
                    if(p.Kind!=WorldPawnKind.Army || p.Arrives<=view.SoundTime || p.Started>view.SoundTime)continue;
                    world.PawnPosition(p,view.SoundTime,out float x,out float y);
                    CountMarch(Math.Max(1,p.Soldiers),x,y);
                }
            foreach(var job in world.Jobs)
            {
                if(job.Kind!="move"&&job.Kind!="deploy")continue;
                advancing.Add(job);
                bool seen=columns.TryGetValue(job,out var old);
                world.FieldPosition(job,view.SoundTime,out float x,out float y);
                float gain=view.Audible(x,y,out float pan);
                var target=world.Cells[job.Next];
                bool home=target.Id==world.Local.Capital && !observer && job.Side!=world.Player;
                bool related=home||job.Side==world.Player&&!observer;
                if(job.ContactTime>0)
                {
                    if(related||gain>.08f)
                    {
                        fighting+=job.Number+target.Garrison;
                        if(target.Capital)siegeUntil=now+1;
                        if(seen && old.contact==0 && home)Report("alert",true);
                    }
                    if(gain>battleVolume){battleVolume=gain;battlePan=pan;}
                }
                else if(job.Due>view.SoundTime)CountMarch(job.Number,x,y);
                if(!fresh && seen && old.number>job.Number && gain>.04f)
                {
                    string role=RealmState.MarchKind(job,0);
                    Soundscape.Fx(role=="guard"?"shieldhit":role=="cavalry"?"metalhit":"clothhit",gain*.62f,pan);
                    Bark(role,job.Side,"hurt",pan,gain);
                    if(job.ContactTime==0)TowerShot(job);
                }
                columns[job]=new Column{number=job.Number,contact=job.ContactTime};
            }
            ended.Clear();
            foreach(var pair in columns)
            {
                var job=pair.Key;
                if(advancing.Contains(job))continue;
                ended.Add(job);
                if(fresh || job.Kind!="move")continue;
                var cell=world.Cells[job.To];
                if(job.Number<=0 && pair.Value.number>0 && job.ContactTime==0)TowerShot(job);
                if(job.ContactTime<=0)continue;
                float gain=view.Audible(cell.X,cell.Y,out float pan);
                if(gain>.05f)
                {
                    Soundscape.Fx("metalhit",gain*.56f,pan);
                    if(job.Number<=0)Bark(RealmState.MarchKind(job,0),job.Side,"death",pan,gain);
                    else if(cell.Owner==job.Side)Bark("group",0,"victory",pan,gain);
                }
                if(!observer && cell.Owner==job.Side)
                {
                    if(job.Side==world.Player){Report("capture");Soundscape.Sting(12);}
                    else if(job.Engaged==world.Player){Report("lost");Soundscape.Sting(14);}
                }
                else if(!observer && job.Engaged==world.Player && cell.Capital)Soundscape.Sting(11);
                else if(!observer && job.Side==world.Player)Soundscape.Sting(13);
            }
            foreach(var job in ended)columns.Remove(job);
            if(moving>=4)
            {
                float gain=marchVolume*Mathf.Min(.65f,.1f+.042f*Mathf.Sqrt(moving));
                Soundscape.Loop("march",gain,marchPan,"march");
                if(moving>=31)Soundscape.Loop("flag",gain*.5f,marchPan,"march");
                if(moving>=81)Soundscape.Loop("charge",gain*.42f,marchPan,"march");
            }
            if(battleVolume>.03f)Soundscape.Loop("clash",battleVolume*(fighting>=30?.59f:.32f),battlePan,"combat");
        }

        void TowerShot(RealmJob job)
        {
            var site=world.Cells[job.To];
            if(!site.Capital || site.Owner<0 || job.Next!=job.To || site.Owner==job.Side)return;
            var list=site.Owner==world.Player&&world.DirectControl?world.Buildings:world.Powers[site.Owner].Town;
            if(list==null)return;
            world.FieldPosition(job,world.Time,out float x,out float y);
            foreach(var b in list)
            {
                if(!b.Ready||b.Kind!="tower"||b.Health<=0||(x-b.X)*(x-b.X)+(y-b.Y)*(y-b.Y)>64)continue;
                float gain=view.Audible(b.X,b.Y,out float pan);
                if(gain>0)Soundscape.Fx("bow",.6f*gain,pan);
                break;
            }
        }

        void CountMarch(int n,float x,float y)
        {
            float gain=view.Audible(x,y,out float pan);
            if(gain<=.03f)return;
            moving+=n;
            if(gain>marchVolume){marchVolume=gain;marchPan=pan;}
        }

        // Owned by the rendered actor. Reset on entry into a view or a new animation;
        // the sound clock follows the exact normalized sample sent to the rig.
        internal struct Motion
        {
            public float phase,voice;
            public double at;
            public int generation;
            public string clip;
            public float x,y;
        }
        internal void Animate(ref Motion m,int id,string role,float x,float y,string clip,float phase,int work=-1,bool clearance=false,bool danger=false)
        {
            if(world==null || world.Paused)return;
            float now=Time.unscaledTime;
            // Slow GPU readback can take seconds while the simulation advances a fraction of a stride.
            bool first=m.clip==null || m.generation!=session || view.SoundTime<m.at || view.SoundTime-m.at>1.5;
            m.generation=session;
            bool change=first||clip!=m.clip;
            float old=m.phase;
            bool moved=x!=m.x||y!=m.y;
            bool walking=Walk(m.clip);
            m.x=x;m.y=y;m.phase=phase;m.at=view.SoundTime;m.clip=clip;
            if(first)m.voice=now+5+Math.Abs(id%11);
            if(!change && phase==old)return;
            float gain=view.Audible(x,y,out float pan,true);
            if(gain<=.02f)return;
            if(change)
            {
                if(!first && walking && !Walk(clip))
                {
                    if(role=="cavalry"||role=="breaker")Soundscape.Fx("brake",gain*.44f,pan,"march");
                    if(id>=0 && role!="farmer" && role!="scout" && clip=="Idle")Bark(role,id,"arrive",pan,gain);
                }
                if(!first && walking && work>=0 && role=="farmer")Bark(role,id,"resume",pan,gain);
                if(!first && danger)Bark(role,id,"spot",pan,gain);
                return;
            }
            if(Walk(clip))
            {
                if(!moved)return;
                if(clip=="Move"){Soundscape.Loop("cart",gain*.36f,pan,"march");return;}
                if(now<nextStep || !(Cross(old,phase,0)||Cross(old,phase,.5f)))return;
                nextStep=now+(moving>30?.11f:.044f);
                bool horse=clip=="Gallop";
                string floor=view.StepAt(x,y,weather);
                Soundscape.Fx(horse?"hoof":floor,gain*(horse?.59f:.39f),pan,"march");
                if(horse && floor!="grass")Soundscape.Fx(floor,gain*.21f,pan,"march");
                if(old>phase && (role=="guard"||role=="pike"||horse))
                    Soundscape.Fx(horse?"reins":"armor",gain*.16f,pan,"march");
                return;
            }
            if(work>=0)
            {
                if(now>=nextWork && (Cross(old,phase,.5f)||work==2&&Cross(old,phase,.9f)))
                {
                    nextWork=now+.09f;
                    string tool=clearance?(work==0?"weed":work==1?"chop":"mine"):work==0?"harvest":"coin";
                    Soundscape.Fx(tool,gain*.65f,pan,"work");
                }
                if(now>=m.voice && SoundPrefs.Enabled("idle"))
                {
                    m.voice=now+24;
                    Bark(role,id,clearance?(work==0?"grass":work==1?"tree":"stone"):work==0?"grain":"coin",pan,gain,chatter:true);
                }
                return;
            }
            if(clip=="Idle" || clip=="Rest" || clip=="Civil")
            {
                if(now>=m.voice)
                {
                    m.voice=now+23+Math.Abs(id%23);
                    if(SoundPrefs.Enabled("idle"))Bark(role,id,clip=="Civil"?"work":clip=="Rest"&&role=="farmer"?"rest":"idle",pan,gain*.67f,chatter:true);
                }
                return;
            }
            if(role=="farmer" || clip=="Build" || clip=="Hit" || clip=="Fall")return;
            if(now<nextAttack)return;
            if(Cross(old,phase,.18f) && (role=="bow"||role=="breaker"))
            {
                Soundscape.Fx(role=="bow"?"draw":"winch",gain*.42f,pan);
                nextAttack=now+.052f;
            }
            else if(Cross(old,phase,.55f))
            {
                string sound=role switch{
                    "pike" or "Guard"=>"pike","cavalry"=>"lance","bow" or "BanditArcher"=>"bow",
                    "breaker"=>"launch","medic"=>"heal",_=>"blade"
                };
                Soundscape.Fx(sound,gain*.71f,pan);
                if(sound=="blade" && Math.Abs(id)%3==0) Soundscape.Fx("parry",gain*.38f,pan);
                if(sound=="bow"||sound=="launch")Soundscape.Fx(sound=="bow"?"arrow":"rockfly",gain*.36f,pan);
                nextAttack=now+.074f;
                if(now>=m.voice)
                {
                    m.voice=now+11;
                    Bark(role,id,!string.IsNullOrEmpty(role)&&char.IsUpper(role[0])?"work":role is "medic" or "breaker"?"special":"fight",pan,gain);
                }
            }
        }
        static bool Walk(string clip)=>clip=="Walk"||clip=="Run"||clip=="Gallop"||clip=="Move";
        static bool Cross(float from,float to,float key)=>from>to ? key>from||key<=to : key>from&&key<=to;
        void Bark(string role,int id,string evt,float pan,float gain,bool chatter=false)
        {
            if(gain<.21f || Time.unscaledTime<nextBark || string.IsNullOrEmpty(role))return;
            nextBark=Time.unscaledTime+3.2f;
            Soundscape.Say(role,id,evt,pan,gain*.8f,chatter);
        }
    }
}
