using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FluxPrototype
{
    enum Kind { OrbL, OrbR, Double, Rod }

    sealed class FluxNote
    {
        public float time;          // song time
        public Kind kind;
        public Vector2 pos;         // metres; x from the centre line, y from eye height
        public float angle;         // rods: angle of the tether that cuts it best, degrees from horizontal
        public bool chain;          // part of a rod run
        public Move move;           // which move of the choreography it belongs to
        // runtime
        public bool spawned, done, yellow, wrong;   // yellow: only the stretched yellow string cuts it, all other rods need the normal one / wrong: the other string went through
        public float eyeY;
        public Vector3 world, prevWorld; public bool hasPrev;
        public float touchL = -9, touchR = -9, speedL, speedR, bestL = 9, bestR = 9; public float nearL = 9, nearR = 9;
        public NoteView view;
        public Color? own; public Color color;      // the map's colour for this note / what it is drawn in
        public bool swapped;                        // moved to the other hand, keeps that hand's colour
    }

    /// Reads the beats out of any normal Beat Saber map. What is played on them is made in Moves.cs.
    static class FluxChart
    {
        // seconds between things, by difficulty: Easy Normal Hard Expert Expert+
        static readonly float[] Gap = { 0.72f, 0.56f, 0.42f, 0.33f, 0.27f };
        static readonly float[] ChainGap = { 0.46f, 0.36f, 0.27f, 0.21f, 0.17f };
        static readonly float[] Tilt = { 25f, 38f, 52f, 64f, 74f };

        public static int DiffIndex(BeatmapDifficulty d) => Mathf.Clamp((int)d, 0, 4);

        public static List<FluxNote> Build(IReadonlyBeatmapData data, BeatmapDifficulty difficulty, float density, float timeScale, float startTime, bool yellow = true)
        {
            int d = DiffIndex(difficulty); float real = Mathf.Max(0.3f, timeScale);                    // faster song = notes must be further apart in song time
            var res = Choreographer.Compose(Group(data, startTime + 1.2f * real), Gap[d] / density * real, ChainGap[d] / Mathf.Sqrt(density) * real, Tilt[d], real, yellow);
            res.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.kind.CompareTo(b.kind)); return res;
        }

        static List<Tap> Group(IReadonlyBeatmapData data, float minTime)
        {
            var res = new List<Tap>(); Tap cur = default; bool open = false, both = false;
            foreach (var n in data.GetBeatmapDataItems<NoteData>(0).OrderBy(x => x.time))
            {
                if (n.colorType == ColorType.None || n.gameplayType == NoteData.GameplayType.Bomb || n.gameplayType == NoteData.GameplayType.BurstSliderElement) continue;
                if (n.time < minTime || IsFake(n)) continue;
                if (!open || n.time - cur.t > 0.045f)
                {
                    if (open) res.Add(cur);
                    cur = new Tap { t = n.time, beat = n.beat, strength = Strength(n.beat) }; open = true; both = false;
                }
                if (n.colorType == ColorType.ColorA) { if (!cur.l) { cur.l = true; cur.lc = LevelColors.Of(n); } }
                else if (!cur.r) { cur.r = true; cur.rc = LevelColors.Of(n); }
                if (cur.l && cur.r && !both) { both = true; cur.strength += 0.3f; }
            }
            if (open) res.Add(cur);
            return res;
        }

        static float Strength(float beat)
        {
            float f = beat - Mathf.Floor(beat); if (f > 0.97f) f = 0;
            if (f < 0.03f) return Mathf.RoundToInt(beat) % 2 == 0 ? 1.05f : 1f;
            if (Mathf.Abs(f - 0.5f) < 0.03f) return 0.7f;
            if (Mathf.Abs(f - 0.25f) < 0.03f || Mathf.Abs(f - 0.75f) < 0.03f) return 0.42f;
            return 0.3f;
        }
        // Noodle maps carry decoration notes that are not meant to be hit
        static bool IsFake(NoteData n)
        {
            var t = n.GetType(); if (t == typeof(NoteData)) return false;
            if (!(t.GetProperty("customData")?.GetValue(n) is IDictionary<string, object> cd)) return false;
            return True(cd, "NE_fake") || True(cd, "_fake") || True(cd, "uninteractable") || (cd.TryGetValue("_interactable", out var v) && v is bool b && !b);
        }
        static bool True(IDictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is bool b && b;
    }
}
