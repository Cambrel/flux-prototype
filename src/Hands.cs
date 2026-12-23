using System;
using System.IO;
using UnityEngine;

namespace FluxPrototype
{
    struct HandPose
    {
        public Vector3 pos, prev; public Quaternion rot; public float speed, fist; public bool live;
    }

    /// Two hologram hands, their cocoons of wavy light and the tether between them.
    sealed class Hands
    {
        // ---- hand mesh data (assets/hand.bin, made by tools/make_hand.py) ----
        static Vector3[] _vp, _vn, _bone; static int[] _parent, _tri, _wa, _wb; static float[] _w;
        static void LoadMesh()
        {
            if (_vp != null) return;
            using (var s = typeof(Hands).Assembly.GetManifestResourceStream("FluxPrototype.hand.bin")) using (var r = new BinaryReader(s))
            {
                int nv = r.ReadInt32(), nt = r.ReadInt32(), nb = r.ReadInt32();
                Vector3 V() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                _parent = new int[nb]; _bone = new Vector3[nb];
                for (int i = 0; i < nb; i++) { _parent[i] = r.ReadInt32(); _bone[i] = V(); }
                var vp = new Vector3[nv]; _vn = new Vector3[nv]; _wa = new int[nv]; _wb = new int[nv]; _w = new float[nv];
                for (int i = 0; i < nv; i++) { vp[i] = V(); _vn[i] = V(); _wa[i] = r.ReadInt32(); _wb[i] = r.ReadInt32(); _w[i] = r.ReadSingle(); }
                _tri = new int[nt * 3]; for (int i = 0; i < _tri.Length; i++) _tri[i] = r.ReadInt32();
                _vp = vp;
            }
        }

        const int Loops = 18, Pts = 56, Strands = 9, TP = 24;
        readonly GlowMesh _skinL, _skinR, _fx; readonly MeshRenderer _rl, _rr, _rf;
        readonly Quaternion[][] _qs; readonly Vector3[][] _ts;
        readonly Vector3[] _pp = new Vector3[64]; readonly Color[] _pc = new Color[64]; readonly float[] _pw = new float[64];
        readonly float[] _sin = new float[Pts], _cos = new float[Pts];
        readonly float[] _curl = new float[2], _flash = new float[2]; float _cut; public float merged, stretch;
        public const float YellowAt = 0.90f; const float StretchFrom = YellowAt - 0.05f, StretchFull = YellowAt + 0.05f;      // metres between the hands: beyond YellowAt the string is yellow and cuts yellow wires only. A quick change of colour, so it shows which kind it cuts

        public Hands(Gfx g, Transform root)
        {
            LoadMesh();
            _qs = new[] { new Quaternion[_bone.Length], new Quaternion[_bone.Length] }; _ts = new[] { new Vector3[_bone.Length], new Vector3[_bone.Length] };
            for (int i = 0; i < Pts; i++) { _sin[i] = Mathf.Sin(i * Mathf.PI * 2 / Pts); _cos[i] = Mathf.Cos(i * Mathf.PI * 2 / Pts); }
            _skinL = new GlowMesh("FluxHandL", _vp.Length + 400) { fixedTris = true }; _skinR = new GlowMesh("FluxHandR", _vp.Length + 400) { fixedTris = true }; _fx = new GlowMesh("FluxTether", 8192);
            _rl = Gfx.NewObject("HandL", root, _skinL.mesh, g.hand, 40); _rr = Gfx.NewObject("HandR", root, _skinR.mesh, g.hand, 40);
            _rf = Gfx.NewObject("Tether", root, _fx.mesh, g.glow, 42);
        }

        public bool Visible { set { _rl.enabled = _rr.enabled = _rf.enabled = value; } }
        public void Flash(bool left, float k) { int i = left ? 0 : 1; _flash[i] = Mathf.Max(_flash[i], k); }
        public void Cut(float k) { _cut = Mathf.Max(_cut, k); }

        HandPose _l, _r; Vector3 _eye; float _time; Color _cl, _cr, _cm;
        public void Prepare(in HandPose l, in HandPose r, float dt, Vector3 eye)
        {
            _l = l; _r = r; _eye = eye; _time = Time.time;
            for (int i = 0; i < 2; i++) { _flash[i] *= Mathf.Exp(-dt * 7f); _curl[i] = Mathf.Lerp(_curl[i], i == 0 ? l.fist : r.fist, 1 - Mathf.Exp(-dt * 26f)); }
            _cut *= Mathf.Exp(-dt * 6.5f);
            _cl = Pal.Left; _cr = Pal.Right; _cm = Pal.Both;
        }
        public void BuildL() => Skin(_skinL, _l, true, _cl, _curl[0], _flash[0], _eye);
        public void BuildR() => Skin(_skinR, _r, false, _cr, _curl[1], _flash[1], _eye);
        public void Upload() { _skinL.Upload(); _skinR.Upload(); _fx.Upload(); }

