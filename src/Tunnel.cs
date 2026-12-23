using System.Collections.Generic;
using UnityEngine;

namespace FluxPrototype
{
    /// The world: night-blue backdrop with stars, drifting crystals and the segmented ring tunnel.
    sealed class Tunnel
    {
        const int Rings = 10, Seg = 72;
        static readonly float[] Z = { 13f, 14.8f, 16.8f, 19f, 21.5f, 24.4f, 27.8f, 31.8f, 36.5f, 42f };
        const float R = 4.5f;

        readonly GlowMesh _sky, _rings, _gems; readonly MeshRenderer[] _r = new MeshRenderer[3];
        readonly Transform _root; readonly float[] _env = new float[Seg / 2]; readonly float[] _pulse = new float[Rings];
        struct Gem { public Vector3 p; public float s, h; public Vector3 axis; public float spin; }
        readonly Gem[] _g = new Gem[46]; readonly Gem[] _bead = new Gem[84];
        float _spin, _hue, _waveT = 99, _waveK, _bass, _shapeT; int _shape, _nextShape = 1;
        public float centerY = 1.3f;
        bool _off;
        /// In a map with its own world there is no tunnel at all.
        public bool Off { set { _off = value; foreach (var r in _r) r.enabled = !value; } }
        float _time, _dt, _danger; Vector3 _eye; readonly float[] _c0 = new float[Seg], _s0 = new float[Seg], _c1 = new float[Seg], _s1 = new float[Seg], _o0 = new float[Seg], _o1 = new float[Seg];

        public Tunnel(Gfx g, Transform root)
        {
            _root = new GameObject("FluxWorld").transform; _root.SetParent(root, false);
            _sky = new GlowMesh("FluxSky", 4096, false); BuildSky();
            _rings = new GlowMesh("FluxRings", Rings * Seg * 8) { fixedTris = true };
            for (int i = 0; i < Seg; i++) { float a0 = (i + 0.07f) * Mathf.PI * 2 / Seg, a1 = (i + 0.93f) * Mathf.PI * 2 / Seg; _c0[i] = Mathf.Cos(a0); _s0[i] = Mathf.Sin(a0); _c1[i] = Mathf.Cos(a1); _s1[i] = Mathf.Sin(a1); } _gems = new GlowMesh("FluxGems", 8192);
            _r[0] = Gfx.NewObject("Sky", _root, _sky.mesh, g.glow, -100);
            _r[1] = Gfx.NewObject("Crystals", _root, _gems.mesh, g.glow, -90);
            _r[2] = Gfx.NewObject("Rings", _root, _rings.mesh, g.glow, -80);
            for (int i = 0; i < _g.Length; i++)
            {
                float a = Noise.H(i * 3 + 1) * Mathf.PI * 2, d = Mathf.Lerp(8f, 23f, Noise.H(i * 3 + 2));
                _g[i] = new Gem { p = new Vector3(Mathf.Cos(a) * d * 1.25f, Mathf.Sin(a) * d * 0.8f + 1.5f, Mathf.Lerp(7f, 48f, Noise.H(i * 3 + 3))), s = Mathf.Lerp(0.16f, 0.62f, Mathf.Pow(Noise.H(i + 900), 2)), h = Noise.H(i + 500), axis = new Vector3(Noise.H(i + 40) - .5f, 1, Noise.H(i + 41) - .5f).normalized, spin = Mathf.Lerp(-26f, 26f, Noise.H(i + 77)) };
            }
            // six strings of small beads that trail along the tunnel
            for (int i = 0; i < _bead.Length; i++)
            {
                int s = i / 14, k = i % 14; float a = s * Mathf.PI / 3 + 0.35f + k * 0.035f * (s % 2 == 0 ? 1 : -1), d = 6.4f + k * 0.18f;
                _bead[i] = new Gem { p = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 16f + k * 1.25f), s = 0.09f, h = 0.05f, axis = Vector3.up, spin = 60 };
            }
        }

