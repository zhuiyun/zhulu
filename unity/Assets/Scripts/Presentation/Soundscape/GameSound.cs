using UnityEngine;
using Zhulu.Simulation;
using System;
namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        Soundscape soundscape;
        partial void Impact(Vector3 end,bool stone)
        {
            if(!IsPlaying || Paused || CameraController==null)return;
            var offset=end-CameraController.Pivot;
            if(offset.sqrMagnitude>576)return;
            var point=TerrainMeshBuilder.WorldToSim(end);
            string key=Host.Map.TerrainAt(point.X,point.Y,Host.State.Tick)==TerrainType.Ford?"waterhit":"groundhit";
            foreach(var b in Host.State.Buildings)
                if(b.Kind!="trap" && Vec2.Distance(b.Pos,point)<1.5)
                {key=b.Kind is "base" or "wall" or "tower"?"stonehit":"woodhit";break;}
            if(key=="groundhit")
                foreach(var u in Host.State.Units)
                    if(Vec2.Distance(u.Pos,point)<.8 && (SpectatorOmniscient||Host.IsVisible(PlayerSide,u.Pos)))
                    {key=u.Kind=="guard"?"shieldhit":u.Role==UnitRole.Cavalry?"metalhit":"clothhit";break;}
            float pan=Vector3.Dot(offset,CameraController.transform.right)/18;
            Soundscape.Fx(key,(stone?.9f:.58f)/(1+offset.magnitude*.11f),pan);
        }
        partial void StartSoundscape()
        {
            soundscape=gameObject.AddComponent<Soundscape>();
        }
        partial void MixSoundscape(bool activeBattle)
        {
            bool onMap=_page==Page.World && !Paused && !_background && _realm!=null && !_realm.InBattle;
            int track=_page switch
            {
                Page.Home or Page.Setup or Page.WorldSetup or Page.Watch or Page.Network or Page.Lobby=>1,
                Page.Sound when !InRealm && Host==null=>1,
                Page.Result when Host!=null && !IsSpectating && Host.State.Winner==PlayerSide=>12,
                _=>activeBattle?-1:0
            };
            soundscape.Scene(onMap?_realm:null,onMap?_worldView:null,track);
        }
    }

    public sealed partial class BattleAudio
    {
        partial void ApplySettings()
        {
            if(!Soundscape.Active)return;
            _wind.volume=_water.volume=_score.volume=0;
            if(SoundPrefs.Enabled("mute"))
                _voice.volume=_effects.volume=_steps.volume=_work.volume=_weapons.volume=0;
        }
        static string RoleFor(SimState s, SimUnit u)
        {
            if(u.Neutral!=NeutralRole.None)return u.Neutral.ToString();
            string kind=FordEconomySim.GetCard(s,u.Kind)?.BaseKind;
            if(kind is "guard" or "bow" or "cavalry" or "ram" or "breaker" or "medic" or "pike" or "farmer")return kind;
            return u.Role switch{UnitRole.Bow=>"bow",UnitRole.Cavalry=>"cavalry",UnitRole.Builder=>"farmer",UnitRole.Cart=>"breaker",_=>"guard"};
        }
        partial void UnitReply(SimState state,int side,SimCommand command,ref bool handled)
        {
            if(!Soundscape.Active)return;
            handled=true;
            foreach(var u in state.Units)
            {
                if(u.Side!=side||u.Id!=command.UnitIds[0])continue;
                string evt=command.Type switch{CommandType.Patrol=>"patrol",CommandType.Focus or CommandType.Advance=>"attack",
                    CommandType.Return=>"retreat",CommandType.Stop=>"select",_=>"move"};
                Soundscape.Say(RoleFor(state,u),u.Id,evt);
                break;
            }
            Soundscape.Fx("order",.5f,0,"ui");
        }
        partial void NewCue(string code,bool spectating,ref bool handled)
        {
            if(!Soundscape.Active)return;
            handled=true;
            if(!spectating && code is ("alert" or "incoming" or "fight" or "lost" or "capture" or "built" or "trained"))
                Soundscape.Say("announcer",0,code);
            if(code=="victory"||code=="defeat"||code=="draw")
            {Soundscape.Sting(code=="victory"?16:code=="defeat"?13:15);return;}
            string fx=code switch{
                "lost"=>"collapse","warning" or "incoming" or "alert"=>"alert","built" or "trained" or "group" or "select" or "order"=>code,
                "reject" or "blocked"=>"reject","fight"=>"rush","hunger" or "shortage"=>"shortage",_=>"confirm"};
            Soundscape.Fx(fx,.7f,0,fx=="collapse"||fx=="rush"?"combat":"ui");
        }
        partial void MixNewField(SimState state,SimUnit moving,SimUnit strike,SimBuilding building,
            bool contact,bool danger,Vec2 center,float time,ref bool handled)
        {
            if(!Soundscape.Active)return;
            float Pan(Vec2 p)=>Mathf.Clamp((float)(p.X-center.X)/24,-.9f,.9f);
            float Gain(Vec2 p)=>(float)(.8/(1+Vec2.Distance(center,p)*.12));
            if(!handled)
            {
                handled=true;
                if(strike==null)return;
                string kind=RoleFor(state,strike);
                string key=kind switch{"breaker"=>"launch","ram"=>"ram","cavalry"=>"lance","bow" or "BanditArcher"=>"bow",
                    "medic"=>"heal","pike" or "Guard"=>"pike",_=>"blade"};
                Soundscape.Fx(key,Gain(strike.Pos),Pan(strike.Pos));
                if(key=="launch"||key=="bow")Soundscape.Fx(key=="launch"?"rockfly":"arrow",Gain(strike.Pos)*.7f,Pan(strike.Pos));
                if(key=="ram")Soundscape.Fx("crack",Gain(strike.Pos)*.55f,Pan(strike.Pos));
                if(strike.Id%5==0)Soundscape.Say(kind,strike.Id,kind.Length>0&&char.IsUpper(kind[0])?"work":"fight",Pan(strike.Pos),Gain(strike.Pos));
                _nextImpact=time+(key=="launch"?.4f:.13f);
                return;
            }
            Soundscape.Score(danger?11:contact?(state.Units.Count>=60?10:9):moving!=null?8:2);
            Soundscape.Loop("wind",.14f);
            if(_waterLevel>0)Soundscape.Loop("river",_waterLevel);
            if(contact)Soundscape.Loop("clash",.25f,0,"combat");
            if(moving!=null&&time>=_nextStep)
            {
                string step=moving.Role switch{UnitRole.Cavalry=>"hoof",UnitRole.Cart=>"cart",_=>"dirt"};
                if(step=="cart")Soundscape.Loop(step,Gain(moving.Pos),Pan(moving.Pos),"march");
                else Soundscape.Fx(step,Gain(moving.Pos),Pan(moving.Pos),"march");
                _nextStep=time+(step=="hoof"?.22f:.32f);
            }
            if(building!=null&&time>=_nextBuild)
            {
                Soundscape.Fx("hammer",Gain(building.Pos),Pan(building.Pos),"build");
                _nextBuild=time+.85f;
            }
        }
    }
}
