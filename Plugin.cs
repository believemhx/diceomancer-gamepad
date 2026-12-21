using System;
using BepInEx;
using BepInEx.Logging;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.Navigation;
using DiceomancerGamepad.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceomancerGamepad
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.mhx.diceomancer.gamepad";
        public const string PluginName = "Diceomancer Gamepad & QoL";
        public const string PluginVersion = "1.0.4";

        public static ManualLogSource Log { get; private set; }
        public static Plugin Instance { get; private set; }

        private static Harmony _harmony;
        private static GameObject _runnerObject;
        private static bool _initialized;

        private void Awake()
        {
            if (_initialized) return;
            _initialized = true;

            Instance = this;
            Log = Logger;
            ModConfig.Bind(Config);

            _harmony = new Harmony(PluginGuid);
            try
            {
                _harmony.PatchAll();
            }
            catch (Exception ex)
            {
                Log.LogError($"Harmony PatchAll encountered an error (continuing startup): {ex}");
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureRunnerExists("Awake");

            Log.LogInfo($"{PluginName} v{PluginVersion} loaded successfully.");
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log?.LogInfo($"Scene loaded: {scene.name} (runner alive: {_runnerObject != null})");
            EnsureRunnerExists($"SceneLoaded:{scene.name}");
            GamepadTooltipHelper.ClearOnPageTransition();
        }

        public static void EnsureRunnerExists(string reason)
        {
            if (_runnerObject != null) return;

            _runnerObject = new GameObject("DiceomancerGamepadRunner");
            DontDestroyOnLoad(_runnerObject);

            _runnerObject.AddComponent<BackgroundMuteModule>();
            _runnerObject.AddComponent<VirtualCursorModule>();
            _runnerObject.AddComponent<PromptHUD>();
            _runnerObject.AddComponent<ModSettingsMenu>();
            _runnerObject.AddComponent<QuickSLModule>();
            _runnerObject.AddComponent<GamepadCoordinator>();

            Log?.LogInfo($"Created DiceomancerGamepadRunner ({reason}).");
        }
    }
}
