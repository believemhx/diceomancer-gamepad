using System.Collections.Generic;
using System.Linq;
using Card;
using Combat;
using Combat.BattleWorld;
using Combat.Enemy;
using Command;
using DG.Tweening;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using Relic;
using RollNumber;
using UI;
using UI.Tooltip;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;
using Utilities.Audio;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Handles all in-battle Xbox controls:
    /// - Hand card browsing (D-Pad / LS Left-Right only — never accidentally jumps to relics on Up/Down!)
    /// - Instant card casting (A), enemy targeting with native Bezier arrow (A or Y to confirm / B to cancel)
    /// - Convert card to mana (default X)
    /// - LT cycles battle focus areas: Hand -> Active Relics -> Enemies & Passive Relics (inspect tooltips) -> Hand
    /// - End Turn (RT) with in-place badge cleanly outside the button
    /// </summary>
    public class BattleNavigator
    {
        private enum SubMode
        {
            Hand,
            TargetEnemy,
            ActiveRelics,
            InspectBoard,
            PlayerBuffs
        }

        private class InspectTarget
        {
            public Object Key;
            public Vector3 WorldPos;
            public Bounds WorldBounds;
            public Vector2 FocusSize;
            public TooltipTrigger Tooltip;
            public CharacterEnemy Enemy;
        }

        private struct PlayerBuffTarget
        {
            public Object Key;
            public Vector3 WorldPos;
            public Bounds WorldBounds;
            public TooltipTrigger Tooltip;
            public int AbilityListIndex; // >= 0 if AbilityBase, -1 if SpecialStateBase
        }

        private SubMode _subMode = SubMode.Hand;
        private int _handIndex;
        private int _enemyIndex;
        private int _relicIndex;
        private int _buffIndex;
        private Object _highlightedBuff;
        private PlayerAbilityManager _highlightManager;
        private Object _focusedInspectKey;
        private Object _lastTooltipUpdatedInspectKey;
        private CardBase _targetingCard;
        private CardBase _lastVisualCard;
        private int _lastVisualHandCount = -1;
        private static XboxIcon ManaButton => (XboxIcon)ModConfig.ManaButton.Value;
        private static XboxIcon EndButton => (XboxIcon)ModConfig.EndTurnButton.Value;
        // B cancels outside the hand and Y activates the selected relic.
        private bool CanUseEndButton => _subMode != SubMode.TargetEnemy
            && (EndButton != XboxIcon.B || _subMode == SubMode.Hand)
            && (EndButton != XboxIcon.Y || _subMode != SubMode.ActiveRelics);
        private XboxIcon? _heldButton;
        private CardBase _heldCard;
        private float _holdTime;
        private int _holdFrame;
        private float _upHoldTimer;
        private bool _upHoldTriggered;
        private int _rsTargetLastDir;
        private float _rsTargetRepeatTimer;
        private readonly List<CharacterEnemy> _enemyScratch = new List<CharacterEnemy>(8);
        private readonly List<RelicHolder> _activeRelicScratch = new List<RelicHolder>(8);
        private readonly List<InspectTarget> _inspectScratch = new List<InspectTarget>(24);
        private readonly List<PlayerBuffTarget> _buffScratch = new List<PlayerBuffTarget>(24);

        private const float BuffPreviewHoldSeconds = 0.28f;

        public bool IsTargetingEnemy => _subMode == SubMode.TargetEnemy && _targetingCard != null;

        public void Reset()
        {
            CancelTargeting();
            ClearPlayerAbilityHighlight();
            GamepadTooltipHelper.Clear();
            _subMode = SubMode.Hand;
            _focusedInspectKey = null;
            _lastTooltipUpdatedInspectKey = null;
            _lastVisualCard = null;
            _lastVisualHandCount = -1;
            CancelHold();
            _upHoldTimer = 0f;
            _upHoldTriggered = false;
            _rsTargetLastDir = 0;
            _rsTargetRepeatTimer = 0f;
        }

        private void ClearPlayerAbilityHighlight()
        {
            if (_highlightManager != null && TooltipSystem.Instance != null)
                ReflectionHelpers.PlayerAbilityUnHighlight(_highlightManager);
            _highlightManager = null;
            _highlightedBuff = null;
        }

        private void InterruptBuffPreview()
        {
            _upHoldTimer = 0f;
            if (_subMode != SubMode.PlayerBuffs) return;
            ClearPlayerAbilityHighlight();
            _subMode = SubMode.Hand;
        }

        public void OnEnterVirtualCursor()
        {
            InterruptBuffPreview();
            CancelTargeting();
            if (CardSelector.Instance != null)
            {
                CardSelector.Instance.ReleaseHighlightCard();
                CardSelector.Instance.ReleaseSelectCard();
            }
            if (CardManager.Instance != null)
            {
                RestoreHandPositions(CardManager.Instance);
            }
            GamepadTooltipHelper.ClearOnPageTransition();
            PromptHUD.Instance?.HideCardTopPrompts();
            PromptHUD.Instance?.HideFocusFrame();
            _lastVisualCard = null;
        }

        public void Update(XboxInputState input, float dt)
        {
            var cm = CardManager.Instance;
            var cs = CardSelector.Instance;
            var um = UIManager.Instance;
            if (cm == null || cs == null || um == null) return;

            bool busy = PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy();

            // Place helpful inline Xbox icons on battle HUD elements
            PlaceBattleInlineBadges(cm, um, busy);

            if (busy || cs.GetSelectorState() != CardSelector.CardSelectorState.Idle)
            {
                InterruptBuffPreview();
                if (_subMode == SubMode.TargetEnemy) CancelTargeting();
                GamepadTooltipHelper.Clear();
                _lastVisualCard = null;
                _lastVisualHandCount = -1;
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                return;
            }

            // Global battle shortcuts available across sub-modes (except while targeting)
            if (_subMode != SubMode.TargetEnemy)
            {
                // End Turn via RT (with optional radial hold ring)
                if (CanUseEndButton && HandleEndTurn(input, dt))
                {
                    return;
                }

                // LT cycles battle focus areas cleanly: Hand -> Active Relics -> Enemies & Passive Relics -> Hand
                if (input.LTDown)
                {
                    CycleBattleArea(cm, cs);
                    return;
                }

                // Short-press RB directly opens Discard Pile in battle!
                if (input.RBTap)
                {
                    OpenDiscardPile(cm, um);
                    return;
                }
            }

            switch (_subMode)
            {
                case SubMode.Hand:
                    UpdateHandMode(input, dt, cm, cs);
                    break;
                case SubMode.TargetEnemy:
                    UpdateTargetEnemyMode(input, cm, cs, um);
                    break;
                case SubMode.ActiveRelics:
                    UpdateActiveRelicsMode(input);
                    break;
                case SubMode.InspectBoard:
                    UpdateInspectBoardMode(input);
                    break;
                case SubMode.PlayerBuffs:
                    UpdatePlayerBuffsMode(input);
                    break;
            }
        }

        private void CycleBattleArea(CardManager cm, CardSelector cs)
        {
            var activeRelics = CollectActiveRelics();
            var inspectTargets = CollectInspectTargets();
            bool hasHand = cm != null && cm.cardHand != null && cm.cardHand.Count > 0;
            bool hasActiveRelics = activeRelics.Count > 0;
            bool hasInspect = inspectTargets.Count > 0;

            SubMode next = _subMode;
            if (_subMode == SubMode.Hand || _subMode == SubMode.PlayerBuffs)
            {
                if (hasActiveRelics) next = SubMode.ActiveRelics;
                else if (hasInspect) next = SubMode.InspectBoard;
                else if (_subMode == SubMode.PlayerBuffs && hasHand) next = SubMode.Hand;
            }
            else if (_subMode == SubMode.ActiveRelics)
            {
                if (hasInspect) next = SubMode.InspectBoard;
                else if (hasHand) next = SubMode.Hand;
            }
            else if (_subMode == SubMode.InspectBoard)
            {
                if (hasHand) next = SubMode.Hand;
                else if (hasActiveRelics) next = SubMode.ActiveRelics;
            }

            if (next == _subMode) return;

            SwitchToSubMode(next, cm, cs, activeRelics, inspectTargets);
        }

        private void SwitchToSubMode(SubMode next, CardManager cm, CardSelector cs, List<RelicHolder> activeRelics = null, List<InspectTarget> inspectTargets = null)
        {
            if (_subMode == SubMode.Hand && next != SubMode.Hand)
            {
                cs?.ReleaseHighlightCard();
                if (cm != null) RestoreHandPositions(cm);
            }
            if (_subMode == SubMode.PlayerBuffs && next != SubMode.PlayerBuffs)
            {
                ClearPlayerAbilityHighlight();
            }

            GamepadTooltipHelper.Clear();
            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.HideCardTopPrompts();
            PromptHUD.Instance?.HideModeHintBanner();
            _lastVisualCard = null;
            _lastTooltipUpdatedInspectKey = null;
            _upHoldTimer = 0f;
            _subMode = next;

            if (next == SubMode.ActiveRelics)
            {
                int count = activeRelics != null ? activeRelics.Count : CollectActiveRelics().Count;
                _relicIndex = count > 0 ? Mathf.Clamp(_relicIndex, 0, count - 1) : 0;
            }
            else if (next == SubMode.InspectBoard)
            {
                var list = inspectTargets ?? CollectInspectTargets();
                if (list.Count > 0)
                {
                    // Prefer focusing an alive enemy first when entering InspectBoard
                    InspectTarget firstEnemy = null;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].Enemy != null)
                        {
                            firstEnemy = list[i];
                            break;
                        }
                    }
                    _focusedInspectKey = (firstEnemy ?? list[0]).Key;
                }
                else
                {
                    _focusedInspectKey = null;
                }
            }

            AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
        }

        private void UpdateHandMode(XboxInputState input, float dt, CardManager cm, CardSelector cs)
        {
            // Hold clean UP (D-Pad Up or strict Left Stick Up) for 0.28s to preview Player Buffs & SpecialStates!
            // Quick taps or diagonal sweeps while browsing hand cards NEVER accidentally trigger this.
            bool holdingCleanUp = (input.DPad.y > 0.5f && Mathf.Abs(input.DPad.x) < 0.4f) || (input.LeftStick.y > 0.62f && Mathf.Abs(input.LeftStick.x) < 0.40f);
            if (holdingCleanUp)
            {
                if (!_upHoldTriggered)
                {
                    _upHoldTimer += dt;
                    if (_upHoldTimer >= 0.10f && _upHoldTimer < BuffPreviewHoldSeconds && !_heldButton.HasValue)
                    {
                        var preview = CollectPlayerBuffTargets();
                        if (preview.Count > 0 && preview[0].Key is Component first)
                            PromptHUD.Instance?.ShowRadialHold(XboxIcon.DPadUp, "查看状态",
                                _upHoldTimer / BuffPreviewHoldSeconds, first.transform);
                    }
                    if (_upHoldTimer >= BuffPreviewHoldSeconds)
                    {
                        _upHoldTriggered = true;
                        var buffs = CollectPlayerBuffTargets();
                        if (buffs.Count > 0)
                        {
                            _buffIndex = 0;
                            SwitchToSubMode(SubMode.PlayerBuffs, cm, cs);
                            return;
                        }
                        else
                        {
                            PromptHUD.Instance?.ShowToast("当前暂无玩家 Buff / 状态", 1.2f);
                        }
                    }
                }
            }
            else
            {
                _upHoldTimer = 0f;
                _upHoldTriggered = false;
            }

            var hand = cm.cardHand;

            if (hand == null || hand.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                return;
            }

            // Navigate hand left / right ONLY (Up/Down never jumps out of hand while playing cards!)
            if (input.NavPulse.x != 0)
            {
                _handIndex = (_handIndex + input.NavPulse.x + hand.Count) % hand.Count;
            }
            _handIndex = Mathf.Clamp(_handIndex, 0, hand.Count - 1);

            CardBase focusedCard = hand[_handIndex];
            if (focusedCard == null || !focusedCard.gameObject.activeInHierarchy || focusedCard.GetCardPlace() != CardPlace.Hand)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                return;
            }
            if (_lastVisualCard != focusedCard || _lastVisualHandCount != hand.Count)
            {
                _lastVisualCard = focusedCard;
                _lastVisualHandCount = hand.Count;
                ApplyHandCardFocusVisual(cs, hand, _handIndex);
            }

            // Hand card already has a vivid vanilla orange border & zoom — hide redundant box and float prompt pill cleanly ABOVE the top card border!
            PromptHUD.Instance?.HideFocusFrame();

            Bounds cardBounds = focusedCard.GetTooltipOwnerBounds();
            Vector3 cardTopWorld = cardBounds.size.sqrMagnitude > 0.001f
                ? new Vector3(cardBounds.center.x, cardBounds.max.y, cardBounds.center.z)
                : focusedCard.transform.position + new Vector3(0f, 2.3f, 0f);

            bool canConvert = ManaConverter.Instance != null && ManaConverter.Instance.CanCardBeConvertedIntoMana(focusedCard, false).canBeConverted;
            if (canConvert)
            {
                PromptHUD.Instance?.ShowCardTopPrompts(
                    cardTopWorld,
                    14f,
                    new PromptEntry(XboxIcon.A, "打出"),
                    new PromptEntry(ManaButton, ModConfig.RequireHoldToConvertMana.Value ? "长按转法力" : "转法力"));
            }
            else
            {
                PromptHUD.Instance?.ShowCardTopPrompts(
                    cardTopWorld,
                    14f,
                    new PromptEntry(XboxIcon.A, "打出"));
            }

            // A: Play card (or enter target selection if targeted)
            if (input.ADown)
            {
                TryStartCastCard(focusedCard, cm, cs);
                return;
            }

            if (ActionTriggered(input, dt, ManaButton, ModConfig.RequireHoldToConvertMana.Value, focusedCard))
            {
                var check = ManaConverter.Instance != null
                    ? ManaConverter.Instance.CanCardBeConvertedIntoMana(focusedCard, showHelper: true)
                    : (false, null);
                if (check.canBeConverted)
                {
                    cs.ReleaseSelectCard();
                    cs.ReleaseHighlightCard();
                    cm.TryToExchangeCardToMana(focusedCard);
                }
                else
                {
                    AudioManager.Instance?.PlaySFXOnce("UIDeny");
                }
            }
        }

        private void TryStartCastCard(CardBase card, CardManager cm, CardSelector cs)
        {
            if (card == null) return;

            // Pre-check mana/requirements so player gets immediate feedback before aiming
            CardPayment payment = card.CheckCanBePlayed(showHelper: true);
            if (!payment.CanBePaid)
            {
                AudioManager.Instance?.PlaySFXOnce("UIDeny");
                return;
            }

            if (card.IsCardHasTargetOpponent())
            {
                var enemies = GetSelectableEnemies();
                if (enemies.Count == 0)
                {
                    AudioManager.Instance?.PlaySFXOnce("UIDeny");
                    return;
                }

                _targetingCard = card;
                _enemyIndex = Mathf.Clamp(_enemyIndex, 0, enemies.Count - 1);
                _subMode = SubMode.TargetEnemy;
                _rsTargetLastDir = 0;
                _rsTargetRepeatTimer = 0f;

                // Dismiss hovered card tooltip immediately so it never blocks the battlefield while aiming!
                cs.isMouseInHandArea = false;
                cs.ReleaseHighlightCard();
                GamepadTooltipHelper.ClearOnPageTransition();
                PromptHUD.Instance?.HideCardTopPrompts();

                // Trigger native selection & Bezier aiming line
                ReflectionHelpers.CardSelectorSetSelected(cs, card);
                card.ReturnToPermanentPos();
                ReflectionHelpers.RaiseOnUsingCardWithTarget(card);
                UpdateTargetingVisual(cs, enemies[_enemyIndex]);
            }
            else
            {
                // Direct non-target cast
                cs.isMouseInHandArea = false;
                cs.ReleaseHighlightCard();
                cs.ReleaseSelectCard();
                GamepadTooltipHelper.ClearOnPageTransition();
                PromptHUD.Instance?.HideCardTopPrompts();
                card.SetCardTargetCharacter(null);
                ReflectionHelpers.CardManagerTryUseCard(cm, card);
            }
        }

        private void UpdateTargetEnemyMode(XboxInputState input, CardManager cm, CardSelector cs, UIManager um)
        {
            var enemies = GetSelectableEnemies();
            if (_targetingCard == null || !cm.cardHand.Contains(_targetingCard) || enemies.Count == 0)
            {
                CancelTargeting();
                return;
            }

            if (input.BDown)
            {
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                CancelTargeting();
                return;
            }

            // Support D-Pad, Left Stick, AND Right Stick horizontal aiming so moving RS never breaks enemy targeting!
            int dirX = input.NavPulse.x;
            if (dirX == 0)
            {
                int rsDir = Mathf.Abs(input.RightStick.x) >= 0.45f ? (input.RightStick.x > 0f ? 1 : -1) : 0;
                if (rsDir == 0)
                {
                    _rsTargetLastDir = 0;
                    _rsTargetRepeatTimer = 0f;
                }
                else if (rsDir != _rsTargetLastDir)
                {
                    dirX = rsDir;
                    _rsTargetLastDir = rsDir;
                    _rsTargetRepeatTimer = 0.28f;
                }
                else
                {
                    _rsTargetRepeatTimer -= Time.unscaledDeltaTime;
                    if (_rsTargetRepeatTimer <= 0f)
                    {
                        dirX = rsDir;
                        _rsTargetRepeatTimer = 0.16f;
                    }
                }
            }

            if (dirX != 0)
            {
                _enemyIndex = (_enemyIndex + dirX + enemies.Count) % enemies.Count;
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            _enemyIndex = Mathf.Clamp(_enemyIndex, 0, enemies.Count - 1);

            CharacterEnemy target = enemies[_enemyIndex];
            UpdateTargetingVisual(cs, target);

            PromptHUD.Instance?.ShowFocusAtWorldPoint(target.transform.position + new Vector3(0f, 0.3f, 0f), new Vector2(180f, 180f), badge: null);
            PromptHUD.Instance?.ShowCardTopPrompts(
                target.transform.position + new Vector3(0f, 0.3f, 0f),
                112f,
                new PromptEntry(XboxIcon.Y, "确认打出"),
                new PromptEntry(XboxIcon.B, "取消"));

            if (input.ADown || input.YDown)
            {
                CardBase cardToCast = _targetingCard;
                cardToCast.SetCardTargetCharacter(target);
                cs.isMouseInHandArea = false;
                cs.TriggerOnCancelUsingCardWithTarget();
                cs.CleanSelectedEnemy();
                _targetingCard = null;
                _subMode = SubMode.Hand;
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                GamepadTooltipHelper.ClearOnPageTransition();

                bool ok = ReflectionHelpers.CardManagerTryUseCard(cm, cardToCast);
                if (!ok)
                {
                    cs.ReleaseSelectCard();
                }
            }
        }

        private void UpdateTargetingVisual(CardSelector cs, CharacterEnemy enemy)
        {
            if (_targetingCard == null || enemy == null) return;
            ReflectionHelpers.CardSelectorSetEnemy(cs, enemy);
            _targetingCard.SetCardTargetCharacter(enemy);

            if (UIManager.Instance != null && UIManager.Instance.hasLine && UIManager.Instance.theLine != null && UIManager.Instance.theLine.p2 != null)
            {
                UIManager.Instance.theLine.p2.transform.DOKill();
                UIManager.Instance.theLine.p2.transform.position = enemy.transform.position;
            }
        }

        private void CancelTargeting()
        {
            if (_targetingCard != null && CardSelector.Instance != null)
            {
                CardSelector.Instance.TriggerOnCancelUsingCardWithTarget();
                CardSelector.Instance.CleanSelectedEnemy();
                CardSelector.Instance.ReleaseSelectCard();
            }
            _targetingCard = null;
            if (_subMode == SubMode.TargetEnemy)
            {
                _subMode = SubMode.Hand;
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
            }
            _lastVisualCard = null;
        }

        private void UpdateActiveRelicsMode(XboxInputState input)
        {
            var activeRelics = CollectActiveRelics();
            if (activeRelics.Count == 0)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                _subMode = SubMode.Hand;
                return;
            }

            if (input.BDown)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                _subMode = SubMode.Hand;
                _lastVisualCard = null;
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            _relicIndex = Mathf.Clamp(_relicIndex, 0, activeRelics.Count - 1);
            RelicHolder relic = activeRelics[_relicIndex];

            // Support BOTH vertical (Up/Down along left relic column) and horizontal (Left/Right) navigation!
            if (input.NavPulse != Vector2Int.zero)
            {
                RelicHolder next = SpatialNavigator.FindNext(activeRelics, relic, input.NavPulse, r => SpatialNavigator.WorldToScreen(r.transform.position));
                if ((next == null || next == relic) && activeRelics.Count > 1)
                {
                    int step = input.NavPulse.y != 0 ? -input.NavPulse.y : input.NavPulse.x;
                    int nextIdx = (_relicIndex + step + activeRelics.Count) % activeRelics.Count;
                    next = activeRelics[nextIdx];
                }
                if (next != null && next != relic)
                {
                    _relicIndex = activeRelics.IndexOf(next);
                    relic = next;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            bool canUse = ReflectionHelpers.RelicCanBeActive(relic);
            PromptHUD.Instance?.ShowFocusAtWorldPoint(relic.transform.position, new Vector2(96f, 96f), canUse ? XboxIcon.A : (XboxIcon?)null);
            GamepadTooltipHelper.Focus(relic.GetTooltipTrigger());

            if (input.ADown || input.YDown)
            {
                if (canUse)
                {
                    GamepadTooltipHelper.Clear();
                    PromptHUD.Instance?.HideFocusFrame();
                    if (TryActivateRelicSafely(relic))
                    {
                        _subMode = SubMode.Hand;
                    }
                }
                else
                {
                    AudioManager.Instance?.PlaySFXOnce("UIDeny");
                }
            }
        }

        private void UpdateInspectBoardMode(XboxInputState input)
        {
            var targets = CollectInspectTargets();
            if (targets.Count == 0 || input.BDown)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                _subMode = SubMode.Hand;
                _lastVisualCard = null;
                if (input.BDown) AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            InspectTarget focused = null;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Key == _focusedInspectKey)
                {
                    focused = targets[i];
                    break;
                }
            }
            if (focused == null)
            {
                focused = targets[0];
                _focusedInspectKey = focused.Key;
            }

            if (input.NavPulse != Vector2Int.zero)
            {
                InspectTarget next = SpatialNavigator.FindNext(targets, focused, input.NavPulse, t => SpatialNavigator.WorldToScreen(t.WorldPos));
                if ((next == null || next == focused) && targets.Count > 1)
                {
                    int curIdx = targets.IndexOf(focused);
                    int step = input.NavPulse.x != 0 ? input.NavPulse.x : -input.NavPulse.y;
                    next = targets[(curIdx + step + targets.Count) % targets.Count];
                }
                if (next != null && next != focused)
                {
                    focused = next;
                    _focusedInspectKey = focused.Key;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (focused.Enemy != null && _lastTooltipUpdatedInspectKey != focused.Key)
            {
                _lastTooltipUpdatedInspectKey = focused.Key;
                ReflectionHelpers.UpdateEnemyTooltip(focused.Enemy);
            }

            PromptHUD.Instance?.ShowFocusAtWorldPoint(focused.WorldPos, focused.FocusSize, badge: null);
            GamepadTooltipHelper.Focus(focused.Tooltip);
        }

        private void UpdatePlayerBuffsMode(XboxInputState input)
        {
            var buffs = CollectPlayerBuffTargets();
            if (buffs.Count == 0 || input.BDown || input.NavPulse.y < 0)
            {
                SwitchToSubMode(SubMode.Hand, CardManager.Instance, CardSelector.Instance);
                if (input.BDown || input.NavPulse.y < 0) AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            if (input.NavPulse.x != 0)
            {
                _buffIndex = (_buffIndex + input.NavPulse.x + buffs.Count) % buffs.Count;
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            _buffIndex = Mathf.Clamp(_buffIndex, 0, buffs.Count - 1);

            PlayerBuffTarget focused = buffs[_buffIndex];
            var ts = TooltipSystem.Instance;
            if (ts != null && !ts.GetLockStatus() && _highlightedBuff != focused.Key)
            {
                var manager = focused.AbilityListIndex >= 0
                    ? ReflectionHelpers.GetPlayerAbilityManager(CharacterPlayer.Instance) : null;
                if (manager != null)
                {
                    // Vanilla highlight already requests the tooltip and restores the previous icon.
                    GamepadTooltipHelper.Clear();
                    ReflectionHelpers.PlayerAbilitySetHighlight(manager, focused.AbilityListIndex);
                    _highlightManager = manager;
                    _highlightedBuff = focused.Key;
                }
                else
                {
                    ClearPlayerAbilityHighlight();
                    GamepadTooltipHelper.Focus(focused.Tooltip);
                }
            }

            PromptHUD.Instance?.ShowFocusAtWorldBounds(focused.WorldBounds, focused.WorldPos, new Vector2(68f, 68f), badge: null);
        }

        private List<PlayerBuffTarget> CollectPlayerBuffTargets()
        {
            _buffScratch.Clear();
            var cp = CharacterPlayer.Instance;
            if (cp == null) return _buffScratch;

            if (cp.specialStates != null)
            {
                for (int i = 0; i < cp.specialStates.Count; i++)
                {
                    var ss = cp.specialStates[i];
                    if (ss == null || !ss.gameObject.activeInHierarchy) continue;
                    var tt = ss.GetComponent<TooltipTrigger>();
                    if (tt == null) continue;
                    Bounds b = ss.GetTooltipOwnerBounds();
                    Vector3 pos = b.size.sqrMagnitude > 0.001f ? b.center : ss.transform.position;
                    _buffScratch.Add(new PlayerBuffTarget
                    {
                        Key = ss,
                        WorldPos = pos,
                        WorldBounds = b,
                        Tooltip = tt,
                        AbilityListIndex = -1
                    });
                }
            }

            if (cp.abilities != null)
            {
                for (int i = 0; i < cp.abilities.Count; i++)
                {
                    var ab = cp.abilities[i];
                    if (ab == null || !ab.gameObject.activeInHierarchy) continue;
                    var tt = ab.tooltipTrigger != null ? ab.tooltipTrigger : ab.GetComponentInChildren<TooltipTrigger>();
                    if (tt == null) continue;
                    Bounds b = ab.GetTooltipOwnerBounds();
                    Vector3 pos = b.size.sqrMagnitude > 0.001f ? b.center : ab.transform.position;
                    _buffScratch.Add(new PlayerBuffTarget
                    {
                        Key = ab,
                        WorldPos = pos,
                        WorldBounds = b,
                        Tooltip = tt,
                        AbilityListIndex = ab.tooltipTrigger != null ? i : -1
                    });
                }
            }

            if (_buffScratch.Count > 1)
            {
                _buffScratch.Sort((a, b) => a.WorldPos.x.CompareTo(b.WorldPos.x));
            }
            return _buffScratch;
        }

        private List<RelicHolder> CollectActiveRelics()
        {
            _activeRelicScratch.Clear();
            var rm = RelicManager.Instance;
            if (rm == null || rm.activatedRelics == null) return _activeRelicScratch;
            for (int i = 0; i < rm.activatedRelics.Count; i++)
            {
                var r = rm.activatedRelics[i];
                if (r != null && r.gameObject.activeInHierarchy)
                {
                    _activeRelicScratch.Add(r);
                }
            }
            return _activeRelicScratch;
        }

        private List<InspectTarget> CollectInspectTargets()
        {
            _inspectScratch.Clear();

            var em = EnemyManager.Instance;
            if (em != null)
            {
                var enemies = em.GetAllEnemy();
                for (int i = 0; i < enemies.Count; i++)
                {
                    var e = enemies[i];
                    if (e == null || e.isDead || !e.gameObject.activeInHierarchy) continue;
                    Bounds eb = e.GetTooltipOwnerBounds();
                    Vector3 pos = eb.size.sqrMagnitude > 0.001f ? eb.center : e.transform.position + new Vector3(0f, 0.3f, 0f);
                    _inspectScratch.Add(new InspectTarget
                    {
                        Key = e,
                        WorldPos = pos,
                        WorldBounds = eb,
                        FocusSize = new Vector2(180f, 180f),
                        Tooltip = ReflectionHelpers.GetEnemyTooltipTrigger(e),
                        Enemy = e
                    });
                }
            }

            var rm = RelicManager.Instance;
            if (rm != null && rm.triggeredRelics != null)
            {
                for (int i = 0; i < rm.triggeredRelics.Count; i++)
                {
                    var r = rm.triggeredRelics[i];
                    if (r == null || !r.gameObject.activeInHierarchy) continue;
                    Bounds rb = r.GetTooltipOwnerBounds();
                    Vector3 pos = rb.size.sqrMagnitude > 0.001f ? rb.center : r.transform.position;
                    _inspectScratch.Add(new InspectTarget
                    {
                        Key = r,
                        WorldPos = pos,
                        WorldBounds = rb,
                        FocusSize = new Vector2(76f, 76f),
                        Tooltip = r.GetTooltipTrigger(),
                        Enemy = null
                    });
                }
            }

            if (_inspectScratch.Count > 1)
            {
                _inspectScratch.Sort((a, b) => a.WorldPos.x.CompareTo(b.WorldPos.x));
            }
            return _inspectScratch;
        }

        private void ApplyHandCardFocusVisual(CardSelector cs, List<CardBase> hand, int selectedIndex)
        {
            if (hand.Count == 0) return;

            cs.isMouseInHandArea = true;
            ReflectionHelpers.CardSelectorSetHighlight(cs, hand[selectedIndex]);

            var scaleCurve = ReflectionHelpers.GetHandScaleCurve(cs);
            var posYCurve = ReflectionHelpers.GetHandPosYCurve(cs);
            var xScaleCurve = ReflectionHelpers.GetHandXScaleCurve(cs);
            if (scaleCurve == null || posYCurve == null || xScaleCurve == null) return;

            var selectedInfo = cs.GetSelectedCardInfo();
            for (int i = 0; i < hand.Count; i++)
            {
                CardBase card = hand[i];
                if (card == null || card == selectedInfo.card) continue;

                float diff = i - selectedIndex;
                float absDiff = Mathf.Abs(diff);
                float t = Mathf.Clamp01(math.remap(0f, hand.Count, 0f, 1f, absDiff));
                float scale = scaleCurve.Evaluate(t);
                float yLift = posYCurve.Evaluate(t) + 1.2f;
                float xPush = xScaleCurve.Evaluate(t);

                Vector3 targetPos = card.GetPermanentPos() - new Vector3(
                    (diff == 0f ? 0f : xPush) * (i <= selectedIndex ? 1f : -1f),
                    -yLift,
                    diff == 0f ? 1f : 0f);

                card.CardDoMove(targetPos, scale, isRot: true, card.GetPermanentRot());
            }
        }

        private void RestoreHandPositions(CardManager cm)
        {
            foreach (var card in cm.cardHand)
            {
                if (card != null) card.ReturnToPermanentPos();
            }
        }

        private List<CharacterEnemy> GetSelectableEnemies()
        {
            _enemyScratch.Clear();
            var em = EnemyManager.Instance;
            if (em == null) return _enemyScratch;
            var all = em.GetAllEnemy();
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e != null && !e.isDead && e.CanBeSelect())
                {
                    _enemyScratch.Add(e);
                }
            }
            if (_enemyScratch.Count > 1)
            {
                _enemyScratch.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            }
            return _enemyScratch;
        }

        private void CancelHold()
        {
            if (!_heldButton.HasValue) return;
            _heldButton = null;
            _heldCard = null;
            PromptHUD.Instance?.HideRadialHold();
        }

        public void CancelInterruptedHold()
        {
            // Cancel if an overlay or a busy command interrupted action polling.
            if (_holdFrame != Time.frameCount) CancelHold();
        }

        private bool ActionTriggered(XboxInputState input, float dt, XboxIcon button, bool requireHold, CardBase card = null)
        {
            var (down, held) = button switch
            {
                XboxIcon.B => (input.BDown, input.BHeld),
                XboxIcon.X => (input.XDown, input.XHeld),
                XboxIcon.Y => (input.YDown, input.YHeld),
                XboxIcon.RT => (input.RTDown, input.RTHeld),
                _ => (false, false)
            };
            if (!requireHold)
            {
                if (down) CancelHold();
                return down;
            }
            if (down)
            {
                _heldButton = button;
                _heldCard = card;
                _holdTime = 0f;
            }
            if (_heldButton != button) return false;
            if (!held || _heldCard != card)
            {
                CancelHold();
                return false;
            }

            _holdFrame = Time.frameCount;
            if (!down) _holdTime += dt;
            float duration = card == null ? 0.5f : 0.35f;
            if (_holdTime < duration)
            {
                if (card != null)
                    PromptHUD.Instance?.ShowPromptHold(button, "转法力", _holdTime / duration, card: true);
                else
                {
                    var end = ReflectionHelpers.GetEndTurnButton(UIManager.Instance);
                    PromptHUD.Instance?.ShowRadialHold(button, "结束回合", _holdTime / duration, end != null ? end.transform : null);
                }
                return false;
            }
            CancelHold();
            return true;
        }

        private bool HandleEndTurn(XboxInputState input, float dt)
        {
            var bm = BattleManager.Instance;
            if (bm == null || !ActionTriggered(input, dt, EndButton, ModConfig.RequireHoldToEndTurn.Value))
                return false;

            CardSelector.Instance?.ReleaseHighlightCard();
            bm.SendEndTurnCommand();
            return true;
        }

        public static bool TryActivateRelicSafely(RelicHolder holder)
        {
            if (holder == null || !holder.gameObject.activeInHierarchy) return false;

            // Mirror vanilla RelicHolder.OnMouseUpAsButton() safety guards to prevent corrupting PlayerCommandHandler
            if (PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy())
            {
                return false;
            }
            if (RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode)
            {
                return false;
            }
            if (PauseMenu.Instance != null && PauseMenu.Instance.isPauseMenuShowing)
            {
                return false;
            }
            if (PickCardManager.Instance != null && PickCardManager.Instance.GetPickCardMode())
            {
                return false;
            }

            if (UIManager.Instance != null)
            {
                var uiState = UIManager.Instance.GetUIShowingMenuState();
                bool isOneDice = holder.Relic != null && holder.Relic.RelicName == "TheOneDice";
                if (uiState != UIShowingMenuState.NoUIShowing && !(uiState == UIShowingMenuState.Book && isOneDice))
                {
                    return false;
                }
            }

            if (ReflectionHelpers.RelicCanBeActive(holder))
            {
                CardSelector.Instance?.ReleaseHighlightCard();
                GamepadTooltipHelper.ClearOnPageTransition();
                ReflectionHelpers.RelicTryActivate(holder);
                return true;
            }

            AudioManager.Instance?.PlaySFXOnce("UIDeny");
            string name = (holder.Relic != null && holder.Relic.RelicName == "TheOneDice") ? "至尊骰充能不足" : "遗物当前无法使用";
            PromptHUD.Instance?.ShowToast(name, 1.2f);
            return false;
        }

        public static bool TryActivateTheOneDice()
        {
            if (RelicManager.Instance == null) return false;
            var (hasDice, holder) = RelicManager.Instance.HasCertainRelic("TheOneDice");
            if (!hasDice || holder == null) return false;

            return TryActivateRelicSafely(holder);
        }

        public static void OpenDrawPile(CardManager cm, UIManager um)
        {
            var dp = ReflectionHelpers.GetDrawPile(cm);
            CardBase[] cards = dp != null ? dp.GetCardLibraryByDefaultOrder() : cm.GetCardLibrary();
            if (cards != null && cards.Length > 0)
            {
                um.ShowPlayerDeck(cards);
                um.SetViewDeckHeaderTextByKey("抽牌堆");
            }
            else
            {
                PromptHUD.Instance?.ShowToast("抽牌堆为空", 1.0f);
            }
        }

        public static void OpenDiscardPile(CardManager cm, UIManager um)
        {
            CardBase[] cards = cm.GetCardGrave();
            if (cards != null && cards.Length > 0)
            {
                um.ShowPlayerDeck(cards);
                um.SetViewDeckHeaderTextByKey("弃牌堆");
            }
            else
            {
                PromptHUD.Instance?.ShowToast("弃牌堆为空", 1.0f);
            }
        }

        private void PlaceBattleInlineBadges(CardManager cm, UIManager um, bool busy)
        {
            var hud = PromptHUD.Instance;
            if (hud == null) return;

            hud.BeginInlineBadges();

            if (!busy && _subMode != SubMode.TargetEnemy)
            {
                // End turn badge tightly hugging BottomLeft corner of End Turn button
                Button endTurnBtn = ReflectionHelpers.GetEndTurnButton(um);
                if (CanUseEndButton && endTurnBtn != null && endTurnBtn.gameObject.activeInHierarchy && endTurnBtn.interactable)
                {
                    hud.PlaceInlineBadgeOnTransform(endTurnBtn.transform, EndButton, BadgeAnchor.BottomLeft, 0f);
                }

                // [View] on Draw Pile (short-press draw pile / long-press full deck) and [RB] on Discard Pile
                var dp = ReflectionHelpers.GetDrawPile(cm);
                if (dp != null && dp.gameObject.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeOnTransform(dp.transform, XboxIcon.View, BadgeAnchor.BottomLeft, 0f);
                }
                var gp = ReflectionHelpers.GetDiscardPile(cm);
                if (gp != null && gp.gameObject.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeOnTransform(gp.transform, XboxIcon.RB, BadgeAnchor.BottomLeft, 0f);
                }

                // [LT] area-switch badge snugly hugging the bottom edge of the ENTIRE active relic panel
                if (RelicManager.Instance != null && ReflectionHelpers.TryGetActiveRelicPanelBounds(RelicManager.Instance, out Bounds panelBounds))
                {
                    hud.PlaceInlineBadgeOnWorldBounds(panelBounds, XboxIcon.LT, BadgeAnchor.Bottom, -2f);
                }
                else
                {
                    var activeRelics = CollectActiveRelics();
                    if (activeRelics.Count > 0)
                    {
                        RelicHolder bottomMost = activeRelics[0];
                        for (int i = 1; i < activeRelics.Count; i++)
                        {
                            if (activeRelics[i].transform.position.y < bottomMost.transform.position.y)
                                bottomMost = activeRelics[i];
                        }
                        Bounds b = bottomMost.GetTooltipOwnerBounds();
                        if (b.size.sqrMagnitude > 0.001f)
                            hud.PlaceInlineBadgeOnWorldBounds(b, XboxIcon.LT, BadgeAnchor.Bottom, -2f);
                    }
                }
            }

            hud.EndInlineBadges();
        }
    }
}
