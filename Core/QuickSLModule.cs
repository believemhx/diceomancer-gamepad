using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Card;
using Command;
using DG.Tweening;
using DiceomancerGamepad.Navigation;
using DiceomancerGamepad.UI;
using HarmonyLib;
using RollNumber;
using SaveLoad;
using UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using World;
using World.ChapterMapGenerator;
using World.NewMap;

namespace DiceomancerGamepad.Core
{
    public enum QuickSLMode
    {
        /// <summary>
        /// Ultra-fast reload directly back into the current battle/node without ever showing the map!
        /// </summary>
        RestartCurrentNode,

        /// <summary>
        /// Reload save and land on the map so the player can pick a different node.
        /// </summary>
        ReturnToMap
    }

    /// <summary>
    /// Provides dual-mode Quick SL:
    /// 1. RestartCurrentNode (F9 / LB + Hold RB / Top-Bar Icon 1):
    ///    Direct fast scene reload skipping map visual & redundant transition wipes -> straight back into Turn 1!
    /// 2. ReturnToMap (F8 / LB + Hold LT / Top-Bar Icon 2):
    ///    Reload save and stay on Map to choose another route/node.
    /// </summary>
    public class QuickSLModule : MonoBehaviour
    {
        public static QuickSLModule Instance { get; private set; }

        private static readonly System.Reflection.FieldInfo LlShaderCanvasField =
            AccessTools.Field(typeof(LevelLoader), "shaderCanvas");
        private static readonly System.Reflection.FieldInfo LlCurrentLevelModeField =
            AccessTools.Field(typeof(LevelLoader), "currentLevelMode");
        private static readonly System.Reflection.FieldInfo LlTransitStateField =
            AccessTools.Field(typeof(LevelLoader), "_transitState");

        private float _holdBattleTimer;
        private float _holdMapTimer;
        private float _lastSLTime = -10f;
        private bool _triggeredDuringCurrentHold;
        private bool _isReloading;
        public bool IsReloading => _isReloading;
        private static float _pauseClosingUntil;
        internal static void OnPauseClosed() => _pauseClosingUntil = Time.unscaledTime + 0.25f;

        // SubmitChangeRNumber is async void. Its return does not mean the roll has finished.
        private static RollNumberManager _rollOwner;
        private static bool _submitting;
        private static float _rollExitTime;
        private static int _idleFrames;

        internal static void TrackNumberChange(RollNumberManager owner, bool submitting)
        {
            _rollOwner = owner;
            _submitting = submitting;
            _idleFrames = 0;
            _rollExitTime = Time.unscaledTime;
        }

        private static bool RollPending => _rollOwner != null && _rollOwner == RollNumberManager.Instance;

        private static void CheckRollCompletion()
        {
            if (!RollPending || _submitting || Time.unscaledTime - _rollExitTime < 0.2f) return;
            var commands = PlayerCommandHandler.Instance;
            if (commands == null || commands.GetIsCommandBusy() || commands.HasCommandInQueue() ||
                ReflectionHelpers.HasPendingSubCommands(commands))
                _idleFrames = 0;
            else if (++_idleFrames >= 2)
                _rollOwner = null;
        }

        private static bool SettingsOpen =>
            (ModSettingsMenu.Instance != null && ModSettingsMenu.Instance.IsOpen) ||
            (PauseMenu.Instance != null && PauseMenu.Instance.isPauseMenuShowing);

        private static bool ChangingUI => PlayerCommandHandler.Instance != null &&
            PlayerCommandHandler.Instance.GetCurrentSubCommand().Item2 is SubCommandChangeUI;

        // Instant Direct Battle SL state (consumed during GameManager.ContinueOnMap / InitializeGame)
        public static bool HasPendingInstantNode { get; private set; }
        public static NodeID PendingInstantNodeID { get; private set; }
        public static bool SuppressTransitionWipes { get; private set; }
        private static float _suppressUntilUnscaledTime;

        public bool IsHoldingSLCombo => (_holdBattleTimer > 0.01f || _holdMapTimer > 0.01f) && !_triggeredDuringCurrentHold;

        public static bool ShouldSuppressWipeNow()
        {
            if (!SuppressTransitionWipes) return false;
            if (Time.unscaledTime > _suppressUntilUnscaledTime)
            {
                SuppressTransitionWipes = false;
                return false;
            }
            return true;
        }

        public static void ClearSuppressWipe()
        {
            SuppressTransitionWipes = false;
        }

        public static bool ConsumePendingInstantNode(out NodeID nodeID)
        {
            if (HasPendingInstantNode)
            {
                nodeID = PendingInstantNodeID;
                HasPendingInstantNode = false;
                return true;
            }
            nodeID = default;
            return false;
        }

