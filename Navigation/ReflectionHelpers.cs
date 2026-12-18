using System;
using System.Collections.Generic;
using System.Reflection;
using Card;
using Combat;
using Combat.Enemy;
using Command;
using DG.Tweening;
using DiceUtilities;
using HarmonyLib;
using Loot;
using Relic;
using Rest;
using RollNumber;
using SmallGames;
using SmallGames.Fishing;
using Store;
using Story;
using TachiEDialogue;
using UI;
using UI.Buttons;
using UI.Tooltip;
using UnityEngine;
using UnityEngine.UI;
using World;
using World.NewMap;

namespace DiceomancerGamepad.Navigation
{
    public static class ReflectionHelpers
    {
        // PlayerCommandHandler
        private static readonly FieldInfo PchExecutingCommand = AccessTools.Field(typeof(PlayerCommandHandler), "_executingCommand");
        private static readonly FieldInfo PchSubCommandsQueue = AccessTools.Field(typeof(PlayerCommandHandler), "_subCommandsQueue");
        private static readonly FieldInfo PchExecutingSubCommand = AccessTools.Field(typeof(PlayerCommandHandler), "_executingSubCommand");
        private static readonly FieldInfo PchIsCommandBusy = AccessTools.Field(typeof(PlayerCommandHandler), "isCommandBusy");

        // CardSelector
        private static readonly MethodInfo CsSetHighlightCard = AccessTools.Method(typeof(CardSelector), "SetHighlightCard");
        private static readonly MethodInfo CsSetSelectedCard = AccessTools.Method(typeof(CardSelector), "SetSelectedCard");
        private static readonly MethodInfo CsSetAndHighlightEnemy = AccessTools.Method(typeof(CardSelector), "SetAndHighlightSelectedEnemy");
        private static readonly MethodInfo CsMoveUpHand = AccessTools.Method(typeof(CardSelector), "MoveUpHand");
        private static readonly MethodInfo CsMoveDownHand = AccessTools.Method(typeof(CardSelector), "MoveDownHand");
        private static readonly FieldInfo CsHandPosYCurve = AccessTools.Field(typeof(CardSelector), "handPosYCurve");
        private static readonly FieldInfo CsHandScaleCurve = AccessTools.Field(typeof(CardSelector), "handScaleCurve");
        private static readonly FieldInfo CsHandXScaleCurve = AccessTools.Field(typeof(CardSelector), "handXScaleCurve");
        private static readonly FieldInfo CsOnUsingCardWithTarget = AccessTools.Field(typeof(CardSelector), "OnUsingCardWithTarget");

        // CardManager
        private static readonly MethodInfo CmTryToUseCard = AccessTools.Method(typeof(CardManager), "TryToUseCard");
        private static readonly MethodInfo CmScrollCards = AccessTools.Method(typeof(CardManager), "ScrollCards");
        private static readonly FieldInfo CmDrawPile = AccessTools.Field(typeof(CardManager), "drawPile");
        private static readonly FieldInfo CmDiscardPile = AccessTools.Field(typeof(CardManager), "discardPile");
        private static readonly FieldInfo CmIsShowDeckFlag = AccessTools.Field(typeof(CardManager), "_isShowDeckFlag");

        // CardBase
        private static readonly MethodInfo CbTryAddLoot = AccessTools.Method(typeof(CardBase), "TryToAddToPlayerDeckAsLoot");
        private static readonly MethodInfo CbTryBuyCard = AccessTools.Method(typeof(CardBase), "TryToBuyCard");

        // RollNumberManager
        private static readonly FieldInfo RnmInstruction = AccessTools.Field(typeof(RollNumberManager), "_changeNumberInstruction");
        private static readonly FieldInfo RnmHighlight = AccessTools.Field(typeof(RollNumberManager), "_highLightRNumber");
        private static readonly FieldInfo RnmMouseDown = AccessTools.Field(typeof(RollNumberManager), "_mouseDownRNumber");
        private static readonly FieldInfo RnmReady = AccessTools.Field(typeof(RollNumberManager), "_isReadyToChooseNewRNumber");
        private static readonly FieldInfo RnmSettingMenuBtn = AccessTools.Field(typeof(RollNumberManager), "rollNumberSettingMenuButton");
        private static readonly MethodInfo RnmIsBlock = AccessTools.Method(typeof(RollNumberManager), "IsBlock");
        private static readonly MethodInfo RnmChosenARNumber = AccessTools.Method(typeof(RollNumberManager), "ChosenARNumber");

