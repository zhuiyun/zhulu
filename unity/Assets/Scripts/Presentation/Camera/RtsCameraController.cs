using UnityEngine;

namespace Zhulu.Presentation
{
    // All pointer and keyboard ownership lives in RtsInputController so a
    // blocked menu, cancelled gesture or two-finger pinch never sends an order.
    public sealed class RtsCameraController : MonoBehaviour
    {
        public Vector3 Pivot = new Vector3(40f, 0f, 50f);
        public float Distance = 48f;
        public float MinDistance = 10f;
        public float MaxDistance = 155f;
        public float Yaw;
        public float PanSpeed = 0.9f;
        public float ZoomSpeed = 14f;

        private bool _overview;
        private Camera _lens;
        private Vector3 _priorPivot;
        private float _priorDistance;
        private float _priorYaw;

        public bool IsStrategicZoom => Distance >= 95f;

        // A temporary peek must preserve the view that ToggleOverview will
        // return to, even if the player enters overview again while away.
        internal struct View
        {
            internal Vector3 Pivot, PriorPivot;
            internal float Distance, Yaw, PriorDistance, PriorYaw;
            internal bool Overview;
        }

        internal View CaptureView() => new View {
            Pivot = Pivot, Distance = Distance, Yaw = Yaw, Overview = _overview,
            PriorPivot = _priorPivot, PriorDistance = _priorDistance, PriorYaw = _priorYaw
        };

        internal void RestoreView(View view)
        {
            Pivot = view.Pivot;
            Distance = view.Distance;
            Yaw = view.Yaw;
            _overview = view.Overview;
            _priorPivot = view.PriorPivot;
            _priorDistance = view.PriorDistance;
            _priorYaw = view.PriorYaw;
            Apply();
        }

        private void OnEnable()
        {
            _lens = GetComponent<Camera>();
            if (_lens == null) return;
            // Match the unexplored color in TerrainPBR and RiverWater wherever
            // the viewport extends beyond the map, including after menu returns.
            var fog = new Color(.006f, .012f, .018f);
            _lens.clearFlags = CameraClearFlags.SolidColor;
            _lens.backgroundColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? fog.gamma : fog;
        }

        private bool _spectating;

        public void ResetView(int side, bool spectating = false)
        {
            _spectating = spectating;
            Yaw = side == 1 ? 180f : 0f;
            Focus(new Vector3(side == 1 ? 138f : 30f, 0f, 50f), 48f);
        }

        public void Focus(Vector3 target, float distance = -1f)
        {
            _overview = false;
            Pivot = new Vector3(target.x, 0, target.z);
            if (distance > 0f) Distance = distance;
            Apply();
        }

        public void ToggleOverview()
        {
            if (!_overview)
            {
                _priorPivot = Pivot;
                _priorDistance = Distance;
                _priorYaw = Yaw;
                Pivot = new Vector3(84f, 0f, 50f);
                Distance = 138f;
                Yaw = Mathf.Cos(Yaw * Mathf.Deg2Rad) >= 0 ? 0f : 180f;
            }
            else
            {
                Pivot = _priorPivot;
                Distance = _priorDistance;
                Yaw = _priorYaw;
            }
            _overview = !_overview;
            Apply();
        }

        public void Pan(float right, float forward)
        {
            _overview = false;
            Pivot += Quaternion.Euler(0f, Yaw, 0f) * new Vector3(right, 0f, forward)
                * (Distance * PanSpeed * Time.unscaledDeltaTime);
            Apply();
        }

        private static bool Ground(Camera camera, Vector2 pointer, out Vector3 point)
        {
            Ray ray = camera.ScreenPointToRay(pointer);
            bool hit = new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance);
            point = hit ? ray.GetPoint(distance) : Vector3.zero;
            return hit && distance < camera.farClipPlane;
        }

        // Keep the point below the gesture fixed, even while rotating and zooming.
        public void TransformView(Camera camera, Vector2 from, Vector2 to, float scale, float degrees)
        {
            bool hadAnchor = Ground(camera, from, out Vector3 anchor);
            _overview = false;
            Distance *= scale;
            Yaw = Mathf.Repeat(Yaw + degrees, 360f);
            Apply();
            if (hadAnchor && Ground(camera, to, out Vector3 now))
            {
                Pivot += anchor - now;
                Apply();
            }
        }

        private void LateUpdate() => Apply();

        private void Apply()
        {
            Pivot.x = Mathf.Clamp(Pivot.x, 0f, 168f);
            Pivot.y = 0f;
            Pivot.z = Mathf.Clamp(Pivot.z, 0f, 100f);
            Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
            float pitch = Mathf.Lerp(22f, 68f, Mathf.InverseLerp(MinDistance, MaxDistance, Distance));
            // Raise close spectator shots above cliff faces while preserving the overview.
            if (_spectating) pitch += 20f * (1f - Mathf.InverseLerp(MinDistance, 95f, Distance));
            Quaternion rotation = Quaternion.Euler(pitch, Yaw, 0f);
            transform.SetPositionAndRotation(Pivot - rotation * Vector3.forward * Distance, rotation);

            // A reported hinge can put the normal focal point on a non-interactive
            // display pane. Keep rendering edge to edge but move the pivot under the
            // usable pane's centre. Apply runs for the initial Focus and also before
            // TransformView restores its finger anchor, even with the camera disabled.
            Rect safe = ScreenLayout.Current;
            if (safe.width <= 0 || safe.height <= 0 ||
                safe.Contains(new Vector2(Screen.width * .5f, Screen.height * .5f))) return;
            if (_lens == null) _lens = GetComponent<Camera>();
            if (_lens != null && Ground(_lens, safe.center, out var underCenter))
                transform.position += Pivot - underCenter;
        }
    }
}
