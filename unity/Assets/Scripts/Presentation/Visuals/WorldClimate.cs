using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        void DrawTowns()
        {
            // An outlying building can still be visible after its capital leaves the viewport.
            foreach(var f in _realm.Powers)
            {
                if(!f.Active || f.Town==null || !Exists(f.Capital) || !InSight(f.Capital)) continue;
                var c=_realm.Cells[f.Capital];
                if(Founder(c)!=f || (c.Owner==_realm.Player && _realm.DirectControl)) continue;
                if(!IsHome(c)&&c.ResourceXY!=null)
                    for(int j=0;j<3;j++)
                    {
                        int x=c.ResourceXY[j*2],y=c.ResourceXY[j*2+1];
                        if(Bearing.NearView(_requested,x,y) && _realm.GatherLeftAt(c.Id,j)>0&&_art.ReadyAt(x,y))
                            Instance(Resources3D[j],new Vector3(x,Height(x,y,0),-y),DepositScale(j,LocalScale,_art.Campaign),0);
                    }
                foreach(var b in f.Town)
                {
                    if(b.Health<=0||b.ClearDue>0||RealmState.IsClearing(b.Kind))continue;
                    if(!Bearing.NearView(_requested,b.X,b.Y))continue;
                    float h=Height(b.X,b.Y,0);
                    if(!OnScreen(ScreenPoint(Project(new Vector2(b.X,b.Y),h)),Mathf.Max(80,7*_scale)))continue;
                    float progress=b.Ready?1:Mathf.Lerp(.32f,.98f,Mathf.Clamp01(1-(float)(b.Due-_clock)/20));
                    int before=_used;
                    Instance(BuildingModel(b.Kind),new Vector3(b.X,h,-b.Y),BuildingScale(b.Kind)*progress,b.Facing,true);
                    if(_used>before && b.Ready && b.Kind!="base" && c.Owner!=_realm.Player && _realm.DirectControl)
                        _enemyBuildings.Add((BuildingHit(b.Id,_instances[_used-1]),c.Owner));
                    else if(_used>before && _realm.WatchWorld)
                        _siteHits.Add(BuildingHit(c.Id,_instances[_used-1]));
                }
            }
        }

        static readonly Color[] Clouds={
            Color.clear,new Color(.66f,.78f,.9f,.055f),new Color(.31f,.39f,.52f,.14f),
            new Color(.20f,.36f,.58f,.14f),new Color(.15f,.24f,.41f,.23f),
            new Color(.17f,.19f,.36f,.28f),new Color(.78f,.86f,.89f,.31f),new Color(.9f,.96f,1,.19f)};
        void Lantern(float x,float y,float night)
        {
            var p=ScreenPoint(Project(new Vector2(x,y),Height(x,y,0)+.8f));
            if(!OnScreen(p,16))return;
            float r=Mathf.Clamp(_scale*.25f,2,7);
            Circle(p,r*2.4f,new Color(1,.53f,.08f,.17f*night),0);
            Circle(p,r,new Color(1,.81f,.32f,.93f*night),0);
        }
        void DrawSky(Vector2 size)
        {
            double now=_clock;
            float hour=(float)((7+now/60)%24);
            float sun=Mathf.Sin((hour-6)*Mathf.PI/12);
            float night=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.3f,.32f,sun));
            Rect frame=new Rect(Vector2.zero,size);
            // The night, sunset and cloud tints composite in sequence. At
            // ground level the view crosses less haze than the whole atlas.
            // Keep the lighting readable on armour and pavement at dusk.
            float close=Overview?0:Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,32,_scale*LocalScale));
            Paint(frame,new Color(.06f,.11f,.32f,night*(.54f-.18f*close)));
            Paint(frame,new Color(1,.49f,.1f,(.16f-.09f*close)*Mathf.Clamp01(1-Mathf.Abs(sun)*3)));
            int current=_realm.WeatherAt((long)now),last=_realm.WeatherAt(Math.Max(0,(long)now-240));
            float t=Mathf.SmoothStep(0,1,(float)(now%240)/12f);
            var clouds=Color.Lerp(Clouds[last],Clouds[current],t);
            clouds.a*=1-.35f*close;
            Paint(frame,clouds);
            if(!Overview&&night>.02f&&_scale>2)
            {
                int lanterns=0;
                bool HasLamp(string kind)=>kind!="wall"&&kind!="stakes"&&kind!="trap"&&kind!="farm"&&!RealmState.IsClearing(kind);
                foreach(var c in _window)
                {
                    if(lanterns>=28)break;
                    var f=Founder(c);if(f==null)continue;
                    if(Bearing.NearView(_requested,f.HomeX,f.HomeY))
                    { Lantern(f.HomeX-1.6f,f.HomeY+6,night);Lantern(f.HomeX+1.6f,f.HomeY+6,night);lanterns+=2; }
                    if(f.Town!=null)foreach(var b in f.Town)
                    {
                        if(lanterns>=28)break;
                        if(!b.Ready||!HasLamp(b.Kind)||!Bearing.NearView(_requested,b.X,b.Y))continue;
                        Lantern(b.X,b.Y+1,night);lanterns++;
                    }
                }
                foreach(var b in _realm.Buildings)
                {
                    if(lanterns>=28)break;
                    if(!b.Ready||!HasLamp(b.Kind)||!Bearing.NearView(_requested,b.X,b.Y))continue;
                    Lantern(b.X,b.Y+1,night);lanterns++;
                }
            }
            if(!Overview)
            {
                if(last!=current)Precipitation(size,last,1-t,now);
                Precipitation(size,current,last==current?1:t,now);
            }
        }
        static void Precipitation(Vector2 size,int kind,float alpha,double now)
        {
            if(alpha<=0||kind<3||kind==6)return;
            bool snow=kind==7;
            float time=(float)(now%3600);
            int count=kind==3?34:snow?58:86;
            for(int i=0;i<count;i++)
            {
                float x=Mathf.Repeat(i*.618034f-time*(snow?.026f:.11f)+.018f*Mathf.Sin(i+time),1)*size.x;
                float y=Mathf.Repeat(i*.381f+i*i*.0297f+time*(snow?.12f:.94f)*(1+i%5*.07f),1)*size.y;
                if(snow) Circle(new Vector2(x,y),1.4f+i%3*.5f,new Color(.96f,.98f,1,.76f*alpha),0);
                else Line(new Vector2(x,y),new Vector2(x-3,y+11+i%6),1.2f,new Color(.79f,.91f,1,.49f*alpha));
            }
            if(kind==5&&time%16<.35f)Paint(new Rect(Vector2.zero,size),new Color(.87f,.92f,1,.22f*alpha*(1-time%16/.35f)));
        }
    }
}