        // RelicHolder
        private static readonly MethodInfo RhTryActiveRelic = AccessTools.Method(typeof(RelicHolder), "TryActiveRelic");
        private static readonly MethodInfo RhCanBeActive = AccessTools.Method(typeof(RelicHolder), "CanBeActive");
        private static readonly MethodInfo RhTryBuyRelic = AccessTools.Method(typeof(RelicHolder), "TryToBuyRelic");

        // LootManager
        private static readonly FieldInfo LmAllLootCards = AccessTools.Field(typeof(LootManager), "allLootCards");
        private static readonly FieldInfo LmAllLootRelics = AccessTools.Field(typeof(LootManager), "allLootRelics");
        private static readonly FieldInfo LmLootScene = AccessTools.Field(typeof(LootManager), "lootScene");
        private static readonly FieldInfo LmSkipButton = AccessTools.Field(typeof(LootManager), "skipButton");
        private static readonly FieldInfo LmBackButton = AccessTools.Field(typeof(LootManager), "backButton");

        // Store
        private static readonly FieldInfo SmRefreshButton = AccessTools.Field(typeof(StoreManager), "refreshCardButton");
        private static readonly MethodInfo SduTryBuy = AccessTools.Method(typeof(StoreDiceUpgradeInitializer), "TryToBuyDiceUpgrade");

        // Rest / Story
        private static readonly FieldInfo RsmOptions = AccessTools.Field(typeof(RestSceneManager), "restOptions");
        private static readonly FieldInfo StmChoices = AccessTools.Field(typeof(StoryManager), "_choiceButtonList");

        // Map
        private static readonly FieldInfo MvMapNodes = AccessTools.Field(typeof(MapView), "_mapNodes");
        private static readonly FieldInfo MvScrollNonUI = AccessTools.Field(typeof(MapView), "_scrollNonUI");
        private static readonly FieldInfo SnuiCurrentRelX = AccessTools.Field(typeof(ScrollNonUI), "currentRelX");

        // UIManager / MainMenu
        private static readonly FieldInfo UmEndTurnButton = AccessTools.Field(typeof(UIManager), "endTurnButton");
        private static readonly FieldInfo UmEndTurnButtonObj = AccessTools.Field(typeof(UIManager), "endTurnButtonObj");
        private static readonly FieldInfo MmMenuButtons = AccessTools.Field(typeof(MainMenu), "_menuButtons");
        private static readonly FieldInfo MmNewGamePanel = AccessTools.Field(typeof(MainMenu), "newGamePanel");
        private static readonly FieldInfo MmAbandonPanel = AccessTools.Field(typeof(MainMenu), "abandonRunAndStartNewGamePanel");

        // PickCardManager
        private static readonly FieldInfo PcmPool = AccessTools.Field(typeof(PickCardManager), "_pickCardsPool");
        private static readonly FieldInfo PcmIsViewBattlefield = AccessTools.Field(typeof(PickCardManager), "_isViewBattlefield");

        // TooltipSystem
        private static readonly MethodInfo TsToggleLock = AccessTools.Method(typeof(TooltipSystem), "ToggleLockTooltip");
        private static readonly MethodInfo TsChangeLock = AccessTools.Method(typeof(TooltipSystem), "ChangeTooltipLock");
        private static readonly MethodInfo TsNextPreview = AccessTools.Method(typeof(TooltipSystem), "TryToShowNextPreviewCard");

