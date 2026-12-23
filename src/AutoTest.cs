#if FLUX_DEV
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Zenject;

namespace FluxPrototype
{
    /// Developer self-test, only with "--flux-test": starts a level, lets the bot play, takes pictures, quits.
    /// FLUX_LEVEL (part of the song name), FLUX_DIFF, FLUX_SHOTS "12,20.5", FLUX_OUT (folder), FLUX_LEN (seconds, 0 = to the end), FLUX_BOT=0
    internal class AutoTest : MonoBehaviour
    {
        [Inject] readonly MenuTransitionsHelper _go = null; [Inject] readonly EnvironmentsListModel _envs = null; [Inject] readonly FluxMenu _menu = null; [Inject] readonly MainMenuViewController _main = null; [Inject] readonly SoloFreePlayFlowCoordinator _solo = null; [Inject] readonly PlayerDataModel _player = null; static bool _ran; string _dir;
        static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        static object F(object o, string n) => HarmonyLib.AccessTools.Field(o.GetType(), n)?.GetValue(o);

        IEnumerator Start()
        {
            if (_ran) yield break; _ran = true; Application.logMessageReceived += (m, st, ty) => { if (ty == LogType.Exception && st.Contains("AutoTest+")) { Plugin.Log.Error("CHECK FAILED: the test crashed: " + m); Application.Quit(); } }; string dir = Env("FLUX_OUT", "."), want = Env("FLUX_LEVEL", "Lifelike");
            float t0 = Time.realtimeSinceStartup; while (!SongCore.Loader.AreSongsLoaded && Time.realtimeSinceStartup - t0 < 90) yield return null;
            yield return new WaitForSeconds(2.5f); ScreenCapture.CaptureScreenshot(dir + "/menu.png"); yield return new WaitForSeconds(1f);
            var level = SongCore.Loader.CustomLevels.Values.FirstOrDefault(l => l.songName.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) ?? SongCore.Loader.CustomLevels.Values.FirstOrDefault();
            if (level == null) { Plugin.Log.Error("TEST: no level"); Application.Quit(); yield break; }
            var keys = level.GetBeatmapKeys().ToList(); string diff = Env("FLUX_DIFF", "");
            var key = keys.Where(k => k.beatmapCharacteristic.serializedName == "Standard").DefaultIfEmpty(keys[0]).OrderByDescending(k => k.difficulty.ToString() == diff ? 100 : (int)k.difficulty).First();
            foreach (var fx in Resources.FindObjectsOfTypeAll<PyramidBloomMainEffectSO>()) Plugin.Log.Info($"TEST: bloom {fx.name} boost {F(fx, "_baseColorBoost")} threshold {F(fx, "_baseColorBoostThreshold")} intensity {F(fx, "_bloomIntensity")} alphaW {F(fx, "_alphaWeights")}");
            Plugin.Log.Info($"TEST: {level.songName} [{string.Join(", ", keys.Select(k => k.beatmapCharacteristic.serializedName + "/" + k.difficulty))}] -> {key.difficulty}");
            PluginConfig.Instance.Intro = Env("FLUX_INTRO", "0") == "1" ? "Every level" : "Off"; if (Env("FLUX_PLAN", "") != "") { _dir = dir; DontDestroyOnLoad(gameObject); yield return Plan(Env("FLUX_PLAN", ""), level); PluginConfig.Instance.Enabled = false; PluginConfig.Instance.Intros = 0; yield return new WaitForSeconds(0.5f); Plugin.Log.Info("TEST: done"); Application.Quit(); yield break; }
            bool was = false; int intros = 0; PluginConfig.Instance.Enabled = Env("FLUX_ON", "1") == "1"; PluginConfig.Instance.Density = Env("FLUX_DENSITY", "Normal"); PluginConfig.Instance.YellowWires = Env("FLUX_YELLOW", "On");
            LevelCompletionResults res = null;
            _go.StartStandardLevel("Solo", in key, level, null, null, false, null, GameplayModifiers.noModifiers, new PlayerSpecificSettings(), null, _envs, "Menu", false, false, null, null, (s, r) => { res = r; }, null, null);
            StartCoroutine(Watch(dir, () => res, was, intros)); DontDestroyOnLoad(gameObject);
        }

