#if FLUX_DEV
using System;
using System.Collections;
using System.Linq;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using VRUIControls;

namespace FluxPrototype
{
    /// A simulated person with a slightly shaky, tracked bare hand: looks at a target, moves the hand until the ray is on it, pinches.
    sealed class HandTest
    {
        readonly MonoBehaviour _on; readonly Action<bool, string> _check; readonly Action<string> _pic; readonly System.Random _rnd = new System.Random(5);
        readonly Vector3 _head = new Vector3(0, 1.62f, 0); Vector3 _r = new Vector3(0.18f, 1.22f, 0.38f), _l = new Vector3(-0.2f, 0.95f, 0.15f); float _pr, _pl;
        public float worstAim, secondsAiming; public int aims;
        public HandTest(MonoBehaviour on, Action<bool, string> check, Action<string> pic) { _on = on; _check = check; _pic = pic; HandMenu.Fake = Now; }

        float G() { double a = 1 - _rnd.NextDouble(), b = _rnd.NextDouble(); return (float)(Math.Sqrt(-2 * Math.Log(a)) * Math.Cos(2 * Math.PI * b)); }
        HandMenu.FakePose Now()
        {
            float t = Time.unscaledTime; Vector3 shake(float p) => new Vector3(G(), G(), G()) * 0.0012f + new Vector3(Mathf.Sin(t * 54f), Mathf.Cos(t * 47f), 0) * 0.0008f + new Vector3(-0.004f, -0.010f, -0.003f) * p;   // the hand dips when the fingers close
            return new HandMenu.FakePose { head = _head + new Vector3(Mathf.Sin(t * 0.7f), Mathf.Sin(t * 1.1f), 0) * 0.006f, yaw = 12f * Mathf.Sin(t * 0.5f), right = _r + shake(_pr), left = _l + shake(_pl), pinchR = _pr, pinchL = _pl };
        }
        static VRPointer P => UnityEngine.Object.FindObjectsOfType<VRPointer>().FirstOrDefault(p => p.isActiveAndEnabled);
        static Vector3 Seen(Component c)
        {
            var rt = (RectTransform)c.transform; Vector3 w = rt.TransformPoint(rt.rect.center); var cv = c.GetComponentsInParent<Canvas>().LastOrDefault(x => x.GetComponent<CurvedCanvasSettings>()); if (!cv) return w;
            float R = cv.GetComponent<CurvedCanvasSettings>().radius; Vector3 q = cv.transform.InverseTransformPoint(w); if (R < 1f) return w;
            return cv.transform.TransformPoint(new Vector3(Mathf.Sin(q.x / R) * (R + q.z), q.y, Mathf.Cos(q.x / R) * (R + q.z) - R));
        }
        public static string Over() { var g = P ? P.pointingOver : null; return g ? g.name + " in " + (g.transform.parent ? g.transform.parent.name : "-") : "nothing"; }

        IEnumerator Aim(Component target, bool right = true)
        {
            float t0 = Time.unscaledTime, good = 0;
            while (good < 0.15f && Time.unscaledTime - t0 < 5f)
            {
                var a = P ? P.lastSelectedVrController.viewAnchorTransform : null; if (!a) { yield return null; continue; }
                Vector3 to = Seen(target) - a.position, e = to.normalized - a.forward; e.z = 0; float deg = e.magnitude * Mathf.Rad2Deg; good = deg < 0.45f ? good + Time.unscaledDeltaTime : 0;
                Vector3 step = Vector3.ClampMagnitude(e * 1.4f, 0.55f) * Time.unscaledDeltaTime; if (right) _r += step; else _l += step; yield return null;
            }
            float took = Time.unscaledTime - t0; aims++; secondsAiming += took; if (good < 0.15f) Plugin.Log.Warn($"TEST: could not aim at {target.name}, the ray is on {Over()}");
        }
        IEnumerator Fingers(float from, float to, float s, bool right = true) { for (float t = 0; t < s; t += Time.unscaledDeltaTime) { float v = Mathf.Lerp(from, to, t / s); if (right) _pr = v; else _pl = v; yield return null; } if (right) _pr = to; else _pl = to; }
        public IEnumerator Tap(bool right = true) { yield return Fingers(0, 1, 0.13f, right); yield return new WaitForSecondsRealtime(0.09f); yield return Fingers(1, 0, 0.11f, right); yield return new WaitForSecondsRealtime(0.25f); }
        public IEnumerator Click(Component c, bool right = true) { yield return Aim(c, right); yield return Tap(right); }

