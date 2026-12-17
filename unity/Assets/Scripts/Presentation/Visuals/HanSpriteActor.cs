using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // One shared set of sprite rectangles per unit type. Actor instances only
    // store the displayed frame and pose, never a copy of a texture or material.
    internal sealed class HanSpriteActor
    {
        [Serializable] private sealed class Atlas
        {
            public Entry[] units = null;
        }

        [Serializable] private sealed class Entry
        {
            public string id = null;
            public Frame[] frames = null;
            [NonSerialized] public bool HasCycle, HasAction;

            public bool Prepare()
            {
                if (frames == null || frames.Length == 0 || frames[0] == null) return false;
                if (frames[0].Art != null) return true;
                if (!frames[0].Load()) return false;
                // A missing action frame should only disable this unit's cycle.
                if (frames.Length == 2)
                    HasAction = frames[1] != null && frames[1].Load();
                else if (frames.Length >= 9)
                {
                    for (int i = 1; i <= 8; i++)
                        if (frames[i] == null || !frames[i].Load()) return true;
                    HasCycle = true;
                }
                return true;
            }
        }

        [Serializable] private sealed class Part
        {
            public int x = 0, y = 0, w = 0, h = 0;
        }

        [Serializable] private sealed class Frame
        {
            public string sheet = null;
            public int x = 0, y = 0, w = 0, h = 0;
            public bool left = false;
            public Part[] parts = null;
            [NonSerialized] public Sprite Art;

            public bool Load()
            {
                if (string.IsNullOrEmpty(sheet) || x < 0 || y < 0 || w <= 0 || h <= 0) return false;
                var texture = Resources.Load<Texture2D>("Han2D/" + sheet);
                if (texture == null || x > texture.width - w || y > texture.height - h) return false;
                if (parts != null)
                {
                    if (parts.Length > ushort.MaxValue / 4) return false;
                    foreach (var p in parts)
                        if (p == null || p.w <= 0 || p.h <= 0 || p.x < x || p.y < y ||
                            p.x > x + w - p.w || p.y > y + h - p.h) return false;
                }
                // Atlas coordinates start at top left. Unity measures y from below.
                var rect = new Rect(x, texture.height - y - h, w, h);
                Art = Sprite.Create(texture, rect, new Vector2(.5f, 0f), h, 0, SpriteMeshType.FullRect);
                if (Art != null && parts != null && parts.Length > 0) ClipToParts();
                return Art != null;
            }

            // Clip away adjacent figures using the atlas's non-overlapping bands.
            // OverrideGeometry takes sprite-local pixels with a bottom-left origin.
            // Unity applies the original frame's pivot and pixels-per-unit itself.
            private void ClipToParts()
            {
                var corners = new Vector2[parts.Length * 4];
                var indices = new ushort[parts.Length * 6];
                for (int i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    int x0 = part.x - x, x1 = x0 + part.w;
                    int y1 = y + h - part.y, y0 = y1 - part.h;
                    int v = i * 4, t = i * 6;
                    corners[v] = new Vector2(x0, y0);
                    corners[v + 1] = new Vector2(x1, y0);
                    corners[v + 2] = new Vector2(x1, y1);
                    corners[v + 3] = new Vector2(x0, y1);
                    indices[t] = indices[t + 5] = (ushort)v;
                    indices[t + 1] = (ushort)(v + 1);
                    indices[t + 2] = indices[t + 3] = (ushort)(v + 2);
                    indices[t + 4] = (ushort)(v + 3);
                }
                Art.OverrideGeometry(corners, indices);
            }
        }

        private static Dictionary<string, Entry> _entries;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => _entries = null;

        private static void LoadIndex()
        {
            _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            var file = Resources.Load<TextAsset>("Han2D/atlas");
            if (file == null) return;
            try
            {
                var atlas = JsonUtility.FromJson<Atlas>(file.text);
                if (atlas?.units == null) return;
                foreach (var item in atlas.units)
                    if (!string.IsNullOrEmpty(item?.id)) _entries[item.id] = item;
            }
            catch (ArgumentException e)
            {
                Debug.LogWarning("[Zhulu] Invalid Han2D atlas: " + e.Message);
            }
        }

        // Use the gameplay kind, not the legacy rig. Some Industry riders were
        // represented by carts, and the Industry crossbow used a ballista.
        internal static bool HasCrew(string kind) => kind is
            "breaker" or "porter" or "watch" or "wagon" or "ram" or "gunboat" or "merchant";

        internal static HanSpriteActor TryCreate(Transform parent, SimUnit unit, Era era, float machineSize)
        {
            if (_entries == null) LoadIndex();
            // The Lords civilian uses the same kind as a military construction team.
            string id = unit.Kind == "builder" && unit.Name == "农民" ? "C_farmer" :
                (era == Era.Industry ? "F_" : "K_") + unit.Kind;
            if (!_entries.TryGetValue(id, out var entry)) return null;
            if (!entry.Prepare())
            {
                _entries.Remove(id);
                Debug.LogWarning("[Zhulu] Missing Han2D sprite: " + id);
                return null;
            }
            return new HanSpriteActor(parent, unit, entry, machineSize);
        }

        private readonly Entry _entry;
        private readonly SpriteRenderer _renderer;
        private readonly Transform _body;
        private readonly Vector3 _anchor;
        private int _frame;
        private bool _left;
        internal readonly bool Mounted;

        private HanSpriteActor(Transform parent, SimUnit unit, Entry entry, float machineSize)
        {
            _entry = entry;
            _left = unit.Side == 1;
            Mounted = unit.Kind is "courier" or "cavalry" or "lightHorse" or "wind" or "relay";
            bool crew = machineSize > 0;
            // Operators keep formation beside their vehicle. Only sailors ride
            // on deck. Neither position depends on the moving siege mechanism.
            _anchor = !crew ? Vector3.up * .04f : unit.Kind == "gunboat"
                ? new Vector3(.22f, machineSize * .19f, -.42f)
                : new Vector3(machineSize * .39f, .04f, -.35f);
            float height = crew ? 1.56f : Mounted ? 2.55f :
                unit.Kind is "banner" or "pike" ? 2.22f : 1.9f;
            _body = new GameObject(entry.id).transform;
            _body.SetParent(parent, false);
            _body.localPosition = _anchor;
            _body.localScale = Vector3.one * height;
            _renderer = _body.gameObject.AddComponent<SpriteRenderer>();
            _renderer.spriteSortPoint = SpriteSortPoint.Pivot;
            _renderer.sprite = entry.frames[0].Art;
        }

        internal void Show(bool visible) => _renderer.enabled = visible;

        // This runs every visible frame, including while paused or when animation
        // sampling is throttled. Hysteresis avoids flipping on head-on approaches.
        internal void FaceCamera(Quaternion view, Vector3 heading)
        {
            _body.rotation = view;
            float lateral = Vector3.Dot(heading, view * Vector3.right);
            if (Mathf.Abs(lateral) > .08f) _left = lateral < 0;
            bool flip = _left != _entry.frames[_frame].left;
            if (_renderer.flipX != flip) _renderer.flipX = flip;
        }

        internal void Sample(bool walking, bool attacking, bool supporting, float time,
            float distance, float phase, float hitTime)
        {
            float stride = Mathf.Repeat(distance / (Mounted ? 2.8f : 1.65f), 1);
            float action = attacking ? phase : Mathf.Repeat(time * 1.2f, 1);
            bool working = !walking && !attacking && supporting;
            int index = 0;
            if (_entry.HasCycle)
            {
                if (walking) index = 1 + Mathf.Min(3, (int)(stride * 4));
                else if (attacking || working) index = 5 + Mathf.Min(3, (int)(action * 4));
            }
            else if (_entry.HasAction && (attacking || working) && action >= .27f && action < .72f)
                index = 1;
            if (_frame != index)
            {
                _frame = index;
                _renderer.sprite = _entry.frames[index].Art;
                _renderer.flipX = _left != _entry.frames[index].left;
            }

            // Single-pose art retains its proportions. Follow the ground and the
            // actual strike and damage clocks, without stretching the silhouette.
            float step = walking && !_entry.HasCycle ? .055f * Mathf.Abs(Mathf.Sin(stride * Mathf.PI * 2)) : 0;
            float push = attacking || working ? Mathf.Sin(action * Mathf.PI) * (working ? .08f : .2f) : 0;
            float shock = Mathf.Clamp01(1 - hitTime / .22f);
            _body.localPosition = _anchor + new Vector3(0, step, push - shock * .13f);
            _renderer.color = Color.Lerp(Color.white, new Color(1, .37f, .28f), shock);
        }

        internal void Fall(float progress, Quaternion view)
        {
            float drop = Mathf.SmoothStep(0, 1, progress);
            _body.rotation = view * Quaternion.Euler(0, 0, (_left ? -72 : 72) * drop);
            _renderer.color = new Color(1, 1, 1, 1 - drop);
        }
    }
}