        public void BuildTether()
        {
            HandPose l = _l, r = _r; Vector3 eye = _eye; Color cl = _cl, cr = _cr, cm = _cm;
            _fx.Begin();
            Vector3 pl = l.pos + l.rot * new Vector3(0.012f, 0, 0.030f), pr = r.pos + r.rot * new Vector3(-0.012f, 0, 0.030f), d = pr - pl;
            float dist = d.magnitude; Vector3 ax = dist > 1e-4f ? d / dist : Vector3.right;
            merged = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.30f, 0.17f, dist));
            float time = _time; stretch = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(StretchFrom, StretchFull, dist));
            if (merged < 0.98f)
            {
                float reach = Mathf.Min(0.17f, dist * 0.42f), k = 1 - merged;
                Cocoon(pl, ax, l.rot * Vector3.up, reach, cl, (0.85f + 1.3f * _flash[0] + 0.5f * _cut) * k, 0, time, eye);
                Cocoon(pr, -ax, r.rot * Vector3.up, reach, cr, (0.85f + 1.3f * _flash[1] + 0.5f * _cut) * k, 50, time, eye);
                Tether(pl + ax * reach * 0.93f, pr - ax * reach * 0.93f, cl, cr, k, time, eye);
            }
            if (merged > 0.02f)
            {
                Vector3 c = (pl + pr) * 0.5f; float f = merged * (1 + 0.8f * Mathf.Max(_flash[0], _flash[1]));
                Vector3 up = Mathf.Abs(ax.y) > 0.9f ? Vector3.forward : Vector3.up;
                Ball(c, ax, up, 0.155f, cm, f, 90, time, eye); Ball(c, (up + ax * 0.6f).normalized, Vector3.forward, 0.152f, cm, f * 0.75f, 140, time, eye);
                _fx.Sprite(c, Side(c, eye) * 0.26f, Vector3.up * 0.26f, Pal.Lit(cm, 0.30f * f, 0.08f * f), false);
            }
        }

        static Vector3 Side(Vector3 p, Vector3 eye) => Vector3.Cross(Vector3.up, p - eye).normalized;

        void Cocoon(Vector3 c, Vector3 ax, Vector3 up, float reach, Color col, float light, int seed, float time, Vector3 eye)
        {
            Vector3 u = Vector3.Cross(ax, Mathf.Abs(Vector3.Dot(ax, up)) > 0.94f ? Vector3.forward : up).normalized, w = Vector3.Cross(u, ax), see = (eye - c).normalized; const float R = 0.116f, back = 0.115f;
            for (int i = 0; i < Loops; i++)
            {
                float s = (i + 0.5f) / Loops, x = Mathf.Lerp(-back, reach, s);
                float rad = x < 0 ? R * Mathf.Sqrt(Mathf.Max(0, 1 - x * x / (back * back))) : R * Mathf.Pow(Mathf.Max(0, 1 - Mathf.Pow(x / reach, 1.7f)), 0.8f);
                float tilt = 0.42f * (1 - Mathf.Clamp01(x / reach) * 0.8f);
                for (int j = 0; j < Pts; j++)
                {
                    float wave = Noise.N(_sin[j] * 1.25f + i * 0.55f + seed + time * 1.1f) + 0.75f * Noise.N(_cos[j] * 1.7f + i * 0.35f + seed * 2 - time * 1.5f) + 0.22f * Noise.N(_sin[j] * 4.2f + _cos[j] * 1.3f + i * 1.7f + time * 2.2f);
                    Vector3 dir = u * _cos[j] + w * _sin[j];
                    _pp[j] = c + ax * (x + rad * tilt * _sin[j] + 0.0125f * wave) + dir * (rad * (1 + 0.035f * wave));
                    float near = Mathf.Clamp01(0.5f + 0.75f * Vector3.Dot(dir, see));
                    float glint = 0.55f + 0.70f * near + 0.55f * Mathf.Max(0, Noise.N(j * 0.21f + time * 5f + i * 3.3f));
                    float a = light * glint;
                    _pc[j] = Pal.Lit(Pal.Mix(col, Color.white, 0.10f + 0.10f * a), 0.98f * a, Mathf.Clamp01(0.42f * a)); _pw[j] = 0.0030f;
                }
                _fx.Ribbon(_pp, _pc, _pw, Pts, true, eye);
            }
            _fx.Sprite(c, Side(c, eye) * 0.21f, Vector3.up * 0.21f, Pal.Lit(col, 0.16f * light, 0.04f * light), false);
        }

        void Ball(Vector3 c, Vector3 ax, Vector3 up, float R, Color col, float light, int seed, float time, Vector3 eye)
        {
            Vector3 u = Vector3.Cross(ax, up).normalized, w = Vector3.Cross(u, ax);
            for (int i = 0; i < 12; i++)
            {
                float x = Mathf.Lerp(-0.96f, 0.96f, (i + 0.5f) / 12), rad = Mathf.Sqrt(1 - x * x);
                for (int j = 0; j < Pts; j++)
                {
                    float wave = Noise.N(_sin[j] * 1.3f + i * 0.8f + seed + time * 1.3f) + 0.7f * Noise.N(_cos[j] * 1.9f + i * 0.5f + seed - time * 1.9f);
                    Vector3 dir = u * _cos[j] + w * _sin[j]; float xx = x + 0.13f * wave;
                    _pp[j] = c + (ax * xx + dir * rad).normalized * (R * (1 + 0.03f * wave));
                    float a = light * (0.6f + 0.6f * Mathf.Clamp01(0.5f + Vector3.Dot(dir, (eye - c).normalized)));
                    _pc[j] = Pal.Lit(Pal.Mix(col, Color.white, 0.25f), 1.0f * a, Mathf.Clamp01(0.42f * a)); _pw[j] = 0.0030f;
                }
                _fx.Ribbon(_pp, _pc, _pw, Pts, true, eye);
            }
        }

        void Tether(Vector3 a, Vector3 b, Color ca, Color cb, float k, float time, Vector3 eye)
        {
            Vector3 d = b - a; float len = d.magnitude; if (len < 0.004f) return; d /= len;
            Vector3 u = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up).normalized, w = Vector3.Cross(u, d);
            float amp = Mathf.Min(0.020f, len * 0.05f) * (1 + 2.6f * _cut), sag = Mathf.Min(0.035f, len * 0.05f);
            Color white = Pal.Mix(Pal.White, Pal.Gold, stretch * 0.75f), mid = Pal.Mix(Pal.Both, Pal.Gold, stretch); ca = Pal.Mix(ca, Pal.Gold, stretch); cb = Pal.Mix(cb, Pal.Gold, stretch);
            Color At(float t)
            {
                Color c = t < 0.30f ? Pal.Mix(ca, mid, Mathf.SmoothStep(0, 1, t / 0.30f)) : t > 0.70f ? Pal.Mix(cb, mid, Mathf.SmoothStep(0, 1, (1 - t) / 0.30f)) : mid;
                return Pal.Mix(c, white, Mathf.Exp(-Mathf.Pow((t - 0.5f) * 3.4f, 2)) * 0.85f);
            }
            for (int s = -1; s < Strands; s++)
            {
                for (int i = 0; i < TP; i++)
                {
                    float t = i / (TP - 1f), e = Mathf.Sin(t * Mathf.PI), n1 = 0, n2 = 0;
                    if (s >= 0)
                    {
                        n1 = Noise.N(t * 2.6f + s * 11.3f + time * 3.1f) + 0.35f * Noise.N(t * 9f + s * 5.1f - time * 9f); n2 = Noise.N(t * 2.4f + s * 7.7f - time * 2.6f) + 0.35f * Noise.N(t * 8f + s * 3.9f + time * 8f);
                    }
                    _pp[i] = a + d * (len * t) - w * (sag * e) + (u * n1 + w * n2) * (amp * (0.25f + e));
                    float hot = 0.55f + 0.65f * e + 1.3f * _cut, l = k * hot;
                    if (s < 0) { _pc[i] = Pal.Lit(At(t), 0.42f * l, Mathf.Clamp01(0.14f * l)); _pw[i] = 0.034f + 0.03f * _cut; }        // soft body
                    else { _pc[i] = Pal.Lit(At(t), 1.05f * l, Mathf.Clamp01(0.55f * l)); _pw[i] = s == 0 ? 0.0075f : 0.0032f; }
                }
                _fx.Ribbon(_pp, _pc, _pw, TP, false, eye);
            }
        }

        // ---- skinning ----------------------------------------------------------------------------------

        void Skin(GlowMesh m, in HandPose h, bool left, Color col, float fist, float flash, Vector3 eye)
        {
            float mir = left ? -1f : 1f; var _q = _qs[left ? 0 : 1]; var _t = _ts[left ? 0 : 1];
            for (int b = 0; b < _bone.Length; b++)
            {
                if (b == 0) { _q[0] = Quaternion.identity; _t[0] = _bone[0]; continue; }
                int f = (b - 1) / 3, j = (b - 1) % 3; Quaternion q;
                if (f < 4)
                {
                    float rel = (j == 0 ? 10f : j == 1 ? 17f : 11f) + f * 3f, cl = j == 0 ? 80f : j == 1 ? 98f : 58f;
                    q = Quaternion.Euler(0, -Mathf.Lerp(rel, cl, fist), 0);
                }
                else q = j == 0 ? Quaternion.Euler(0, Mathf.Lerp(0, -18f, fist), Mathf.Lerp(2f, 34f, fist)) : Quaternion.Euler(0, -Mathf.Lerp(8f, 34f, fist), Mathf.Lerp(0, 12f, fist));
                int p = _parent[b]; _t[b] = _t[p] + _q[p] * (_bone[b] - _bone[p]); _q[b] = _q[p] * q;
            }
            m.Begin(); float scan = _time * 0.22f;
            Vector3 le = Quaternion.Inverse(h.rot) * (eye - h.pos); le.x *= mir;               // eye in hand space
            Matrix4x4 M = Matrix4x4.TRS(h.pos, h.rot, new Vector3(mir, 1, 1));
            float boost = 1 + 1.4f * flash; Color hot = Pal.Mix(col, Color.white, 0.55f);
            for (int i = 0; i < _vp.Length; i++)
            {
                int a = _wa[i], b = _wb[i]; float w = _w[i]; Vector3 v = _vp[i];
                Vector3 p = a == b ? _t[a] + _q[a] * (v - _bone[a]) : Vector3.LerpUnclamped(_t[a] + _q[a] * (v - _bone[a]), _t[b] + _q[b] * (v - _bone[b]), w);
                Vector3 n = _q[w > 0.5f ? b : a] * _vn[i], e = le - p;
                float rim = 1 - Mathf.Abs(Vector3.Dot(n, e)) / Mathf.Max(e.magnitude, 1e-4f); rim *= rim;
                float fade = Mathf.Clamp01((v.z + 0.131f) / 0.055f); fade *= fade;
                float wrist = Mathf.Exp(-Mathf.Pow((v.z + 0.085f) * 30f, 2)) * 0.35f, l = (0.40f + 1.00f * rim + wrist) * boost;
                Color c = Pal.Lit(rim > 0.45f ? Pal.Mix(col, hot, (rim - 0.45f) * 1.3f) : col, l * fade, (0.30f + 0.40f * rim) * fade);
                m.Vert(M.MultiplyPoint3x4(p), c, new Vector2(0.5f, v.z / 0.0272f + scan));
            }
            int nt = m.Locked ? 0 : _tri.Length; for (int i = 0; i < nt; i += 3) m.Tri(_tri[i], _tri[i + 1], _tri[i + 2]);
            // the wrist breaks up into little cubes
            for (int i = 0; i < 16; i++)
            {
                float a = Noise.H(i + 60) * 6.283f, z = -0.088f - 0.062f * Noise.H(i + 20) - 0.006f * Mathf.Sin(_time * 1.6f + i), rr = 0.012f + 0.018f * Noise.H(i + 31), s = Mathf.Lerp(0.0022f, 0.0050f, Noise.H(i + 44));
                var c = new Vector3(Mathf.Cos(a) * rr * 0.8f, Mathf.Sin(a) * rr, z); var q = Quaternion.Euler(_time * 30 + i * 50, i * 77, _time * 20);
                for (int f = 0; f < 3; f++)
                {
                    Vector3 n = q * (f == 0 ? Vector3.right : f == 1 ? Vector3.up : Vector3.forward), t = q * (f == 0 ? Vector3.up : f == 1 ? Vector3.forward : Vector3.right), bt = Vector3.Cross(n, t);
                    if (Vector3.Dot(n, le - c) < 0) n = -n;
                    Color k = Pal.Lit(col, 0.45f + 0.25f * f, 0.5f); Vector3 o = c + n * s; int v0 = m.nv; var uv = new Vector2(0.5f, 0.0625f);
                    m.Vert(M.MultiplyPoint3x4(o - (t + bt) * s), k, uv); m.Vert(M.MultiplyPoint3x4(o + (t - bt) * s), k, uv); m.Vert(M.MultiplyPoint3x4(o + (t + bt) * s), k, uv); m.Vert(M.MultiplyPoint3x4(o - (t - bt) * s), k, uv);
                    m.Tri(v0, v0 + 1, v0 + 2); m.Tri(v0, v0 + 2, v0 + 3);
                }
            }
        }

        public void Dispose() { _skinL.Dispose(); _skinR.Dispose(); _fx.Dispose(); }
    }
}