        private bool _captureReloadError;
        private void OnEnable() => Application.logMessageReceived += CaptureReloadError;
        private void OnDisable() => Application.logMessageReceived -= CaptureReloadError;

        private void CaptureReloadError(string message, string trace, LogType type)
        {
            if (!_captureReloadError || (type != LogType.Exception && type != LogType.Error)) return;
            if (Time.unscaledTime - _lastSLTime > 10f) { _captureReloadError = false; return; }
            if (string.IsNullOrEmpty(message) || (!message.Contains("NullReferenceException") &&
                !message.Contains("MissingReferenceException") && !message.Contains("ArgumentNullException"))) return;
            _captureReloadError = false;
            Plugin.Log?.LogWarning($"QuickSL exception +{Time.unscaledTime - _lastSLTime:F2}s, reloading={_isReloading}, rollPending={RollPending}: {message}\n{trace}");
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Update()
        {
            CheckRollCompletion();
            if (!ModConfig.EnableQuickSL.Value || _isReloading) return;

            if (Input.GetKeyDown(ModConfig.QuickSLKeyboardKey.Value))
            {
                TryQuickSL(QuickSLMode.RestartCurrentNode);
            }
            else if (Input.GetKeyDown(ModConfig.QuickSLMapKeyboardKey.Value))
            {
                TryQuickSL(QuickSLMode.ReturnToMap);
            }
        }

        public void UpdateGamepadHold(XboxInputState input, float unscaledDt)
        {
            if (!ModConfig.EnableQuickSL.Value || _isReloading)
            {
                ResetHoldUI();
                return;
            }

            bool battleCombo = input.Connected && input.LBHeld && input.RBHeld;
            bool mapCombo = input.Connected && input.LBHeld && input.LTHeld && !battleCombo;

            if (!battleCombo && !mapCombo)
            {
                ResetHoldUI();
                _triggeredDuringCurrentHold = false;
                return;
            }

            if (_triggeredDuringCurrentHold) return;

            float target = Mathf.Max(0.25f, ModConfig.QuickSLGamepadHoldSeconds.Value);

            if (battleCombo)
            {
                _holdMapTimer = 0f;
                _holdBattleTimer += unscaledDt;
                float progress = Mathf.Clamp01(_holdBattleTimer / target);
                var targetButton = VanillaUIInjector.TopSLBattleButton;
                PromptHUD.Instance?.ShowRadialHold(XboxIcon.RB, "重开本场", progress, targetButton != null ? targetButton.transform : null);

                if (_holdBattleTimer >= target)
                {
                    _triggeredDuringCurrentHold = true;
                    PromptHUD.Instance?.HideRadialHold();
                    TryQuickSL(QuickSLMode.RestartCurrentNode);
                }
            }
            else if (mapCombo)
            {
                _holdBattleTimer = 0f;
                _holdMapTimer += unscaledDt;
                float progress = Mathf.Clamp01(_holdMapTimer / target);
                var targetButton = VanillaUIInjector.TopSLMapButton;
                PromptHUD.Instance?.ShowRadialHold(XboxIcon.LT, "重选节点", progress, targetButton != null ? targetButton.transform : null);

                if (_holdMapTimer >= target)
                {
                    _triggeredDuringCurrentHold = true;
                    PromptHUD.Instance?.HideRadialHold();
                    TryQuickSL(QuickSLMode.ReturnToMap);
                }
            }
        }

        private void ResetHoldUI()
        {
            if (_holdBattleTimer > 0f || _holdMapTimer > 0f)
            {
                PromptHUD.Instance?.HideRadialHold();
            }
            _holdBattleTimer = 0f;
            _holdMapTimer = 0f;
        }

        public bool CanQuickSL(out string reason)
        {
            if (Time.unscaledTime - _lastSLTime < 0.8f || _isReloading)
            {
                reason = "正在读档中...";
                return false;
            }

            if (LevelLoader.Instance == null || LevelLoader.Instance.GetCurrentLevelMode() != LevelLoader.CurrentLevelMode.InGame)
            {
                reason = "请在局内冒险中使用快捷 SL";
                return false;
            }

            if (LevelLoader.Instance.GetTransitState() != LevelLoader.TransitState.Idle)
            {
                reason = "场景切换中，请稍候";
                return false;
            }

            if (WorldManager.Instance == null || WorldManager.Instance.currentGeneratedChapterMap == null ||
                SystemManager.Instance == null || PlayerCommandHandler.Instance == null)
            {
                reason = "当前场景尚未就绪";
                return false;
            }
            ChapterMapName chapter = WorldManager.Instance.currentGeneratedChapterMap.chapterMapName;
            if (chapter == ChapterMapName.Prologue || chapter == ChapterMapName.TheWorldBetween)
            {
                reason = "当前章节（序章/中间界）不支持读档";
                return false;
            }

            string saveDir = Application.persistentDataPath + "/FULLVERSAVE/";
            if (!File.Exists(saveDir + "CampaignSave.xml") || !File.Exists(saveDir + "WorldSave.xml"))
            {
                reason = "未找到有效存档文件";
                return false;
            }

            if (SaveLoadManager.Instance == null || !SaveLoadManager.Instance.LoadCampaignInfo().hasValidInfo)
            {
                reason = "当前存档不可用";
                return false;
            }

            reason = null;
            return true;
        }

        public void TryQuickSL(QuickSLMode mode = QuickSLMode.RestartCurrentNode)
        {
            if (!CanQuickSL(out string reason))
            {
                PromptHUD.Instance?.ShowToast(reason, 1.8f);
                return;
            }

            _lastSLTime = Time.unscaledTime;
            _captureReloadError = true;
            Plugin.Log?.LogInfo($"QuickSL requested: mode={mode}, rollPending={RollPending}, subcommand={PlayerCommandHandler.Instance.GetCurrentSubCommand().Item2?.GetType().Name}");
            StartCoroutine(ExecuteQuickSLRoutine(mode));
        }

        private IEnumerator ExecuteQuickSLRoutine(QuickSLMode mode)
        {
            _isReloading = true;
            try
            {
                ResetHoldUI();
                var world = WorldManager.Instance;
                var scene = SceneManager.GetActiveScene();
                var owner = RollNumberManager.Instance;
                bool closingSettings = SettingsOpen || Time.unscaledTime < _pauseClosingUntil || ChangingUI;
                float deadline = Time.unscaledTime + 3f;
                if (closingSettings)
                {
                    if (ModSettingsMenu.Instance != null && ModSettingsMenu.Instance.IsOpen)
                        ModSettingsMenu.Instance.Close();
                    if (PauseMenu.Instance != null && PauseMenu.Instance.isPauseMenuShowing)
                        PauseMenu.Instance.Resume();
                    // Defer destruction until after this button event and the Resume tween.
                    yield return null;
                }

                if (RollPending) PromptHUD.Instance?.ShowToast("等待改数结算后读档…", 1f);
                while (true)
                {
                    var handler = PlayerCommandHandler.Instance;
                    if (scene != SceneManager.GetActiveScene() || world == null || world != WorldManager.Instance ||
                        world.currentGeneratedChapterMap == null || !ReferenceEquals(owner, RollNumberManager.Instance) ||
                        handler == null || SystemManager.Instance == null || LevelLoader.Instance == null ||
                        LevelLoader.Instance.GetCurrentLevelMode() != LevelLoader.CurrentLevelMode.InGame ||
                        LevelLoader.Instance.GetTransitState() != LevelLoader.TransitState.Idle || SettingsOpen)
                    {
                        Plugin.Log?.LogWarning("QuickSL cancelled: scene or settings changed while waiting.");
                        PromptHUD.Instance?.ShowToast("场景或设置已变化，已取消读档", 1.5f);
                        yield break;
                    }

                    bool settling = RollPending || ChangingUI || Time.unscaledTime < _pauseClosingUntil ||
                        (closingSettings && handler.GetIsCommandBusy());
                    if (!settling) break;
                    if (Time.unscaledTime >= deadline || (RollPending && !_submitting && owner.isInChoosingNumberMode))
                    {
                        Plugin.Log?.LogWarning($"QuickSL cancelled: submitting={_submitting}, subcommand={handler.GetCurrentSubCommand().Item2?.GetType().Name}");
                        PromptHUD.Instance?.ShowToast("改数或场景切换尚未完成，请稍后重试", 1.5f);
                        yield break;
                    }
                    yield return null;
                }
                yield return ReloadScene(mode);
            }
            finally
            {
                _isReloading = false;
            }
        }

        private IEnumerator ReloadScene(QuickSLMode mode)
        {
            HasPendingInstantNode = false;
            SuppressTransitionWipes = false;

            bool directNodeRestart =
                mode == QuickSLMode.RestartCurrentNode &&
                WorldManager.Instance != null &&
                WorldManager.Instance.GetCampaignState() != CampaignState.Traveling &&
                WorldManager.Instance.currentMapNode != null &&
                WorldManager.Instance.currentMapNode.node != null;

            if (directNodeRestart)
            {
                HasPendingInstantNode = true;
                PendingInstantNodeID = WorldManager.Instance.currentMapNode.node.nodeID;
                SuppressTransitionWipes = true;
                _suppressUntilUnscaledTime = Time.unscaledTime + 3.0f;
                PromptHUD.Instance?.ShowToast("正在极速重开本场...", 1.2f);
                Plugin.Log.LogInfo($"QuickSL: Direct instant restart -> node ({PendingInstantNodeID.sectionIndex}, {PendingInstantNodeID.nodeIndex}).");
            }
            else
            {
                PromptHUD.Instance?.ShowToast("正在返回地图重选节点...", 1.5f);
                Plugin.Log.LogInfo("QuickSL: ReturnToMap.");
            }

            try
            {
                // IMPORTANT: Do NOT call LeaveChooseRNumberWithoutDoingAnything() or LeavePickCardMode()
                // right before LoadSceneAsync — resolving those UniTasks wakes up PlayerCommandHandler's
                // ExecuteNewSubCommand() continuation right as _executingSubCommand is cleared and the scene unloads!
                // Letting SceneManager.LoadSceneAsync("Scenes/Main") destroy the old scene cleanly abandons them.
                GamepadTooltipHelper.ClearOnPageTransition();
                DOTween.KillAll();
                ReflectionHelpers.ResetPlayerCommandHandler();
                SystemManager.Instance.SetModeToContinue();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"QuickSL pre-cleanup failed: {ex}");
                HasPendingInstantNode = false;
                SuppressTransitionWipes = false;
                yield break;
            }

            AsyncOperation op;
            try
            {
                op = SceneManager.LoadSceneAsync("Scenes/Main");
                if (op == null) throw new InvalidOperationException("Failed to start scene load.");
            }
            catch (Exception ex)
            {
                HasPendingInstantNode = false;
                ClearSuppressWipe();
                Plugin.Log?.LogError($"QuickSL scene load failed: {ex}");
                PromptHUD.Instance?.ShowToast("读档失败，请查看插件日志", 1.5f);
                yield break;
            }
            while (!op.isDone) yield return null;

            if (LevelLoader.Instance != null)
            {
                if (LlShaderCanvasField?.GetValue(LevelLoader.Instance) is Canvas shaderCanvas && Camera.main != null)
                    shaderCanvas.worldCamera = Camera.main;
                LlCurrentLevelModeField?.SetValue(LevelLoader.Instance, LevelLoader.CurrentLevelMode.InGame);
                LlTransitStateField?.SetValue(LevelLoader.Instance, LevelLoader.TransitState.Idle);
            }
            yield return new WaitForSecondsRealtime(directNodeRestart ? 0.45f : 0.35f);
        }

