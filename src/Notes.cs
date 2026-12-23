using System;
using System.Collections.Generic;
using UnityEngine;

namespace FluxPrototype
{
    /// A pooled note object; the mesh is shared per look, fade and tint go through a property block.
    sealed class NoteView
    {
        public GameObject go; public Transform t; public MeshRenderer glow, body; public MeshFilter fg, fb;
        public bool Visible { set { glow.enabled = body.enabled = value; } }
        public int Order { set { body.sortingOrder = value * 2 + Gfx.Lift; glow.sortingOrder = value * 2 + 1 + Gfx.Lift; } }
        public NoteMeshes.Look Look { set { fg.sharedMesh = value.glow; fb.sharedMesh = value.body; } }
    }

    /// Baked meshes for the five note looks. Everything faces -z (towards the player).
    sealed class NoteMeshes : IDisposable
    {
        public sealed class Look { public Mesh body, glow; }
        public readonly Look pair, rod, yellow; readonly Dictionary<int, Look> _orbs = new Dictionary<int, Look>(); readonly List<KeyValuePair<Color, Look>> _made = new List<KeyValuePair<Color, Look>>();
        readonly List<GlowMesh> _all = new List<GlowMesh>();
        readonly Gfx _gfx; readonly Transform _root; readonly Stack<NoteView> _pool = new Stack<NoteView>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public const float OrbR_ = 0.15f, RodHalf = 0.44f, CutHalf = 0.33f, YellowHalf = 0.53f, YellowCut = 0.45f;

        public NoteMeshes(Gfx gfx, Transform root)
        {
            _gfx = gfx; _root = root;
            pair = Bake("pair", Pair); rod = Bake("rod", RodMesh); yellow = Bake("yellow", YellowMesh);
        }

        /// One mesh per colour. A rainbow map shares at most 40, the rest take the closest one.
        public Look OrbOf(Color c)
        {
            int q(float x) => Mathf.RoundToInt(Mathf.Clamp01(x) * 15); int key = q(c.r) << 8 | q(c.g) << 4 | q(c.b); if (_orbs.TryGetValue(key, out var look)) return look;
            if (_made.Count < 40) { look = Bake("orb" + key, (b, m) => Orb(b, m, Vector2.zero, c, 1f, true)); _made.Add(new KeyValuePair<Color, Look>(c, look)); }
            else { float best = 9; foreach (var k in _made) { var d = k.Key - c; float e = d.r * d.r + d.g * d.g + d.b * d.b; if (e < best) { best = e; look = k.Value; } } }
            return _orbs[key] = look;
        }

        Look Bake(string n, Action<GlowMesh, GlowMesh> build)
        {
            var b = new GlowMesh("Flux body " + n, 2048, false); var g = new GlowMesh("Flux glow " + n, 2048, false); b.Begin(); g.Begin(); build(b, g); b.Upload(3f); g.Upload(3f); _all.Add(b); _all.Add(g);
            return new Look { body = b.mesh, glow = g.mesh };
        }

        public NoteView Get(Look m)
        {
            NoteView v;
            if (_pool.Count > 0) v = _pool.Pop();
            else
            {
                v = new NoteView { go = new GameObject("FluxNote") }; v.t = v.go.transform; v.t.SetParent(_root, false);
                v.body = Gfx.NewObject("Body", v.t, m.body, _gfx.solid, 0); v.glow = Gfx.NewObject("Glow", v.t, m.glow, _gfx.glow, 1); v.fb = v.body.GetComponent<MeshFilter>(); v.fg = v.glow.GetComponent<MeshFilter>();
            }
            v.Look = m; v.go.SetActive(true); return v;
        }
        public void Release(NoteView v) { if (v == null) return; v.go.SetActive(false); _pool.Push(v); }

        public void Tint(NoteView v, float light, float alpha)
        {
            _mpb.SetColor(ColorId, new Color(light, light, light, alpha)); v.glow.SetPropertyBlock(_mpb); v.body.SetPropertyBlock(_mpb);
        }