        // DiceManager / Dialogue / SmallGames
        private static readonly FieldInfo DmCanSkip = AccessTools.Field(typeof(DiceManager), "_canSkipResultAnimation");
        private static readonly MethodInfo DmSkip = AccessTools.Method(typeof(DiceManager), "SkipResultAnimation");
        private static readonly FieldInfo FrTimerRunning = AccessTools.Field(typeof(FishingRod), "_isTimerRunning");
        private static readonly MethodInfo FrOnClick = AccessTools.Method(typeof(FishingRod), "OnClick");
        private static readonly FieldInfo CjStarted = AccessTools.Field(typeof(SmallGameCircleJudge), "_isGameStarted");
        private static readonly MethodInfo CjSuccess = AccessTools.Method(typeof(SmallGameCircleJudge), "Success");
        private static readonly MethodInfo CjFailure = AccessTools.Method(typeof(SmallGameCircleJudge), "Failure");
        private static readonly FieldInfo TdSequence = AccessTools.Field(typeof(TachiEDialogueBuilder), "_sequence");
        private static readonly MethodInfo TdEndDialogue = AccessTools.Method(typeof(TachiEDialogueBuilder), "EndDialogueScene");
        private static readonly MethodInfo TdShowDialogue = AccessTools.Method(typeof(TachiEDialogueBuilder), "ShowDialogue");

        public static void ResetPlayerCommandHandler()
        {
            var pch = PlayerCommandHandler.Instance;
            if (pch == null) return;

            pch.isStopReceiveNewCommand = false;
            pch.CommandQueue.Clear();
            if (PchSubCommandsQueue?.GetValue(pch) is Queue<SubCommand> subQ)
            {
                subQ.Clear();
            }
            PchExecutingCommand?.SetValue(pch, null);
            PchExecutingSubCommand?.SetValue(pch, null);
            PchIsCommandBusy?.SetValue(pch, false);
        }

        public static void CardSelectorSetHighlight(CardSelector cs, CardBase card) => CsSetHighlightCard?.Invoke(cs, new object[] { card });
        public static void CardSelectorSetSelected(CardSelector cs, CardBase card) => CsSetSelectedCard?.Invoke(cs, new object[] { card });
        public static void CardSelectorSetEnemy(CardSelector cs, CharacterEnemy enemy) => CsSetAndHighlightEnemy?.Invoke(cs, new object[] { enemy });
        public static void CardSelectorMoveUpHand(CardSelector cs) => CsMoveUpHand?.Invoke(cs, null);
        public static void CardSelectorMoveDownHand(CardSelector cs) => CsMoveDownHand?.Invoke(cs, null);
        public static AnimationCurve GetHandPosYCurve(CardSelector cs) => CsHandPosYCurve?.GetValue(cs) as AnimationCurve;
        public static AnimationCurve GetHandScaleCurve(CardSelector cs) => CsHandScaleCurve?.GetValue(cs) as AnimationCurve;
        public static AnimationCurve GetHandXScaleCurve(CardSelector cs) => CsHandXScaleCurve?.GetValue(cs) as AnimationCurve;

        public static void RaiseOnUsingCardWithTarget(CardBase card)
        {
            if (CsOnUsingCardWithTarget?.GetValue(null) is Action<CardBase> del)
            {
                del.Invoke(card);
            }
        }

        public static bool CardManagerTryUseCard(CardManager cm, CardBase card)
        {
            if (cm == null || card == null || CmTryToUseCard == null) return false;
            return (bool)CmTryToUseCard.Invoke(cm, new object[] { card });
        }

        public static void CardManagerScrollCards(CardManager cm, float delta) => CmScrollCards?.Invoke(cm, new object[] { delta });
        public static DrawPile GetDrawPile(CardManager cm) => cm != null ? CmDrawPile?.GetValue(cm) as DrawPile : null;
        public static DiscardPile GetDiscardPile(CardManager cm) => cm != null ? CmDiscardPile?.GetValue(cm) as DiscardPile : null;
        public static bool IsShowDeckFlag(CardManager cm) => cm != null && CmIsShowDeckFlag != null && (bool)CmIsShowDeckFlag.GetValue(cm);

        public static void CardBaseTakeLoot(CardBase card) => CbTryAddLoot?.Invoke(card, null);
        public static void CardBaseBuyFromStore(CardBase card) => CbTryBuyCard?.Invoke(card, null);

