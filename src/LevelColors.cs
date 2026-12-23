using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FluxPrototype
{
    /// The hands wear the level's colours: first its colour scheme (map, stage or the player's own override, exactly what the sabers would get),
    /// then the colour of single notes when a map (Chroma) paints them during the song.
    static class LevelColors
    {
        static readonly Color Dark = new Color(0.27f, 0.27f, 0.37f), Bright = new Color(1f, 0.97f, 1f);
        static readonly Color SchemeRed = new Color(0.784f, 0.078f, 0.078f), SchemeBlue = new Color(0.157f, 0.557f, 0.824f);     // the game's standard pair

        static float Dist(Color a, Color b) { float r = a.r - b.r, g = a.g - b.g, bl = a.b - b.b; return Mathf.Sqrt(r * r + g * g + bl * bl); }

        /// Same colour, but strong enough to be seen as light: greys become white or "dark", the rest shines.
        static Color Vivid(Color c)
        {
            Color.RGBToHSV(new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b)), out float h, out float s, out float v);
            if (v < 0.22f || (s < 0.18f && v < 0.5f)) return Dark;
            if (s < 0.18f) return Bright;
            return Deep(h, Mathf.Max(Mathf.Lerp(s, 1f, 0.5f), 0.8f));
        }
        static Color Deep(float h, float s)
        {
            var c = Color.HSVToRGB(h, s, 1f);
            for (int i = 0; i < 8 && 0.21f * c.r * c.r + 0.72f * c.g * c.g + 0.07f * c.b * c.b < 0.13f; i++) c = Color.Lerp(c, Color.white, 0.07f);      // pure deep blue is nearly invisible in a headset
            return c;
        }

        /// You must always see at a glance which hand a note is for: two clearly different hues, or one strong colour and white.
        /// (Dark grey against white looked right in a black and white map, but every miss of a real player there was a hit with the wrong hand.)
        static void Separate(ref Color l, ref Color r)
        {
            bool lc = Hue(l, out float hl), rc = Hue(r, out float hr);
            if (lc && rc) { if (Mathf.Abs(Mathf.DeltaAngle(hl * 360, hr * 360)) < 45f) r = Bright; }
            else if (lc) r = Bright;
            else if (rc) l = Bright;
            else if (r == Dark && l != Dark) { r = Violet; l = Bright; }
            else { l = Violet; r = Bright; }
        }
        static readonly Color Violet = new Color(0.50f, 0.16f, 1f);
        static bool Hue(Color c, out float h) { Color.RGBToHSV(c, out h, out float s, out _); return c != Dark && s > 0.3f; }

        /// What the level itself wants: its painted difficulty, its own scheme, or the colours of its stage. The player's "override colors" option does not count here.
        static string Own(GameplayCoreSceneSetupData s, out Color l, out Color r)
        {
            ColorScheme c = null; string from = "stage"; var k = s.beatmapKey;
            try { c = s.beatmapLevel.GetColorScheme(k.beatmapCharacteristic, k.difficulty); if (c != null && c.overrideNotes) from = "level"; else c = null; } catch (Exception) { c = null; }
            if (c == null) c = (s.originalEnvironmentInfo ? s.originalEnvironmentInfo : s.targetEnvironmentInfo).colorScheme.colorScheme;
            l = c.saberAColor; r = c.saberBColor;
            var d = SongCore.Collections.GetCustomLevelSongDifficultyData(k); if (d == null) return from;
            if (d._colorLeft != null) { l = new Color(d._colorLeft.r, d._colorLeft.g, d._colorLeft.b); from = "map"; }
            if (d._colorRight != null) { r = new Color(d._colorRight.r, d._colorRight.g, d._colorRight.b); from = "map"; }
            return from;
        }

        static Color _baseL, _baseR, _goL, _goR;

        /// Colours for the whole level, then for every note. Call before anything is drawn.
        public static void Begin(GameplayCoreSceneSetupData setup, List<FluxNote> notes)
        {
            string mode = PluginConfig.Instance.HandColors, from = mode; int painted = 0; bool own = mode != "Red and blue"; Color a = SchemeRed, b = SchemeBlue;
            if (mode == "My colors") { a = setup.colorScheme.saberAColor; b = setup.colorScheme.saberBColor; }
            else if (own) from = Own(setup, out a, out b);
            if (Dist(a, SchemeRed) < 0.08f && Dist(b, SchemeBlue) < 0.08f) { _baseL = Pal.Red; _baseR = Pal.Cyan; } else { _baseL = Vivid(a); _baseR = Vivid(b); }
            Color l = _baseL, r = _baseR, ll = l, rr = r; Separate(ref ll, ref rr); Pal.Left = _goL = ll; Pal.Right = _goR = rr;

            Pal.Both = Pal.Pink; float best = -1;
            foreach (var c in new[] { Pal.Pink, Bright, new Color(0.30f, 1f, 0.35f), new Color(1f, 0.50f, 0.05f) }) { float d = Mathf.Min(Dist(c, ll), Dist(c, rr)); if (d > best) { best = d; Pal.Both = c; } if (d > 0.55f) break; }
            Pal.BothDeep = Pal.Both == Pal.Pink ? Pal.Magenta : Pal.Both;

            foreach (var n in notes)
            {
                if (n.kind != Kind.OrbL && n.kind != Kind.OrbR) continue;
                bool left = n.kind == Kind.OrbL; if (own && n.own.HasValue) painted++;
                if (!n.swapped) { Color c = own && n.own.HasValue ? Vivid(n.own.Value) : left ? _baseL : _baseR; if (left) l = c; else r = c; }
                ll = l; rr = r; Separate(ref ll, ref rr); n.color = left ? ll : rr;
            }
            Plugin.Log.Info($"FLUX colors: left {Hex(Pal.Left)} right {Hex(Pal.Right)} both {Hex(Pal.Both)}, from {from}: {Hex(a)} {Hex(b)}, {painted} notes with their own color");
        }

        /// Each hand glides to the colour of the next note it has to punch.
        public static void Follow(List<FluxNote> live, float dt)
        {
            FluxNote a = null, b = null;
            foreach (var n in live) { if (n.done) continue; if (n.kind == Kind.OrbL) { if (a == null || n.time < a.time) a = n; } else if (n.kind == Kind.OrbR) { if (b == null || n.time < b.time) b = n; } }
            if (a != null) _goL = a.color; if (b != null) _goR = b.color;
            float k = 1 - Mathf.Exp(-dt * 11f); Pal.Left = Color.Lerp(Pal.Left, _goL, k); Pal.Right = Color.Lerp(Pal.Right, _goR, k);
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        /// The colour a map gives to one note (Chroma: "color", older maps "_color").
        public static Color? Of(NoteData n)
        {
            var t = n.GetType(); if (t == typeof(NoteData) || !(t.GetProperty("customData")?.GetValue(n) is IDictionary<string, object> cd)) return null;
            if (!cd.TryGetValue("color", out var v) && !cd.TryGetValue("_color", out v)) return null;
            if (!(v is System.Collections.IList c) || c.Count < 3) return null;
            try { float F(int i) => Convert.ToSingle(c[i], CultureInfo.InvariantCulture); return new Color(F(0), F(1), F(2)); } catch (Exception) { return null; }
        }
    }
}