        // ---- the real way through the menus ----------------------------------------------------------------
        LevelCompletionResults _res;
        void Pic(string n) => ScreenCapture.CaptureScreenshot(_dir + "/" + n + ".png");
        static void Check(bool ok, string what) { if (ok) Plugin.Log.Info("CHECK ok: " + what); else Plugin.Log.Error("CHECK FAILED: " + what); }

        IEnumerator Play(BeatmapLevel level, string characteristic, string diff, bool pressPlay = false)
        {
            var keys = level.GetBeatmapKeys().Where(k => k.beatmapCharacteristic.serializedName == characteristic).OrderByDescending(k => k.difficulty.ToString() == diff ? 100 : (int)k.difficulty).ToList(); if (keys.Count == 0) { Check(false, "no " + characteristic + " map"); yield break; }
            var key = keys[0]; _res = null; Plugin.Log.Info($"TEST: start {level.songName} {characteristic} {key.difficulty}, FLUX {(PluginConfig.Instance.Enabled ? "on" : "off")}");
            Session.Last = null; if (pressPlay) _solo.StartLevel(null, false); else _go.StartStandardLevel("Solo", in key, level, null, null, false, null, GameplayModifiers.noModifiers, _solo.playerSettings, null, _envs, "Menu", false, false, null, null, (s, r) => { _res = r; }, null, null);
            float t0 = Time.realtimeSinceStartup; AudioTimeSyncController a = null;
            while (Time.realtimeSinceStartup - t0 < 20) { a = FindObjectOfType<AudioTimeSyncController>(); if (a && a.state == AudioTimeSyncController.State.Playing) break; yield return null; }
            Check(a && a.state == AudioTimeSyncController.State.Playing, "the song is playing");
        }
        static float Song() { var a = FindObjectOfType<AudioTimeSyncController>(); return a ? a.songTime : 1e9f; }
        IEnumerator Until(float t) { float t0 = Time.realtimeSinceStartup; while (_res == null && Song() < t && Time.realtimeSinceStartup - t0 < 60) yield return null; }
        IEnumerator Finish() { FindObjectOfType<StandardLevelGameplayManager>()?.HandleSongDidFinish(); float t0 = Time.realtimeSinceStartup; while (_res == null && Time.realtimeSinceStartup - t0 < 12) { if (Session.Last != null) _res = Session.Last; yield return null; } while (!_solo.isActivated && Time.realtimeSinceStartup - t0 < 12) yield return null; Check(_res != null, "back from the level"); yield return new WaitForSeconds(2.2f); }

        IEnumerator ShowTab()
        {
            var gs = BeatSaberMarkupLanguage.GameplaySetup.GameplaySetup.Instance; ((Transform)F(gs, "vanillaTab")).gameObject.SetActive(false); var mods = (Transform)F(gs, "modsTab"); mods.gameObject.SetActive(true); yield return new WaitForSeconds(0.4f);
            foreach (var ts in mods.GetComponentsInChildren<BeatSaberMarkupLanguage.Components.TabSelector>(true)) { var sc = ts.TextSegmentedControl; for (int i = 0; i < sc.NumberOfCells(); i++) if (sc._texts[i] == "FLUX") { sc.SelectCellWithNumber(i); HarmonyLib.AccessTools.Method(ts.GetType(), "TabSelected").Invoke(ts, new object[] { sc, i }); } }
            var cam = Camera.main.transform; var ctl = FindObjectsOfType<MonoBehaviour>().FirstOrDefault(m => m.GetType().Name == "SimpleCameraController"); if (ctl) ctl.enabled = false; var rot = cam.rotation;
            yield return new WaitForSeconds(0.4f); cam.rotation = Quaternion.Euler(8, -52, 0); yield return null; cam.rotation = Quaternion.Euler(8, -52, 0); Pic("tab"); yield return null; yield return null; cam.rotation = rot; if (ctl) ctl.enabled = true;
        }

        /// Freezes the game for 90 ms about three times a second: the worst case for fast notes.
        IEnumerator Hitches(FluxController c) { while (c) { yield return new WaitForSecondsRealtime(0.24f); System.Threading.Thread.Sleep(90); } }