        void BuildSky()
        {
            const int A = 40, B = 24; const float D = 320f; _sky.Begin();
            Color C(float e)
            {   // e = height angle -1..1: deep navy, a brighter band at the horizon, teal floor
                float band = Mathf.Exp(-e * e * 38f), low = Mathf.Clamp01(-e * 1.6f);
                Color c = new Color(0.0006f, 0.0008f, 0.0050f) + new Color(0.0004f, 0.0030f, 0.0300f) * band + new Color(0.0000f, 0.0038f, 0.0075f) * low;
                return new Color(c.r / 0.02f, c.g / 0.02f, c.b / 0.02f, 0.02f);
            }
            for (int j = 0; j < B; j++) for (int i = 0; i < A; i++)
            {
                float e0 = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, (float)j / B), e1 = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, (j + 1f) / B), a0 = i * Mathf.PI * 2 / A, a1 = (i + 1) * Mathf.PI * 2 / A;
                Vector3 P(float a, float e) => new Vector3(Mathf.Cos(e) * Mathf.Sin(a), Mathf.Sin(e), Mathf.Cos(e) * Mathf.Cos(a)) * D;
                _sky.Quad(P(a0, e0), P(a1, e0), P(a1, e1), P(a0, e1), C(Mathf.Sin(e0)), C(Mathf.Sin(e0)), C(Mathf.Sin(e1)), C(Mathf.Sin(e1)));
            }
            for (int i = 0; i < 420; i++)
            {
                float y = Noise.H(i * 5 + 11) * 2 - 1, a = Noise.H(i * 5 + 12) * Mathf.PI * 2, h = Mathf.Sqrt(1 - y * y), s = Mathf.Lerp(0.35f, 1.15f, Mathf.Pow(Noise.H(i * 5 + 13), 4));
                Vector3 d = new Vector3(h * Mathf.Sin(a), y, h * Mathf.Cos(a)), rt = Vector3.Cross(Vector3.up, d).normalized * s, up = Vector3.Cross(d, rt).normalized * s;
                _sky.Sprite(d * (D * 0.96f), rt, up, Pal.Lit(Pal.Mix(Color.white, Pal.Blue, Noise.H(i * 5 + 14) * 0.7f), Mathf.Lerp(0.35f, 1.1f, Noise.H(i * 5 + 15)), 0.25f), false);
            }
            _sky.Upload(2000f);
        }

        public void Beat(float strength) { _waveT = 0; _waveK = Mathf.Max(strength, _waveK * 0.5f); }
        public void NextShape() { _shape = _nextShape; _nextShape = (_nextShape + 1 + (int)(Time.time % 2)) % 4; if (_nextShape == _shape) _nextShape = (_nextShape + 1) % 4; _shapeT = 0; }

        static readonly int[] Sides = { 0, 4, 7, 6 };
        static float Outline(int shape, float a)
        {
            int n = Sides[shape]; if (n == 0) return 1f;
            float w = Mathf.PI * 2 / n, x = Mathf.Repeat(a + (n == 4 ? Mathf.PI / 4 : 0) - Mathf.PI / 2, w) - w / 2, poly = Mathf.Cos(w / 2) / Mathf.Cos(x);
            return n == 4 ? Mathf.Lerp(poly * 1.14f, 1f, 0.42f) : poly * 1.03f;    // rounded square, crisp heptagon / hexagon
        }

        static Color Ramp(float h)
        {   // blue -> violet -> magenta -> back
            h = Mathf.Repeat(h, 1f) * 3f;
            return h < 1 ? Pal.Mix(Pal.Blue, Pal.Violet, h) : h < 2 ? Pal.Mix(Pal.Violet, Pal.Magenta, h - 1) : Pal.Mix(Pal.Magenta, Pal.Blue, h - 2);
        }

        public void Prepare(float dt, List<float> spectrum, float danger, Vector3 eye)
        {
            _time = Time.time; _dt = dt; _danger = danger; _eye = eye;
            _shapeT = Mathf.Min(1, _shapeT + dt * 0.8f);
            float bass = 0;
            if (spectrum != null)
            {
                for (int i = 0; i < 4; i++) bass += spectrum[i];
                for (int i = 0; i < _env.Length; i++)
                {
                    float f = i * 40f / _env.Length; int k = (int)f; float s = Mathf.Lerp(spectrum[k], spectrum[k + 1], f - k);
                    _env[i] = Mathf.Lerp(_env[i], Mathf.Clamp01(s * 1.7f), 1 - Mathf.Exp(-dt * 16f));
                }
            }
            _bass = Mathf.Lerp(_bass, Mathf.Clamp01(bass * 0.55f), 1 - Mathf.Exp(-dt * 12f));
            _spin += dt * (0.05f + 0.12f * _bass); _hue += dt * 0.045f; _waveT += dt; _waveK *= Mathf.Exp(-dt * 0.6f);

            float blend = Mathf.SmoothStep(0, 1, _shapeT);
            for (int i = 0; i < Seg; i++)
            {
                float a0 = (i + 0.07f) * Mathf.PI * 2 / Seg, a1 = (i + 0.93f) * Mathf.PI * 2 / Seg;
                _o0[i] = Mathf.Lerp(Outline(_shape, a0), Outline(_nextShape, a0), 1 - blend); _o1[i] = Mathf.Lerp(Outline(_shape, a1), Outline(_nextShape, a1), 1 - blend);
            }
        }

        public void BuildRings()
        {
            float danger = _danger;
            _rings.Begin();
            var mid = new Vector3(0, centerY, 0);
            for (int i = Rings - 1; i >= 0; i--)
            {
                float far = i / (Rings - 1f), dir = i % 2 == 0 ? 1 : -1, twist = _spin * dir + i * 0.21f;
                float w = _waveT * 26f - (Rings - 1 - i) * 1.0f;                            // light travels from the far end to the player
                float hit = w > 0 ? Mathf.Exp(-w * 0.42f) * _waveK : 0;
                float pop = 1f + 0.018f * _bass + 0.02f * hit;
                for (int s = 0; s < Seg; s++)
                {
                    float am = (s + 0.5f) * Mathf.PI * 2 / Seg;
                    int mirror = s < Seg / 2 ? s : Seg - 1 - s; float e = _env[(mirror + i * 2) % _env.Length];
                    float r0 = R * pop * _o0[s], r1 = R * pop * _o1[s];
                    if (_off) { var no = Color.clear; _rings.Quad(mid, mid, mid, mid, no, no, no, no); _rings.Quad(mid, mid, mid, mid, no, no, no, no); continue; }
                    float thick = 0.20f + 0.10f * far + 0.60f * e * (1 - 0.35f * far) + 0.16f * hit;
                    float field = Mathf.Sin(am * 2 + twist * 2.4f + i * 0.9f) * 0.5f + 0.5f;
                    Color c = Ramp(_hue + field * 0.42f + far * 0.55f);
                    float light = 0.50f + 0.75f * e + 0.80f * hit + 0.30f * _bass * (1 - far);
                    if (danger > 0) { c = Pal.Mix(c, Pal.Red, danger * 0.8f); }
                    Vector3 d0 = new Vector3(_c0[s], _s0[s]), d1 = new Vector3(_c1[s], _s1[s]), z = new Vector3(0, 0, Z[i]);
                    Color hot = Pal.Lit(Pal.Mix(c, Color.white, 0.12f + 0.25f * hit), light * 1.35f, Mathf.Clamp01(0.30f + 0.40f * light)), body = Pal.Lit(c, light * 0.85f, 0.45f), fade = Pal.Lit(c, light * 0.22f, 0.12f);
                    float edge = 0.040f + 0.020f * far;
                    _rings.Quad(mid + z + d0 * r0, mid + z + d1 * r1, mid + z + d1 * (r1 + edge), mid + z + d0 * (r0 + edge), hot, hot, hot, hot);
                    _rings.Quad(mid + z + d0 * (r0 + edge), mid + z + d1 * (r1 + edge), mid + z + d1 * (r1 + edge + thick), mid + z + d0 * (r0 + edge + thick), body, body, fade, fade);
                }
            }
        }

        public void Upload() { _rings.Upload(); if (!_off) _gems.Upload(); }

        public void BuildGems()
        {
            if (_off) return;
            float dt = _dt; Vector3 eye = _eye; _gems.Begin(); Quaternion turn = Quaternion.Euler(0, 0, _spin * 14f);
            for (int i = 0; i < _g.Length; i++)
            {
                ref Gem g = ref _g[i]; g.p.z -= dt * (0.35f + 0.9f * _bass); if (g.p.z < -6f) g.p.z += 56f;
                float fade = Mathf.Clamp01((50f - g.p.z) / 8f) * Mathf.Clamp01((g.p.z + 6f) / 4f);
                DrawGem(g, Pal.Mix(Pal.Violet, g.h > 0.6f ? Pal.Magenta : Pal.Blue, 0.35f + 0.4f * g.h), (0.62f + 0.45f * _bass) * fade, eye);
            }
            for (int i = 0; i < _bead.Length; i++)
            {
                var g = _bead[i]; float ph = Mathf.Repeat(_time * 0.9f - i % 14 * 0.12f, 1f);
                g.p = turn * g.p + new Vector3(0, centerY, 0);
                DrawGem(g, Pal.Blue, 0.55f + 0.75f * Mathf.Pow(1 - ph, 4), eye);
            }
        }

        void DrawGem(in Gem g, Color c, float light, Vector3 eye)
        {
            var q = Quaternion.AngleAxis(_time * g.spin + g.h * 360, g.axis); float s = g.s;
            Vector3 up = g.p + g.axis * s * 1.5f, dn = g.p - g.axis * s * 1.5f, x = q * Vector3.right * s * 0.62f, z = q * Vector3.forward * s * 0.62f;
            x -= g.axis * Vector3.Dot(x, g.axis); z -= g.axis * Vector3.Dot(z, g.axis);
            Vector3 e = (eye - g.p).normalized;
            for (int k = 0; k < 4; k++)
            {
                Vector3 a = g.p + (k == 0 ? x : k == 1 ? z : k == 2 ? -x : -z), b = g.p + (k == 0 ? z : k == 1 ? -x : k == 2 ? -z : x);
                Vector3 n = (a + b) * 0.5f - g.p; if (Vector3.Dot(n, e) < -0.02f * s) continue;
                float f = Mathf.Clamp01(Vector3.Dot(n.normalized, e));
                _gems.Tri(a, b, up, Pal.Lit(c, light * (0.35f + 0.55f * f), 0.35f)); _gems.Tri(a, b, dn, Pal.Lit(c, light * (0.22f + 0.38f * f), 0.35f));
                if (s < 0.1f) continue;
                Color l = Pal.Lit(Pal.Mix(c, Color.white, 0.25f), light * 1.5f, 0.35f); float w = 0.010f + s * 0.035f;
                _gems.Line(a, up, w, w, l, l, eye); _gems.Line(a, dn, w, w, l, l, eye); _gems.Line(a, b, w, w, l, l, eye);
            }
        }

        public void Dispose() { _sky.Dispose(); _rings.Dispose(); _gems.Dispose(); }
    }
}
