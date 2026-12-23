using UnityEngine;

namespace FluxPrototype
{
    /// All debris and sparks in one mesh: needles, glassy shards, soft dots and shock rings.
    sealed class Sparks
    {
        enum T : byte { Needle, Shard, Dot, Ring }
        struct P { public T type; public Vector3 pos, vel; public float life, max, size; public Color c; public Quaternion rot; public Vector3 spin; public Vector3 a, b, cc; }
        const int N = 1400;
        readonly P[] _p = new P[N]; int _next, _alive;
        readonly GlowMesh _m; public readonly MeshRenderer r;

        public Sparks(Gfx g, Transform root) { _m = new GlowMesh("FluxSparks", 6144); r = Gfx.NewObject("Sparks", root, _m.mesh, g.glow, 30); }

        void Add(P p) { p.max = p.life; _p[_next] = p; _next = (_next + 1) % N; }

        public void Needles(Vector3 at, Vector3 dir, float spread, float speed, int n, Color c, float size = 1f)
        {
            for (int i = 0; i < n; i++)
            {
                Vector3 v = (dir + Random.insideUnitSphere * spread) * speed * Random.Range(0.35f, 1.25f);
                Add(new P { type = T.Needle, pos = at + Random.insideUnitSphere * 0.05f, vel = v, life = Random.Range(0.25f, 0.75f), size = Random.Range(0.8f, 1.6f) * size, c = Color.Lerp(c, Color.white, Random.value * 0.65f) });
            }
        }
        public void Shards(Vector3 at, Vector3 dir, float speed, int n, Color c, float size = 1f)
        {
            for (int i = 0; i < n; i++)
            {
                float s = Random.Range(0.009f, 0.022f) * size;
                Add(new P
                {
                    type = T.Shard, pos = at + Random.insideUnitSphere * 0.09f, vel = (dir * 0.7f + Random.insideUnitSphere) * speed * Random.Range(0.4f, 1.2f), life = Random.Range(0.6f, 1.3f), size = 1, c = c,
                    rot = Random.rotation, spin = Random.insideUnitSphere * 420f, a = Random.insideUnitSphere * s * 1.5f, b = Random.insideUnitSphere * s * 1.5f, cc = Random.insideUnitSphere * s * 1.5f
                });
            }
        }
        public void Dots(Vector3 at, Vector3 dir, float speed, int n, Color c)
        {
            for (int i = 0; i < n; i++)
                Add(new P { type = T.Dot, pos = at + Random.insideUnitSphere * 0.08f, vel = (dir + Random.insideUnitSphere * 0.8f) * speed * Random.Range(0.2f, 1f), life = Random.Range(0.5f, 1.3f), size = Random.Range(0.006f, 0.015f), c = c });
        }
        public void Ring(Vector3 at, float size, Color c, float life = 0.35f) => Add(new P { type = T.Ring, pos = at, life = life, size = size, c = c });

        public void Tick(float dt, Vector3 eye)
        {
            _m.Begin(); _alive = 0;
            float drag = Mathf.Exp(-2.2f * dt);
            for (int i = 0; i < N; i++)
            {
                ref P p = ref _p[i]; if (p.life <= 0) continue;
                p.life -= dt; if (p.life <= 0) continue;
                _alive++;
                p.vel *= drag; p.vel.y -= (p.type == T.Shard ? 1.6f : 0.5f) * dt; p.pos += p.vel * dt;
                float k = p.life / p.max, room = Mathf.Clamp01(((p.pos - eye).sqrMagnitude - 0.06f) * 5f);        // nothing flares up right in the player's face
                if (room <= 0) continue; float kk = k * room;
                switch (p.type)
                {
                    case T.Needle:
                    {
                        float sp = p.vel.magnitude; if (sp < 1e-4f) break;
                        Vector3 d = p.vel / sp * Mathf.Clamp(sp * 0.034f, 0.012f, 0.16f) * p.size;
                        var c = Pal.Lit(p.c, 1.5f * kk, 0.55f * kk);
                        _m.Line(p.pos - d * 0.5f, p.pos + d * 0.5f, 0.0045f * p.size, 0.0015f * p.size, c, c, eye); break;
                    }
                    case T.Shard:
                    {
                        p.rot = Quaternion.Euler(p.spin * dt) * p.rot;
                        Vector3 a = p.pos + p.rot * p.a, b = p.pos + p.rot * p.b, c = p.pos + p.rot * p.cc, d = p.pos - p.rot * (p.a + p.b) * 0.5f;
                        float s = Mathf.Abs(Vector3.Dot(p.rot * Vector3.forward, Vector3.back)), f = Mathf.Clamp01(k * 2.2f) * room;
                        _m.Tri(a, b, c, Pal.Lit(p.c, (0.45f + 1.0f * s) * f, 0.5f * f)); _m.Tri(a, b, d, Pal.Lit(p.c, (0.9f - 0.5f * s) * f, 0.45f * f)); break;
                    }
                    case T.Dot:
                    {
                        Vector3 rgt = Vector3.Cross(Vector3.up, p.pos - eye).normalized * p.size;
                        _m.Sprite(p.pos, rgt, Vector3.up * p.size, Pal.Lit(p.c, 1.8f * kk, 0.7f * kk), false); break;
                    }
                    case T.Ring:
                    {
                        float s = p.size * (1.1f - 0.85f * k * k); float f = k * k * 0.7f;
                        _m.Sprite(p.pos, Vector3.right * s, Vector3.up * s, Pal.Lit(p.c, 1.1f * f, 0.28f * f), true); break;
                    }
                }
            }
            r.enabled = _alive > 0; if (_alive > 0) _m.Upload();
        }
        public void Dispose() => _m.Dispose();
    }
}
