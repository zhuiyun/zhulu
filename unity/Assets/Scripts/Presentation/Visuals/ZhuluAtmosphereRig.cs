using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Configures realistic sun lighting, soft shadows, hemispheric ambient
    /// and aerial fog tailored to each of the 6 continental biome types.
    /// </summary>
    public sealed class ZhuluAtmosphereRig : MonoBehaviour
    {
        public Light SunLight;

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
