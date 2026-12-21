using BackGround;
using Card;
using Combat;
using Command;
using Cysharp.Threading.Tasks;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.Navigation;
using DiceomancerGamepad.UI;
using HarmonyLib;
using RollNumber;
using SmallGames;
using SmallGames.Fishing;
using TachiEDialogue;
using UI;
using UI.ManaCustomColor;
using Utilities;
using World;

namespace DiceomancerGamepad.Patches
{
    /// <summary>
    /// Harmony patches for:
    /// 1. Preventing stationary mouse from fighting Gamepad focus
    /// 2. Optional Ascension SL curse bypass
    /// 3. Zero-overhead lifecycle tracking (no FindObjectOfType polling!)
    /// 4. Injecting vanilla-styled Quick SL top-bar button & PauseMenu gamepad settings icon
    /// </summary>
    [HarmonyPatch]
    public static class InputPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(LogManager), nameof(LogManager.AddLogBySubCommand))]
        private static bool LogManager_AddLogBySubCommand_Prefix(SubCommand __0)
        {
            // Guard against null SubCommand when Quick SL or concurrent relic activation aborts an in-flight command
            return __0 != null;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LogManager), nameof(LogManager.AddLogByCommandEnd))]
        private static bool LogManager_AddLogByCommandEnd_Prefix(ICommand __0)
        {
            return __0 != null;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardSelector), "OnMouseOver")]
        private static bool CardSelector_OnMouseOver_Prefix()
        {
            return GamepadCoordinator.Instance == null || !GamepadCoordinator.Instance.IsNativeFocusControlling;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardSelector), "OnMouseExit")]
        private static bool CardSelector_OnMouseExit_Prefix()
        {
            return GamepadCoordinator.Instance == null || !GamepadCoordinator.Instance.IsNativeFocusControlling;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CardSelector), "DragCard")]
        private static bool CardSelector_DragCard_Prefix()
        {
            return GamepadCoordinator.Instance == null || !GamepadCoordinator.Instance.IsNativeFocusControlling;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RollNumberManager), "SubmitChangeRNumber")]
        private static void BeforeNumberSubmit(RollNumberManager __instance) =>
            QuickSLModule.TrackNumberChange(__instance, true);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(RollNumberManager), "LeaveChooseRNumberMod")]
        private static void AfterNumberSelection(RollNumberManager __instance) =>
            QuickSLModule.TrackNumberChange(__instance, false);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RollNumberManager), "Update")]
        private static bool RollNumberManager_Update_Prefix()
        {
            if (GamepadCoordinator.Instance != null && GamepadCoordinator.Instance.IsNativeFocusControlling)
            {
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CampaignManager), nameof(CampaignManager.GetAscensionShouldActiveForCertainAspect))]
        private static void CampaignManager_SaveLoadPunishment_Postfix(AscensionAdjustor __0, ref bool __result)
        {
            if (__0 == AscensionAdjustor.SaveLoadPunishment && ModConfig.BypassSaveLoadCurse.Value)
            {
                __result = false;
            }
        }

        // ==================== ZERO-OVERHEAD SCENE OBJECT TRACKING ====================

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CreditsPanel), nameof(CreditsPanel.OpenCredit))]
        private static void TrackCredits(CreditsPanel __instance) => SceneObjectTracker.Credits = __instance;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ManaColorManager), "OpenColorPickPanel")]
        private static void TrackColors(ManaColorManager __instance) => SceneObjectTracker.ManaColors = __instance;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TutorialGameOverScreen), nameof(TutorialGameOverScreen.Initialize))]
        private static void TrackTutorialResult(TutorialGameOverScreen __instance) => SceneObjectTracker.TutorialResult = __instance;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenu), "Start")]
        private static void MainMenu_Start_Postfix(MainMenu __instance)
        {
            SceneObjectTracker.ActiveMainMenu = __instance;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameOverScreen), nameof(GameOverScreen.Initialize))]
        private static void GameOverScreen_Initialize_Postfix(GameOverScreen __instance)
        {
            SceneObjectTracker.ActiveGameOver = __instance;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TachiEDialogueBuilder), nameof(TachiEDialogueBuilder.InitializeTachiEDialogue))]
        private static void TachiEDialogue_Init_Postfix(TachiEDialogueBuilder __instance)
        {
            SceneObjectTracker.ActiveDialogue = __instance;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(FishingRod), nameof(FishingRod.StartFishing))]
        private static void FishingRod_Start_Postfix(FishingRod __instance)
        {
            SceneObjectTracker.ActiveFishingRod = __instance;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SmallGameCircleJudge), nameof(SmallGameCircleJudge.StartSmallGame))]
        private static void CircleJudge_Start_Postfix(SmallGameCircleJudge __instance)
        {
            SceneObjectTracker.ActiveCircleJudge = __instance;
        }

        // ==================== VANILLA UI INJECTION ====================

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UIManager), nameof(UIManager.GameStartUIInitialize))]
        private static void UIManager_GameStartUIInitialize_Postfix(UIManager __instance)
        {
            VanillaUIInjector.InjectTopBarSLButton(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PauseMenu), "Update")]
        private static bool PauseMenu_Update_Prefix()
        {
            // Prevent Esc inside ModSettingsMenu from simultaneously closing PauseMenu behind it
            if (ModSettingsMenu.Instance != null && ModSettingsMenu.Instance.IsOpen)
            {
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PauseMenu), nameof(PauseMenu.ShowPauseMenu))]
        private static void PauseMenu_Show_Postfix(PauseMenu __instance)
        {
            VanillaUIInjector.OnPauseMenuShow(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PauseMenu), nameof(PauseMenu.Resume))]
        private static void PauseMenu_Resume_Postfix(PauseMenu __instance)
        {
            QuickSLModule.OnPauseClosed();
            VanillaUIInjector.OnPauseMenuHide(__instance);
        }

        // ==================== ULTRA-FAST DIRECT BATTLE SL (SKIP MAP & WIPE) ====================

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameManager), "ContinueOnMap")]
        private static bool GameManager_ContinueOnMap_Prefix()
        {
            if (QuickSLModule.HasPendingInstantNode)
            {
                QuickSLModule.PerformSilentContinueOnMap();
                return false; // Skip sliding the Map UI onto screen!
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameManager), "InitializeGame")]
        private static void GameManager_InitializeGame_Postfix()
        {
            if (QuickSLModule.HasPendingInstantNode)
            {
                QuickSLModule.TriggerDirectNodeReentryAfterInit();
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CommandSceneTransitAnimation), nameof(CommandSceneTransitAnimation.Execute))]
        private static bool CommandSceneTransitAnimation_Execute_Prefix(ref UniTask __result)
        {
            if (QuickSLModule.ShouldSuppressWipeNow())
            {
                __result = UniTask.CompletedTask;
                return false; // Skip redundant 0.75s + 0.25s black-screen wipes during instant SL!
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CommandTransitToSpecificScene), nameof(CommandTransitToSpecificScene.Execute))]
        private static void CommandTransitToSpecificScene_Execute_Postfix()
        {
            // Once direct SL has finished entering the battle/node, re-enable normal transitions
            QuickSLModule.ClearSuppressWipe();
        }

        // ==================== ANTI-DRIFT BACKGROUND PARALLAX LOCK ====================

        private static readonly System.Reflection.FieldInfo BgMouPos = AccessTools.Field(typeof(BackGroundBase), "_mouPos");
        private static readonly System.Reflection.FieldInfo BgOffset = AccessTools.Field(typeof(BackGroundBase), "_offset");
        private static readonly System.Reflection.FieldInfo BgOffsetForTurn = AccessTools.Field(typeof(BackGroundBase), "_offsetForTurn");
        private static readonly System.Reflection.FieldInfo BgFrontPos = AccessTools.Field(typeof(BackGroundBase), "_frontPos");
        private static readonly System.Reflection.FieldInfo BgMidPos = AccessTools.Field(typeof(BackGroundBase), "_midPos");
        private static readonly System.Reflection.FieldInfo BgFarPos = AccessTools.Field(typeof(BackGroundBase), "_farPos");
        private static readonly System.Reflection.FieldInfo BgEnemiesPos = AccessTools.Field(typeof(BackGroundBase), "_enemiesPos");
        private static readonly System.Reflection.FieldInfo BgTransFront = AccessTools.Field(typeof(BackGroundBase), "bgTransFront");
        private static readonly System.Reflection.FieldInfo BgTransMid = AccessTools.Field(typeof(BackGroundBase), "bgTransMid");
        private static readonly System.Reflection.FieldInfo BgTransFar = AccessTools.Field(typeof(BackGroundBase), "bgTransFar");
        private static readonly System.Reflection.FieldInfo BgLayerEnemy = AccessTools.Field(typeof(BackGroundBase), "layerEnemy");
        private static readonly System.Reflection.FieldInfo BgFrontMulti = AccessTools.Field(typeof(BackGroundBase), "frontMoveMulti");
        private static readonly System.Reflection.FieldInfo BgMidMulti = AccessTools.Field(typeof(BackGroundBase), "midMoveMulti");
        private static readonly System.Reflection.FieldInfo BgFarMulti = AccessTools.Field(typeof(BackGroundBase), "farMoveMulti");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BackGroundBase), "Update")]
        private static bool BackGroundBase_Update_Prefix(BackGroundBase __instance)
        {
            if (!ModConfig.DisableBackgroundParallax.Value || __instance == null) return true;
            if (BgOffsetForTurn == null || BgMouPos == null || BgOffset == null || BgFrontMulti == null || BgMidMulti == null || BgFarMulti == null)
            {
                return true;
            }

            // Lock parallax mouse anchor to screen center (0.5, 0.5) so background & enemies stay rock-steady,
            // while still preserving intentional enemy-turn camera offset (_offsetForTurn).
            var turnOffset = (UnityEngine.Vector3)BgOffsetForTurn.GetValue(__instance);
            var offset = new UnityEngine.Vector3(turnOffset.x, turnOffset.y, 0f);
            BgMouPos.SetValue(__instance, new UnityEngine.Vector3(0.5f, 0.5f, 0f));
            BgOffset.SetValue(__instance, offset);

            float frontM = (float)BgFrontMulti.GetValue(__instance);
            float midM = (float)BgMidMulti.GetValue(__instance);
            float farM = (float)BgFarMulti.GetValue(__instance);

            if (BgTransFront.GetValue(__instance) is UnityEngine.Transform tf && tf != null)
                tf.localPosition = (UnityEngine.Vector3)BgFrontPos.GetValue(__instance) + offset * (0f - frontM);
            if (BgTransMid.GetValue(__instance) is UnityEngine.Transform tm && tm != null)
                tm.localPosition = (UnityEngine.Vector3)BgMidPos.GetValue(__instance) + offset * (0f - midM);
            if (BgTransFar.GetValue(__instance) is UnityEngine.Transform tr && tr != null)
                tr.localPosition = (UnityEngine.Vector3)BgFarPos.GetValue(__instance) + offset * (0f - farM);
            if (BgLayerEnemy.GetValue(__instance) is UnityEngine.Transform te && te != null)
                te.localPosition = (UnityEngine.Vector3)BgEnemiesPos.GetValue(__instance) + offset * (0f - midM);

            return false;
        }
    }
}
