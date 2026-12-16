using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Handles unit selection and drawn-line formation deployment on the 3D terrain.
    /// Hold Right Mouse Button (or toggle Lineup mode with L) and drag to draw a battle line.
    /// </summary>
    public sealed class RtsInputController : MonoBehaviour
    {
        public BattleBootstrap Bootstrap;
        public Camera MainCamera;
        public int PlayerSide = 0;

        private readonly List<int> _selectedIds = new List<int>();
        private bool _drawingLine;
        private Vector3 _lineStartWorld;
        private Vector3 _lineEndWorld;
        private LineRenderer _previewLine;

        public IReadOnlyList<int> SelectedIds => _selectedIds;

        private void Awake()
        {
            if (MainCamera == null) MainCamera = Camera.main;
            var go = new GameObject("FormationLinePreview");
            go.transform.SetParent(transform, false);
            _previewLine = go.AddComponent<LineRenderer>();
            _previewLine.positionCount = 2;
            _previewLine.startWidth = 0.45f;
            _previewLine.endWidth = 0.45f;
            _previewLine.useWorldSpace = true;
            _previewLine.enabled = false;
        }

        public void SelectAllArmy()
        {
            _selectedIds.Clear();
            if (Bootstrap?.Host?.State == null) return;
            foreach (SimUnit u in Bootstrap.Host.State.Units)
            {
                if (u.Side == PlayerSide && u.Hp > 0 && u.Role != UnitRole.Builder)
                    _selectedIds.Add(u.Id);
            }
        }

        private void Update()
        {
            if (Bootstrap?.Host?.State == null || MainCamera == null) return;

            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.L))
                SelectAllArmy();

            if (Input.GetMouseButtonDown(1) && _selectedIds.Count > 0)
            {
                if (TryPickTerrain(Input.mousePosition, out Vector3 hit))
                {
                    _drawingLine = true;
                    _lineStartWorld = hit;
                    _lineEndWorld = hit;
                    UpdatePreviewLine(true);
                }
            }
            else if (_drawingLine && Input.GetMouseButton(1))
            {
                if (TryPickTerrain(Input.mousePosition, out Vector3 hit))
                {
                    _lineEndWorld = hit;
                    UpdatePreviewLine(true);
                }
            }
            else if (_drawingLine && Input.GetMouseButtonUp(1))
            {
                _drawingLine = false;
                UpdatePreviewLine(false);
                IssueFormationMove(_lineStartWorld, _lineEndWorld);
            }
        }

        private void IssueFormationMove(Vector3 startWorld, Vector3 endWorld)
        {
            Vec2 a = TerrainMeshBuilder.WorldToSim(startWorld);
            Vec2 b = TerrainMeshBuilder.WorldToSim(endWorld);
            bool isLine = Vec2.Distance(a, b) >= 1.2;
            Vec2 goal = isLine ? new Vec2((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5) : b;

            Bootstrap.Host.Submit(PlayerSide, new SimCommand
            {
                Type = CommandType.Move,
                UnitIds = _selectedIds.ToArray(),
                Points = new[] { goal },
                Formation = isLine ? FormationKind.Line : FormationKind.Compact,
                FormationLine = isLine ? new[] { a, b } : null
            });
        }

        private void UpdatePreviewLine(bool visible)
        {
            _previewLine.enabled = visible;
            if (!visible) return;
            _previewLine.SetPosition(0, _lineStartWorld + Vector3.up * 0.35f);
            _previewLine.SetPosition(1, _lineEndWorld + Vector3.up * 0.35f);
        }

        private bool TryPickTerrain(Vector3 screenPos, out Vector3 hitPoint)
        {
            Ray ray = MainCamera.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 500f))
            {
                hitPoint = hit.point;
                return true;
            }
            hitPoint = Vector3.zero;
            return false;
        }
    }
}
