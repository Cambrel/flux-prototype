using System.Collections.Generic;
using HarmonyLib;
using HMUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR;
using VRUIControls;

namespace FluxPrototype
{
    /// Makes every menu usable with bare hands, in FLUX and in normal Beat Saber.
    /// SteamVR shows hands to the game as Touch controllers without a stick: the ray then follows the wrist, a click needs a 90 % pinch
    /// and lists cannot be scrolled. Here the ray comes from the arm (like in the headset's own menus), a pinch does not move it,
    /// and lists are dragged. Real controllers are recognised by their stick and buttons and keep the normal pointer.
    static class HandMenu
    {
        const float Press = 0.72f, Release = 0.42f, Touching = 0.30f;      // pinch strength
        const float HoldAngle = 1.3f, DragUnits = 4f;                      // how far the hand may drift before a pinch becomes a drag

        sealed class Hand
        {
            public bool left; public Transform anchor; public Pose rest, set; public bool moved;
            public Vector3 pos; Vector3 _vel; public bool started;
            public float raw, reported; public bool pinched, selectOnly, waiting; public int tap;
            public Quaternion carry = Quaternion.identity; public Vector3 carryPos; public bool held, dragging; public float touchedAt = -9;
            public Quaternion aim = Quaternion.identity, heldAim; public Vector3 heldPos;
            readonly Quaternion[] _hq = new Quaternion[16]; readonly Vector3[] _hp = new Vector3[16]; readonly float[] _ht = new float[16]; int _h;

            /// Steady when the hand is slow, no lag when it is fast.
            public void Follow(Vector3 p, float dt)
            {
                if (!started) { pos = p; _vel = Vector3.zero; started = true; return; }
                _vel = Vector3.Lerp(_vel, (p - pos) / dt, Alpha(3f, dt)); pos = Vector3.Lerp(pos, p, Alpha(1.6f + 16f * _vel.magnitude, dt));
            }
            public void Remember(float t) { _h = (_h + 1) & 15; _hq[_h] = aim; _hp[_h] = pos; _ht[_h] = t; }
            /// Where the ray was just before the fingers started to close.
            public void Hold(float t)
            {
                int k = _h; for (int i = 0; i < 15 && _ht[k] > t - 0.07f && _ht[(k + 15) & 15] > 0; i++) k = (k + 15) & 15;
                heldAim = carry * _hq[k]; heldPos = _hp[k] + carryPos; held = true; dragging = false;
            }
        }
        static float Alpha(float hz, float dt) { float r = 1f / (2f * Mathf.PI * hz); return dt / (dt + r); }

        static readonly Dictionary<VRController, Hand> _hands = new Dictionary<VRController, Hand>();
        static Vector3 _head; static float _bodyYaw; static bool _headOk; static int _frame = -9; static float _time; static bool _reading;
        static float _controllerSeen = -99; static Watch _watch; static VRPointer _pointer; static Transform _cursor; static Vector3 _cursorScale;
        static ScrollView _list; static float _listFrom, _listGrab, _listSpeed; static bool _listMoved;

#if FLUX_DEV
        public struct FakePose { public Vector3 head, left, right; public float yaw, pinchL, pinchR; }
        public static System.Func<FakePose> Fake;
        static bool Faking => Fake != null;
#else
        static bool Faking => false;
#endif
        public static bool Scrolling => _listMoved;

