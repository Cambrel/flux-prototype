using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Libraries.HM.HMLib.VR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Zenject;

namespace FluxPrototype
{
    /// What the mod knows about the level being played; the Harmony patches read it.
    static class Session
    {
        public static bool Active;                 // this level runs as FLUX
        public static FluxController Current;
        public static LevelCompletionResults Last; // results we produced ourselves
        public static string LastKey;
        public static bool MapWorld;               // the map builds its own world: keep it, FLUX only adds hands and notes

        /// True for maps with prefabs, post effects or an edited stage (Vivify / Chroma). Read by reflection: those mods are optional.
        public static bool HasOwnWorld(IReadonlyBeatmapData data)
        {
            try
            {
                if (data.GetType().GetProperty("customEventDatas")?.GetValue(data) is IEnumerable events)
                    foreach (var e in events)
                        switch (e.GetType().GetProperty("eventType")?.GetValue(e) as string)
                        {
                            case "InstantiatePrefab": case "Blit": case "ApplyPostProcessing": case "SetRenderingSettings": case "CreateScreenTexture": return true;
                        }
                return data.GetType().GetProperty("customData")?.GetValue(data) is IDictionary<string, object> cd && (Any(cd, "environment") || Any(cd, "_environment"));
            }
            catch (Exception x) { Plugin.Log.Warn("could not read the map's own world: " + x.Message); return false; }
        }
        static bool Any(IDictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is ICollection c && c.Count > 0;
    }

    [DefaultExecutionOrder(20000)]      // after the scripts that move the player
    sealed class FluxController : MonoBehaviour
    {
        [Inject] readonly AudioTimeSyncController _audio = null;
        [Inject] readonly IReadonlyBeatmapData _data = null;
        [Inject] readonly GameplayCoreSceneSetupData _setup = null;
        [Inject] readonly SaberManager _sabers = null;
        [Inject] readonly GameEnergyCounter _energy = null;
        [Inject] readonly IVRPlatformHelper _vr = null;
        [InjectOptional] readonly HapticFeedbackManager _haptics = null;
        [InjectOptional] readonly PauseController _pause = null;
        [InjectOptional] readonly ILevelEndActions _end = null;
        [InjectOptional] readonly BasicSpectrogramData _spectrum = null;

        // seconds of approach and metres per second, Easy..Expert+
        static readonly float[] Lead = { 2.5f, 2.25f, 2.0f, 1.8f, 1.65f }, Speed = { 8.5f, 9.8f, 11.2f, 12.8f, 14.2f };
        const float OrbZ = 0.50f, RodZ = 0.42f, PairZ = 0.46f, GoneZ = -0.30f;

        Gfx _gfx; Tunnel _world; Hands _hands; NoteMeshes _meshes; Sparks _sparks; Sound _sound; Hud _hud; Crew _crew; Action[] _jobsAll, _jobsWorld;
        List<FluxNote> _notes; int _next; readonly List<FluxNote> _live = new List<FluxNote>();
        HandPose _l, _r; Camera _cam; float _eyeY = 1.62f; bool _eyeSet;
        float _lead, _speed, _lastSong = float.NaN; bool _hidden, _ended; int _beat = -1;
        HapticPresetSO _hPunch, _hSlice;

        // score
        public int score, baseScore, maxBase, combo, maxCombo, good, missed, multiplier = 1, yellowCut, yellowAll, bestHit, hitSum; int _multStep;
        int _sliceStep, _wrongFar, _wrongNear; float _missGlow; bool _told, _yellowOn;
        public float Ratio => maxBase > 0 ? (float)baseScore / maxBase : 1f;
        public int NoteCount => _notes?.Count ?? 0;
        public IReadOnlyList<FluxNote> Notes => _notes;
        public float SongTime => _audio.songTime;
        public Bot bot;

        static Vector3 HitPoint(FluxNote n, float eye, float z) => new Vector3(n.pos.x, eye + n.pos.y, z);
        static float HitZ(Kind k) => k == Kind.Rod ? RodZ : k == Kind.Double ? PairZ : OrbZ;

        /// Runs before the first map script does.
        [Inject] void Construct() { string w = PluginConfig.Instance.World; Session.MapWorld = w == "Song's stage" || (w != "FLUX tunnel" && Session.HasOwnWorld(_data)); Gfx.Lift = Session.MapWorld ? 200 : 0; }