        public IEnumerator Menus(MainMenuViewController main, SoloFreePlayFlowCoordinator solo)
        {
            HMLibWarm(); yield return new WaitForSecondsRealtime(0.8f); _check(P && P.lastSelectedVrController, "the ray is there");
            // how still is the ray while the hand is "still"?
            var an = P.lastSelectedVrController.viewAnchorTransform; Vector3 mean = Vector3.zero; var dirs = new System.Collections.Generic.List<Vector3>(); for (int i = 0; i < 90; i++) { yield return null; dirs.Add(an.forward); mean += an.forward; }
            mean.Normalize(); float rms = Mathf.Sqrt(dirs.Average(d => Mathf.Pow(Vector3.Angle(d, mean), 2))); _check(rms < 0.30f, $"the ray is steady: {rms:0.00} degrees");
            yield return Click(main._soloButton); yield return new WaitForSecondsRealtime(2.2f); _check(solo.isActivated, "Solo opens with a pinch"); if (!solo.isActivated) { Plugin.Log.Error("TEST: ray on " + Over()); _pic("hand-fail"); yield break; }
            _pic("hand-list");
            var table = UnityEngine.Object.FindObjectOfType<LevelCollectionTableView>(); var tv = table._tableView; BeatmapLevel picked = null; int events = 0; table.didSelectLevelEvent += (x, lv) => { picked = lv; events++; };
            Plugin.Log.Info($"TEST: list of {tv.numberOfCells} rows, can scroll {tv.scrollView.scrollableSize:0} units");
            foreach (int row in new[] { 1, 3, 2, 4 })
            {
                var cell = tv.visibleCells.OrderBy(c => c.idx).Skip(row).FirstOrDefault(c => c is LevelListTableCell); if (!cell) continue; string want = ((LevelListTableCell)cell)._songNameText.text; picked = null; int n = events;
                yield return Click(cell); yield return new WaitForSecondsRealtime(0.3f); _check(picked != null && events == n + 1 && want.Contains(picked.songName), $"a pinch picks \"{want}\" -> \"{picked?.songName}\"");
            }
            if (tv.scrollView.scrollableSize > 5)
            {
                float at = tv.scrollView.position; var sel = picked; int n = events; var c0 = tv.visibleCells.OrderBy(c => c.idx).Skip(3).First(); yield return Aim(c0); yield return Fingers(0, 1, 0.12f);
                for (float t = 0; t < 0.45f; t += Time.unscaledDeltaTime) { _r.y += 0.22f * Time.unscaledDeltaTime; yield return null; } bool moving = HandMenu.Scrolling; _pic("hand-scroll"); yield return Fingers(1, 0, 0.1f); yield return new WaitForSecondsRealtime(0.8f);
                _check(moving && tv.scrollView.position > at + 5f && events == n, $"pinch and move scrolls the list {at:0} -> {tv.scrollView.position:0}, nothing picked by accident");
                float at2 = tv.scrollView.position; var c1 = tv.visibleCells.OrderBy(c => c.idx).Skip(2).First(c => c is LevelListTableCell); string w = ((LevelListTableCell)c1)._songNameText.text; picked = null; yield return Click(c1); yield return new WaitForSecondsRealtime(0.3f); _check(picked != null && w.Contains(picked.songName), $"picking after scrolling: \"{w}\"");
            }
            // the other hand
            _l = new Vector3(-0.18f, 1.22f, 0.38f); yield return new WaitForSecondsRealtime(0.4f); int m = events; yield return Tap(false); _check(P.lastSelectedVrController.node == UnityEngine.XR.XRNode.LeftHand && events == m, "the first pinch of the left hand takes the ray and clicks nothing");
            yield return Tap(true); _check(P.lastSelectedVrController.node == UnityEngine.XR.XRNode.RightHand, "and back to the right hand"); _l = new Vector3(-0.2f, 0.95f, 0.15f);
        }
        static void HMLibWarm() { PluginConfig.Instance.MenuHands = "Auto"; }

        public IEnumerator PressPlay(StandardLevelDetailView v) { yield return Click(v.actionButton); }
        public IEnumerator Continue()
        {
            var m = UnityEngine.Object.FindObjectOfType<PauseMenuManager>(); yield return new WaitForSecondsRealtime(0.8f); _pic("hand-pause"); yield return Click(m._continueButton);
        }
        /// After the menu closes, the controllers must be exactly as the game wants them.
        public void Untouched() { foreach (var c in UnityEngine.Object.FindObjectsOfType<VRController>()) if (c.mouseMode && c.viewAnchorTransform.localPosition.magnitude > 0.001f) { _check(false, "controller left moved: " + c.name + " " + c.viewAnchorTransform.localPosition); return; } _check(true, "no controller is left moved in play"); }
        public void Done() { HandMenu.Fake = null; }
    }
}
#endif