        public void Dispose() { foreach (var g in _all) g.Dispose(); }

        // ---- shapes -------------------------------------------------------------------------------

        static Vector3 Dir(float a) => new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);

        /// Flat band between two radii following a closed outline.
        static void Band(GlowMesh m, Func<float, Vector3> o, float r0, float r1, float z, int n, Func<float, Color> c0, Func<float, Color> c1)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n, b = (i + 1) * Mathf.PI * 2 / n; var zz = new Vector3(0, 0, z);
                m.Quad(o(a) + Dir(a) * r0 + zz, o(b) + Dir(b) * r0 + zz, o(b) + Dir(b) * r1 + zz, o(a) + Dir(a) * r1 + zz, c0(a), c0(b), c1(b), c1(a));
            }
        }

        /// The front half of a torus with painted light: dark body, bright silhouette edges.
        static void Torus(GlowMesh bd, GlowMesh m, Func<float, Vector3> o, float R, float tube, Color col, int n, int k, float body)
        {
            for (int i = 0; i < n; i++) for (int j = 0; j < k; j++)
            {
                float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n, b0 = Mathf.PI * j / k, b1 = Mathf.PI * (j + 1) / k;
                Vector3 P(float a, float b) => o(a) + Dir(a) * (R + tube * Mathf.Cos(b)) - new Vector3(0, 0, tube * Mathf.Sin(b));
                Color B(float a, float b)
                {
                    float sheen = Mathf.Pow(Mathf.Clamp01(0.5f + 0.5f * Mathf.Sin(a * 3 + 0.6f)), 3) * Mathf.Sin(b);
                    return Pal.Body(col, body * (0.30f + 0.42f * Mathf.Abs(Mathf.Cos(b)) + 0.40f * sheen));
                }
                Color E(float b) { float edge = Mathf.Pow(Mathf.Abs(Mathf.Cos(b)), 5f); return Pal.Lit(Pal.Mix(col, Color.white, edge * 0.22f), 0.95f * edge, 0.55f * edge); }
                bd.Quad(P(a0, b0), P(a1, b0), P(a1, b1), P(a0, b1), B(a0, b0), B(a1, b0), B(a1, b1), B(a0, b1));
                m.Quad(P(a0, b0), P(a1, b0), P(a1, b1), P(a0, b1), E(b0), E(b0), E(b1), E(b1));
            }
        }

        static void Orb(GlowMesh bd, GlowMesh m, Vector2 at, Color col, float s, bool halo)
        {
            var c = new Vector3(at.x, at.y, 0); Vector3 O(float a) => c;
            if (halo) m.Sprite(c + new Vector3(0, 0, 0.05f), Vector3.right * 0.33f, Vector3.up * 0.33f, Pal.Lit(col, 0.42f, 0.10f), false);
            Color glass = Pal.Body(col, 0.13f, 0.86f);
            Band(bd, O, 0f, 0.098f * s, 0.01f, 32, _ => glass, _ => glass);
            Torus(bd, m, O, 0.122f * s, 0.028f * s, col, 44, 7, 1f);
            // white crescent
            for (int i = 0; i < 44; i++)
            {
                float a0 = i * Mathf.PI * 2 / 44, a1 = (i + 1) * Mathf.PI * 2 / 44;
                float W(float a) => (0.0045f + 0.016f * Mathf.Pow(0.5f + 0.5f * Mathf.Cos(a - 0.35f), 1.6f)) * s;
                Color K(float a) => Pal.Lit(Pal.Mix(col, Color.white, 0.86f), 0.55f + 0.6f * (0.5f + 0.5f * Mathf.Cos(a - 0.35f)), 0.85f);
                float r = 0.083f * s; var z = new Vector3(0, 0, -0.004f);
                m.Quad(c + Dir(a0) * (r - W(a0)) + z, c + Dir(a1) * (r - W(a1)) + z, c + Dir(a1) * r + z, c + Dir(a0) * r + z, K(a0), K(a1), K(a1), K(a0));
            }
            // core
            Color core = Pal.Body(col, 0.92f), rim = Pal.Lit(Pal.Mix(col, Color.white, 0.6f), 1.05f, 0.85f);
            Band(bd, O, 0f, 0.033f * s, -0.008f, 28, _ => core, _ => core);
            Band(m, O, 0.031f * s, 0.037f * s, -0.008f, 28, _ => rim, _ => rim);
        }

        static void Pair(GlowMesh bd, GlowMesh m)
        {
            const float h = 0.082f; Color col = Pal.Both;
            Vector3 O(float a) => new Vector3(Mathf.Cos(a) >= 0 ? h : -h, 0, 0);
            m.Sprite(new Vector3(0, 0, 0.05f), Vector3.right * 0.46f, Vector3.up * 0.34f, Pal.Lit(Pal.BothDeep, 0.40f, 0.10f), false);
            Color glass = Pal.Body(Pal.BothDeep, 0.15f, 0.86f);
            Band(bd, O, 0f, 0.10f, 0.01f, 48, _ => glass, _ => glass);
            Torus(bd, m, O, 0.122f, 0.026f, Pal.Mix(Pal.BothDeep, col, 0.5f), 56, 7, 1f);
            Color line = Pal.Lit(Pal.Mix(col, Color.white, 0.65f), 1.0f, 0.85f);
            Band(m, O, 0.080f, 0.089f, -0.004f, 56, _ => line, _ => line);
            foreach (float sx in new[] { -1f, 1f })
            {
                var c = new Vector3(sx * 0.066f, 0, 0); Vector3 Q(float a) => c;
                Color core = Pal.Body(col, 0.90f), rim = Pal.Lit(Pal.Mix(col, Color.white, 0.7f), 1.05f, 0.85f);
                Band(bd, Q, 0f, 0.036f, -0.008f, 28, _ => core, _ => core);
                Band(m, Q, 0.034f, 0.041f, -0.008f, 28, _ => rim, _ => rim);
            }
        }

        /// Front half of a cylinder along x with painted light; col(x) gives colour*light with alpha.
        static void Cyl(GlowMesh m, float x0, float x1, float rad, int nx, int k, Func<float, float, Color> col, float y = 0)
        {
            for (int i = 0; i < nx; i++) for (int j = 0; j < k; j++)
            {
                float xa = Mathf.Lerp(x0, x1, (float)i / nx), xb = Mathf.Lerp(x0, x1, (i + 1f) / nx), b0 = Mathf.PI * j / k, b1 = Mathf.PI * (j + 1) / k;
                Vector3 P(float x, float b) => new Vector3(x, y + rad * Mathf.Cos(b), -rad * Mathf.Sin(b));
                m.Quad(P(xa, b0), P(xb, b0), P(xb, b1), P(xa, b1), col(xa, Mathf.Cos(b0)), col(xb, Mathf.Cos(b0)), col(xb, Mathf.Cos(b1)), col(xa, Mathf.Cos(b1)));
            }
        }

        static void RodMesh(GlowMesh bd, GlowMesh m)
        {
            Color cy = Pal.Right; const float inner = 0.31f, end = RodHalf;
            m.Sprite(new Vector3(0, 0, 0.05f), Vector3.right * 0.40f, Vector3.up * 0.15f, Pal.Lit(Pal.Both, 0.42f, 0.10f), false);
            // tube: cyan ends, pink shoulders, white-hot middle = where to cut
            Cyl(bd, -inner, inner, 0.0135f, 20, 4, (x, e) => Pal.Body(Pal.Mix(Pal.Both, cy, Mathf.SmoothStep(0, 1, Mathf.Abs(x) / inner * 1.5f)), 0.75f));
            Cyl(m, -inner, inner, 0.0135f, 28, 5, (x, e) =>
            {
                float a = Mathf.Abs(x) / inner; Color c = a < 0.34f ? Pal.Mix(Color.white, Pal.Both, Mathf.SmoothStep(0, 1, (a - 0.12f) / 0.22f)) : Pal.Mix(Pal.Both, cy, Mathf.SmoothStep(0, 1, (a - 0.34f) / 0.24f));
                return Pal.Lit(c, Mathf.Lerp(1.45f, 0.70f, Mathf.SmoothStep(0, 1, a * 1.7f)) * (0.72f + 0.28f * (1 - e * e)), a < 0.5f ? 0.95f : 0.45f);
            });
            foreach (float s in new[] { -1f, 1f })
            {
                float U(float x) => Mathf.InverseLerp(inner - 0.01f, end, Mathf.Abs(x));
                Color Cap(float x, float e) { float sheen = Mathf.Exp(-Mathf.Pow((e - 0.45f) * 3.2f, 2)), edge = Mathf.Pow(Mathf.Abs(e), 5f); return Pal.Body(Pal.Mix(cy, Color.white, 0.12f * sheen), 0.42f + 0.38f * sheen + 0.35f * edge); }
                Color Shine(float x, float e)
                {
                    float u = U(x), edge = Mathf.Pow(Mathf.Abs(e), 6f); bool band = (u > 0.16f && u < 0.24f) || (u > 0.76f && u < 0.84f);
                    return band ? Pal.Lit(Pal.Mix(cy, Color.white, 0.75f), 1.0f, 0.85f) : Pal.Lit(cy, 0.70f * edge, 0.5f * edge);
                }
                Cyl(bd, s * (inner - 0.01f), s * end, 0.044f, 4, 9, Cap); Cyl(m, s * (inner - 0.01f), s * end, 0.0442f, 26, 9, Shine);
                Color rim = Pal.Lit(Pal.Mix(cy, Color.white, 0.4f), 1.2f, 0.9f);
                float ex = s * end; m.Quad(new Vector3(ex - 0.004f, -0.044f, -0.004f), new Vector3(ex + 0.002f, -0.044f, -0.004f), new Vector3(ex + 0.002f, 0.044f, -0.004f), new Vector3(ex - 0.004f, 0.044f, -0.004f), rim, rim, rim, rim);
            }
        }

        /// Seven yellow wires between two plates: waits for the yellow string.
        static void YellowMesh(GlowMesh bd, GlowMesh m)
        {
            Color g = Pal.Gold; const float inner = 0.43f, end = YellowHalf, half = 0.10f;
            m.Sprite(new Vector3(0, 0, 0.05f), Vector3.right * 0.66f, Vector3.up * 0.30f, Pal.Lit(g, 0.55f, 0.12f), false);
            for (int w = 0; w < 7; w++)
            {
                float y = Mathf.Lerp(-half * 0.86f, half * 0.86f, w / 6f);
                Cyl(m, -inner, inner, 0.0062f, 20, 3, (x, e) =>
                {
                    float a = Mathf.Abs(x) / inner; float hot = Mathf.Exp(-a * a * 9f);
                    return Pal.Lit(Pal.Mix(g, Color.white, 0.75f * hot), 0.78f + 0.65f * hot, 0.88f);
                }, y);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                float a = s * inner, b = s * end; var z = new Vector3(0, 0, -0.03f);
                Color dim = Pal.Body(g, 0.62f), lit = Pal.Body(g, 0.95f), rim = Pal.Lit(Pal.Mix(g, Color.white, 0.45f), 1.15f, 0.9f);
                bd.Quad(new Vector3(a, -half) + z, new Vector3(b, -half) + z, new Vector3(b, half) + z, new Vector3(a, half) + z, dim, lit, lit, dim);
                const float t = 0.007f;
                void Edge(Vector3 p, Vector3 q, Vector3 n) => m.Quad(p + z, q + z, q + n * t + z, p + n * t + z, rim, rim, rim, rim);
                Edge(new Vector3(a, -half), new Vector3(a, half), Vector3.right * s); Edge(new Vector3(b, -half), new Vector3(b, half), Vector3.left * s);
                Edge(new Vector3(a, -half), new Vector3(b, -half), Vector3.up); Edge(new Vector3(a, half), new Vector3(b, half), Vector3.down);
            }
        }
    }
}