        void Start()
        {
            Session.Current = this;
            int d = FluxChart.DiffIndex(_setup.beatmapKey.difficulty); _lead = Lead[d]; _speed = Speed[d];
            var cfg = PluginConfig.Instance; float density = cfg.Density == "Chill" ? 0.75f : cfg.Density == "Wild" ? 1.3f : 1f;
            _notes = FluxChart.Build(_data, _setup.beatmapKey.difficulty, density, _audio._initData.timeScale, _audio._initData.startSongTime, _yellowOn = cfg.YellowWires != "Off"); yellowAll = _notes.Count(n => n.yellow);
            Plugin.Log.Info($"FLUX: {_setup.beatmapLevel.songName} {_setup.beatmapKey.difficulty}: {_notes.Count} notes ({_notes.Count(n => n.kind == Kind.OrbL)} left, {_notes.Count(n => n.kind == Kind.OrbR)} right, {_notes.Count(n => n.kind == Kind.Double)} pink, {_notes.Count(n => n.kind == Kind.Rod)} rods), {yellowAll} of them yellow");

            LevelColors.Begin(_setup, _notes); _hold = cfg.Intro != "Off";
            _gfx = new Gfx(); _world = new Tunnel(_gfx, transform); _meshes = new NoteMeshes(_gfx, transform); foreach (var n in _notes) if (n.kind == Kind.OrbL || n.kind == Kind.OrbR) _meshes.OrbOf(n.color); _world.Off = Session.MapWorld; _hands = new Hands(_gfx, transform); _sparks = new Sparks(_gfx, transform); _crew = new Crew();
            _jobsAll = new Action[] { _hands.BuildTether, _hands.BuildL, _hands.BuildR, _world.BuildRings, _world.BuildGems }; _jobsWorld = new Action[] { _world.BuildRings, _world.BuildGems };
            _sound = new Sound(gameObject) { volume = Mathf.Clamp01(_setup.playerSpecificSettings.sfxVolume) };
            _hud = new Hud(transform) { hidden = _setup.playerSpecificSettings.noTextsAndHuds };
            _hPunch = Haptic(0.07f, 1f, 0.35f); _hSlice = Haptic(0.09f, 0.75f, 0.8f);
            if (_pause) { _pause.didPauseEvent += OnPause; _pause.didStartToResumeEvent += OnResume; }
            if (_end != null) _end.levelFailedEvent += OnFail;
            if (!_hold) HowTo();
            StartCoroutine(HideOldWorld());
        }

        void HowTo() { var cfg = PluginConfig.Instance; if (cfg.Intros < 3) { cfg.Intros++; _told = true; _hud.Say("PUNCH each ring with the hand of the same color\nCUT the rods with the beam between your hands\nYELLOW WIRES = hands far apart\nWIDE RINGS = both hands together", 6.5f, Color.white); } }

        static HapticPresetSO Haptic(float len, float str, float freq)
        {
            var h = ScriptableObject.CreateInstance<HapticPresetSO>(); h._duration = len; h._strength = str; h._frequency = freq; h._continuous = false; h._useAdvancedHapticsOnSupportedPlatforms = false; return h;
        }
        void Buzz(bool left, HapticPresetSO p) { if (_haptics) _haptics.PlayHapticFeedback(left ? XRNode.LeftHand : XRNode.RightHand, p); }

        void OnPause() { _hidden = true; _sound.HoldIntro(true); }
        void OnResume() { _hidden = false; _sound.HoldIntro(false); _l.live = _r.live = false; }
        void OnFail() { _ended = true; }

        /// The song's normal stage goes dark; FLUX brings its own world.
        IEnumerator HideOldWorld()
        {
            if (Session.MapWorld)
            {   // the mapper's stage stays exactly as built, only the normal score display goes
                Plugin.Log.Info("FLUX: this map has its own world, keeping it");
                for (int i = 0; i < 6; i++) { yield return new WaitForSecondsRealtime(0.2f); foreach (var h in Resources.FindObjectsOfTypeAll<CoreGameHUDController>()) if (h.gameObject.scene.IsValid() && h.gameObject.activeSelf) h.gameObject.SetActive(false); }
                foreach (var fx in Resources.FindObjectsOfTypeAll<SaberClashEffect>()) if (fx.gameObject.scene.IsValid()) fx.gameObject.SetActive(false);
                yield break;
            }
            string env = _setup.targetEnvironmentInfo.sceneInfo.sceneName;
            for (int pass = 0; pass < 8; pass++)
            {
                yield return pass == 0 ? null : new WaitForSecondsRealtime(0.3f);
                var sc = SceneManager.GetSceneByName(env);
                if (!sc.IsValid() || !sc.isLoaded) continue;
                foreach (var root in sc.GetRootGameObjects()) Strip(root.transform, pass);
            }
            foreach (var fx in Resources.FindObjectsOfTypeAll<SaberClashEffect>()) if (fx.gameObject.scene.IsValid()) fx.gameObject.SetActive(false);
        }
        void Strip(Transform t, int pass)
        {
            if (t.GetComponent<Context>() || t.GetComponentInChildren<Context>(true))
            {   // keep the injection container alive, switch off only what hangs next to it
                foreach (var r in t.GetComponents<Renderer>()) r.enabled = false;
                foreach (Transform c in t) Strip(c, pass);
                return;
            }
            if (t.gameObject.activeSelf) { if (Plugin.Testing) Plugin.Log.Debug($"stage off [{pass}]: {t.name}"); t.gameObject.SetActive(false); }
        }

