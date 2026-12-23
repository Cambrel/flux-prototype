using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.GameplaySetup;
using BeatSaberMarkupLanguage.MenuButtons;
using HarmonyLib;
using IPA;
using IPA.Config.Stores;
using IPA.Loader;
using SiraUtil.Zenject;
using UnityEngine;
using Zenject;
using IPALogger = IPA.Logging.Logger;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace FluxPrototype
{
    internal class PluginConfig
    {
        public static PluginConfig Instance;
        public virtual bool Enabled { get; set; } = false;
        public virtual string Density { get; set; } = "Normal";   // Chill, Normal, Wild
        public virtual string YellowWires { get; set; } = "On";               // On: hands far apart make the yellow string, and only that cuts yellow wires | Off: no yellow wires
        public virtual string HandColors { get; set; } = "From the level";    // From the level | My colors (the game's own color settings) | Red and blue
        public virtual string Intro { get; set; } = "Every level";            // Every level | Off
        public virtual string World { get; set; } = "Auto";       // Auto: the map's own world if it has one | Song's stage | FLUX tunnel
        public virtual string MenuHands { get; set; } = "Auto";   // Auto | Always | Off
        public virtual bool HandsLast { get; set; } = false;      // what Auto saw last
        public virtual int Intros { get; set; } = 0;
        public virtual int YellowHints { get; set; } = 0;
    }

    [Plugin(RuntimeOptions.SingleStartInit)]
    internal class Plugin
    {
        internal static IPALogger Log; 
#if FLUX_DEV
        internal static bool Testing;
#else
        internal static readonly bool Testing = false;
#endif

        [Init]
        public Plugin(IPALogger log, IPA.Config.Config conf, Zenjector zen)
        {
            Log = log; PluginConfig.Instance = conf.Generated<PluginConfig>();
#if FLUX_DEV
            Testing = Environment.GetCommandLineArgs().Contains("--flux-test");
#endif
            zen.Install<GameInstaller>(Location.StandardPlayer); zen.Install<MenuInstaller>(Location.Menu);
        }
        [OnStart] public void Start() => new Harmony("cz.cambrel.fluxprototype").PatchAll(typeof(Plugin).Assembly);
        [OnExit] public void Exit() { }
    }

    internal class GameInstaller : Installer
    {
        public override void InstallBindings()
        {
            Session.Current = null; Session.Active = PluginConfig.Instance.Enabled;
            if (Session.Active) Container.Bind<FluxController>().FromNewComponentOnNewGameObject().WithGameObjectName("FLUX PROTOTYPE").AsSingle().NonLazy();
        }
    }
    internal class MenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<FluxMenu>().AsSingle().NonLazy();
#if FLUX_DEV
            if (Plugin.Testing) Container.Bind<AutoTest>().FromNewComponentOnNewGameObject().AsSingle().NonLazy();
#endif
        }
    }

    /// Menu entry (MODS list on the left of the main menu) and the FLUX tab next to the song list.
    internal class FluxMenu : IInitializable, IDisposable
    {
        [Inject] readonly MainMenuViewController _main = null; [Inject] readonly GameplaySetup _setup = null; [Inject] readonly MenuButtons _buttons = null;
        internal static bool Entering; MenuButton _button;

        public void Initialize()
        {
            _button = new MenuButton("FLUX PROTOTYPE", "Play any song with your hands: punch and slice", Enter); _buttons.RegisterButton(_button);
            _setup.AddTab("FLUX", "FluxPrototype.flux-tab.bsml", this, MenuType.Solo);
        }
        public void Enter()
        {
            PluginConfig.Instance.Enabled = true; Entering = true;
            try { _main.HandleMenuButton(MainMenuViewController.MenuButton.SoloFreePlay); } finally { Entering = false; }
        }
        public void Dispose() { _buttons.UnregisterButton(_button); _setup.RemoveTab("FLUX"); }

        [UIValue("enabled")] bool On { get => PluginConfig.Instance.Enabled; set => PluginConfig.Instance.Enabled = value; }
        [UIValue("yellow")] string Yellow { get => PluginConfig.Instance.YellowWires; set => PluginConfig.Instance.YellowWires = value; }
        [UIValue("yellow-modes")] List<object> YellowModes => new List<object> { "On", "Off" };
        [UIValue("hand-colors")] string HandColors { get => PluginConfig.Instance.HandColors; set => PluginConfig.Instance.HandColors = value; }
        [UIValue("hand-color-modes")] List<object> HandColorModes => new List<object> { "From the level", "My colors", "Red and blue" };
        [UIValue("intro")] string Intro { get => PluginConfig.Instance.Intro; set => PluginConfig.Instance.Intro = value; }
        [UIValue("intro-modes")] List<object> IntroModes => new List<object> { "Every level", "Off" };
        [UIValue("world")] string World { get => PluginConfig.Instance.World; set => PluginConfig.Instance.World = value; }
        [UIValue("worlds")] List<object> Worlds => new List<object> { "Auto", "Song's stage", "FLUX tunnel" };
        [UIValue("menu-hands")] string MenuHands { get => PluginConfig.Instance.MenuHands; set => PluginConfig.Instance.MenuHands = value; }
        [UIValue("menu-hand-modes")] List<object> MenuHandModes => new List<object> { "Auto", "Always", "Off" };
        [UIValue("density")] string Density { get => PluginConfig.Instance.Density; set => PluginConfig.Instance.Density = value; }
        [UIValue("densities")] List<object> Densities => new List<object> { "Chill", "Normal", "Wild" };
    }

    /// FLUX best scores live in their own file; the game's own records are never touched.
    static class Best
    {
        static string Path => Plugin.Testing ? System.IO.Path.Combine(Environment.GetEnvironmentVariable("FLUX_OUT") ?? ".", "scores.json") : System.IO.Path.Combine(IPA.Utilities.UnityGame.UserDataPath, "FluxPrototype.scores.json");
        public static bool Submit(string key, int score)
        {
            try
            {
                var d = File.Exists(Path) ? Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(Path)) : null; d = d ?? new Dictionary<string, int>();
                if (score <= 0 || (d.TryGetValue(key, out int old) && old >= score)) return false;
                d[key] = score; File.WriteAllText(Path, Newtonsoft.Json.JsonConvert.SerializeObject(d, Newtonsoft.Json.Formatting.Indented)); return true;
            }
            catch (Exception e) { Plugin.Log.Warn("could not save the FLUX best score: " + e.Message); return false; }
        }
    }

    // ---- patches: all of them do nothing unless the level is running as FLUX --------------------------------

    [HarmonyPatch(typeof(BeatmapObjectSpawnController))]
    static class NoNormalNotes
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch("HandleNoteDataCallback")] static bool Note() => !Session.Active;
        [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch("HandleObstacleDataCallback")] static bool Wall() => !Session.Active;
        [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch("HandleSliderDataCallback")] static bool Arc() => !Session.Active;
    }
    /// The sabers must exist (other mods look them up) but nobody may see them.
    [HarmonyPatch(typeof(SaberModelContainer), "Start")]
    static class InvisibleSabers
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix(SaberModelContainer __instance)
        {
            if (!Session.Active) return;
            foreach (var t in __instance.GetComponentsInChildren<SaberTrail>(true)) t.enabled = false;
            foreach (var r in __instance.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var l in __instance.GetComponentsInChildren<BloomPrePassLight>(true)) l.enabled = false;
        }
    }

    /// One Saber maps switch one hand off; FLUX always needs both.
    [HarmonyPatch(typeof(SaberManager), "Start")]
    static class BothHands
    {
        [HarmonyPriority(Priority.Last)]
        static void Prefix(SaberManager __instance) { if (Session.Active) AccessTools.Field(typeof(SaberManager), "_initData").SetValue(__instance, new SaberManager.InitData(false)); }
    }

    /// Scripted maps: their world, camera effects and player movement run; swapping the note and saber models does not
    /// (FLUX has neither). Maps that only animate normal notes keep their scripts off.
    [HarmonyPatch]
    static class NoMapScripts
    {
        static System.Reflection.MethodBase Target() => AccessTools.Method(AccessTools.TypeByName("Heck.Event.CustomEventController"), "HandleCallback");
        static bool Prepare() => AccessTools.TypeByName("Heck.Event.CustomEventController") != null && Target() != null;
        static System.Reflection.MethodBase TargetMethod() => Target();
        static System.Reflection.PropertyInfo _type;
        static bool Prefix(object __0)
        {
            if (!Session.Active) return true; if (!Session.MapWorld) return false;
            _type = _type ?? __0.GetType().GetProperty("eventType"); return (_type?.GetValue(__0) as string) != "AssignObjectPrefab";
        }
    }

    [HarmonyPatch(typeof(PrepareLevelCompletionResults), nameof(PrepareLevelCompletionResults.FillLevelCompletionResults))]
    static class OurResults { static void Postfix(ref LevelCompletionResults __result) { if (Session.Active && Session.Current) __result = Session.Current.Results(__result); } }

    /// "New high score" on the results screen compares with earlier FLUX runs. (IsNewHighScore itself is inlined, so the hook sits here.)
    [HarmonyPatch(typeof(ResultsViewController), nameof(ResultsViewController.Init))]
    static class OurHighScore
    {
        static void Prefix(LevelCompletionResults levelCompletionResults, bool practice, ref bool newHighScore)
        {
            if (Session.Last == null || !ReferenceEquals(levelCompletionResults, Session.Last)) return;
            newHighScore = !practice && levelCompletionResults.levelEndStateType == LevelCompletionResults.LevelEndStateType.Cleared && Best.Submit(Session.LastKey, levelCompletionResults.modifiedScore);
        }
    }
    [HarmonyPatch(typeof(SoloFreePlayFlowCoordinator), "mainTitle", MethodType.Getter)]
    static class Title { static void Postfix(ref string __result) { if (PluginConfig.Instance.Enabled) __result = "FLUX PROTOTYPE"; } }

    /// The normal Solo / Party buttons always mean normal Beat Saber.
    [HarmonyPatch(typeof(MainMenuViewController), "HandleMenuButton")]
    static class NormalMeansNormal
    {
        static void Prefix(MainMenuViewController.MenuButton menuButton)
        {
            if (!FluxMenu.Entering && PluginConfig.Instance.Enabled && (menuButton == MainMenuViewController.MenuButton.SoloFreePlay || menuButton == MainMenuViewController.MenuButton.Party)) PluginConfig.Instance.Enabled = false;
        }
    }
}
