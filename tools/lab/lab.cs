// Runs the choreographer on map rhythms from maps.py without the game and checks what a body can do. Input lines: "# name|diff" and "time beat l r strength".
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using UnityEngine;
namespace FluxPrototype
{
    enum Kind { OrbL, OrbR, Double, Rod }
    sealed class FluxNote { public float time, angle; public Kind kind; public Vector2 pos; public bool chain, yellow; public Move move; public Color? own; }
    static class Noise { public static float H(int n) { unchecked { uint x = (uint)n * 374761393u + 668265263u; x = (x ^ (x >> 13)) * 1274126177u; return ((x ^ (x >> 16)) & 0xffffff) / 16777216f; } } }
    static class Lab
    {
        static readonly float[] Gap = { 0.72f, 0.56f, 0.42f, 0.33f, 0.27f }, Chain = { 0.46f, 0.36f, 0.27f, 0.21f, 0.17f }, Tilt = { 25f, 38f, 52f, 64f, 74f };
        static void Main(string[] a)
        {
            float density = float.Parse(a[1], CultureInfo.InvariantCulture); string name = null; var taps = new List<Tap>(); bool show = a.Length > 2;
            foreach (var l in File.ReadLines(a[0]).Append("# end|0"))
            {
                if (l[0] != '#') { var f = l.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); taps.Add(new Tap { t = f[0], beat = f[1], l = f[2] > 0, r = f[3] > 0, strength = f[4] }); continue; }
                if (taps.Count > 0) One(name, taps, density, show && name.Contains(a[2])); name = l.Substring(2); taps.Clear();
            }
        }
        static void One(string name, List<Tap> taps, float density, bool show)
        {
            int d = int.Parse(name.Split('|')[1]); float gap = Gap[d] / density, chain = Chain[d] / Mathf.Sqrt(density);
            var n = Choreographer.Compose(taps, gap, chain, Tilt[d], 1, true).OrderBy(x => x.time).ToList(); var beats = new HashSet<float>(taps.Select(x => x.t));
            var bad = new List<string>(); FluxNote L = null, R = null, last = null; float fast = 0, same = 9, turn = 0;
            foreach (var x in n)
            {
                if (!beats.Contains(x.time)) bad.Add($"off beat {x.time}"); if ((x.kind == Kind.OrbL && x.pos.x > 0) || (x.kind == Kind.OrbR && x.pos.x < 0)) bad.Add($"wrong side {x.time}");
                if (last != null && x.time - last.time > 0.001f && x.time - last.time < chain * 0.97f) bad.Add($"too close {x.time:0.00} after {x.time - last.time:0.000}");
                if (last != null && last.yellow != x.yellow && x.time - last.time < (x.yellow ? 0.5f : 0.38f)) bad.Add($"no time for the arms {x.time:0.00} ({x.time - last.time:0.00})");
                Vector2 H(FluxNote y, int s) => y.kind == Kind.Rod ? y.pos + (Vector2)new Vector3(Mathf.Cos(y.angle * Mathf.Deg2Rad), Mathf.Sin(y.angle * Mathf.Deg2Rad)) * (s * (y.yellow ? 0.53f : 0.30f)) : y.kind == Kind.Double ? y.pos + new Vector2(0.09f * s, 0) : y.pos;
                if (x.kind != Kind.OrbR) { if (L != null) { float dt = x.time - L.time; fast = Mathf.Max(fast, (H(x, -1) - H(L, -1)).magnitude / dt); if (x.kind == Kind.OrbL && L.kind == Kind.OrbL) same = Mathf.Min(same, dt); } L = x; }
                if (x.kind != Kind.OrbL) { if (R != null) { float dt = x.time - R.time; fast = Mathf.Max(fast, (H(x, 1) - H(R, 1)).magnitude / dt); if (x.kind == Kind.OrbR && R.kind == Kind.OrbR) same = Mathf.Min(same, dt); } R = x; }
                if (last != null && last.kind == Kind.Rod && x.kind == Kind.Rod) turn = Mathf.Max(turn, Mathf.Abs(x.angle - last.angle) / (x.time - last.time)); last = x;
            }
            float len = taps[taps.Count - 1].t - taps[0].t; string Seq() { var s = new List<string>(); float from = 0; string cur = null; foreach (var x in n) if (cur != x.move.ToString()) { if (cur != null) s.Add($"{cur} {x.time - from:0}s"); cur = x.move.ToString(); from = x.time; } return string.Join(", ", s); }
            Console.WriteLine($"{name,-38} {len,4:0}s {taps.Count,5} beats {n.Count,4} notes {n.Count / len,4:0.0}/s  L{n.Count(x => x.kind == Kind.OrbL)} R{n.Count(x => x.kind == Kind.OrbR)} both{n.Count(x => x.kind == Kind.Double)} rod{n.Count(x => x.kind == Kind.Rod && !x.yellow)} yellow{n.Count(x => x.yellow)} | hand {fast:0.0} m/s, same hand {same:0.00}s, turn {turn:0} deg/s | bad {bad.Count} {string.Join("; ", bad.Take(3))}");
            if (show) Console.WriteLine("   " + Seq());
        }
    }
}
