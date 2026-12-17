using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// The daylight and weather depend only on the match clock and map seed.
    /// Rain is cosmetic. Visibility in the simulation always wins.
    /// </summary>
    public sealed class ZhuluAtmosphereRig : MonoBehaviour
    {
        public Light SunLight;
        private Vector3 _sunAngle;
        private Color _sunDay, _fogDay;
        private float _lightDay;
        public int Detail=2;
        private bool _dry, _snow;
        private long _lastTick;
        private ParticleSystem _rain;

        public void WeatherLayer(Transform parent,Material mist)
        {
            _rain=null;
            if(mist==null || _dry) return;
            var go=new GameObject("江南细雨");
            go.transform.SetParent(parent,false);
            go.transform.rotation=Quaternion.Euler(90,0,0);
            _rain=go.AddComponent<ParticleSystem>();
            _rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=_rain.main;
            main.playOnAwake=false;
            main.startLifetime=_snow ? 3.6f : .86f;
            main.startSpeed=_snow ? 5.6f : 23;
            main.startSize=_snow ? .16f : .085f;
            main.maxParticles=420;
            main.startColor=new Color(.76f,.91f,1,.46f);
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var area=_rain.shape;
            area.shapeType=ParticleSystemShapeType.Box;
            area.scale=new Vector3(58,54,.05f);
            var renderer=go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=mist;
            renderer.renderMode=_snow ? ParticleSystemRenderMode.Billboard : ParticleSystemRenderMode.Stretch;
            renderer.velocityScale=.027f;
        }

        public void FollowClock(long tick,uint seed,Vector3 center)
        {
            if(_rain!=null) _rain.transform.position=center+Vector3.up*18;
            if(tick==_lastTick || SunLight==null) return;
            _lastTick=tick;
            float phase=(tick%7200)*(2*Mathf.PI/7200f);
            float altitude=Mathf.Cos(phase);
            float day=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.48f,.47f,altitude));
            float dusk=1-Mathf.SmoothStep(0,1,Mathf.Abs(altitude)*2.8f);
            uint period=(uint)(tick/1200);
            uint coin=unchecked((period+seed)*2654435761u);
            float age=tick%1200;
            float rain=!_dry && period>0 && (coin>>29)<3 ? Mathf.SmoothStep(0,1,Mathf.Min(age,1200-age)/110f) : 0;
            Color light=Color.Lerp(new Color(.42f,.63f,1),_sunDay,day);
            light=Color.Lerp(light,new Color(1,.59f,.32f),dusk);
            SunLight.color=Color.Lerp(light,new Color(.61f,.79f,1),.42f*rain);
            SunLight.intensity=Mathf.Lerp(.79f,_lightDay,day)*(1-.15f*rain);
            SunLight.shadowStrength=(.28f+.3f*day)*(1-.58f*rain);
            SunLight.transform.rotation=Quaternion.Euler(_sunAngle.x*(.72f+.28f*Mathf.Abs(altitude)),_sunAngle.y+Mathf.Sin(phase)*38,0);
            RenderSettings.fogColor=Color.Lerp(Color.Lerp(new Color(.14f,.22f,.36f),_fogDay,day),new Color(.83f,.53f,.35f),dusk*.6f);
            bool fog=FordGameHost.HeavyFog(tick,seed);
            RenderSettings.fogStartDistance=fog ? 46 : 75-32*rain;
            RenderSettings.fogEndDistance=fog ? 162 : 245;
            SunLight.shadows=Detail==1 ? LightShadows.None : Detail==2 ? LightShadows.Hard : LightShadows.Soft;
            if(_rain==null) return;
            if(rain<=0)
            {
                if(_rain.isPlaying) _rain.Stop();
                return;
            }
            var emission=_rain.emission;
            emission.rateOverTime=(_snow ? 100 : 420)*rain*(Detail==1 ? .2f : Detail==2 ? .55f : 1f);
            if(!_rain.isPlaying) _rain.Play();
        }

        public void ApplyBiome(MapKind map, Era era)
        {
            if (SunLight == null)
            {
                SunLight = FindFirstObjectByType<Light>();
                if (SunLight == null)
                {
                    var go = new GameObject("SunLight");
                    SunLight = go.AddComponent<Light>();
                    SunLight.type = LightType.Directional;
                }
            }

            SunLight.shadows = LightShadows.Soft;
            SunLight.shadowStrength = 0.72f;
            SunLight.shadowBias = 0.03f;
            SunLight.shadowNormalBias = 0.25f;

            Color sunColor, skyAmb, equatorAmb, groundAmb, fogColor;
            Vector3 euler;

            switch (map)
            {
                case MapKind.Qishan:
                case MapKind.Ridge:
                case MapKind.Plateau:
                    sunColor = new Color(1.00f, 0.90f, 0.76f);
                    skyAmb = new Color(0.55f, 0.58f, 0.65f);
                    equatorAmb = new Color(0.54f, 0.44f, 0.36f);
                    groundAmb = new Color(0.28f, 0.20f, 0.16f);
                    fogColor = new Color(0.76f, 0.69f, 0.60f);
                    euler = new Vector3(42f, -38f, 0f);
                    break;
                case MapKind.Oasis:
                    sunColor = new Color(1.00f, 0.95f, 0.80f);
                    skyAmb = new Color(0.56f, 0.68f, 0.78f);
                    equatorAmb = new Color(0.68f, 0.60f, 0.44f);
                    groundAmb = new Color(0.38f, 0.31f, 0.21f);
                    fogColor = new Color(0.84f, 0.78f, 0.64f);
                    euler = new Vector3(52f, -25f, 0f);
                    break;
                case MapKind.Forest:
                    sunColor = new Color(0.95f, 0.94f, 0.84f);
                    skyAmb = new Color(0.42f, 0.54f, 0.56f);
                    equatorAmb = new Color(0.32f, 0.40f, 0.34f);
                    groundAmb = new Color(0.16f, 0.21f, 0.16f);
                    fogColor = new Color(0.54f, 0.64f, 0.60f);
                    euler = new Vector3(38f, -48f, 0f);
                    break;
                case MapKind.Bay:
                case MapKind.Islands:
                    sunColor = new Color(0.96f, 0.96f, 0.92f);
                    skyAmb = new Color(0.48f, 0.62f, 0.74f);
                    equatorAmb = new Color(0.46f, 0.55f, 0.60f);
                    groundAmb = new Color(0.20f, 0.25f, 0.28f);
                    fogColor = new Color(0.64f, 0.74f, 0.80f);
                    euler = new Vector3(46f, -32f, 0f);
                    break;
                default: // Valley / River
                    sunColor = new Color(1.00f, 0.94f, 0.83f);
                    skyAmb = new Color(0.48f, 0.60f, 0.68f);
                    equatorAmb = new Color(0.46f, 0.50f, 0.44f);
                    groundAmb = new Color(0.22f, 0.24f, 0.19f);
                    fogColor = new Color(0.66f, 0.75f, 0.76f);
                    euler = new Vector3(44f, -34f, 0f);
                    break;
            }

            if (era == Era.Industry)
            {
                sunColor = Color.Lerp(sunColor, new Color(0.90f, 0.91f, 0.94f), 0.28f);
                fogColor = Color.Lerp(fogColor, new Color(0.58f, 0.63f, 0.66f), 0.35f);
            }

            SunLight.color = sunColor;
            SunLight.intensity = era == Era.Industry ? 1.15f : 1.32f;
            SunLight.transform.rotation = Quaternion.Euler(euler);
            _sunAngle=euler;
            _sunDay=sunColor;
            _lightDay=SunLight.intensity;
            _fogDay=fogColor;
            _dry=map==MapKind.Oasis;
            _snow=map==MapKind.Qishan || map==MapKind.Ridge;
            _lastTick=-1;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyAmb;
            RenderSettings.ambientEquatorColor = equatorAmb;
            RenderSettings.ambientGroundColor = groundAmb;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = 75f;
            RenderSettings.fogEndDistance = 245f;
        }
    }
}