        // ---- frame ----------------------------------------------------------------------------------------

        public double cost; public int costFrames; public readonly double[] laps = new double[5]; double _lap;
        void Lap(int i) { if (!Plugin.Testing) return; double t = _watch.Elapsed.TotalMilliseconds; laps[i] += t - _lap; _lap = t; }
        public string Costs => $"{cost / costFrames:0.00} ms per frame (logic {laps[0] / costFrames:0.00}, build {laps[1] / costFrames:0.00}, upload {laps[2] / costFrames:0.00}, sparks {laps[3] / costFrames:0.00}, text {laps[4] / costFrames:0.00})";
         readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        public bool Hidden => _hidden; public string HandState => $"left {(_l.live ? "on" : "OFF")} right {(_r.live ? "on" : "OFF")}";

        // The intro runs while the game waits to start the song (Intro.cs). Until then no notes and no numbers.
        Intro _intro; bool _hold; public bool InIntro => _intro != null; public float IntroTime => _intro != null ? _intro.t : -1;
        public void StartIntro() { if (_notes == null || _intro != null) return; _hold = true; _intro = new Intro(_gfx, transform); _sound.PlayIntro(); }
        void EndIntro() { _hold = false; if (_intro != null) { _intro.Dispose(); _intro = null; } HowTo(); }

        void LateUpdate()
        {
            if (_notes == null) return;
            if (!Plugin.Testing) { Frame(); return; }
            _watch.Restart(); _lap = 0; Frame(); cost += _watch.Elapsed.TotalMilliseconds; costFrames++;
        }
        void Frame()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f), song = _audio.songTime, ts = Mathf.Max(0.1f, _audio.timeScale);
            if (!_cam || !_cam.isActiveAndEnabled) _cam = Camera.main;
#if FLUX_DEV
            if (bot != null && bot.real && _cam) _cam.transform.position = _base + Quaternion.Inverse(_unturn) * (bot.person + new Vector3(0, 1.62f, 0));
#endif
            Ride(song, dt); Vector3 eye = _cam ? Local(_cam.transform.position) : new Vector3(0, 1.62f, 0);
            if (_cam && eye.y > 0.4f)                                   // 0 = headset not tracked yet
            {
                float wantY = Mathf.Clamp(eye.y, 0.95f, 2.1f), off = Mathf.Abs(wantY - _eyeY);
                _eyeY = _eyeSet ? Mathf.Lerp(_eyeY, wantY, 1 - Mathf.Exp(-dt * (off > 0.18f ? 5f : 0.3f))) : wantY; _eyeSet = true;    // calm while dancing, quick after sitting down
            }
            _world.centerY = _eyeY - 0.22f; _hud.Height = _eyeY - 0.22f;

            bool paused = _hidden;
            if (_hold && _audio.state == AudioTimeSyncController.State.Playing) EndIntro();
            ReadHands(dt, song);
            bool seen = !paused && _l.live && _r.live;
            if (!paused) LevelColors.Follow(_live, dt);
            _hands.Visible = seen; if (seen) _hands.Prepare(_l, _r, dt, eye);