        // RollNumberManager helpers
        public static RollAbleNumber.SetNumberInstruction GetRnmInstruction(RollNumberManager mgr) =>
            RnmInstruction?.GetValue(mgr) as RollAbleNumber.SetNumberInstruction;

        public static bool IsRnmReady(RollNumberManager mgr) =>
            mgr != null && RnmReady != null && (bool)RnmReady.GetValue(mgr);

        public static bool IsRnmSettingMenuShowing(RollNumberManager mgr)
        {
            var btn = RnmSettingMenuBtn?.GetValue(mgr) as RollNumberSettingMenuButton;
            return btn != null && btn.isShowingMenu;
        }

        public static bool IsRNumberBlocked(RollNumberManager mgr, RNumber rNumber) =>
            mgr != null && rNumber != null && RnmIsBlock != null && (bool)RnmIsBlock.Invoke(mgr, new object[] { rNumber });

        public static (bool has, RNumber num) GetRnmHighlighted(RollNumberManager mgr)
        {
            if (mgr == null || RnmHighlight == null) return (false, null);
            return ((bool, RNumber))RnmHighlight.GetValue(mgr);
        }

        public static void SetRnmHighlighted(RollNumberManager mgr, RNumber rNumber)
        {
            if (mgr == null || RnmHighlight == null) return;
            var prev = GetRnmHighlighted(mgr);
            if (prev.has && prev.num == rNumber) return;
            if (!prev.has && rNumber == null) return;

            if (prev.has && prev.num != null && prev.num != rNumber)
            {
                prev.num.UnSetHighLight();
            }

            if (rNumber != null)
            {
                rNumber.SetHighLight();
                RnmHighlight.SetValue(mgr, (true, rNumber));
            }
            else
            {
                RnmHighlight.SetValue(mgr, (false, (RNumber)null));
            }
        }

        public static void SubmitRnmSelection(RollNumberManager mgr, RNumber rNumber)
        {
            if (mgr == null || rNumber == null) return;
            SetRnmHighlighted(mgr, rNumber);
            RnmMouseDown?.SetValue(mgr, rNumber);
            RnmChosenARNumber?.Invoke(mgr, null);
        }

        // Relic helpers
        public static bool RelicCanBeActive(RelicHolder holder) =>
            holder != null && RhCanBeActive != null && (bool)RhCanBeActive.Invoke(holder, null);

        public static void RelicTryActivate(RelicHolder holder) => RhTryActiveRelic?.Invoke(holder, null);
        public static void RelicTryBuy(RelicHolder holder) => RhTryBuyRelic?.Invoke(holder, null);

        // Loot helpers
        public static List<CardBase> GetLootCards(LootManager lm) => lm != null ? LmAllLootCards?.GetValue(lm) as List<CardBase> : null;
        public static List<LootRelicOption> GetLootRelics(LootManager lm) => lm != null ? LmAllLootRelics?.GetValue(lm) as List<LootRelicOption> : null;
        public static GameObject GetLootScene(LootManager lm) => lm != null ? LmLootScene?.GetValue(lm) as GameObject : null;
        public static GameObject GetLootSkipButton(LootManager lm) => lm != null ? LmSkipButton?.GetValue(lm) as GameObject : null;
        public static GameObject GetLootBackButton(LootManager lm) => lm != null ? LmBackButton?.GetValue(lm) as GameObject : null;

        // Store helpers
        public static RefreshCardButton GetStoreRefreshButton(StoreManager sm) => sm != null ? SmRefreshButton?.GetValue(sm) as RefreshCardButton : null;
        public static void TryBuyDiceUpgrade(StoreDiceUpgradeInitializer sdu) => SduTryBuy?.Invoke(sdu, null);

        // Rest & Story
        public static RestOptionBase[] GetRestOptions(RestSceneManager rsm) => rsm != null ? RsmOptions?.GetValue(rsm) as RestOptionBase[] : null;
        public static List<StoryChoiceButton> GetStoryChoices(StoryManager sm) => sm != null ? StmChoices?.GetValue(sm) as List<StoryChoiceButton> : null;