        IEnumerator Plan(string plan, BeatmapLevel level)
        {
            var other = SongCore.Loader.CustomLevels.Values.FirstOrDefault(l => l.GetBeatmapKeys().Any(k => k.beatmapCharacteristic.serializedName == "OneSaber")) ?? level;
            if (plan == "all")
            {   // every installed custom level, every way of playing it, a few seconds each, with a person who does not stand in the middle
                int ok = 0, all = 0; PluginConfig.Instance.Intros = 0; var stand = new Vector3(-0.3f, 0, -0.6f);
                foreach (var lv in SongCore.Loader.CustomLevels.Where(x => Env("FLUX_PATH", "") == "" || x.Key.Contains(Env("FLUX_PATH", ""))).Select(x => x.Value).Where(x => Env("FLUX_ONLY", "") == "" || Env("FLUX_ONLY", "").Split('|').Any(o => x.songName.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(x => x.songName))
                    foreach (var set in lv.GetBeatmapKeys().GroupBy(k => k.beatmapCharacteristic.serializedName))
                    {
                        var key = set.OrderByDescending(k => (int)k.difficulty).First(); string name = $"{lv.songName} {set.Key} {key.difficulty}"; all++; _res = null; Session.Last = null; PluginConfig.Instance.Enabled = true;
                        string err = null; Application.LogCallback log = (m, st, ty) => { if (ty == LogType.Exception && err == null && (st.Contains("FluxPrototype") || m.Contains("Flux"))) err = m; }; Application.logMessageReceived += log;
                        _go.StartStandardLevel("Solo", in key, lv, null, _player.playerData.colorSchemesSettings.GetOverrideColorScheme(), false, lv.GetColorScheme(key.beatmapCharacteristic, key.difficulty), GameplayModifiers.noModifiers, new PlayerSpecificSettings(), new PracticeSettings(Mathf.Clamp(float.Parse(Env("FLUX_FROM", "10"), CultureInfo.InvariantCulture), 0, lv.songDuration * 0.5f), 1f), _envs, "Menu", false, false, null, null, (s1, r) => { _res = r; }, null, null);
                        float t0 = Time.realtimeSinceStartup; AudioTimeSyncController a = null; while (Time.realtimeSinceStartup - t0 < 25) { a = FindObjectOfType<AudioTimeSyncController>(); if (Session.Current && a && a.state == AudioTimeSyncController.State.Playing) break; yield return null; }
                        var c = Session.Current; if (c) c.bot = new Bot { real = true, person = stand }; t0 = Time.realtimeSinceStartup;
                        if (c && a && c.Notes.Count > 0 && c.Notes[0].time - a.songTime > 3f) a.SeekTo((c.Notes[0].time - 2.8f - a._startSongTime) / Mathf.Max(0.1f, a.timeScale));      // long intro: jump to just before the first note
                        while (c && _res == null && Time.realtimeSinceStartup - t0 < 8f && c.good + c.missed < 14) yield return null;
                        bool good = c && err == null && c.missed == 0 && (c.good > 0 || c.NoteCount == 0); if (good) ok++; Pic("all-" + all.ToString("00")); yield return null; yield return null;
                        Check(good, $"{name}: {(c ? $"hit {c.good}, missed {c.missed} of {c.NoteCount}, world {(Session.MapWorld ? "map" : "tunnel")}, travelled {c.Travelled}, hands {LevelColors.Hex(Pal.Left)} {LevelColors.Hex(Pal.Right)}" : "did not start")}{(err != null ? ", error " + err : "")}");
                        var pc = FindObjectOfType<PauseController>(); if (pc) { pc.Pause(); yield return new WaitForSecondsRealtime(0.4f); pc.HandlePauseMenuManagerDidPressMenuButton(); }
                        t0 = Time.realtimeSinceStartup; while ((_res == null || FindObjectOfType<AudioTimeSyncController>()) && Time.realtimeSinceStartup - t0 < 10) yield return null; yield return new WaitForSecondsRealtime(0.8f);
                    }
                Plugin.Log.Info($"TEST: {ok} of {all} custom levels play fine"); yield break;
            }
            if (plan == "intro")
            {   // pictures of the intro, a pause in the middle of it, and the song has to start right after with every note reachable
                PluginConfig.Instance.Intros = 3; int run = 0;
                foreach (var name in Env("FLUX_LEVELS", "Magic|Lifelike").Split('|'))
                {
                    var lv = SongCore.Loader.CustomLevels.Values.First(x => x.songName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0); var key = lv.GetBeatmapKeys().OrderByDescending(k => (int)k.difficulty).First(); _res = null; PluginConfig.Instance.Enabled = true; run++;
                    _go.StartStandardLevel("Solo", in key, lv, null, _player.playerData.colorSchemesSettings.GetOverrideColorScheme(), false, lv.GetColorScheme(key.beatmapCharacteristic, key.difficulty), GameplayModifiers.noModifiers, new PlayerSpecificSettings(), null, _envs, "Menu", false, false, null, null, (s1, r) => { _res = r; }, null, null);
                    float t0 = Time.realtimeSinceStartup; while ((!Session.Current || !Session.Current.InIntro) && Time.realtimeSinceStartup - t0 < 25) yield return null;
                    var c = Session.Current; Check(c && c.InIntro, name + ": the intro plays"); if (!c || !c.InIntro) yield break; c.bot = new Bot { real = true, person = new Vector3(-0.3f, 0, -0.6f) }; t0 = Time.realtimeSinceStartup;
                    var a = FindObjectOfType<AudioTimeSyncController>(); var pc = FindObjectOfType<PauseController>(); bool early = false; float held = 0;
                    foreach (float at in new[] { 0.30f, 0.75f, 0.98f, 1.12f, 1.28f, 1.45f, 1.66f, 2.0f, 2.8f, 3.35f, 3.55f })
                    {
                        while (c.InIntro && c.IntroTime < at) { early |= a.state != AudioTimeSyncController.State.Stopped; yield return null; }
                        Pic($"intro{run}-{at.ToString("0.00", CultureInfo.InvariantCulture)}"); yield return null;
                        if (run == 2 && at == 1.28f)
                        {
                            pc.Pause(); yield return null; float was = c.IntroTime, w = Time.realtimeSinceStartup; yield return new WaitForSecondsRealtime(0.8f); Pic("intro2-paused"); Check(c.InIntro && c.IntroTime == was && c.Hidden, "pause holds the intro"); yield return null;
                            pc.HandlePauseMenuManagerDidPressContinueButton(); while (c.InIntro && c.IntroTime == was && Time.realtimeSinceStartup - w < 6) yield return null; held = Time.realtimeSinceStartup - w; Check(c.InIntro && c.IntroTime > was, $"the intro goes on after the pause ({held:0.0} s)");
                        }
                    }
                    while (c.InIntro) { early |= a.state != AudioTimeSyncController.State.Stopped; yield return null; }
                    float len = Time.realtimeSinceStartup - t0 - held, e = Time.realtimeSinceStartup; while (a.state != AudioTimeSyncController.State.Playing && Time.realtimeSinceStartup - e < 5) yield return null;
                    Check(!early && a.state == AudioTimeSyncController.State.Playing, $"{name}: the song waits for the intro and starts {(Time.realtimeSinceStartup - e) * 1000:0} ms after it (intro took {len:0.0} s)");
                    if (c.Notes.Count > 0 && c.Notes[0].time - a.songTime > 5f) a.SeekTo((c.Notes[0].time - 4f - a._startSongTime) / Mathf.Max(0.1f, a.timeScale));
                    t0 = Time.realtimeSinceStartup; while (_res == null && Time.realtimeSinceStartup - t0 < 14 && c.good + c.missed < 10) yield return null;
                    Pic($"intro{run}-game"); Check(c.good > 0 && c.missed == 0, $"{name}: play is normal afterwards (hit {c.good}, missed {c.missed})"); yield return null; yield return null;
                    pc.Pause(); yield return new WaitForSecondsRealtime(0.4f); pc.HandlePauseMenuManagerDidPressMenuButton(); t0 = Time.realtimeSinceStartup; while ((_res == null || FindObjectOfType<AudioTimeSyncController>()) && Time.realtimeSinceStartup - t0 < 10) yield return null; yield return new WaitForSecondsRealtime(0.8f);
                }
                yield break;
            }
            if (plan == "menu")
            {
                PluginConfig.Instance.Enabled = false; var key = level.GetBeatmapKeys().First(k => k.beatmapCharacteristic.serializedName == "Standard"); _solo.Setup(new LevelSelectionFlowCoordinator.State(SelectLevelCategoryViewController.LevelCategory.All, null, in key, level));
                var ctl = FindObjectsOfType<MonoBehaviour>().FirstOrDefault(m => m.GetType().Name == "SimpleCameraController"); if (ctl) { ctl.enabled = false; Camera.main.transform.SetPositionAndRotation(new Vector3(0, 1.62f, 0), Quaternion.identity); }
                var h = new HandTest(this, Check, Pic); yield return h.Menus(_main, _solo); if (!_solo.isActivated) yield break;
                yield return h.PressPlay(FindObjectOfType<StandardLevelDetailView>()); float t0 = Time.realtimeSinceStartup; AudioTimeSyncController a = null;
                while (Time.realtimeSinceStartup - t0 < 20) { a = FindObjectOfType<AudioTimeSyncController>(); if (a && a.state == AudioTimeSyncController.State.Playing && a.songTime > 0.5f) break; yield return null; }
                Check(a && a.state == AudioTimeSyncController.State.Playing, "Play starts the song with a pinch"); if (!a) { Plugin.Log.Error("TEST: ray on " + HandTest.Over()); Pic("hand-fail"); yield break; }
                h.Untouched(); var pc = FindObjectOfType<PauseController>(); pc.Pause(); yield return h.Continue(); yield return new WaitForSecondsRealtime(1.6f); Check(a && a.state == AudioTimeSyncController.State.Playing, "Continue works with a pinch in the pause menu"); h.Untouched();
                Plugin.Log.Info($"TEST: {h.aims} targets, {h.secondsAiming / Mathf.Max(1, h.aims):0.0} s to aim on average"); h.Done(); yield break;
            }
            if (plan == "flow")
            {
                var key = level.GetBeatmapKeys().First(k => k.beatmapCharacteristic.serializedName == "Standard"); var st = _player.playerData.GetOrCreatePlayerLevelStatsData(in key); var all = _player.playerData.playerAllOverallStatsData.soloFreePlayOverallStatsData;
                string Stats() => $"plays {_player.playerData.levelsStatsData.Values.Sum(x => x.playCount)} best {_player.playerData.levelsStatsData.Values.Sum(x => (long)x.highScore)} solo {all.playedLevelsCount}/{all.goodCutsCount}/{all.totalScore}"; string before = Stats();
                PluginConfig.Instance.Enabled = false; PluginConfig.Instance.Intros = 0; _solo.Setup(new LevelSelectionFlowCoordinator.State(SelectLevelCategoryViewController.LevelCategory.CustomSongs, SongCore.Loader.CustomLevelsPack, in key, level)); _menu.Enter(); yield return new WaitForSeconds(2f); float w0 = Time.realtimeSinceStartup; while (_solo.selectedBeatmapLevel == null && Time.realtimeSinceStartup - w0 < 5) yield return null; Pic("solo");
                Check(_solo.isActivated, "the FLUX button opens the song list"); Check(PluginConfig.Instance.Enabled, "FLUX is on"); Check(_solo.mainTitle == "FLUX PROTOTYPE", "title " + _solo.mainTitle);
                yield return ShowTab();
                yield return new WaitForSeconds(0.5f); Check(_solo.selectedBeatmapLevel == level, "song selected: " + _solo.selectedBeatmapLevel?.songName); yield return Play(level, "Standard", "", true); var c = Session.Current; Check(c, "FLUX runs"); if (!c) yield break; c.bot = new Bot(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                yield return Until(2.5f); Pic("intro"); yield return Until(12f); c.cost = 0; c.costFrames = 0; Array.Clear(c.laps, 0, 5); int f0 = Time.frameCount; float r0 = Time.realtimeSinceStartup; yield return Until(17f);
                Plugin.Log.Info($"TEST: uncapped {(Time.frameCount - f0) / (Time.realtimeSinceStartup - r0):0} fps, FLUX code {c.Costs}"); QualitySettings.vSyncCount = 1;
                var pause = FindObjectOfType<PauseController>(); pause.Pause(); float at = Song(); yield return new WaitForSecondsRealtime(1.2f); Pic("pause"); Check(c.Hidden && Song() == at, "pause stops the song and hides the hands"); int good = c.good, bad = c.missed; yield return new WaitForSecondsRealtime(0.4f);
                pause.HandlePauseMenuManagerDidPressContinueButton(); yield return new WaitForSecondsRealtime(1.5f); yield return Until(24f); Check(!c.Hidden && c.good > good && c.missed == bad, $"play goes on after the pause (hit {c.good}, missed {c.missed})");
                int score = c.score; yield return Finish(); Pic("results"); Check(_res != null && _res.modifiedScore == score && _res.invalidated, $"results show the FLUX score {score}, rank {_res?.rank}"); Check(Stats() == before, $"normal records untouched: {before} | {Stats()}");
                Check(System.IO.File.Exists(_dir + "/scores.json"), "FLUX best score saved in its own file"); Check(!Session.Active, "FLUX is off after the level");
            }
            else
            {
                var ok = other.GetBeatmapKeys().First(k => k.beatmapCharacteristic.serializedName == "Standard"); _solo.Setup(new LevelSelectionFlowCoordinator.State(SelectLevelCategoryViewController.LevelCategory.CustomSongs, SongCore.Loader.CustomLevelsPack, in ok, other));
                PluginConfig.Instance.Enabled = true; _main.HandleMenuButton(MainMenuViewController.MenuButton.SoloFreePlay); yield return new WaitForSeconds(1.5f); Check(!PluginConfig.Instance.Enabled, "the normal Solo button turns FLUX off"); Check(_solo.mainTitle != "FLUX PROTOTYPE", "title " + _solo.mainTitle);
                yield return Play(other, "Standard", "Expert"); yield return Until(2.6f); Pic("normal"); int notes = FindObjectsOfType<NoteController>().Length; Check(!Session.Active && !Session.Current && notes > 0, $"normal mode has its {notes} normal notes"); Check(FindObjectsOfType<SaberTrail>().Any(t => t.enabled), "normal sabers are there");
                // leave through the pause menu so nothing is scored
                FindObjectOfType<PauseController>().Pause(); yield return new WaitForSecondsRealtime(0.6f); FindObjectOfType<PauseController>().HandlePauseMenuManagerDidPressMenuButton(); float t0 = Time.realtimeSinceStartup; while (_res == null && Time.realtimeSinceStartup - t0 < 12) yield return null; yield return new WaitForSeconds(1.5f);
                PluginConfig.Instance.Enabled = true; yield return Play(other, "OneSaber", "Expert"); var c = Session.Current; Check(c, "FLUX runs on a One Saber map"); if (!c) yield break;
                yield return Until(1.5f); Check(c.HandState == "left on right on", "both hands on a One Saber map: " + c.HandState); c.bot = new Bot(); var hitch = StartCoroutine(Hitches(c)); yield return Until(16f); StopCoroutine(hitch); Pic("onesaber"); Check(c.good > 5 && c.missed == 0, $"One Saber map playable, even with 90 ms frame hitches: hit {c.good}, missed {c.missed}"); yield return Finish();
                PluginConfig.Instance.Enabled = true; yield return Play(other, "Standard", "", true); c = Session.Current; float f0 = Time.realtimeSinceStartup; while (Session.Last == null && Time.realtimeSinceStartup - f0 < 30) yield return null; _res = Session.Last; while (!_solo.isActivated && Time.realtimeSinceStartup - f0 < 36) yield return null; Check(_res != null && _res.levelEndStateType == LevelCompletionResults.LevelEndStateType.Failed, $"doing nothing fails the level: {_res?.levelEndStateType}, missed {_res?.missedCount}"); yield return new WaitForSeconds(2f); Pic("failed");
            }
        }

        IEnumerator Watch(string dir, Func<LevelCompletionResults> res, bool was, int intros)
        {
            float t0 = Time.realtimeSinceStartup; while (!Session.Current && Time.realtimeSinceStartup - t0 < 40) yield return null;
            var c = Session.Current; if (!c) { Plugin.Log.Error("TEST: FLUX never started"); yield return new WaitForSeconds(3); ScreenCapture.CaptureScreenshot(dir + "/fail.png"); yield return new WaitForSeconds(1); Application.Quit(); yield break; }
            if (Env("FLUX_BOT", "1") == "1") c.bot = new Bot { wide = Env("FLUX_WIDE", "") == "1", real = Env("FLUX_STAND", "") != "", oldWay = Env("FLUX_OLDWAY", "") == "1", person = Env("FLUX_STAND", "") == "" ? Vector3.zero : new Vector3(float.Parse(Env("FLUX_STAND", "").Split(',')[0], CultureInfo.InvariantCulture), 0, float.Parse(Env("FLUX_STAND", "").Split(',')[1], CultureInfo.InvariantCulture)) };
            var shots = Env("FLUX_SHOTS", "4,8,12,16,20,24,28,32").Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToList(); float len = float.Parse(Env("FLUX_LEN", "36"), CultureInfo.InvariantCulture);
            if (c && Env("FLUX_SHORT", "") == "1") { Bot.wrongOne = c.Notes.First(y => y.yellow); Bot.wrongTwo = c.Notes.First(y => y.kind == Kind.Rod && !y.yellow && y.time > 4); }
            int n = 0, frames = 0; int cuts = 0; float worst = 0, sum = 0; bool shotGold = false, shotPair = false, shotRod = false, shotOrb = false;
            void Shot(string name) { ScreenCapture.CaptureScreenshot(dir + "/" + name + ".png"); }
            float seen = -9, since = Time.realtimeSinceStartup;
            while (c && res() == null && (len <= 0 || c.SongTime < len))
            {
                if (c.SongTime != seen) { seen = c.SongTime; since = Time.realtimeSinceStartup; } else if (Time.realtimeSinceStartup - since > 8) { Plugin.Log.Error("TEST: the song is stuck at " + seen); Shot("stuck"); break; }
                float s = c.SongTime; if (s > 3) { frames++; sum += Time.unscaledDeltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
                if (n < shots.Count && s >= shots[n]) { Shot($"t{shots[n]:00.0}".Replace(',', '.')); n++; }
                else if (s > 5 && c.Notes != null) foreach (var k in c.Notes)
                {
                    float d = k.time - s; if (d < 0.03f || d > 0.10f) continue;
                    if (k.yellow && !shotGold) { shotGold = true; Shot("near-yellow"); break; } if (k.kind == Kind.Double && !shotPair) { shotPair = true; Shot("near-pair"); break; }
                    if (k.kind == Kind.Rod && !k.yellow && !shotRod) { shotRod = true; Shot("near-rod"); break; } if (k.kind <= Kind.OrbR && !shotOrb && s > 7) { shotOrb = true; Shot("near-orb"); break; }
                }
                if (c.yellowCut > cuts) { cuts = c.yellowCut; if (cuts <= 3) Shot("yellow" + cuts); }
                yield return null;
            }
            if (c) Plugin.Log.Info($"TEST: good {c.good} missed {c.missed} of {c.NoteCount} combo {c.maxCombo} score {c.score} ratio {c.Ratio:P1} yellow {c.yellowCut} of {c.yellowAll} | bot top speed {c.bot?.maxSpeed:0.0} m/s {c.bot?.maxAt} | travelled {c.Travelled} | frame avg {sum / Mathf.Max(frames, 1) * 1000:0.0} ms worst {worst * 1000:0} ms");
            if (res() != null) { var r = res(); Plugin.Log.Info($"TEST: finished {r.levelEndStateType} score {r.modifiedScore} rank {r.rank} good {r.goodCutsCount} missed {r.missedCount} invalidated {r.invalidated}"); }
            PluginConfig.Instance.Enabled = was; PluginConfig.Instance.Intros = intros; PluginConfig.Instance.Density = "Normal"; yield return new WaitForSeconds(1.5f); Plugin.Log.Info("TEST: done"); Application.Quit();
        }
    }
}
#endif
