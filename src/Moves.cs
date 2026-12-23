using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FluxPrototype
{
    /// One beat of the map: which hands the mapper used there, how strong it is, the colours it had.
    struct Tap { public float t, beat, strength; public bool l, r; public Color? lc, rc; }

    enum Move { Boxing, Ladder, Wheel, OneTwoCut, OpenClose, Drums, Steering, Scissors, Sway, Stretch, Plane }

    /// The choreographer. A song is cut into phrases of 3 to 6 seconds. Each phrase gets ONE move out of a small set made by hand,
    /// chosen by how busy the music is there, and plays it twice, the second time mirrored. When the same rhythm comes back later in the
    /// song, its move comes back too, so a player learns it.
    /// The rhythm is always the mapper's: notes only ever sit on beats that are in the map.
    sealed class Choreographer
    {
        static readonly Move[] Calm = { Move.OpenClose, Move.Wheel, Move.Stretch, Move.Ladder };
        static readonly Move[] Mid = { Move.Boxing, Move.OneTwoCut, Move.Ladder, Move.OpenClose, Move.Sway, Move.Stretch };
        static readonly Move[] Busy = { Move.OneTwoCut, Move.Steering, Move.Drums, Move.Boxing, Move.Plane, Move.Scissors, Move.Stretch };

        const float Pre = 0.52f, Post = 0.40f;          // seconds kept free around yellow wires: arms out, arms back
        readonly float _gap, _chain, _tilt, _real; readonly bool _yellow;
        readonly List<FluxNote> _res = new List<FluxNote>(); readonly List<float> _used = new List<float>();
        readonly int[] _count = new int[11], _seen = Enumerable.Repeat(-9, 11).ToArray(); int _phrase;
        Color? _cl, _cr; float _last = -9, _lastYellow, _angle; int _hand, _yellowAt;
        sealed class Cluster { public ulong mask; public readonly List<Move> moves = new List<Move>(); public int part; }

        Choreographer(float gap, float chain, float tilt, float real, bool yellow) { _gap = gap; _chain = chain; _tilt = tilt; _real = real; _yellow = yellow; }

        public static List<FluxNote> Compose(List<Tap> taps, float gap, float chainGap, float tilt, float real, bool yellow)
        {
            var c = new Choreographer(gap, chainGap, tilt, real, yellow); if (taps.Count > 0) c.Run(taps); return c._res;
        }

        void Run(List<Tap> taps)
        {
            Tap a = taps[0], z = taps[taps.Count - 1]; float spb = z.beat - a.beat > 1 ? (z.t - a.t) / (z.beat - a.beat) : 0.5f * _real, len = 8;
            while (len * spb < 2.8f * _real && len < 64) len *= 2; while (len * spb > 6f * _real && len > 1) len /= 2;        // odd tempos: a phrase stays 3 to 6 seconds
            var ph = taps.GroupBy(g => Mathf.FloorToInt((g.beat + 0.02f) / len)).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
            float[] busy = ph.Select(p => p.Count + 0.5f * p.Count(g => g.l && g.r)).ToArray(), sorted = busy.OrderBy(x => x).ToArray();
            float lo = sorted[sorted.Length / 10], hi = sorted[sorted.Length * 9 / 10], before = 0; bool flat = hi < lo * 1.25f + 1;
            var known = new List<Cluster>(); Cluster prev = null; var m = Move.Boxing; bool again = false; _lastYellow = a.t;
            for (int i = 0; i < ph.Count; i++, _phrase++)
            {
                float s = busy[i] * 0.6f + busy[Mathf.Max(0, i - 1)] * 0.2f + busy[Mathf.Min(ph.Count - 1, i + 1)] * 0.2f, k = flat ? 0.6f : Mathf.Clamp01((s - lo) / (hi - lo));
                ulong mask = 0; foreach (var g in ph[i]) { int slot = Mathf.RoundToInt(Mathf.Repeat(g.beat + 0.02f, len) / len * 32) & 31; if (g.l) mask |= 1UL << slot; if (g.r) mask |= 1UL << (slot + 32); }
                again = !again && i > 0 && Mathf.Abs(k - before) < 0.30f;                                                          // second round of the same move
                if (!again)
                {
                    Cluster c = null; float best = 0.70f; foreach (var x in known) { float like = Bits(x.mask & mask) / (float)Mathf.Max(1, Bits(x.mask | mask)); if (like >= best) { best = like; c = x; } }
                    if (c == null) known.Add(c = new Cluster { mask = mask });
                    c.part = c == prev ? (c.part + 1) % 3 : 0; prev = c;                                                           // a part that goes on and on gets up to three moves
                    while (c.moves.Count <= c.part) c.moves.Add(Choose(k, c, (int)(mask % 9973)));
                    m = c.moves[c.part]; _count[(int)m]++;
                }
                int first = _res.Count; Emit(m, ph[i], again ? -1 : 1, k, len); _seen[(int)m] = _phrase;
                if (_yellow && _res.Count > first)
                {
                    if (k - before > 0.30f && i > 0) Yellow(_res[first]);                                                         // the drop: arms wide
                    else if (_res[_res.Count - 1].time - _lastYellow > 13f * _real && _res.Count - _yellowAt > 12) Yellow(_res[_res.Count - 1]);
                }
                for (int j = first; j < _res.Count; j++) if (_res[j].yellow) { _lastYellow = _res[j].time; _yellowAt = j; }
                before = k;
            }
            if (_yellow && _res.Count > 4) Yellow(_res[_res.Count - 1]);                                                          // every song ends with one
            var wires = _res.Where(n => n.yellow).Select(n => n.time).ToList();
            _res.RemoveAll(n => !n.yellow && wires.Any(t => n.time > t - Pre * _real && n.time < t + Post * _real));
        }
        static int Bits(ulong x) { int n = 0; while (x != 0) { x &= x - 1; n++; } return n; }

        Move Choose(float k, Cluster c, int seed)
        {
            var set = k < 0.34f ? Calm : k < 0.68f ? Mid : Busy; Move best = set[0]; float low = 1e9f;
            foreach (var m in set)
            {
                if (c.moves.Contains(m) || (!_yellow && m == Move.Plane)) continue;
                float v = _count[(int)m] + (_phrase - _seen[(int)m] <= 3 ? 4 : 0) + 1.2f * Noise.H(seed + (int)m * 131); if (v < low) { low = v; best = m; }
            }
            return best;
        }

        static bool Rods(Move m) => m == Move.Steering || m == Move.Scissors || m == Move.Sway || m == Move.Plane;

        /// Writes one phrase. h: 1 = left hand, -1 = right hand; every note stays on the side of its hand.
        void Emit(Move m, List<Tap> all, int dir, float k, float len)
        {
            float gap = _gap * Mathf.Lerp(1.35f, 1f, k);
            if (m == Move.Plane) gap = Mathf.Max(_chain * 1.25f, 0.30f * _real); else if (Rods(m)) gap = _chain * Mathf.Lerp(1.5f, 1f, k);
            else if (m == Move.Stretch) gap = Mathf.Max(gap, (Pre + 0.02f) * _real); else if (m == Move.OpenClose) gap = Mathf.Max(gap * 1.15f, 0.36f * _real);
            var p = Thin(all, gap, _used); float room = Rods(m) ? _gap : gap; p.RemoveAll(g => g.t - _last < room * 0.98f); if (p.Count == 0) return;
            if (_hand != 0 && p[0].t - _last < 0.5f * _real) dir = -_hand;                      // begin with the hand that has rested
            float turn = 0, was = p[0].t;
            for (int i = 0; i < p.Count; i++)
            {
                var g = p[i]; if (g.lc.HasValue) _cl = g.lc; if (g.rc.HasValue) _cr = g.rc;
                int h = i % 2 == 0 ? dir : -dir, q; float dt = (g.t - was) / _real, phase = g.beat / len * Mathf.PI * 2; was = g.t;
                switch (m)
                {
                    case Move.Boxing:       // jab jab, hook hook, body body, jab, BOTH
                        q = i % 8; if (q == 7) Both(m, g, 0, -0.16f); else if (q == 2 || q == 3) Punch(m, g, h, 0.47f, -0.20f); else if (q == 4 || q == 5) Punch(m, g, h, 0.22f, -0.45f); else Punch(m, g, h, 0.17f, -0.15f); break;
                    case Move.Ladder:       // left right left right, higher and wider each time (mirrored: down), then BOTH
                        q = i % 6; float up = dir > 0 ? q / 4f : 1 - q / 4f; if (q == 5) Both(m, g, 0, dir > 0 ? -0.06f : -0.44f); else Punch(m, g, h, Mathf.Lerp(0.15f, 0.44f, q / 4f), Mathf.Lerp(-0.46f, -0.07f, up)); break;
                    case Move.Wheel:        // each hand draws a circle on its own side
                        float a = (i / 2) * Mathf.PI / 3 * dir; Punch(m, g, h, 0.31f + 0.17f * Mathf.Cos(a), -0.26f + 0.19f * Mathf.Sin(a)); break;
                    case Move.OneTwoCut:    // one, two, CUT
                        q = i % 3; int lead = i / 3 % 2 == 0 ? dir : -dir; if (q < 2) Punch(m, g, q == 0 ? lead : -lead, 0.22f, -0.14f); else Rod(m, g, lead * 0.6f * _tilt, 0, -0.28f, false); break;
                    case Move.OpenClose:    // clap, both out, clap, both out
                        if (i % 2 == 0) Both(m, g, 0, -0.24f); else { Punch(m, g, 1, 0.46f, -0.18f); Punch(m, g, -1, 0.46f, -0.18f); _hand = 0; } break;
                    case Move.Drums:        // a low drum roll, two high ones, low, BOTH
                        q = i % 8; if (q == 7) Both(m, g, 0, -0.30f); else Punch(m, g, h, 0.18f, q == 4 || q == 5 ? -0.12f : -0.44f); break;
                    case Move.Steering:     // the beam turns like a steering wheel, there and back
                        turn += dt * 135f; Rod(m, g, (Mathf.PingPong(turn, 2 * _tilt) - _tilt) * dir, 0, -0.30f, true); break;
                    case Move.Scissors:     // cuts that cross each other
                        Rod(m, g, i == 0 ? dir * 0.65f * _tilt : Mathf.MoveTowards(_angle, (i % 2 == 0 ? dir : -dir) * 0.65f * _tilt, 280f * dt), 0, -0.28f, true); break;
                    case Move.Sway:         // the whole body leans from side to side
                        Rod(m, g, Mathf.Sin(phase * 2) * 0.6f * _tilt * dir, 0.18f * Mathf.Sin(phase * 2) * dir, -0.30f - 0.08f * Mathf.Cos(phase * 4), true); break;
                    case Move.Plane:        // arms wide like wings, a whole run of yellow wires
                        Rod(m, g, Mathf.Sin(phase * 2) * 19f * dir, 0.06f * Mathf.Sin(phase * 2) * dir, -0.27f, true); Yellow(_res[_res.Count - 1]); break;
                    default:                // clap and STRETCH; without yellow wires clap and cut
                        if (i % 2 == 0) Both(m, g, 0, -0.26f); else { Rod(m, g, (i % 4 == 1 ? 1 : -1) * 9f * dir, 0, -0.27f, false); if (_yellow) Yellow(_res[_res.Count - 1]); } break;
                }
                _used.Add(g.t); _last = g.t;
            }
        }

        void Punch(Move m, Tap g, int h, float x, float y) { _res.Add(new FluxNote { time = g.t, kind = h > 0 ? Kind.OrbL : Kind.OrbR, pos = new Vector2(-h * x, y), own = h > 0 ? _cl : _cr, move = m }); _hand = h; }
        void Both(Move m, Tap g, float x, float y) { _res.Add(new FluxNote { time = g.t, kind = Kind.Double, pos = new Vector2(x, y), move = m }); _hand = 0; }
        void Rod(Move m, Tap g, float angle, float x, float y, bool chain) { _res.Add(new FluxNote { time = g.t, kind = Kind.Rod, pos = new Vector2(x, y), angle = angle, chain = chain, move = m }); _angle = angle; _hand = 0; }
        static void Yellow(FluxNote n)
        {
            if (n.kind != Kind.Rod) { n.kind = Kind.Rod; n.angle = 0; n.own = null; n.chain = false; }
            n.yellow = true; n.angle = Mathf.Clamp(n.angle, -20f, 20f); n.pos = new Vector2(Mathf.Clamp(n.pos.x, -0.08f, 0.08f), -0.27f);
        }

        /// Greedy: strongest beat first, nothing nearer than gap to what is already taken.
        static List<Tap> Thin(List<Tap> src, float gap, List<float> taken)
        {
            var times = new List<float>(taken.Skip(Mathf.Max(0, taken.Count - 4))); times.Sort(); var res = new List<Tap>();
            foreach (var g in src.OrderByDescending(x => x.strength).ThenBy(x => x.t))
            {
                int k = times.BinarySearch(g.t); if (k < 0) k = ~k;
                if ((k < times.Count && times[k] - g.t < gap * 0.98f) || (k > 0 && g.t - times[k - 1] < gap * 0.98f)) continue;
                times.Insert(k, g.t); res.Add(g);
            }
            res.Sort((x, y) => x.t.CompareTo(y.t)); return res;
        }
    }
}
