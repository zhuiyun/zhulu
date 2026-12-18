using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using FingerTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase = UnityEngine.InputSystem.TouchPhase;
#else
using Phase = UnityEngine.TouchPhase;
#endif

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private enum Motion { Idle, Pending, Pan, Move, Box, Line, Hud, Mini, Place }
        private Motion _motion;
        private Vector2 _start, _at, _sample;
        private float _pressedAt;
        private const float BoxDelay = .18f;
        private bool _touch, _right, _add;
        private int _origin = -1;
        private string _pressed;
        private int _finger = -1;
        private bool _multi, _pinching;
        private Vector2 _center, _span;
        private Vec2 _siteOffset, _wallAnchor;
        private bool _draggingSite;
        private readonly List<Vec2> _trace = new List<Vec2>(MaxPins - 1);
        private Rect _safe;
        private int _screenRevision = -1;
        private float _scale, _width, _height;
        private Vector2 Ui(Vector2 p) => new Vector2(p.x - _safe.xMin, _safe.yMax - p.y) / _scale;
        private Vector2 ScreenPoint(Vector2 p) => new Vector2(_safe.xMin + p.x * _scale, _safe.yMax - p.y * _scale);
        private float Held => Time.unscaledTime - _pressedAt;
        private bool BoxArmed => _touch && Held >= BoxDelay && _plan == Plan.Direct;
        private Rect Box
        {
            get
            {
                // Use the same visible margin for horizontal swipes, preview and selection.
                float edge = _touch ? 2f : 0f;
                return Rect.MinMaxRect(Mathf.Min(_start.x, _at.x) - edge, Mathf.Min(_start.y, _at.y) - edge,
                    Mathf.Max(_start.x, _at.x) + edge, Mathf.Max(_start.y, _at.y) + edge);
            }
        }

        private void OnEnable()
        {
#if ENABLE_INPUT_SYSTEM
            EnhancedTouchSupport.Enable();
#endif
        }

        private void OnDisable()
        {
            CancelPointer();
#if ENABLE_INPUT_SYSTEM
            EnhancedTouchSupport.Disable();
#endif
        }

        private void OnDestroy()
        {
            if (_mapTexture != null) Destroy(_mapTexture);
        }

        private void OnApplicationFocus(bool focused) { if (!focused) CancelPointer(); }
        private void OnApplicationPause(bool paused) { if (paused) CancelPointer(); }

        private void CancelPointer()
        {
            CancelFrontPeek();
            _deckWheel = false;
            _dragMembers.Clear();
            _motion = Motion.Idle;
            _finger = _origin = -1;
            _pressed = null;
            _trace.Clear();
            _multi = _pinching = false;
        }

        private void Back()
        {
            if (_motion != Motion.Idle || _multi) { CancelPointer(); return; }
            if (Bootstrap.IsSpectating)
            {
                if (_cleanScreen) _cleanScreen = false;
                else if (_watchStats) _watchStats = false;
                else Bootstrap.ShowMenu();
                return;
            }
            if (_plan == Plan.Direct && _panel == Panel.None && FrontBack()) return;
            if (_panel == Panel.Queue || _panel == Panel.Science || _panel == Panel.Demolish)
            {
                Open(Panel.Facility);
                return;
            }
            if (_hasPlot || _pins.Count > 0) { RemovePin(); return; }
            if (_plan != Plan.Direct || _panel != Panel.None) { EndPlan(); return; }
            Bootstrap.ShowMenu();
        }

        private bool GrabSite(Vector2 at)
        {
            if (!Ground(at, out var here)) return false;
            if (Vec2.Distance(here, _plot) > FordEconomySim.BuildRadius(_blueprint))
            {
                // The roof can project well above the footprint at close zoom.
                if (!Project(_plot, out var marker)) return false;
                if (Project(_plot, out var roof, 3.5f))
                {
                    var axis = roof - marker;
                    marker += axis * Mathf.Clamp01(Vector2.Dot(at - marker, axis) / Mathf.Max(.001f, axis.sqrMagnitude));
                }
                if (Vector2.Distance(marker, at) > 24f) return false;
            }
            _siteOffset = new Vec2(_plot.X - here.X, _plot.Y - here.Y);
            _draggingSite = false;
            return true;
        }

        private void Begin(Vector2 screen, bool touch, bool right = false, bool middle = false, bool additive = false)
        {
            if (!_safe.Contains(screen)) return;
            _start = _at = _sample = Ui(screen);
            _touch = touch;
            _right = right;
            _add = additive;
            _pressedAt = Time.unscaledTime;
            _pressed = HudHit(_start);
            _origin = -1;
            _trace.Clear();
            if (_pressed != null)
            {
                if (!Bootstrap.IsSpectating) DeckBegin(_pressed);
                _motion = _pressed == "mini" ? Motion.Mini : Motion.Hud;
                return;
            }
            if (_panel != Panel.None)
            {
                EndPlan();
                return;
            }
            _motion = middle ? Motion.Pan : Motion.Pending;
            if (Bootstrap.IsSpectating) return;
            if (!middle && !right && _plan == Plan.Build && LinearSite && Ground(_start, out var anchor))
            {
                // Dragging the endpoint edits this route. Dragging elsewhere
                // starts another route. Two fingers and middle mouse still pan.
                bool endpoint = Vec2.Distance(anchor, _plot) <= 1.5 ||
                    (PreviewCount > 0 && Vec2.Distance(anchor, PreviewPoint(PreviewCount - 1)) <= 1.5);
                _wallAnchor = _lineStart.HasValue && endpoint ? _lineStart.Value : anchor;
                _draggingSite = false;
                _motion = Motion.Place;
                return;
            }
            if (!middle && !right && HasBuildPreview && GrabSite(_start))
            {
                _motion = Motion.Place;
                return;
            }
            if (!right && !middle && _plan == Plan.Direct)
            {
                var unit = Nearest(_start, false).Unit;
                if (Friendly(unit)) _origin = unit.Id;
            }
        }

        private void Drag(Vector2 screen, float? duration = null)
        {
            Vector2 prior = _at;
            _at = Ui(screen);
            float delta = Vector2.Distance(_at, _start);
            if (_motion == Motion.Hud && !_right && !Bootstrap.IsSpectating)
                DeckDrag(duration ?? Held, delta);
            if (_motion == Motion.Pending && _plan == Plan.Tactics && !_right && !Bootstrap.IsSpectating) return;
            if (_motion == Motion.Pending && delta > (_touch ? 9f : 5f))
            {
                if (Bootstrap.IsSpectating) _motion = Motion.Pan;
                else if (_plan == Plan.Line || (_right && _plan == Plan.Direct && _selected.Count != 0)) _motion = Motion.Line;
                else if (_plan == Plan.Direct && !_right && (!_touch || !Bootstrap.DragToMarch || (duration ?? Held) >= BoxDelay))
                    _motion = Motion.Box;
                // Keep the original selection until release. Another finger can still take over.
                else if (_origin >= 0 && Find(_origin) != null) _motion = Motion.Move;
                else _motion = Motion.Pan;
                prior = _start;
            }
            if (_motion == Motion.Mini && delta > 5f) FocusMini(_at);
            if (_motion == Motion.Place && (_draggingSite || delta > (_touch ? 6f : 2f)) && _safe.Contains(screen) &&
                HudHit(_at) == null && Ground(_at, out var site))
            {
                _draggingSite = true;
                if (LinearSite) PositionLine(_wallAnchor, site);
                else PositionSite(new Vec2(site.X + _siteOffset.X, site.Y + _siteOffset.Y));
            }
            if (_motion == Motion.Pan && prior != _at)
            {
                TakeCamera();
                Rig.TransformView(MainCamera, ScreenPoint(prior), screen, 1f, 0f);
            }
            if (_motion == Motion.Move && _trace.Count < MaxPins - 1 && Vector2.Distance(_sample, _at) >= 40f &&
                HudHit(_at) == null && Ground(_at, out var p))
            {
                _trace.Add(p);
                _sample = _at;
            }
        }

        private bool InBox(SimUnit u)
        {
            return Friendly(u) && ((Project(u.Pos, out var p) && Box.Contains(p)) ||
                (Project(u.Pos, out var upper, u.Role == UnitRole.Boat ? 2.2f : 1.2f) && Box.Contains(upper)));
        }

        private bool CanOpenSites(out Vec2 position)
        {
            position = default;
            return _plan == Plan.Direct && Lords && _origin < 0 && (_selected.Count == 0 || HasWorker()) &&
                HudHit(_at) == null && Nearest(_at, false).Empty && Ground(_at, out position);
        }

        private void Release(Vector2 screen, float? duration = null)
        {
            if (_motion == Motion.Idle) return;
            Drag(screen, duration);
            string hit = HudHit(_at);
            // A quick tap after the box indicator appears is still a tap, not a command menu.
            bool held = (duration ?? Held) >= .42f;
            if (_motion == Motion.Mini)
            {
                if (held && Vector2.Distance(_at, _start) < 6f) { TakeCamera(); Rig.ToggleOverview(); }
                else FocusMini(_at);
            }
            else if (_motion == Motion.Hud)
            {
                if (!_right && (Bootstrap.IsSpectating || !DeckRelease(hit, held)) && hit == _pressed)
                    OnButton(hit, held);
            }
            else if (Bootstrap.IsSpectating)
            {
                if (_motion == Motion.Pending && !_right && hit == null && _safe.Contains(screen))
                    SpectatorTap(_at);
            }
            else if (_touch && (_motion == Motion.Box || _motion == Motion.Move) &&
                     Vector2.Distance(_start, _at) < 12f)
                Notice("已取消拖动");
            else if (_motion == Motion.Box && _safe.Contains(screen))
            {
                if (!_add) _selected.Clear();
                _portraitPage = 0;
                foreach (var u in State.Units)
                    if (InBox(u) && (!_add || !_selected.Contains(u.Id))) _selected.Add(u.Id);
                if (_selected.Count != 0) SelectedCue();
                EndPlan();
                _noticeUntil = 0;
            }
            else if (_motion != Motion.Pan && !(_motion == Motion.Place && _draggingSite) &&
                     hit == null && _safe.Contains(screen))
            {
                if (_motion == Motion.Line) Line(_start, _at);
                else if (_plan == Plan.Build)
                {
                    // Tapping or dragging the preview can only change the site.
                    // Confirmation requires a new press on the dock button.
                    if (Ground(_at, out var site)) PositionSite(site);
                    else Notice("请在战场范围内选址");
                }
                else if (held && _motion == Motion.Pending && !_right && _plan != Plan.Direct && _plan != Plan.Tactics)
                {
                    EndPlan();
                    Notice("已取消操作");
                }
                else if (held && _motion == Motion.Pending && !_right && CanOpenSites(out var ground))
                {
                    OpenSites(ground);
                }
                else if (held && _motion == Motion.Pending && !_right && _plan == Plan.Direct &&
                    (_origin >= 0 || _selected.Count != 0))
                {
                    if (_origin >= 0 && !_selected.Contains(_origin)) Choose(Find(_origin), false, false);
                    if (_selected.Count != 0) Open(Panel.Orders);
                }
                else
                {
                    if (_motion == Motion.Move && !_selected.Contains(_origin))
                    {
                        var source = Find(_origin);
                        if (source == null) { CancelPointer(); return; }
                        Choose(source, false, false);
                    }
                    bool issuing = _right || _motion == Motion.Move || _plan == Plan.Escort;
                    var pick = Nearest(_at, issuing);
                    // Resolve the originally touched friendly even if it moved under the pointer.
                    if (!issuing && _origin >= 0) pick = new Pick { Unit = Find(_origin) };
                    if (_origin < 0 || issuing || pick.Unit != null)
                        Direct(_at, pick, issuing, _motion == Motion.Move, _add);
                }
            }
            CancelPointer();
        }

        // Keep both contacts in one gesture until *all* fingers have lifted.
        // A cancelled contact and the trailing finger can never issue a tap.
        private struct Contact
        {
            public int Id;
            public Phase State;
            public Vector2 Pos;
            public float? Duration;
            public bool Up => State == Phase.Ended || State == Phase.Canceled;

            public Contact(int id, Phase state, Vector2 pos, double startTime, double eventTime)
            {
                Id = id;
                State = state;
                Pos = pos;
                double elapsed = eventTime - startTime;
                Duration = elapsed >= 0 && elapsed <= float.MaxValue ? (float?)elapsed : null;
            }
        }

        private bool TouchFrame(int count, Contact a, Contact b)
        {
            if (count == 0)
            {
                if (_finger >= 0 || _multi) CancelPointer();
                return false;
            }
            // EnhancedTouch can report the next tap immediately after the last
            // Ended frame. Only a fresh Began can release the multi-touch guard.
            if (_multi && count == 1 && a.State == Phase.Began) CancelPointer();
            if (count >= 2 || _multi)
            {
                if (!_multi) { CancelPointer(); _multi = true; }
                if (count != 2 || a.Up || b.Up || !_safe.Contains(a.Pos) || !_safe.Contains(b.Pos))
                {
                    _pinching = false;
                    return true;
                }
                if (a.Id > b.Id) (a, b) = (b, a);
                var span = b.Pos - a.Pos;
                var center = (a.Pos + b.Pos) * .5f;
                bool valid = span.magnitude > 16f * _scale;
                if (_pinching && valid && a.State != Phase.Began && b.State != Phase.Began)
                {
                    TakeCamera();
                    Rig.TransformView(MainCamera, _center, center, _span.magnitude / span.magnitude, Vector2.SignedAngle(_span, span));
                }
                _pinching = valid;
                _center = center;
                _span = span;
                return true;
            }
            if (a.State == Phase.Began)
            {
                CancelPointer();
                _finger = a.Id;
                Begin(a.Pos, true);
            }
            else if (a.Id == _finger)
            {
                // EnhancedTouch may split a short tap over two very slow frames.
                // Use event duration for decisions, the frame clock for live hints.
                if (a.State == Phase.Canceled || !_safe.Contains(a.Pos)) CancelPointer();
                else if (a.State == Phase.Ended) Release(a.Pos, a.Duration);
                else if (_motion != Motion.Idle) Drag(a.Pos, a.Duration);
            }
            return true;
        }

        private void Update()
        {
            if (MainCamera == null) MainCamera = Camera.main;
            if (!Active)
            {
                CancelPointer();
                // Release the finished simulation and its pathfinding caches after leaving.
                if (_oldHost != null && (Bootstrap == null || Bootstrap.Host == null)) ResetBattle();
                return;
            }
            if (Host != _oldHost)
            {
                ResetBattle();
                _oldHost = Host;
            }
            Rect safe = ScreenLayout.Current;
            if (_screenRevision != ScreenLayout.Revision || _safe != safe)
            {
                CancelPointer();
                _buttons.Clear();
                _screenRevision = ScreenLayout.Revision;
                _safe = safe;
                _scale = ScreenLayout.BattleScale(_safe);
                if (_scale <= 0) return;
                _width = _safe.width / _scale;
                _height = _safe.height / _scale;
            }
            if (_scale <= 0) return;
            RefreshSelection();
            if (!Bootstrap.IsSpectating) { UpdateDeckFronts(); UpdateTactics(); }
            // Never interpret a tap on an as-yet-unpainted button as a world command.
            if (_buttons.Count == 0 && !Bootstrap.IsSpectating) return;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { Back(); return; }
            var touches = FingerTouch.activeTouches;
            Contact Get(int i)
            {
                if (i >= touches.Count) return default;
                var t = touches[i];
                return new Contact(t.touchId, t.phase, t.screenPosition, t.startTime, t.time);
            }
            if (TouchFrame(touches.Count, Get(0), Get(1))) return;
            if (keyboard != null)
            {
                bool free = !OrderKeys(keyboard.aKey.wasPressedThisFrame, keyboard.sKey.wasPressedThisFrame,
                    keyboard.pKey.wasPressedThisFrame, keyboard.fKey.wasPressedThisFrame);
                Shortcuts(keyboard.rightArrowKey.isPressed || free && keyboard.dKey.isPressed,
                    keyboard.leftArrowKey.isPressed || free && keyboard.aKey.isPressed,
                    keyboard.upArrowKey.isPressed || free && keyboard.wKey.isPressed,
                    keyboard.downArrowKey.isPressed || free && keyboard.sKey.isPressed,
                    keyboard.spaceKey.wasPressedThisFrame, keyboard.ctrlKey.isPressed, keyboard.digit1Key.wasPressedThisFrame,
                    keyboard.digit2Key.wasPressedThisFrame, keyboard.digit3Key.wasPressedThisFrame);
            }
            var mouse = Mouse.current;
            if (mouse == null) return;
            MouseFrame(mouse.position.ReadValue(), mouse.scroll.ReadValue().y,
                mouse.leftButton.wasPressedThisFrame, mouse.rightButton.wasPressedThisFrame, mouse.middleButton.wasPressedThisFrame,
                mouse.leftButton.wasReleasedThisFrame || mouse.rightButton.wasReleasedThisFrame || mouse.middleButton.wasReleasedThisFrame,
                keyboard != null && keyboard.shiftKey.isPressed);
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) { Back(); return; }
            Contact Get(int i)
            {
                if (i >= Input.touchCount) return default;
                var t = Input.GetTouch(i);
                return new Contact { Pos = t.position, State = t.phase, Id = t.fingerId };
            }
            if (TouchFrame(Input.touchCount, Get(0), Get(1))) return;
            bool free = !OrderKeys(Input.GetKeyDown(KeyCode.A), Input.GetKeyDown(KeyCode.S), Input.GetKeyDown(KeyCode.P), Input.GetKeyDown(KeyCode.F));
            Shortcuts(Input.GetKey(KeyCode.RightArrow) || free && Input.GetKey(KeyCode.D),
                Input.GetKey(KeyCode.LeftArrow) || free && Input.GetKey(KeyCode.A),
                Input.GetKey(KeyCode.UpArrow) || free && Input.GetKey(KeyCode.W),
                Input.GetKey(KeyCode.DownArrow) || free && Input.GetKey(KeyCode.S),
                Input.GetKeyDown(KeyCode.Space), Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl),
                Input.GetKeyDown(KeyCode.Alpha1), Input.GetKeyDown(KeyCode.Alpha2), Input.GetKeyDown(KeyCode.Alpha3));
            MouseFrame(Input.mousePosition, Input.mouseScrollDelta.y, Input.GetMouseButtonDown(0), Input.GetMouseButtonDown(1),
                Input.GetMouseButtonDown(2), Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2),
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
#endif
        }

        private void MouseFrame(Vector2 position, float scroll, bool left, bool right, bool middle, bool up, bool shift)
        {
            if (right && (_panel != Panel.None || _plan != Plan.Direct)) { EndPlan(); CancelPointer(); return; }
            if (left || right || middle) Begin(position, false, right, middle, shift);
            if (up) Release(position);
            else if (_motion != Motion.Idle) Drag(position);
            else if (scroll != 0 && _safe.Contains(position) && HudHit(Ui(position)) == null)
            {
                TakeCamera();
                Rig.TransformView(MainCamera, position, position, scroll > 0 ? .85f : 1.18f, 0);
            }
        }

        private bool OrderKeys(bool advance, bool stop, bool patrol, bool follow)
        {
            if (Bootstrap.IsSpectating || _selected.Count == 0) return false;
            if (_motion != Motion.Idle || _panel != Panel.None || _plan == Plan.Build) return true;
            if (advance) SetPlan(Plan.Advance);
            else if (stop) OnButton("stop", false);
            else if (patrol) SetPlan(Plan.Patrol);
            else if (follow) OnButton("follow", false);
            return true;
        }

        private void Shortcuts(bool d, bool a, bool w, bool s, bool space, bool ctrl, bool one, bool two, bool three)
        {
            if (space) { TakeCamera(); Rig.ToggleOverview(); }
            if (!Bootstrap.IsSpectating && (one || two || three)) UseGroup(one ? 0 : two ? 1 : 2, ctrl);
            if (d || a || w || s)
            {
                TakeCamera();
                Rig.Pan((d ? 1 : 0) - (a ? 1 : 0), (w ? 1 : 0) - (s ? 1 : 0));
            }
        }
    }
}
