using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Realistic 3D unit actor with automatic distance-based LOD:
    /// close/tactical view renders the sculpted 3D GLB model + march dust;
    /// high-altitude strategic zoom switches cleanly to a crisp tactical counter.
    /// </summary>
    public sealed class UnitVisualActor : MonoBehaviour
    {
        public int UnitId;
        public int Side;

        private GameObject _modelRoot;
        private GameObject _strategicIcon;
        private GameObject _selectionRing;
        private ParticleSystem _marchDust;
        private bool _inStrategicMode;

        public void Initialize(SimUnit unit, Era era, ArtCatalog catalog)
        {
            UnitId = unit.Id;
            Side = unit.Side;

            GameObject prefab = catalog != null ? catalog.GetUnitPrefab(era, unit.Side, unit) : null;
            float height = unit.Role == UnitRole.Cavalry ? 2.65f : unit.Role == UnitRole.Cart ? 3.2f : 1.95f;

            if (prefab != null)
            {
                _modelRoot = Instantiate(prefab, transform);
                _modelRoot.name = "Model3D";
                _modelRoot.transform.localPosition = Vector3.zero;
                EnvironmentPropPlacer.NormalizeScale(_modelRoot, height);
            }
            else
            {
                _modelRoot = GameObject.CreatePrimitive(unit.Role == UnitRole.Cavalry ? PrimitiveType.Cube : PrimitiveType.Capsule);
                _modelRoot.name = "ModelFallback";
                _modelRoot.transform.SetParent(transform, false);
                _modelRoot.transform.localScale = unit.Role == UnitRole.Cavalry
                    ? new Vector3(1.1f, 1.3f, 2.1f)
                    : new Vector3(0.82f, 0.95f, 0.82f);
                _modelRoot.transform.localPosition = new Vector3(0f, height * 0.48f, 0f);
                _modelRoot.GetComponent<MeshRenderer>().material.color = SideColor(unit.Side);
            }

            _selectionRing = CreateRing(SideColor(unit.Side), unit.Role == UnitRole.Cavalry ? 1.85f : 1.15f);
            _selectionRing.SetActive(false);

            _strategicIcon = CreateStrategicCounter(SideColor(unit.Side));
            _strategicIcon.SetActive(false);

            _marchDust = CreateMarchDust();
        }

        public void UpdateVisual(Vector3 targetPos, bool moving, bool selected, bool strategicZoom, float lerpFactor)
        {
            Vector3 dir = targetPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0005f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), lerpFactor);
            }
            transform.position = Vector3.Lerp(transform.position, targetPos, lerpFactor);

            if (_selectionRing != null) _selectionRing.SetActive(selected);

            if (strategicZoom != _inStrategicMode)
            {
                _inStrategicMode = strategicZoom;
                if (_modelRoot != null) _modelRoot.SetActive(!strategicZoom);
                if (_strategicIcon != null) _strategicIcon.SetActive(strategicZoom);
            }

            if (_marchDust != null)
            {
                bool emit = moving && !strategicZoom;
                if (emit && !_marchDust.isPlaying) _marchDust.Play();
                else if (!emit && _marchDust.isPlaying) _marchDust.Stop();
            }
        }

        private GameObject CreateRing(Color tint, float diameter)
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "SelectionRing";
            ring.transform.SetParent(transform, false);
            ring.transform.localScale = new Vector3(diameter, 0.04f, diameter);
            ring.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            Destroy(ring.GetComponent<Collider>());
            ring.GetComponent<MeshRenderer>().material.color = Color.Lerp(tint, new Color(1f, 0.88f, 0.45f), 0.65f);
            return ring;
        }

        private GameObject CreateStrategicCounter(Color tint)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            quad.name = "StrategicCounter";
            quad.transform.SetParent(transform, false);
            quad.transform.localScale = new Vector3(2.2f, 0.28f, 2.2f);
            quad.transform.localPosition = new Vector3(0f, 2.8f, 0f);
            Destroy(quad.GetComponent<Collider>());
            quad.GetComponent<MeshRenderer>().material.color = tint;
            return quad;
        }

        private ParticleSystem CreateMarchDust()
        {
            var go = new GameObject("MarchDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.15f, -0.35f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.startLifetime = 0.75f;
            main.startSpeed = 0.65f;
            main.startSize = 0.6f;
            main.startColor = new Color(0.76f, 0.70f, 0.56f, 0.36f);
            var emission = ps.emission;
            emission.rateOverTime = 7f;
            ps.Stop();
            return ps;
        }

        private static Color SideColor(int side) =>
            side == 0 ? new Color(0.36f, 0.72f, 0.96f) : new Color(0.96f, 0.46f, 0.34f);
    }
}
