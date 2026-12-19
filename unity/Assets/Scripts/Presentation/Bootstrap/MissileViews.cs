using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private sealed class Flight
        {
            internal GameObject Model;
            internal Vector3 Start, End;
            internal float Duration, Age, Arc;
            internal bool Stone, Flying;
            internal LineRenderer Trace;
        }
        private readonly List<Flight> _flights=new List<Flight>();
        private readonly List<UnitVisualActor> _falling=new List<UnitVisualActor>();
        private int FlightLimit => _detail==1 ? 40 : _detail==2 ? 90 : 160;

        private void ResetViewEffects()
        {
            foreach(var flight in _flights)
            {
                flight.Flying=false;
                flight.Model.SetActive(false);
            }
            foreach(var actor in _actors.Values) actor.CancelFlight();
            foreach(var actor in _falling)
            {
                actor.gameObject.SetActive(false);
                Destroy(actor.gameObject);
            }
            _falling.Clear();
        }

        // Flight and hit feedback are cosmetic. Damage was resolved on the authoritative tick.
        private void Fire(SimUnit unit,Vector3 start,long now)
        {
            if (Catalog==null || unit.FiredAt<=0 || unit.FiredAt<=_visualTick || _visualTick<0 ||
                now-unit.FiredAt>3 || (!SpectatorOmniscient && !Host.IsVisible(PlayerSide,unit.AttackPoint))) return;
            bool stone=unit.Kind=="breaker" || unit.Role==UnitRole.Boat;
            bool rifle=unit.Kind=="bow" && Host.State.Config.Era==Era.Industry;
            if (!stone && unit.Role!=UnitRole.Bow && !rifle) return;
            // Remote projections already remove shots revealing a hidden trap.
            if(IsLocalSpectator)
                foreach(var building in Host.State.Buildings)
                    if(building.Kind=="trap" && building.Pos.Equals(unit.AttackPoint)) return;
            var prefab=stone ? Catalog.RockShot : Catalog.Arrow;
            if(rifle ? Catalog.Markers==null : prefab==null) return;
            Flight flight=null;
            int spare=-1;
            for(int i=0;i<_flights.Count;i++)
            {
                var f=_flights[i];
                if(f.Flying) continue; // Includes shots waiting for the arm to release.
                if(f.Stone==stone && (f.Trace!=null)==rifle) { flight=f; break; }
                spare=i;
            }
            if (flight==null)
            {
                // Keep a shared budget. A previous volley of arrows must not
                // permanently reserve every slot when a catapult fires later.
                bool full=_flights.Count>=FlightLimit;
                if(full && spare<0) return;
                if(rifle)
                {
                    var flash=new GameObject("Rifle tracer");
                    flash.transform.SetParent(_scene.transform,false);
                    var trace=flash.AddComponent<LineRenderer>();
                    trace.sharedMaterial=Catalog.Markers;
                    trace.useWorldSpace=true;
                    trace.positionCount=2;
                    trace.startWidth=.025f;
                    trace.endWidth=.085f;
                    trace.startColor=new Color(1,.42f,.04f,.12f);
                    trace.endColor=new Color(1,.86f,.46f,1);
                    flight=new Flight { Model=flash,Trace=trace };
                }
                else
                {
                    var model=Instantiate(prefab,_scene.transform,false);
                    EnvironmentPropPlacer.NormalizeScale(model,stone ? .65f : 1.12f);
                    flight=new Flight { Model=model,Stone=stone };
                }
                if(full)
                {
                    Destroy(_flights[spare].Model);
                    _flights[spare]=flight;
                }
                else _flights.Add(flight);
            }
            // A crewed catapult or ballista already animates a local round.
            // Let its arm reach release before handing off to this pooled flight.
            float delay=_actors.TryGetValue(unit.Id,out var actor) ? actor.PrepareMissile(unit,ref start) : 0;
            flight.Start=delay>0 ? start : start+Vector3.up*(stone ? 2.6f : 1.44f);
            flight.End=TerrainMeshBuilder.SimToWorld(Host.Map,unit.AttackPoint,now,.92f);
            float distance=Vector3.Distance(flight.Start,flight.End);
            flight.Arc=rifle ? 0 : distance*(stone ? .32f : unit.Kind=="crossbow" ? .04f : .13f);
            flight.Duration=rifle ? .115f : Mathf.Clamp(distance/(stone ? 25 : 44),.085f,.72f);
            flight.Age=delay>0 ? Mathf.Min(0,(float)((now-unit.FiredAt)*FordGameHost.StepSeconds)-delay) : 0;
            flight.Flying=true;
            flight.Model.transform.position=flight.Start;
            flight.Model.SetActive(flight.Age>=0);
        }

        partial void Impact(Vector3 end,bool stone);
        private void AnimateEffects(float dt,bool strategic)
        {
            // The player may lower the detail setting during a battle.
            for(int i=_flights.Count-1;i>=FlightLimit;i--)
            {
                _flights[i].Model.SetActive(false);
                Destroy(_flights[i].Model);
                _flights.RemoveAt(i);
            }
            foreach(var f in _flights)
            {
                if(!f.Flying) continue;
                f.Age+=dt;
                float t=f.Age/f.Duration;
                if(t>=1 || strategic || (IsSpectating && !SpectatorOmniscient &&
                    !Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(f.End))))
                {
                    if(t>=1 && !strategic && (SpectatorOmniscient || Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(f.End))))
                        Impact(f.End,f.Stone);
                    f.Flying=false;
                    f.Model.SetActive(false);
                    continue;
                }
                if(t<0) continue;
                Vector3 flight=Vector3.Lerp(f.Start,f.End,t)+Vector3.up*(4*f.Arc*t*(1-t));
                bool visible=SpectatorOmniscient || Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(flight));
                if(visible!=f.Model.activeSelf) f.Model.SetActive(visible);
                f.Model.transform.position=flight;
                if(f.Trace!=null)
                {
                    f.Trace.SetPosition(0,Vector3.Lerp(f.Start,f.End,Mathf.Max(0,t-.21f)));
                    f.Trace.SetPosition(1,flight);
                }
                else if(!f.Stone) f.Model.transform.rotation=Quaternion.FromToRotation(Vector3.up,
                    f.End-f.Start+Vector3.up*(4*f.Arc*(1-2*t)));
            }
            for(int i=_falling.Count-1;i>=0;i--)
                if(strategic || (IsSpectating && !SpectatorOmniscient &&
                    !Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(_falling[i].gameObject.transform.position))) ||
                    _falling[i].Fall(dt))
                {
                    Destroy(_falling[i].gameObject);
                    _falling.RemoveAt(i);
                }
        }
    }
}
