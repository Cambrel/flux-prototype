using UnityEngine;

namespace FluxPrototype
{
    /// Plays the chart by itself with human-like reach. Used by the self-test: if it misses, the chart or the hit test is wrong.
    sealed class Bot
    {
        public float maxSpeed; public string maxAt = ""; int _i; bool _init; public bool wide, real, oldWay; public Vector3 person; public HandPose l, r;
        public static FluxNote wrongOne, wrongTwo;       // test: these two are tried with the wrong kind of string
        struct Key { public float t; public Vector3 p; }
        Key _la, _lb, _ra, _rb;

        static void Want(FluxNote n, float eye, out Vector3 l, out Vector3 r, out bool useL, out bool useR)
        {
            float y = (n.spawned ? n.eyeY : eye) + n.pos.y; l = r = Vector3.zero; useL = useR = false; const float palm = 0.035f;
            switch (n.kind)
            {
                case Kind.OrbL: useL = true; l = new Vector3(n.pos.x, y, 0.50f - palm); break;
                case Kind.OrbR: useR = true; r = new Vector3(n.pos.x, y, 0.50f - palm); break;
                case Kind.Double: useL = useR = true; l = new Vector3(n.pos.x - 0.09f, y, 0.46f - palm); r = new Vector3(n.pos.x + 0.09f, y, 0.46f - palm); break;
                default: useL = useR = true; Vector3 d = Quaternion.Euler(0, 0, n.angle) * Vector3.right * (n.yellow != (n == wrongOne || n == wrongTwo) ? 0.53f : 0.30f), c = new Vector3(n.pos.x, y, 0.42f); l = c - d; r = c + d; break;
            }
        }

        public void Drive(FluxController c, ref HandPose l, ref HandPose r, float song, float eye, float dt)
        {
            Vector3 restL = new Vector3(-0.26f, eye - 0.42f, 0.26f), restR = new Vector3(0.26f, eye - 0.42f, 0.26f); var notes = c.Notes; if (wide) { restL = new Vector3(-0.42f, eye + 0.12f, 0.60f); restR = new Vector3(0.42f, eye - 0.52f, 0.60f); }
            if (!_init) { _init = true; _la = _lb = new Key { t = -9, p = restL }; _ra = _rb = new Key { t = -9, p = restR }; l.pos = restL; r.pos = restR; }
            while (_i < notes.Count && notes[_i].time < song) { Want(notes[_i], eye, out var a, out var b, out bool ua, out bool ub); if (ua) _la = new Key { t = notes[_i].time, p = a }; if (ub) _ra = new Key { t = notes[_i].time, p = b }; _i++; }
            bool fl = false, fr = false; _lb.t = _rb.t = 1e9f;
            for (int k = _i; k < notes.Count && k < _i + 12 && !(fl && fr); k++)
            {
                Want(notes[k], eye, out var a, out var b, out bool ua, out bool ub);
                if (ua && !fl) { fl = true; _lb = new Key { t = notes[k].time, p = a }; } if (ub && !fr) { fr = true; _rb = new Key { t = notes[k].time, p = b }; }
            }
            Move(ref l, _la, _lb, restL, song, dt, "L"); Move(ref r, _ra, _rb, restR, song, dt, "R");
        }

        void Move(ref HandPose h, Key a, Key b, Vector3 rest, float song, float dt, string who)
        {
            Vector3 p; float gap = b.t - a.t;
            if (gap > 0.7f)
            {   // go back to rest, then reach out again in the last third of a second
                float back = Mathf.SmoothStep(0, 1, (song - a.t) / 0.35f), go = Mathf.SmoothStep(0, 1, 1 - (b.t - song) / 0.35f);
                p = Vector3.Lerp(Vector3.Lerp(a.p, rest, back), b.p, go);
            }
            else { float t = Mathf.Clamp01((song - a.t) / Mathf.Max(gap, 0.01f)); p = Vector3.Lerp(a.p, b.p, Mathf.SmoothStep(0, 1, t)); p.z -= 0.16f * Mathf.Sin(t * Mathf.PI) * Mathf.Clamp01(gap / 0.4f); }
            h.prev = h.live ? h.pos : p; h.pos = p; h.live = true; float v = (h.pos - h.prev).magnitude / Mathf.Max(dt, 1e-3f); h.speed = Mathf.Max(Mathf.Lerp(h.speed, v, 0.4f), h.speed * Mathf.Exp(-dt * 9f));
            if (Time.deltaTime < 0.04f && v > maxSpeed) { maxSpeed = v; maxAt = $"{who} at {song:0.0}s"; }
            var look = new Vector3((p.x - rest.x) * 0.5f, (p.y - rest.y) * 0.5f + 0.12f, 0.55f); h.rot = Quaternion.Slerp(h.rot.x == 0 && h.rot.w == 0 ? Quaternion.identity : h.rot, Quaternion.LookRotation(look), 1 - Mathf.Exp(-dt * 14f));
        }
    }
}
