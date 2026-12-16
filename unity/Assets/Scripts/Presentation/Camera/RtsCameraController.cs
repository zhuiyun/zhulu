using UnityEngine;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Smooth RTS camera supporting micro close-up, tactical command distance,
    /// and high-altitude strategic overview with clamped map bounds.
    /// </summary>
    public sealed class RtsCameraController : MonoBehaviour
    {
        public Vector3 Pivot = new Vector3(40f, 0f, 50f);
        public float Distance = 48f;
        public float MinDistance = 10f;
        public float MaxDistance = 155f;
        public float Yaw = 0f;
        public float PanSpeed = 0.9f;
        public float ZoomSpeed = 14f;

        private bool _overview;
        private Vector3 _priorPivot;
        private float _priorDistance;

        public bool IsStrategicZoom => Distance >= 95f;

        public void ToggleOverview()
        {
            if (!_overview)
            {
                _priorPivot = Pivot;
                _priorDistance = Distance;
                Pivot = new Vector3(84f, 0f, 50f);
                Distance = 138f;
                _overview = true;
            }
            else
            {
                Pivot = _priorPivot;
                Distance = _priorDistance;
                _overview = false;
            }
        }

        private void LateUpdate()
        {
            float moveX = 0f, moveZ = 0f;
            if (Input.GetKey(KeyCode.W)) moveZ += 1f;
            if (Input.GetKey(KeyCode.S)) moveZ -= 1f;
            if (Input.GetKey(KeyCode.D)) moveX += 1f;
            if (Input.GetKey(KeyCode.A)) moveX -= 1f;

            if (Mathf.Abs(moveX) > 0.01f || Mathf.Abs(moveZ) > 0.01f)
            {
                Quaternion rot = Quaternion.Euler(0f, Yaw, 0f);
                Vector3 delta = rot * new Vector3(moveX, 0f, moveZ) * (Distance * PanSpeed * Time.unscaledDeltaTime);
                Pivot += delta;
                _overview = false;
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                Distance = Mathf.Clamp(Distance - scroll * ZoomSpeed, MinDistance, MaxDistance);
                _overview = false;
            }

            if (Input.GetKeyDown(KeyCode.Space)) ToggleOverview();

            Pivot.x = Mathf.Clamp(Pivot.x, 0f, 168f);
            Pivot.z = Mathf.Clamp(Pivot.z, 0f, 100f);

            float pitch = Mathf.Lerp(22f, 68f, Mathf.InverseLerp(MinDistance, MaxDistance, Distance));
            Quaternion camRot = Quaternion.Euler(pitch, Yaw, 0f);
            transform.position = Pivot - camRot * Vector3.forward * Distance;
            transform.rotation = camRot;
        }
    }
}