            if (_intro != null) { _intro.Visible = !paused; if (!paused) { _intro.Frame(dt, eye, _eyeY, _sparks, _world, side => { if (side <= 0) Buzz(true, _hSlice); if (side >= 0) Buzz(false, _hSlice); }); if (_intro.Done) EndIntro(); } }
            if (!paused && !_hold)
            {
                Spawn(song, ts);
                for (int i = _live.Count - 1; i >= 0; i--) { var n = _live[i]; Step(n, song, ts); if (n.done) { _meshes.Release(n.view); n.view = null; _live.RemoveAt(i); } }
                Pulse(song);
            }
            foreach (var n in _live) if (n.view != null) n.view.Visible = !paused;
            _missGlow = Mathf.MoveTowards(_missGlow, 0, dt * 2.2f);
            float danger = Mathf.Max(_missGlow * 0.55f, _energy.energy < 0.25f ? 0.35f + 0.25f * Mathf.Sin(Time.time * 6f) : 0);
            _world.Prepare(paused ? 0 : dt, _spectrum ? _spectrum.ProcessedSamples : null, danger, eye); Lap(0);
            _crew.Run(seen ? _jobsAll : _jobsWorld); Lap(1); _world.Upload(); if (seen) _hands.Upload(); Lap(2);
            _sparks.Tick(paused ? 0 : dt, eye);
            Lap(3); _hud.hidden = _hold || _setup.playerSpecificSettings.noTextsAndHuds; _hud.Tick(combo, score, Ratio, multiplier, dt); Lap(4);
            _lastSong = song;
        }

        float _widest;

        // Some maps carry the player through their world. All FLUX positions are relative to the player's own platform, and this object follows it.
        Transform _platform; int _platformTries; Vector3 _base; Quaternion _unturn = Quaternion.identity;
        Vector3 Local(Vector3 w) => _unturn * (w - _base) - _stand;
        void Ride(float song, float dt)
        {
            if (!_platform && _cam && _platformTries < 600 && _platformTries++ % 10 == 0)
                for (var t = _cam.transform; t; t = t.parent) if (t.name == "NoodlePlayerTransformRoot") { _platform = t; Plugin.Log.Info("FLUX: this map moves the player, following"); break; }
            if (!_platform) { Stand(song, dt); transform.localPosition = _stand; return; }
            Vector3 p0 = Vector3.zero; Quaternion r0 = Quaternion.identity; if (_platform.parent) { p0 = _platform.parent.position; r0 = _platform.parent.rotation; }
            Quaternion turn = _platform.rotation * Quaternion.Inverse(r0); _base = _platform.position - turn * p0; _unturn = Quaternion.Inverse(turn); Stand(song, dt); transform.SetPositionAndRotation(_base + turn * _stand, turn);
        }

        // Notes come to where the player stands, not to the middle of the play space: a saber would still reach, a bare hand would not.
        Vector3 _stand; bool _standSet; float _farthest;
        void Stand(float song, float dt)
        {
#if FLUX_DEV
            if (bot != null && bot.oldWay) return;
#endif
            if (!_cam) return; Vector3 e = _unturn * (_cam.transform.position - _base); if (e.y < 0.4f) return;                 // headset not tracked yet
            Vector3 want = new Vector3(Mathf.Clamp(e.x, -2f, 2f), 0, Mathf.Clamp(e.z, -2f, 2f)), off = want - _stand; _farthest = Mathf.Max(_farthest, off.magnitude);
            if (!_standSet) { _stand = want; _standSet = true; return; }
            bool soon = _notes.Count > 0 && _notes[0].time - song < 1.2f;                                                      // before the song gets going: simply follow
            float free = soon ? 0.22f : 0.03f; if (off.magnitude > free) _stand += off * ((off.magnitude - free) / off.magnitude) * (1 - Mathf.Exp(-dt * (soon ? 1.5f : 5f)));   // leaning and dancing do not move the notes
        }
        public Vector3 Travelled => _base;