        // Map
        public static List<MapNode> GetMapNodes(MapView mv) => mv != null ? MvMapNodes?.GetValue(mv) as List<MapNode> : null;
        public static ScrollNonUI GetMapScroller(MapView mv) => mv != null ? MvScrollNonUI?.GetValue(mv) as ScrollNonUI : null;
        public static float GetScrollNonUIRelX(ScrollNonUI s) => s != null && SnuiCurrentRelX != null ? (float)SnuiCurrentRelX.GetValue(s) : 0f;

        // UIManager & MainMenu
        public static Button GetEndTurnButton(UIManager um) => um != null ? UmEndTurnButton?.GetValue(um) as Button : null;
        public static GameObject GetEndTurnButtonObj(UIManager um) => um != null ? UmEndTurnButtonObj?.GetValue(um) as GameObject : null;
        public static MainMenuButton[] GetMainMenuButtons(MainMenu mm) => mm != null ? MmMenuButtons?.GetValue(mm) as MainMenuButton[] : null;
        public static StartNewGamePanel GetNewGamePanel(MainMenu mm) => mm != null ? MmNewGamePanel?.GetValue(mm) as StartNewGamePanel : null;
        public static AbandonRunPanel GetAbandonPanel(MainMenu mm) => mm != null ? MmAbandonPanel?.GetValue(mm) as AbandonRunPanel : null;

        // PickCard
        public static List<CardBase> GetPickCardPool(PickCardManager pcm) => pcm != null ? PcmPool?.GetValue(pcm) as List<CardBase> : null;
        public static bool IsPickCardViewingBattlefield(PickCardManager pcm) => pcm != null && PcmIsViewBattlefield != null && (bool)PcmIsViewBattlefield.GetValue(pcm);

        // Tooltip
        public static void ToggleLockTooltip()
        {
            if (TooltipSystem.Instance != null)
            {
                TsToggleLock?.Invoke(TooltipSystem.Instance, null);
            }
        }

        public static void UnlockTooltipIfLocked()
        {
            var ts = TooltipSystem.Instance;
            if (ts != null && ts.GetLockStatus())
            {
                TsChangeLock?.Invoke(ts, new object[] { false });
            }
        }

        public static void NextPreviewCardTooltip()
        {
            if (TooltipSystem.Instance != null)
            {
                TsNextPreview?.Invoke(TooltipSystem.Instance, null);
            }
        }

        // Dice / Dialogue / Minigames
        public static bool TrySkip3DDiceResult()
        {
            var dm = DiceManager.Instance;
            if (dm != null && DmCanSkip != null && (bool)DmCanSkip.GetValue(dm))
            {
                DmSkip?.Invoke(dm, null);
                return true;
            }
            return false;
        }

        public static bool TryTriggerFishingClick(FishingRod rod)
        {
            if (rod != null && FrTimerRunning != null && (bool)FrTimerRunning.GetValue(rod))
            {
                FrOnClick?.Invoke(rod, null);
                return true;
            }
            return false;
        }

        public static bool TryTriggerCircleJudge(SmallGameCircleJudge judge)
        {
            if (judge == null || CjStarted == null || !(bool)CjStarted.GetValue(judge)) return false;
            if (judge.aimPos > judge.judgeMidPos - judge.judgeRange && judge.aimPos < judge.judgeMidPos + judge.judgeRange)
                CjSuccess?.Invoke(judge, null);
            else
                CjFailure?.Invoke(judge, null);
            return true;
        }

        public static bool TryAdvanceDialogue(TachiEDialogueBuilder builder)
        {
            if (builder == null || builder._homeDialogues == null) return false;
            if (builder._index == builder._homeDialogues.Count)
            {
                TdEndDialogue?.Invoke(builder, null);
            }
            else if (TdSequence?.GetValue(builder) is Sequence seq && seq.IsActive())
            {
                seq.Complete();
            }
            else if (builder._index >= 0 && builder._index < builder._homeDialogues.Count)
            {
                TdShowDialogue?.Invoke(builder, new object[] { builder._homeDialogues[builder._index] });
            }
            return true;
        }
    }
}
