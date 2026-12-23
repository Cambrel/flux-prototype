using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace FluxPrototype
{
    /// Colours. The glow shader is premultiplied: rgb is multiplied by alpha, and alpha is what Beat Saber's bloom reads.
    static class Pal
    {
        public static readonly Color Red = new Color(1f, 0.07f, 0.17f);
        public static readonly Color Cyan = new Color(0.04f, 0.82f, 1f);
        /// What the level gives to the hands and notes (LevelColors), these four change per level and during a song.
        public static Color Left = Red, Right = Cyan, Both = new Color(1f, 0.42f, 0.95f), BothDeep = new Color(1f, 0.08f, 0.78f);
        public static readonly Color Pink = new Color(1f, 0.42f, 0.95f);
        public static readonly Color Gold = new Color(1f, 0.74f, 0.04f);
        public static readonly Color White = new Color(1f, 0.95f, 1f);
        public static readonly Color Blue = new Color(0.05f, 0.28f, 1f);
        public static readonly Color Violet = new Color(0.40f, 0.10f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.08f, 0.78f);

        const float Glow = 0.46f;      // Beat Saber turns alpha into bloom AND white; keep it low or every colour goes pastel

        /// Colour for the "solid" material: covers what is behind it, never glows.
        public static Color Body(Color c, float light, float cover = 0.96f)
        {
            float k = light * Mathf.Sqrt(Mathf.Max(light, 0)); return new Color(c.r * c.r * k, c.g * c.g * k, c.b * c.b * k, cover);
        }

        /// c * light on screen, with "bloom" (0..1) as the alpha that covers the background and feeds the bloom.
        public static Color Lit(Color c, float light, float bloom)
        {
            bloom = Mathf.Max(bloom * Glow, 0.004f);
            float k = light * Mathf.Sqrt(Mathf.Max(light, 0)) / bloom;      // the game renders in linear light: c*c is close to c.linear
            return new Color(c.r * c.r * k, c.g * c.g * k, c.b * c.b * k, bloom);
        }
        public static Color Mix(Color a, Color b, float t) => Color.LerpUnclamped(a, b, t);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Vtx { public Vector3 p; public Color c; public Vector2 uv; }

    /// Growable triangle buffer with float colours (HDR), rebuilt every frame or baked once.
    sealed class GlowMesh : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public readonly Mesh mesh;
        public Vtx[] v; public int[] idx; public int nv, ni;
        int _gpuV, _gpuI;
        /// Set when the triangles never change: they are then built and sent to the GPU once.
        public bool fixedTris; public bool Locked { get; private set; }

        // spots in the atlas (see Gfx.BuildAtlas)
        public static readonly Vector2 Solid = new Vector2(0.5f, 0.375f);
        const float LineV = 0.10f;

        public GlowMesh(string name, int verts = 1024, bool dynamic = true)
        {
            mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            if (dynamic) mesh.MarkDynamic();
            v = new Vtx[verts]; idx = new int[verts * 3 / 2];
        }

        public void Begin() { nv = 0; if (!Locked) ni = 0; }

        void Need(int dv, int di)
        {
            if (nv + dv > v.Length) Array.Resize(ref v, Math.Max(v.Length * 2, nv + dv));
            if (ni + di > idx.Length) Array.Resize(ref idx, Math.Max(idx.Length * 2, ni + di));
        }

        public int Vert(Vector3 p, Color c, Vector2 uv)
        {
            Need(1, 0);
            v[nv].p = p; v[nv].c = c; v[nv].uv = uv;
            return nv++;
        }
        public void Tri(int a, int b, int c) { if (Locked) return; Need(0, 3); idx[ni++] = a; idx[ni++] = b; idx[ni++] = c; }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) => Tri(Vert(a, col, Solid), Vert(b, col, Solid), Vert(c, col, Solid));

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            Need(4, 6);
            int i = nv;
            Vert(a, ca, Solid); Vert(b, cb, Solid); Vert(c, cc, Solid); Vert(d, cd, Solid);
            Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
        }

        /// Soft glowing line piece that always faces the viewer.
        public void Line(Vector3 a, Vector3 b, float wa, float wb, Color ca, Color cb, Vector3 eye)
        {
            Vector3 side = Vector3.Cross(b - a, eye - (a + b) * 0.5f);
            float m = side.magnitude; if (m < 1e-9f) return;
            side /= m;
            Need(4, 6);
            int i = nv;
            Vert(a - side * wa, ca, new Vector2(0, LineV)); Vert(a + side * wa, ca, new Vector2(1, LineV));
            Vert(b + side * wb, cb, new Vector2(1, LineV)); Vert(b - side * wb, cb, new Vector2(0, LineV));
            Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
        }

        /// Polyline as one connected soft ribbon. pts/cols/widths are read from 0..n-1.
        public void Ribbon(Vector3[] pts, Color[] cols, float[] w, int n, bool closed, Vector3 eye)
        {
            if (n < 2) return;
            int first = nv; Need((n + 1) * 2, (n + 1) * 6);
            int count = closed ? n + 1 : n;
            for (int k = 0; k < count; k++)
            {
                int i = k % n;
                Vector3 prev = pts[closed ? (i + n - 1) % n : Math.Max(i - 1, 0)];
                Vector3 next = pts[closed ? (i + 1) % n : Math.Min(i + 1, n - 1)];
                Vector3 p = pts[i];
                Vector3 side = Vector3.Cross(next - prev, eye - p);
                float m = side.magnitude; side = m > 1e-9f ? side * (w[i] / m) : Vector3.zero;
                Vert(p - side, cols[i], new Vector2(0, LineV)); Vert(p + side, cols[i], new Vector2(1, LineV));
                if (k > 0)
                {
                    int q = first + (k - 1) * 2;
                    Tri(q, q + 1, q + 3); Tri(q, q + 3, q + 2);
                }
            }
        }

        /// Camera-facing sprite. ring=false: soft dot, ring=true: soft ring.
        public void Sprite(Vector3 p, Vector3 right, Vector3 up, Color c, bool ring)
        {
            Need(4, 6);
            float u0 = ring ? 0.504f : 0.004f, u1 = ring ? 0.996f : 0.496f;
            int i = nv;
            Vert(p - right - up, c, new Vector2(u0, 0.504f)); Vert(p + right - up, c, new Vector2(u1, 0.504f));
            Vert(p + right + up, c, new Vector2(u1, 0.996f)); Vert(p - right + up, c, new Vector2(u0, 0.996f));
            Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
        }

        public void Upload(float bounds = 500f)
        {
            if (_gpuV != v.Length) { mesh.SetVertexBufferParams(v.Length, Layout); _gpuV = v.Length; }
            if (nv > 0) mesh.SetVertexBufferData(v, 0, 0, nv, 0, Quiet);
            if (Locked) return;
            if (_gpuI != idx.Length) { mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt32); _gpuI = idx.Length; }
            if (ni > 0) mesh.SetIndexBufferData(idx, 0, 0, ni, Quiet);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, ni), Quiet);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * bounds);
            Locked = fixedTris;
        }

        public void Dispose() { if (mesh) UnityEngine.Object.Destroy(mesh); }
    }

    /// Shared textures and materials for one level; destroyed with it.
    sealed class Gfx : IDisposable
    {
        public readonly Material glow, hand, solid;
        readonly Texture2D _atlas, _scan;

        public Gfx()
        {
            var sh = FindShader();
            _atlas = BuildAtlas(); _scan = BuildScanlines();
            glow = new Material(sh) { name = "FluxGlow", mainTexture = _atlas, renderQueue = 3000 };
            solid = MakeSolid(sh);
            hand = new Material(sh) { name = "FluxHand", mainTexture = _scan, renderQueue = 3000 };
        }

        /// Beat Saber's own particle shader with alpha writing switched off: a cover without bloom.
        Material MakeSolid(Shader fallback)
        {
            var s = Shader.Find("Custom/CustomParticles") ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x.name == "Custom/CustomParticles");
            if (!s || !s.isSupported) { Plugin.Log.Warn("particle shader not found, note bodies will glow"); return new Material(fallback) { name = "FluxSolid", mainTexture = _atlas }; }
            var m = new Material(s) { name = "FluxSolid", renderQueue = 3000 };
            // the full set the shader was built with, so the VR (both eyes) variant is an exact match and never a guess
            m.shaderKeywords = new[] { "VERTEX_COLOR", "DISTORTION_TARGET_MAIN", "_DISSOLVE_GRID_NONE", "_EROSION_SOURCE_EROSION", "_MASK2BLEND_MULTIPLY", "_MASKBLEND_MULTIPLY", "_VERTEXCHANNELS_RGBA" };
            void F(string n, float v) { if (m.HasProperty(n)) m.SetFloat(n, v); }
            F("_BlendSrcFactor", 5); F("_BlendDstFactor", 10); F("_BlendSrcFactorA", 0); F("_BlendDstFactorA", 10); F("_BlendOp", 0); F("_CullMode", 0); F("_ZTest", 4); F("_CustomZWrite", 0); F("_EnableVertexColor", 1);
            m.SetColor("_Color", Color.white); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", Texture2D.whiteTexture);
            return m;
        }

        static Shader FindShader()
        {
            var s = Shader.Find("Sprites/Default");
            if (!s) s = Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x.name == "Sprites/Default");
            if (!s)
            {
                var go = new GameObject("FluxShaderProbe");
                s = go.AddComponent<SpriteRenderer>().sharedMaterial?.shader;
                UnityEngine.Object.Destroy(go);
            }
            if (!s) throw new Exception("FLUX: the Sprites/Default shader is missing from this game version");
            Plugin.Log.Debug($"glow shader: {s.name}, supported={s.isSupported}");
            return s;
        }

        static Texture2D BuildAtlas()
        {
            const int S = 256; var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float a = 0;
                if (y < 60)
                {   // line profile: hot core with a soft skirt
                    float d = Mathf.Abs((x + 0.5f) / S * 2 - 1);
                    a = Mathf.Clamp01(Mathf.Exp(-d * d * 26f) + 0.26f * Mathf.Pow(1 - d, 2.2f));
                    if (x < 2 || x > S - 3) a = 0;
                }
                else if (y < 126) a = 1;
                else if (y >= 128)
                {
                    float cx = x < 128 ? 63.5f : 191.5f;
                    float d = new Vector2(x - cx, y - 191.5f).magnitude / 62f;
                    if (x < 128) a = d >= 1 ? 0 : Mathf.Pow(1 - d, 2.6f);
                    else a = d >= 1 ? 0 : Mathf.Exp(-Mathf.Pow((d - 0.82f) * 11f, 2)) + 0.12f * d * d * Mathf.Clamp01((1 - d) * 8);
                }
                byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255);
                px[y * S + x] = new Color32(255, 255, 255, b);
            }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = "FluxAtlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, true); return t;
        }

        static Texture2D BuildScanlines()
        {
            const int H = 128; var px = new Color32[4 * H];
            for (int y = 0; y < H; y++)
            {
                float s = Mathf.Repeat(y / 16f, 1f);
                float a = 0.42f + 0.58f * Mathf.Exp(-Mathf.Pow((s - 0.5f) * 4.2f, 2));
                for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            var t = new Texture2D(4, H, TextureFormat.RGBA32, true, true) { name = "FluxScan", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, true); return t;
        }

        /// Draw order is fixed by hand: nothing here writes depth, everything is light.
        public static MeshRenderer Attach(GameObject go, Mesh m, Material mat, int order)
        {
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.sortingOrder = order + Lift;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }
        /// Added to every draw order: maps with their own world draw at 0, FLUX must stay on top of their clouds.
        public static int Lift;

        public static MeshRenderer NewObject(string name, Transform parent, Mesh m, Material mat, int order)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            return Attach(go, m, mat, order);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(glow); UnityEngine.Object.Destroy(hand); UnityEngine.Object.Destroy(solid);
            UnityEngine.Object.Destroy(_atlas); UnityEngine.Object.Destroy(_scan);
        }
    }

    static class Noise
    {
        static readonly float[] T = MakeTable();
        static float[] MakeTable() { var r = new System.Random(7); var t = new float[256]; for (int i = 0; i < 256; i++) t[i] = (float)r.NextDouble() * 2 - 1; return t; }
        /// Smooth 1D value noise, -1..1.
        public static float N(float x)
        {
            int i = Mathf.FloorToInt(x); float f = x - i; f = f * f * (3 - 2 * f);
            return T[i & 255] + (T[(i + 1) & 255] - T[i & 255]) * f;
        }
        /// Cheap repeatable 0..1 hash.
        public static float H(int n) { unchecked { uint x = (uint)n * 374761393u + 668265263u; x = (x ^ (x >> 13)) * 1274126177u; return ((x ^ (x >> 16)) & 0xFFFFFF) / 16777216f; } }
    }
}
