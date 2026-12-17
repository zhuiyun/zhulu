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

        // Flight and hit feedback are cosmetic. Damage was resolved on the authoritative tick.
        private void Fire(SimUnit unit,Vector3 start,long now)
        {
            if (Catalog==null || unit.FiredAt<=0 || unit.FiredAt<=_visualTick || _visualTick<0 ||
                now-unit.FiredAt>3 || !Host.IsVisible(PlayerSide,unit.AttackPoint)) return;
            bool stone=unit.Kind=="breaker" || unit.Role==UnitRole.Boat;
            bool rifle=unit.Kind=="bow" && Host.State.Config.Era==Era.Industry;
            if (!stone && unit.Role!=UnitRole.Bow && !rifle) return;
            var prefab=stone ? Catalog.RockShot : Catalog.Arrow;
            if(rifle ? Catalog.Markers==null : prefab==null) return;
            Flight flight=null;
            foreach(var f in _flights)
                if(!f.Flying && f.Stone==stone && (f.Trace!=null)==rifle) { flight=f; break; }
            if (flight==null)
            {
                // Budget applies only to short-lived visual effects, never to deployed units.
                if (_flights.Count>=(_detail==1 ? 40 : _detail==2 ? 90 : 160)) return;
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
                _flights.Add(flight);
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

        private void AnimateEffects(float dt,bool strategic)
        {
            foreach(var f in _flights)
            {
                if(!f.Flying) continue;
                f.Age+=dt;
                float t=f.Age/f.Duration;
                if(t>=1 || strategic)
                {
                    f.Flying=false;
                    f.Model.SetActive(false);
                    continue;
                }
                if(t<0) continue;
                Vector3 flight=Vector3.Lerp(f.Start,f.End,t)+Vector3.up*(4*f.Arc*t*(1-t));
                bool visible=Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(flight));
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
                if(strategic || _falling[i].Fall(dt))
                {
                    Destroy(_falling[i].gameObject);
                    _falling.RemoveAt(i);
                }
        }
    }
}