        /// Called once a frame, right before the menu looks at what the ray hits.
        static void Tick(VRPointer pointer)
        {
            var sel = pointer._lastSelectedVrController; VRController l = pointer._leftVRController, r = pointer._rightVRController; var cam = Camera.main;
            if (!sel || !l || !r || !cam || (sel.mouseMode && !Faking) || !HandsInUse(l, r)) { Restore(); return; }
            if (!_watch) { _watch = new GameObject("FLUX menu hands").AddComponent<Watch>(); Object.DontDestroyOnLoad(_watch.gameObject); }
            if (_pointer != pointer) { Restore(); _pointer = pointer; }
            float now = Time.unscaledTime, dt = Mathf.Clamp(now - _time, 0.001f, 0.1f); bool fresh = Time.frameCount - _frame > 2; _time = now; _frame = Time.frameCount;
            if (fresh) { _headOk = false; foreach (var h in _hands.Values) h.started = false; }

            var room = sel.transform.parent; Vector3 head = In(room, cam.transform.position); Vector3 fwd = room ? room.InverseTransformDirection(cam.transform.forward) : cam.transform.forward; float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
#if FLUX_DEV
            FakePose fake = default; if (Faking) { fake = Fake(); head = fake.head; yaw = fake.yaw; }
#endif
            if (!_headOk) { _head = head; _bodyYaw = yaw; _headOk = true; } _head = Vector3.Lerp(_head, head, Alpha(1.5f, dt));
            // looking around must not move the ray: the body only follows once the head is turned far
            float off = Mathf.DeltaAngle(_bodyYaw, yaw); if (Mathf.Abs(off) > 30f) _bodyYaw += (off - Mathf.Sign(off) * 30f) * Alpha(1f, dt);

            foreach (var c in new[] { l, r })
            {
                var h = Get(c, c == l); Vector3 p = In(room, c.transform.position); _reading = true; h.raw = c.triggerValue; _reading = false;
#if FLUX_DEV
                if (Faking) { p = h.left ? fake.left : fake.right; h.raw = h.left ? fake.pinchL : fake.pinchR; }
#endif
                h.Follow(p, dt); Aim(h); Pinch(h, c == sel, now, dt, pointer);
            }

            var s = Get(sel, sel == l); Quaternion aim = s.carry * s.aim; Vector3 from = s.pos + s.carryPos + aim * new Vector3(0, 0, 0.07f);
            foreach (var kv in _hands) if (kv.Value != s) PutBack(kv.Value);
            if (!s.moved || Changed(s)) { s.rest = new Pose(s.anchor.localPosition, s.anchor.localRotation); s.moved = true; }
            if (room) s.anchor.SetPositionAndRotation(room.TransformPoint(from), room.rotation * aim); else s.anchor.SetPositionAndRotation(from, aim);
            s.set = new Pose(s.anchor.localPosition, s.anchor.localRotation);
            Scroll(s, dt); Cursor(pointer, s);
        }
        static Vector3 In(Transform room, Vector3 w) => room ? room.InverseTransformPoint(w) : w;
        static bool Changed(Hand h) => (h.anchor.localPosition - h.set.position).sqrMagnitude > 1e-8f || Quaternion.Angle(h.anchor.localRotation, h.set.rotation) > 0.05f;
        static Hand Get(VRController c, bool left) { if (!_hands.TryGetValue(c, out var h)) _hands[c] = h = new Hand { left = left, anchor = c.viewAnchorTransform }; return h; }

        /// The ray goes from a point near the shoulder through the hand. That point sinks and slides along a little, so a relaxed low hand still points at the menu.
        static void Aim(Hand h)
        {
            var body = Quaternion.Euler(0, _bodyYaw, 0); Vector3 p = Quaternion.Inverse(body) * (h.pos - _head); float side = h.left ? -1 : 1;
            var pivot = new Vector3(side * 0.17f + 0.25f * (p.x - side * 0.17f), -0.22f + 0.6f * (Mathf.Clamp(p.y, -0.7f, 0.1f) + 0.15f), -0.10f);
            Vector3 d = p - pivot; d.z = Mathf.Max(d.z, 0.15f); h.aim = body * Quaternion.LookRotation(d);
        }

        static void Pinch(Hand h, bool selected, float now, float dt, VRPointer pointer)
        {
            bool was = h.pinched; h.pinched = h.raw >= (was ? Release : Press);
            if (h.raw < Touching) h.touchedAt = -9; else if (h.touchedAt < 0) { h.touchedAt = now; h.Hold(now); }
            if (h.held)
            {
                if (h.tap == 0 && !h.pinched && (h.touchedAt < 0 || now - h.touchedAt > 0.4f)) h.held = false;                       // no pinch came, or it is over
                else if (!h.dragging) { h.carry = h.heldAim * Quaternion.Inverse(h.aim); h.carryPos = h.heldPos - h.pos; if (h.pinched && Quaternion.Angle(h.carry, Quaternion.identity) > HoldAngle) h.dragging = true; }
            }
            if (!h.held) { float a = 1 - Mathf.Exp(-9f * dt); h.carry = Quaternion.Slerp(h.carry, Quaternion.identity, a); h.carryPos = Vector3.Lerp(h.carryPos, Vector3.zero, a); }
            h.Remember(now);

            if (h.pinched && !was)
            {
                h.selectOnly = !selected; h.waiting = false;                    // the first pinch of the other hand only takes over the ray
                if (selected) { _list = ListUnderRay(pointer); if (_list) { h.waiting = true; _listMoved = false; _listFrom = _list.position; _listGrab = OnList(h); _listSpeed = 0; } }
            }
            if (!h.pinched && was && h.waiting) { h.waiting = false; if (_listMoved) { if (_list) _list.ScrollTo(_list.position + _listSpeed * 0.22f, true); _listMoved = false; } else h.tap = 3; _list = null; }
            if (h.tap > 0) { h.tap--; h.reported = h.tap > 0 ? 1f : 0f; }
            else h.reported = !h.pinched ? 0f : h.selectOnly || h.waiting ? 0.5f : 1f;
        }