        /// <summary>
        /// Called by Harmony Prefix on GameManager.ContinueOnMap during Instant Direct Battle SL:
        /// sets exact vanilla map/hero/visited state WITHOUT ever sliding the map onto screen!
        /// </summary>
        public static void PerformSilentContinueOnMap()
        {
            if (MapManager.Instance == null || WorldManager.Instance == null) return;

            List<NodeID> pathByID = MapManager.Instance.CurrentMapPath?.PathByID;
            if (pathByID != null && pathByID.Count > 0)
            {
                NodeID prevId = pathByID[pathByID.Count - 1];
                MapNode prevNode = WorldManager.Instance.GetMapNodeByID(prevId);
                if (prevNode != null)
                {
                    WorldManager.Instance.currentMapNode = prevNode;
                    HeroManager.Instance?.MoveHero(prevNode);
                }
            }
            MapView.Instance?.SetVisitedByPath();
        }

        /// <summary>
        /// Called by Harmony Postfix on GameManager.InitializeGame during Instant Direct Battle SL:
        /// immediately jumps straight into the saved target node without ever showing the map!
        /// </summary>
        public static void TriggerDirectNodeReentryAfterInit()
        {
            if (!ConsumePendingInstantNode(out NodeID targetId)) return;

            if (WorldManager.Instance != null && MapPlayerTracker.Instance != null)
            {
                MapNode target = WorldManager.Instance.GetMapNodeByID(targetId);
                if (target != null && !target.visited && !target.locked)
                {
                    Plugin.Log?.LogInfo($"QuickSL: Entering node ({targetId.sectionIndex}, {targetId.nodeIndex}) directly without map!");
                    MapPlayerTracker.Instance.SelectNode(target);
                    return;
                }
            }

            // Fallback: if node was already visited or unavailable, open map cleanly
            ClearSuppressWipe();
            new SubCommandChangeUI(new UIChangeInfo { UIShowingMenuState = UIShowingMenuState.Map });
        }
    }
}
