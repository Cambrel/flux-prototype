using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace FluxPrototype
{
    /// "MADE BY" flies out of the tunnel and lets the big letters of CAMBREL fall, before every level. Everything is built from the outlines below; the
    /// timing is the one of intro/motion.py and intro/sound.py.
    sealed class Intro : IDisposable
    {
        const float Len = 3.7f, In = 0.42f, Snap = 0.78f, Drop = 0.86f, Step = 0.075f, Fall = 0.30f, Out = 3.05f;
        const float Dist = 4.3f, Big = 0.118f, Small = 0.046f, Hang = 1.42f, Below = 0.95f;      // metres; Below = landing line under eye height
        static readonly int[] Rank = { 5, 3, 1, 0, 2, 4, 6 };                                     // B falls first, then outwards
        static readonly float[] Tilt = { -24, 18, -30, 22, -16, 28, -26 };
        static float Land(int i) => Drop + Step * Rank[i] + Fall;
        static float LastLand => Drop + Step * 6 + Fall;

        // outline (clockwise) + holes (counter-clockwise) on a grid, 7 high
        static readonly Dictionary<char, float[][]> Shapes = new Dictionary<char, float[][]>
        {
            ['M'] = new[] { new[] { 0, 0, 0, 7, 1.7f, 7, 3.2f, 4.7f, 4.7f, 7, 6.4f, 7, 6.4f, 0, 4.8f, 0, 4.8f, 4.1f, 3.2f, 1.8f, 1.6f, 4.1f, 1.6f, 0 } },
            ['A'] = new[] { new[] { 0, 0, 0, 5.6f, 1.4f, 7, 3.8f, 7, 5.2f, 5.6f, 5.2f, 0, 3.6f, 0, 3.6f, 2, 1.6f, 2, 1.6f, 0 }, new[] { 1.6f, 3.5f, 3.6f, 3.5f, 3.6f, 5, 3.2f, 5.4f, 2, 5.4f, 1.6f, 5 } },
            ['D'] = new[] { new[] { 0, 0, 0, 7, 3.6f, 7, 5.2f, 5.4f, 5.2f, 1.6f, 3.6f, 0 }, new[] { 1.6f, 1.6f, 3.1f, 1.6f, 3.6f, 2.1f, 3.6f, 4.9f, 3.1f, 5.4f, 1.6f, 5.4f } },
            ['E'] = new[] { new[] { 0, 0, 0, 7, 4.6f, 7, 4.6f, 5.45f, 1.6f, 5.45f, 1.6f, 4.3f, 4, 4.3f, 4, 2.75f, 1.6f, 2.75f, 1.6f, 1.55f, 4.6f, 1.55f, 4.6f, 0 } },
            ['B'] = new[] { new[] { 0, 0, 0, 7, 3.9f, 7, 5, 5.9f, 5, 4.5f, 4.2f, 3.65f, 5.2f, 2.7f, 5.2f, 1.2f, 4, 0 }, new[] { 1.6f, 4.3f, 3.1f, 4.3f, 3.5f, 4.7f, 3.5f, 5.2f, 3.2f, 5.5f, 1.6f, 5.5f }, new[] { 1.6f, 1.5f, 3.3f, 1.5f, 3.6f, 1.8f, 3.6f, 2.5f, 3.3f, 2.9f, 1.6f, 2.9f } },
            ['Y'] = new[] { new[] { 1.9f, 0, 1.9f, 2.7f, 0, 5.2f, 0, 7, 1.6f, 7, 1.6f, 5.8f, 2.7f, 4.3f, 3.8f, 5.8f, 3.8f, 7, 5.4f, 7, 5.4f, 5.2f, 3.5f, 2.7f, 3.5f, 0 } },
            ['C'] = new[] { new[] { 1.4f, 0, 0, 1.4f, 0, 5.6f, 1.4f, 7, 4.9f, 7, 4.9f, 5.4f, 2, 5.4f, 1.6f, 5, 1.6f, 2, 2, 1.6f, 4.9f, 1.6f, 4.9f, 0 } },
            ['R'] = new[] { new[] { 0, 0, 0, 7, 3.8f, 7, 5.1f, 5.7f, 5.1f, 3.9f, 4.1f, 2.9f, 5.2f, 1.1f, 5.2f, 0, 3.6f, 0, 3.6f, 0.9f, 2.6f, 2.6f, 1.6f, 2.6f, 1.6f, 0 }, new[] { 1.6f, 4.1f, 3.1f, 4.1f, 3.5f, 4.5f, 3.5f, 5.1f, 3.1f, 5.5f, 1.6f, 5.5f } },
            ['L'] = new[] { new[] { 0, 0, 0, 7, 1.6f, 7, 1.6f, 1.6f, 4.8f, 1.6f, 4.8f, 0 } },
        };

        struct Edge { public Vector2 a, b, n; }
        sealed class Glyph { public Edge[] edges; public Vector2[] front; public float width; }
        static readonly Dictionary<char, Glyph> _glyphs = new Dictionary<char, Glyph>();

        static Glyph Get(char c)
        {
            if (_glyphs.TryGetValue(c, out var g)) return g;
            var loops = Shapes[c]; float w = 0; for (int i = 0; i < loops[0].Length; i += 2) w = Mathf.Max(w, loops[0][i]);
            var edges = new List<Edge>(); var ys = new List<float>(); for (float y = 0; y <= 7.01f; y += 0.5f) ys.Add(y);
            foreach (var l in loops)
                for (int i = 0; i < l.Length; i += 2)
                {
                    int j = (i + 2) % l.Length; ys.Add(l[i + 1]); Vector2 P(int k) => new Vector2(l[k] - w / 2 + l[k + 1] * 0.10f, l[k + 1]);      // leaning a little, like the logo
                    Vector2 a = P(i), b = P(j), d = (b - a).normalized; edges.Add(new Edge { a = a, b = b, n = new Vector2(-d.y, d.x) });
                }
            // the front face as flat bands: between two corner heights the outline is straight, so left and right borders pair up exactly
            ys.Sort(); var front = new List<Vector2>();
            for (int i = 1; i < ys.Count; i++)
            {
                float y0 = ys[i - 1], y1 = ys[i], m = (y0 + y1) / 2; if (y1 - y0 < 1e-3f) continue;
                float X(Edge e, float y) => Mathf.LerpUnclamped(e.a.x, e.b.x, (y - e.a.y) / (e.b.y - e.a.y));
                var cut = edges.Where(e => (e.a.y > m) != (e.b.y > m)).OrderBy(e => X(e, m)).ToList();
                for (int k = 0; k + 1 < cut.Count; k += 2) { front.Add(new Vector2(X(cut[k], y0), y0)); front.Add(new Vector2(X(cut[k + 1], y0), y0)); front.Add(new Vector2(X(cut[k + 1], y1), y1)); front.Add(new Vector2(X(cut[k], y1), y1)); }
            }
            return _glyphs[c] = new Glyph { edges = edges.ToArray(), front = front.ToArray(), width = w };
        }

        /// Middle of every letter, in grid units.
        static KeyValuePair<Glyph, float>[] Layout(string text)
        {
            var res = new List<KeyValuePair<Glyph, float>>(); float x = 0;
            foreach (char c in text) { if (c == ' ') { x += 2.6f; continue; } var g = Get(c); res.Add(new KeyValuePair<Glyph, float>(g, x + g.width / 2)); x += g.width + 1; }
            return res.Select(k => new KeyValuePair<Glyph, float>(k.Key, k.Value - (x - 1) / 2)).ToArray();
        }

        readonly KeyValuePair<Glyph, float>[] _big = Layout("CAMBREL"), _small = Layout("MADE BY");
        readonly GlowMesh[] _m = new GlowMesh[4]; readonly MeshRenderer[] _r = new MeshRenderer[4]; readonly bool[] _down = new bool[7]; bool _snapped;
        readonly Vector3[] _pp = new Vector3[64]; readonly Color[] _pc = new Color[64]; readonly float[] _pw = new float[64];
        readonly List<KeyValuePair<float, int>> _order = new List<KeyValuePair<float, int>>();
        float _y = -1; public float t; public bool Done => t >= Len;
        public bool Visible { set { foreach (var r in _r) r.enabled = value; } }

        public Intro(Gfx g, Transform root) { for (int i = 0; i < 4; i++) { _m[i] = new GlowMesh("FluxIntro" + i, 4096); _r[i] = Gfx.NewObject("Intro" + i, root, _m[i].mesh, i % 2 == 0 ? g.solid : g.glow, 20 + i); } }

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        /// buzz: -1 left hand, 1 right hand, 0 both
        public void Frame(float dt, Vector3 eye, float eyeY, Sparks sparks, Tunnel world, Action<int> buzz)
        {
            t += dt; if (_y < 0) _y = eyeY - Below;
            foreach (var m in _m) m.Begin();
            float gone = Ease((t - Out) / (Len - Out)); gone *= gone;
            float kick = 0; for (int i = 0; i < 7; i++) { float s = t - (Land(i) - Fall); if (s > 0) kick += 0.030f * Mathf.Exp(-s * 11); }          // it jumps with every letter it lets go
            float b = Mathf.Clamp01(t / In) - 1, far = -(2.2f * b * b * b + 1.2f * b * b), top = _y + Hang + kick;
            if (!_snapped && t > In * 0.8f) { _snapped = true; world.Beat(0.8f); }

            // MADE BY
            float f = Mathf.Pow(Mathf.Max(far, 0), 1.4f), z = Dist + 11 * f - Mathf.Max(-far, 0) * 0.5f - gone * 5f, lit = 1 + 1.6f * (t > In * 0.8f ? Mathf.Exp(-(t - In) * 7) : 0);
            foreach (var k in _small) Letter(_m[0], _m[1], k.Key, new Vector3(k.Value * Small * (1 + gone * 1.2f), top + gone * 1.8f - 0.6f * f, z), Quaternion.Euler(-gone * 40, 0, 0), Small, Pal.White, 0.95f, lit, Fade(z), eye);
            Wire(top, gone, eye);

            // CAMBREL
            for (int i = 0; i < 7; i++)
            {
                float at = Land(i), s = t - at; if (s < -Fall) continue;
                Color c = i < 3 ? Pal.Left : i == 3 ? Pal.Both : Pal.Right; float h, turn, size = 1, flash = 0, p = Mathf.Clamp01((s + Fall) / Fall);
                if (s < 0) { h = Hang * (1 - p * p); turn = Tilt[i] * Mathf.Sin(p * Mathf.PI * 0.5f) * (1 - p * p * p * p); size = 0.32f + 0.68f * Ease(p * 1.6f); }
                else
                {
                    h = 0.11f * Mathf.Sin(Mathf.Min(s / 0.20f, 1) * Mathf.PI) + (s > 0.2f ? 0.025f * Mathf.Sin(Mathf.Min((s - 0.20f) / 0.11f, 1) * Mathf.PI) : 0); turn = Tilt[i] * 0.10f * Mathf.Exp(-s * 9) * Mathf.Cos(s * 34); flash = Mathf.Exp(-s * 5.5f);
                }
                float x = _big[i].Value * Big * (0.33f + 0.67f * Ease(Mathf.Pow(p, 0.75f)));
                if (s >= 0 && !_down[i])
                {
                    _down[i] = true; bool last = Rank[i] == 6; var foot = new Vector3(x, _y + 0.03f, Dist - 0.2f); var up = new Vector3(0, 1, -0.25f).normalized;
                    sparks.Shards(foot, up, 2.1f, 9, c, 1.1f); sparks.Needles(foot, up, 1.1f, 4.2f, last ? 60 : 30, c, 1.2f); sparks.Dots(foot, up, 2.4f, 10, Pal.White);
                    world.Beat(last ? 2.0f : 0.7f); buzz(last ? 0 : Math.Sign(i - 3));
                }
                // at the end the letters fly past on all sides, never through the player's head
                float side = Mathf.Sign(i - 3) * (i == 3 ? 0 : 1); z = Dist - 0.15f * (1 - size) - gone * 5f;
                var pos = new Vector3(x * (1 + gone * 2f) + side * gone * 0.6f, _y + h + gone * (i == 3 ? 2.6f : i % 2 == 1 ? 0.9f : -0.5f), z);
                Letter(_m[2], _m[3], _big[i].Key, pos, Quaternion.Euler(-gone * 50, side * gone * 35, turn), Big * size, c, 0.74f, 1 + 2.2f * flash, Fade(z), eye);
            }

            // the line they land on
            float first = t - Land(3);
            if (first > 0) { float L = Ease(first / 0.5f) * 3.1f, k = (0.35f + 0.9f * Mathf.Exp(-Mathf.Max(t - LastLand, 0) * 3)) * (1 - gone); Color c0 = Pal.Lit(Pal.Left, k, 0.4f * k), c1 = Pal.Lit(Pal.White, k, 0.6f * k), c2 = Pal.Lit(Pal.Right, k, 0.4f * k); Vector3 a = new Vector3(-L, _y - 0.03f, Dist - 0.13f), m = new Vector3(0, a.y, a.z), e = new Vector3(L, a.y, a.z); _m[1].Line(a, m, 0.012f, 0.016f, c0, c1, eye); _m[1].Line(m, e, 0.016f, 0.012f, c1, c2, eye); }
            foreach (var m in _m) m.Upload();
        }

        static float Fade(float z) => Mathf.Clamp01((z - 0.9f) / 1.3f);

        /// Restless wire under MADE BY until the last letter is down.
        void Wire(float top, float gone, Vector3 eye)
        {
            float on = Ease((t - 0.50f) / 0.12f) * (1 - Ease((t - LastLand + 0.02f) / 0.35f)), half = 0.92f * Ease((t - 0.46f) / 0.28f); if (on < 0.02f) return;
            for (int k = 0; k < 3; k++)
            {
                for (int j = 0; j < 64; j++)
                {
                    float u = j / 63f, e = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.6f), n = Noise.N(u * 7 + k * 9 + t * 9) + 0.5f * Noise.N(u * 19 - t * 17 + k * 5);
                    _pp[j] = new Vector3((u * 2 - 1) * half, top - 0.055f + e * n * 0.085f * on * (1 + 0.3f * k), Dist - 0.06f);
                    Color c = u < 0.5f ? Pal.Mix(Pal.Left, Pal.White, u * 2) : Pal.Mix(Pal.White, Pal.Right, u * 2 - 1); _pc[j] = Pal.Lit(c, (k == 0 ? 1.9f : 1.2f) * on, (k == 0 ? 0.95f : 0.6f) * on); _pw[j] = k == 0 ? 0.021f : 0.012f;
                }
                _m[1].Ribbon(_pp, _pc, _pw, 64, false, eye);
            }
        }

        static readonly Vector3 Sun = new Vector3(-0.45f, 0.75f, -0.5f).normalized;

        void Letter(GlowMesh body, GlowMesh glow, Glyph g, Vector3 pos, Quaternion rot, float size, Color col, float face, float lit, float alpha, Vector3 eye)
        {
            if (alpha < 0.01f) return; const float deep = 1.05f; var M = Matrix4x4.TRS(pos, rot, Vector3.one * size); Vector3 P(Vector2 p, float z) => M.MultiplyPoint3x4(new Vector3(p.x, p.y, z));
            // sides that face the player, the far ones first
            _order.Clear();
            for (int i = 0; i < g.edges.Length; i++) { var e = g.edges[i]; Vector3 mid = P((e.a + e.b) / 2, 0); if (Vector3.Dot(rot * (Vector3)e.n, eye - mid) > 0) _order.Add(new KeyValuePair<float, int>(-(eye - mid).sqrMagnitude, i)); }
            _order.Sort((x, y) => x.Key.CompareTo(y.Key));
            foreach (var o in _order)
            {
                var e = g.edges[o.Value]; float l = (0.24f + 0.55f * Mathf.Max(0, Vector3.Dot(rot * (Vector3)e.n, Sun))) * Mathf.Sqrt(lit); Color near = Pal.Body(col, l, 0.98f * alpha), back = Pal.Body(col, l * 0.35f, 0.98f * alpha);
                body.Quad(P(e.a, -deep), P(e.b, -deep), P(e.b, deep), P(e.a, deep), near, near, back, back);
            }
            // front, brighter at the top, with one shine running over the word once it stands
            float shine = (t - LastLand - 0.15f) * 7f - 3.6f;
            Color F(Vector2 p) { Vector3 w = P(p, -deep); float s = Mathf.Exp(-Mathf.Pow((w.x + (w.y - _y) * 0.5f - shine) * 3.2f, 2)); return Pal.Body(Pal.Mix(col, Color.white, 0.10f + 0.65f * s), (face * (0.55f + 0.45f * p.y / 7f) + 0.35f * s) * Mathf.Sqrt(lit), 0.98f * alpha); }
            var q = g.front; for (int i = 0; i < q.Length; i += 4) body.Quad(P(q[i], -deep), P(q[i + 1], -deep), P(q[i + 2], -deep), P(q[i + 3], -deep), F(q[i]), F(q[i + 1]), F(q[i + 2]), F(q[i + 3]));
            // glowing outline and a soft halo
            Color rim = Pal.Lit(Pal.Mix(col, Color.white, 0.22f), 1.05f * lit * alpha, Mathf.Clamp01(0.55f * lit) * alpha); float wide = 0.15f * size;
            foreach (var e in g.edges) { Vector2 d = (e.b - e.a).normalized * 0.05f; glow.Line(P(e.a - d, -deep - 0.04f), P(e.b + d, -deep - 0.04f), wide, wide, rim, rim, eye); }
            glow.Sprite(P(new Vector2(0.35f, 3.5f), -deep), rot * Vector3.right * (size * 6.5f), rot * Vector3.up * (size * 6.5f), Pal.Lit(col, 0.16f * lit * alpha, 0.05f * alpha), false);
        }

        public void Dispose() { foreach (var m in _m) m.Dispose(); foreach (var r in _r) if (r) UnityEngine.Object.Destroy(r.gameObject); }
    }

    /// The game loads the level, plays our intro in its own "intro" state (pause works there), and only then starts the song.
    [HarmonyPatch(typeof(StandardLevelGameplayManager), "Start")]
    static class IntroFirst
    {
        static void Postfix(StandardLevelGameplayManager __instance, ref IEnumerator __result) { if (Session.Active && PluginConfig.Instance.Intro != "Off") __result = Wrap(__instance, __result); }
        static IEnumerator Wrap(StandardLevelGameplayManager m, IEnumerator game)
        {
            int nulls = 0; bool played = false;
            while (game.MoveNext())
            {
                var now = game.Current; yield return now; if (now == null) nulls++;
                if (played || nulls != 1 || !(now is WaitUntil) || m._audioTimeSyncController.songFailedToLoad) continue;          // = the song is loaded and could start
                played = true; var c = Session.Current; if (!c) continue;
                c.StartIntro(); while (c && c.InIntro) yield return null;
            }
        }
    }
}