        // ---- lists: a short pinch picks, pinch and move scrolls ----
        static ScrollView ListUnderRay(VRPointer pointer)
        {
            var go = pointer.pointingOver; if (!go || ExecuteEvents.GetEventHandler<IDragHandler>(go)) return null;                 // sliders need a real press
            var v = go.GetComponentInParent<ScrollView>(); return v && v._scrollViewDirection == ScrollView.ScrollViewDirection.Vertical && v.scrollableSize > 0.5f ? v : null;
        }
        static float OnList(Hand h)
        {
            var t = _list.viewportTransform; var a = h.anchor; var ray = new Ray(a.position, a.forward);
            return new Plane(t.forward, t.position).Raycast(ray, out float d) && d < 40f ? t.InverseTransformPoint(ray.GetPoint(d)).y : _listGrab;
        }
        static void Scroll(Hand h, float dt)
        {
            if (!h.waiting) return; if (!_list) { h.waiting = false; h.selectOnly = true; _listMoved = false; return; }
            float move = OnList(h) - _listGrab; if (!_listMoved) { if (Mathf.Abs(move) < DragUnits) return; _listMoved = true; _listGrab += move; move = 0; }
            float before = _list.position; _list.ScrollTo(_listFrom + move, false); _listSpeed = Mathf.Lerp(_listSpeed, (_list.position - before) / dt, Alpha(5f, dt));
        }

        /// The dot gets smaller while the fingers close: there is no button to feel.
        static void Cursor(VRPointer pointer, Hand h)
        {
            var c = pointer.cursorTransform; if (c != _cursor) { if (_cursor) _cursor.localScale = _cursorScale; _cursor = c; if (c) _cursorScale = c.localScale; }
            if (c) c.localScale = _cursorScale * (h.pinched ? 0.55f : 1.15f - 0.45f * Mathf.Clamp01(h.raw / Press));
        }

        // ---- hands or controllers? ----
        static bool HandsInUse(VRController l, VRController r)
        {
            var cfg = PluginConfig.Instance; if (Faking) return true; if (cfg.MenuHands == "Off") return false; if (cfg.MenuHands == "Always") return true;
            float now = Time.unscaledTime; _reading = true; float pull = Mathf.Max(l.triggerValue, r.triggerValue); _reading = false;
            if (OnlyOnControllers(l) || OnlyOnControllers(r)) { _controllerSeen = now; if (cfg.HandsLast) { cfg.HandsLast = false; Plugin.Log.Info("menu: controllers"); } }
            else if (!cfg.HandsLast && pull > 0.6f && now - _controllerSeen > 8f) { cfg.HandsLast = true; Plugin.Log.Info("menu: bare hands"); }
            return cfg.HandsLast;
        }
        static bool OnlyOnControllers(VRController c)
        {
            if (c.thumbstick.sqrMagnitude > 0.01f) return true; var d = InputDevices.GetDeviceAtXRNode(c.node); if (!d.isValid) return false;
            return On(d, CommonUsages.primary2DAxisTouch) || On(d, CommonUsages.primary2DAxisClick) || On(d, CommonUsages.primaryTouch) || On(d, CommonUsages.primaryButton);
        }
        static bool On(InputDevice d, InputFeatureUsage<bool> u) => d.TryGetFeatureValue(u, out bool v) && v;

        static void PutBack(Hand h)
        {
            if (h.moved && h.anchor && !Changed(h)) h.anchor.SetLocalPositionAndRotation(h.rest.position, h.rest.rotation); h.moved = false;
        }
        static void Restore()
        {
            if (_pointer is null && _hands.Count == 0) return;
            foreach (var h in _hands.Values) PutBack(h); _hands.Clear(); if (_cursor) _cursor.localScale = _cursorScale; _cursor = null; _pointer = null; _list = null; _listMoved = false; _headOk = false;
        }
        /// The same controllers may carry the sabers: give them back untouched as soon as no menu is open.
        [DefaultExecutionOrder(30000)] sealed class Watch : MonoBehaviour { void LateUpdate() { if (Time.frameCount - _frame > 1) Restore(); } }

        [HarmonyPatch(typeof(VRInputModule), "GetMousePointerEventData")]
        static class BeforeRay
        {
            static void Prefix(VRPointer ____vrPointer)
            {
                try { if (____vrPointer) Tick(____vrPointer); }
                catch (System.Exception e) { if (!_failed) Plugin.Log.Error("menu hands: " + e); _failed = true; _reading = false; Restore(); }
            }
            static bool _failed;
        }
        [HarmonyPatch(typeof(VRController), nameof(VRController.triggerValue), MethodType.Getter)]
        static class Trigger
        {
            static void Postfix(VRController __instance, ref float __result)
            {
                if (!_reading && Time.frameCount - _frame <= 1 && _hands.TryGetValue(__instance, out var h)) __result = h.reported;
            }
        }
    }
}
