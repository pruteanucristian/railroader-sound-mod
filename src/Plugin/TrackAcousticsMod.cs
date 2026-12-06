using System;
using System.IO;
using DynamicTrackAcoustics.Adapters;
using DynamicTrackAcoustics.Core;
using DynamicTrackAcoustics.Unity;
using HarmonyLib;
using Railroader.Modding;
using UnityEngine;

namespace DynamicTrackAcoustics
{
    /// <summary>
    /// Native MOW mod entry point (listed in Info.json "assemblies").
    /// Signatures match the game's Railroader.Modding interfaces as used by other native DLL mods.
    /// </summary>
    public sealed class TrackAcousticsMod : IModEntryPoint, IWorldLifecycle
    {
        public const string HarmonyId = "dynamic-track-acoustics";
        public const string SettingsFileName = "TrackAcoustics.settings.json";

        internal static TrackAcousticsMod Instance { get; private set; }
        internal static AcousticsSettings Settings { get; private set; }

        private IModContext _context;
        private Harmony _harmony;
        private GameObject _root;
        private AcousticsEngine _engine;

        public void OnModLoad(IModContext context)
        {
            Instance = this;
            _context = context;
            Settings = SettingsLoader.Load(Path.Combine(context.ModDirectory, SettingsFileName), Info, Warn);

            _harmony = new Harmony(HarmonyId);
            _harmony.PatchAll(typeof(TrackAcousticsMod).Assembly);
            CreateConfigWindow();
            Info("loaded (region " + Settings.RegionPreset + ", " + Settings.MaxJointVoices + " joint / " +
                 Settings.MaxBrakeVoices + " brake voices)");
        }

        public void OnModUnload()
        {
            DestroyWorldObjects();
            if (_window != null) UnityEngine.Object.Destroy(_window);
            _window = null;
            if (_harmony != null) _harmony.UnpatchAll(HarmonyId);
            _harmony = null;
            Instance = null;
        }

        private GameObject _window;
        private bool _inWorld;

        private string SettingsPath => Path.Combine(_context.ModDirectory, SettingsFileName);

        /// <summary>The tuning window lives for the whole session (menus included), toggled with Ctrl+Shift+A.</summary>
        private void CreateConfigWindow()
        {
            try
            {
                _window = new GameObject("DynamicTrackAcoustics.Config");
                UnityEngine.Object.DontDestroyOnLoad(_window);
                var w = _window.AddComponent<ConfigWindow>();
                w.ResetTracking = () => _engine?.ResetTracking();
                w.Save = SaveSettings;
                w.Reload = () => ReplaceSettings(SettingsLoader.Load(SettingsPath, Info, Warn), "reloaded from file");
                w.Defaults = () => ReplaceSettings(new AcousticsSettings().Normalize(), "defaults (not saved)");
            }
            catch (Exception e)
            {
                Warn("config window unavailable: " + e.Message);
            }
        }

        private string SaveSettings()
        {
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(Settings, Newtonsoft.Json.Formatting.Indented,
                new Newtonsoft.Json.Converters.StringEnumConverter());
            File.WriteAllText(SettingsPath, json);
            Info("settings saved from the config window");
            return "Saved " + DateTime.Now.ToString("HH:mm:ss") + " to " + SettingsPath;
        }

        /// <summary>New settings object: the engine and its brake models hold references, so rebuild them.</summary>
        private string ReplaceSettings(AcousticsSettings settings, string what)
        {
            Settings = settings;
            if (_inWorld) OnWorldLoad();
            Info("settings " + what);
            return "Settings " + what + " " + DateTime.Now.ToString("HH:mm:ss");
        }

        public void OnWorldLoad()
        {
            _inWorld = true;
            DestroyWorldObjects();
            try
            {
                _root = new GameObject("DynamicTrackAcoustics");
                var bank = UnitySoundBank.Load(Path.Combine(_context.ModDirectory, "Sounds"), Warn);
                Info("sound bank: " + bank.Summary());

                var output = new UnityAudioOutput(_root.transform, bank, Settings.MaxJointVoices, Settings.MaxBrakeVoices);
                _engine = new AcousticsEngine(Settings, new GameTrainSource(Warn), new GameTrackInfo(Info, Warn), new GameCameraSource(),
                    bank, output);
                if (Settings.DebugJoints)
                {
                    _engine.DebugLog = m => Info("debug " + m);
                    _engine.DebugExtra = () => "stock Roll calls " + StockJointClackPatch.RollCalls +
                                               ", stock clacks played " + StockClackPlayCounter.Plays;
                }

                var runner = _root.AddComponent<AcousticsRunner>();
                runner.Init(_engine, Warn);
            }
            catch (Exception e)
            {
                Warn("world load failed: " + e);
                DestroyWorldObjects();
            }
        }

        public void OnWorldUnload()
        {
            _inWorld = false;
            DestroyWorldObjects();
        }

        private void DestroyWorldObjects()
        {
            if (_engine != null)
            {
                try { _engine.Reset(); } catch (Exception e) { Warn("reset failed: " + e.Message); }
                _engine = null;
            }
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        internal void Info(string message)
        {
            if (_context != null) _context.Log.Info("[TrackAcoustics] " + message);
        }

        internal void Warn(string message)
        {
            if (_context != null) _context.Log.Warning("[TrackAcoustics] " + message);
        }
    }
}