        void ReadHands(float dt, float song)
        {
            if (bot != null && !bot.real) bot.Drive(this, ref _l, ref _r, song, _eyeY, dt);
#if FLUX_DEV
            if (bot != null && bot.real)
            {   // the test person moves the real saber objects, in the room, and the mod has to find them like with a real player
                bot.Drive(this, ref bot.l, ref bot.r, song, _eyeY, dt); var turn = Quaternion.Inverse(_unturn);
                _sabers.leftSaber.transform.SetPositionAndRotation(_base + turn * (bot.person + bot.l.pos), turn * bot.l.rot); _sabers.rightSaber.transform.SetPositionAndRotation(_base + turn * (bot.person + bot.r.pos), turn * bot.r.rot);
            }
#endif
            Read(ref _l, _sabers.leftSaber, XRNode.LeftHand, dt); Read(ref _r, _sabers.rightSaber, XRNode.RightHand, dt);
            if (!_l.live || !_r.live || _hidden || _ended) return;
            float apart = (_l.pos - _r.pos).magnitude; if (apart < 2.5f) _widest = Mathf.Max(_widest, apart);
        }
        void Read(ref HandPose h, Saber s, XRNode node, float dt)
        {
            if (bot != null && !bot.real) return;
            bool on = s && s.gameObject.activeInHierarchy;
            if (!on) { h.live = false; return; }
            var t = s.transform; Vector3 p = Local(t.position); h.prev = h.live ? h.pos : p; h.pos = p; h.rot = _unturn * t.rotation; h.live = true;
            float v = (h.pos - h.prev).magnitude / Mathf.Max(Time.deltaTime, 1e-3f); h.speed = Mathf.Max(Mathf.Lerp(h.speed, v, 1 - Mathf.Exp(-dt * 30f)), h.speed * Mathf.Exp(-dt * 9f));
            float grip = _vr.GetTriggerValue(node);
            var dev = InputDevices.GetDeviceAtXRNode(node);
            if (dev.TryGetFeatureValue(CommonUsages.grip, out float g)) grip = Mathf.Max(grip, g);
            if ((dev.TryGetFeatureValue(CommonUsages.gripButton, out bool gb) && gb) || (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool tb) && tb)) grip = 1;
            h.fist = Mathf.Clamp01(grip * 1.25f);
        }

        void Spawn(float song, float ts)
        {
            while (_next < _notes.Count && _notes[_next].time - song < _lead * ts)
            {
                var n = _notes[_next++]; if ((song - n.time) / ts > 0.1f) { n.done = true; continue; }
                n.spawned = true; n.view = _meshes.Get(LookOf(n)); n.eyeY = _eyeY; _live.Add(n);
                var cfg = PluginConfig.Instance; if (n.yellow && !_told && cfg.YellowHints < 3) { _told = true; cfg.YellowHints++; _hud.Say("YELLOW WIRES = HANDS FAR APART", 3.5f, Color.white); }
            }
        }
        NoteMeshes.Look LookOf(FluxNote n) => n.kind == Kind.OrbL || n.kind == Kind.OrbR ? _meshes.OrbOf(n.color) : n.kind == Kind.Double ? _meshes.pair : n.yellow ? _meshes.yellow : _meshes.rod;

        void Step(FluxNote n, float song, float ts)
        {
            float left = (n.time - song) / ts, age = Mathf.Clamp01(1 - left / _lead);
            float open = Mathf.SmoothStep(0.30f, 1f, Mathf.Clamp01(age / 0.62f));                       // notes fan out of the tunnel's centre
            if (left > 0.85f) n.eyeY = _eyeY;                           // the height is final only when the note gets close
            Vector3 hit = HitPoint(n, n.eyeY, HitZ(n.kind));
            n.prevWorld = n.hasPrev ? n.world : new Vector3(hit.x, hit.y, hit.z + left * _speed);
            n.world = new Vector3(hit.x * open, Mathf.Lerp(_world.centerY, hit.y, open), hit.z + left * _speed); n.hasPrev = true;
            float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / 0.16f)), exit = Mathf.Clamp01((n.world.z - GoneZ) / 0.3f);
            var t = n.view.t; t.localPosition = n.world; t.localScale = Vector3.one * (0.35f + 0.65f * grow);
            t.localRotation = n.kind == Kind.Rod ? Quaternion.Euler(0, 0, n.angle + 90f + (1 - open) * 70f) : Quaternion.identity;
            float near = Mathf.InverseLerp(_lead * 0.9f, 0.1f, left);
            _meshes.Tint(n.view, (0.75f + 0.35f * near) * (_ended ? 0.5f : 1), grow * exit); n.view.Order = Mathf.Clamp((int)(-n.world.z * 1.4f), -36, 6);
            if (_ended || !_l.live || !_r.live) { if (n.world.z < GoneZ) n.done = true; return; }
            if (left < 0.12f) { n.nearL = Mathf.Min(n.nearL, Sweep(_l, n)); n.nearR = Mathf.Min(n.nearR, Sweep(_r, n)); }

            float when = (song - n.time) / ts;
            if (n.kind == Kind.Rod) TryRod(n, when);
            else if (n.kind == Kind.Double) TryPair(n, when, song / ts);
            else TryOrb(n, when);
            if (!n.done && n.world.z < GoneZ) Miss(n);
        }

        // ---- hits -----------------------------------------------------------------------------------------

        /// Closest approach of a hand to a note during this frame, both moving.
        static float Sweep(in HandPose h, FluxNote n, float zStretch = 1f)
        {
            Vector3 palm = h.rot * new Vector3(0, 0, 0.035f), a = n.prevWorld - (h.prev + palm), b = n.world - (h.pos + palm); a.z *= zStretch; b.z *= zStretch;
            Vector3 d = b - a; float m = d.sqrMagnitude, t = m > 1e-9f ? Mathf.Clamp01(-Vector3.Dot(a, d) / m) : 1; return (a + d * t).magnitude;
        }
        static float Timing(float when) => Mathf.Clamp01(1 - Mathf.Max(0, Mathf.Abs(when) - 0.035f) / 0.11f);

        void TryOrb(FluxNote n, float when)
        {
            bool left = n.kind == Kind.OrbL; ref HandPose h = ref (left ? ref _l : ref _r); float d = Sweep(h, n);
            if (d > 0.225f) return;
            float power = Mathf.Clamp01((h.speed - 0.35f) / 2.0f);
            int pts = Mathf.RoundToInt(40 + 35 * power + 15 * Timing(when) + 10 * Mathf.Clamp01(1 - (d - 0.05f) / 0.17f));
            Hit(n, pts, 0.011f); _hands.Flash(left, 0.6f + 0.6f * power); Buzz(left, _hPunch); _sound.Punched(left, power, -when);
            Vector3 dir = ((h.pos - h.prev).normalized * power + new Vector3(0, 0.05f, 0.9f)).normalized; Color c = n.color;
            _sparks.Needles(n.world, dir, 0.75f, 3.6f + 2.2f * power, 44 + (int)(26 * power), c); _sparks.Shards(n.world, dir, 1.7f + power, 15, c); _sparks.Ring(n.world, 0.20f + 0.08f * power, c);
        }

        void TryPair(FluxNote n, float when, float now)
        {
            float a = Sweep(_l, n), b = Sweep(_r, n);
            if (a < 0.27f) { n.touchL = now; n.speedL = _l.speed; n.bestL = Mathf.Min(n.bestL, a); }
            if (b < 0.27f) { n.touchR = now; n.speedR = _r.speed; n.bestR = Mathf.Min(n.bestR, b); }
            if (n.touchL < 0 || n.touchR < 0 || Mathf.Abs(n.touchL - n.touchR) > 0.14f || (_l.pos - _r.pos).magnitude > 0.42f) return;
            float power = Mathf.Clamp01((Mathf.Max(n.speedL, n.speedR) - 0.3f) / 1.7f);
            int pts = Mathf.RoundToInt(40 + 30 * power + 15 * Timing(when) + 15 * Mathf.Clamp01(1 - ((_l.pos - _r.pos).magnitude - 0.18f) / 0.2f));
            Hit(n, pts, 0.014f); _hands.Flash(true, 1); _hands.Flash(false, 1); Buzz(true, _hPunch); Buzz(false, _hPunch); _sound.Paired(-when); _world.Beat(0.9f);
            Color c = Pal.Both; var dir = new Vector3(0, 0.08f, 1);
            _sparks.Needles(n.world, dir, 0.9f, 4.6f, 80, c, 1.2f); _sparks.Shards(n.world, dir, 2.3f, 26, c, 1.2f); _sparks.Dots(n.world, dir, 2.2f, 24, c); _sparks.Ring(n.world, 0.34f, c, 0.4f);
        }

        void TryRod(FluxNote n, float when)
        {
            if ((_l.pos - _r.pos).magnitude < 0.16f) return;
            Vector3 axis = Quaternion.Euler(0, 0, n.angle + 90f) * Vector3.right;
            float half = n.yellow ? NoteMeshes.YellowCut : NoteMeshes.CutHalf;
            // check points at most 5 cm apart, so a rod cannot jump over the tether when a frame takes long
            int Sub = Mathf.Clamp(Mathf.CeilToInt(((n.world - n.prevWorld).magnitude + (_l.pos - _l.prev).magnitude + (_r.pos - _r.prev).magnitude) / 0.05f), 2, 60);
            for (int i = 1; i <= Sub; i++)
            {
                float k = i / (float)Sub; Vector3 c = Vector3.Lerp(n.prevWorld, n.world, k), a = Vector3.Lerp(_l.prev, _l.pos, k), b = Vector3.Lerp(_r.prev, _r.pos, k);
                if (Mathf.Abs(c.z - (a.z + b.z) * 0.5f) > 0.6f) continue;
                if (!Cross(a, b, c - axis * half, c + axis * half, out float d, out float u, out float along)) continue;
                if (d > (n.yellow ? 0.11f : 0.085f)) continue;
                float square = 1 - Mathf.Abs(Vector3.Dot((b - a).normalized, axis)); if (square < 0.12f) continue;
                if (_yellowOn && n.yellow != (b - a).magnitude >= Hands.YellowAt)
                {   // the other kind of string: it slides off with a few sparks, and there is time to change until the rod is gone
                    if (!n.wrong) { n.wrong = true; _sparks.Dots(Vector3.Lerp(a, b, along), new Vector3(0, 0.05f, 1), 1.4f, 10, n.yellow ? Pal.Gold : Pal.Both); }
                    continue;
                }
                Slice(n, when, u, Mathf.Clamp01(square * 1.25f), Vector3.Lerp(a, b, along)); return;
            }
        }
        /// Closest points of the tether a-b and the rod p-q. u: -1..1 along the rod.
        static bool Cross(Vector3 a, Vector3 b, Vector3 p, Vector3 q, out float dist, out float u, out float along)
        {
            Vector3 d1 = b - a, d2 = q - p, r = a - p; float A = Vector3.Dot(d1, d1), E = Vector3.Dot(d2, d2), F = Vector3.Dot(d2, r), C = Vector3.Dot(d1, r), B = Vector3.Dot(d1, d2), den = A * E - B * B;
            dist = 9; u = 0; along = 0; if (den < 1e-7f) return false;
            float s = (B * F - C * E) / den, t = (A * F - B * C) / den; if (s < 0.02f || s > 0.98f || t < 0 || t > 1) return false;
            dist = (a + d1 * s - (p + d2 * t)).magnitude; u = t * 2 - 1; along = s; return true;
        }

        void Slice(FluxNote n, float when, float u, float square, Vector3 at)
        {
            int pts = Mathf.RoundToInt(40 + 25 * (1 - u * u) + 20 * square + 15 * Timing(when));
            Hit(n, pts, n.chain ? 0.007f : 0.012f); _hands.Cut(n.yellow ? 1.6f : 1f); Buzz(true, _hSlice); Buzz(false, _hSlice);
            Vector3 axis = Quaternion.Euler(0, 0, n.angle + 90f) * Vector3.right, c = n.world, dir = new Vector3(0, 0.05f, 1); Color col = n.yellow ? Pal.Gold : Pal.Both;
            _sparks.Needles(at, dir, 0.8f, 4.2f, n.yellow ? 110 : 46, n.yellow ? Pal.Gold : Pal.White); _sparks.Dots(at, dir, 2.2f, n.yellow ? 40 : 12, col);
            Color cap = n.yellow ? Pal.Gold : Pal.Right; float end = n.yellow ? 0.48f : 0.36f;
            _sparks.Shards(c + axis * end, (axis + dir).normalized, 2.0f, 9, cap, 1.15f); _sparks.Shards(c - axis * end, (dir - axis).normalized, 2.0f, 9, cap, 1.15f); _sparks.Ring(at, n.yellow ? 0.34f : 0.16f, col);
            _sound.Sliced(n.chain ? _sliceStep++ : 0, -when); if (!n.chain) _sliceStep = 0;
            if (n.yellow) { yellowCut++; if (!n.chain) _sound.Paired(-when); _world.Beat(0.9f); }
        }

        void Hit(FluxNote n, int pts, float energy)
        {
            n.done = true; good++; _moves[(int)n.move, 0]++; combo++; maxCombo = Mathf.Max(maxCombo, combo); bestHit = Mathf.Max(bestHit, pts); hitSum += pts;
            maxBase += 100 * MaxMult(good + missed);
            if (multiplier < 8 && ++_multStep >= multiplier * 2) { multiplier *= 2; _multStep = 0; }
            int p = Mathf.Clamp(pts, 0, 100) * multiplier; baseScore += p; score += p;
            if (energy > 0) _energy.ProcessEnergyChange(energy);
            _world.Beat(0.35f);
        }
        /// Best multiplier possible at the n-th note, same ladder as normal Beat Saber.
        static int MaxMult(int n) => n < 2 ? 1 : n < 6 ? 2 : n < 14 ? 4 : 8;

        void Miss(FluxNote n)
        {
            n.done = true; missed++; _moves[(int)n.move, 1]++; combo = 0; maxBase += 100 * MaxMult(good + missed); multiplier = Mathf.Max(1, multiplier / 2); _multStep = 0;
            if (_why.Length < 700) _why.Append($" {(n.kind == Kind.OrbL ? "red" : n.kind == Kind.OrbR ? "blue" : n.kind == Kind.Double ? "both" : n.yellow ? n.wrong ? "yellow(string too short)" : "yellow" : n.wrong ? "rod(string was yellow)" : "rod")}:{n.move}@{n.time:0.0}s L{n.nearL * 100:0}{(Tracked(XRNode.LeftHand) ? "" : "?")} R{n.nearR * 100:0}{(Tracked(XRNode.RightHand) ? "" : "?")},");
            if (n.wrong && (n.yellow ? _wrongNear++ : _wrongFar++) < 2) _hud.Say(n.yellow ? "HANDS FURTHER APART" : "HANDS CLOSER TOGETHER", 1.6f, Color.white);
            _missGlow = 1; _sound.Missed(); _energy.ProcessEnergyChange(n.chain ? -0.05f : -0.10f);
            if (Plugin.Testing) Plugin.Log.Warn($"miss {n.kind} t={n.time:0.00} pos={n.pos} angle={n.angle:0} L={_l.pos} R={_r.pos} world={n.world}");
        }

        readonly int[,] _moves = new int[11, 2]; string MovesText => string.Join(", ", Enumerable.Range(0, 11).Where(i => _moves[i, 0] + _moves[i, 1] > 0).Select(i => $"{(Move)i} {_moves[i, 0]}/{_moves[i, 0] + _moves[i, 1]}"));
        readonly System.Text.StringBuilder _why = new System.Text.StringBuilder();
        static bool Tracked(XRNode node) { var d = InputDevices.GetDeviceAtXRNode(node); return d.isValid && (!d.TryGetFeatureValue(CommonUsages.isTracked, out bool t) || t); }

        void Pulse(float song)
        {
            int b = Mathf.FloorToInt(song * _setup.beatmapLevel.beatsPerMinute / 60f); if (b == _beat) return;
            _beat = b; if (b < 0) return; _world.Beat(b % 4 == 0 ? 0.8f : 0.35f); if (b > 0 && b % 32 == 0) _world.NextShape();
        }

        // ---- end of level -----------------------------------------------------------------------------------

        public LevelCompletionResults Results(LevelCompletionResults o)
        {
            var rank = missed == 0 && Ratio >= 0.97f ? RankModel.Rank.SSS : Ratio > 0.9f ? RankModel.Rank.SS : Ratio > 0.8f ? RankModel.Rank.S : Ratio > 0.65f ? RankModel.Rank.A : Ratio > 0.5f ? RankModel.Rank.B : Ratio > 0.35f ? RankModel.Rank.C : Ratio > 0.2f ? RankModel.Rank.D : RankModel.Rank.E;
            float avg = good > 0 ? (float)hitSum / good : 0;
            // invalidated = true: the game then never saves this as a normal score and never uploads it
            var r = new LevelCompletionResults(o.gameplayModifiers, score, score, rank, missed == 0 && good > 0, o.leftSaberMovementDistance, o.rightSaberMovementDistance, o.leftHandMovementDistance, o.rightHandMovementDistance,
                o.levelEndStateType, o.levelEndAction, o.energy, good, 0, missed, 0, 0, bestHit, hitSum, good, 0, avg, maxCombo, o.endSongTime, true);
            Session.Last = r; var k = _setup.beatmapKey; Session.LastKey = $"{k.levelId}|{k.beatmapCharacteristic.serializedName}|{k.difficulty}";
            Plugin.Log.Info($"FLUX results: {o.levelEndStateType} score {score} ({Ratio:P1}, {rank}), hit {good}, missed {missed}, best combo {maxCombo}, yellow {yellowCut} of {yellowAll}, widest reach {_widest:0.00} m, stood at {_stand.x:0.00} {_stand.z:0.00} (moved {_farthest:0.00}), eyes {_eyeY:0.00} m, world {(Session.MapWorld ? "map" : "tunnel")}");
            Plugin.Log.Info("FLUX moves, hit/all: " + MovesText);
            if (missed > 0) Plugin.Log.Info("FLUX misses, closest hand in cm (? = hand not tracked):" + _why);
            return r;
        }

        void OnDestroy()
        {
            if (_pause) { _pause.didPauseEvent -= OnPause; _pause.didStartToResumeEvent -= OnResume; }
            if (_end != null) _end.levelFailedEvent -= OnFail;
            _crew?.Dispose(); _world?.Dispose(); _hands?.Dispose(); _meshes?.Dispose(); _sparks?.Dispose(); _sound?.Dispose(); _gfx?.Dispose();
            foreach (var h in new[] { _hPunch, _hSlice }) if (h) Destroy(h);
            if (_intro != null) { _intro.Dispose(); _intro = null; }
            if (Session.Current == this) { Session.Current = null; Session.Active = false; Session.MapWorld = false; Gfx.Lift = 0; }
        }
    }
}
