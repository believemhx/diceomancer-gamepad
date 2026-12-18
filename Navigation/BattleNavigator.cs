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
using UI;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;
using Utilities.Audio;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Handles all in-battle Xbox controls:
    /// - Hand card browsing (D-Pad / LS Left-Right) with native hover fan & tooltips
    /// - Instant card casting (A), enemy targeting with native Bezier arrow (A / B)
    /// - Instant Convert Card to Mana (X) + Multi-color Mana Selector support
    /// - Instant The One Dice activation (Y) & Active Relics row (D-Pad Up)
    /// - End Turn (RT), Draw/Discard Pile quick view (LB / RB), Full Deck (LT)
    /// </summary>
    public class BattleNavigator
    {
        private enum SubMode
        {
            Hand,
            TargetEnemy,
            ActiveRelics
        }

        private SubMode _subMode = SubMode.Hand;
        private int _handIndex;
        private int _enemyIndex;
        private int _relicIndex;
        private CardBase _targetingCard;
        private CardBase _lastVisualCard;
        private int _lastVisualHandCount = -1;
        private float _endTurnHoldTimer;
        private bool _endTurnTriggeredOnHold;
        private readonly List<CharacterEnemy> _enemyScratch = new List<CharacterEnemy>(8);

        public bool IsTargetingEnemy => _subMode == SubMode.TargetEnemy && _targetingCard != null;

        public void Reset()
        {
            CancelTargeting();
            _subMode = SubMode.Hand;
            _lastVisualCard = null;
            _lastVisualHandCount = -1;
            _endTurnHoldTimer = 0f;
            _endTurnTriggeredOnHold = false;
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
                if (_subMode == SubMode.TargetEnemy) CancelTargeting();
                _lastVisualCard = null;
                _lastVisualHandCount = -1;
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.Menu, "菜单"),
                    new PromptEntry(XboxIcon.RS, "虚拟指针")
                );
                return;
            }

            // Global battle shortcuts available across sub-modes (except while targeting)
            if (_subMode != SubMode.TargetEnemy)
            {
                if (input.YDown)
                {
                    if (TryActivateTheOneDice())
                    {
                        return;
                    }
                }

                if (input.LBDown)
                {
                    OpenDrawPile(cm, um);
                    return;
                }

                if (input.RBDown)
                {
                    OpenDiscardPile(cm, um);
                    return;
                }

                if (input.LTDown)
                {
                    um.PlayerDeckButton();
                    return;
                }

                // End Turn via RT
                if (HandleEndTurn(input, dt))
                {
                    return;
                }
            }

            switch (_subMode)
            {
                case SubMode.Hand:
                    UpdateHandMode(input, cm, cs);
                    break;
                case SubMode.TargetEnemy:
                    UpdateTargetEnemyMode(input, cm, cs, um);
                    break;
                case SubMode.ActiveRelics:
                    UpdateActiveRelicsMode(input);
                    break;
            }
        }

        private void UpdateHandMode(XboxInputState input, CardManager cm, CardSelector cs)
        {
            var hand = cm.cardHand;

            // Press D-Pad Up to inspect / activate active relics (including The One Dice & other active relics)
            if (input.NavPulse.y > 0 && RelicManager.Instance != null && RelicManager.Instance.activatedRelics.Count > 0)
            {
                cs.ReleaseHighlightCard();
                RestoreHandPositions(cm);
                _subMode = SubMode.ActiveRelics;
                _relicIndex = Mathf.Clamp(_relicIndex, 0, RelicManager.Instance.activatedRelics.Count - 1);
                return;
            }

            if (hand == null || hand.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.Y, "唯一骰子"),
                    new PromptEntry(XboxIcon.RT, "结束回合"),
                    new PromptEntry(XboxIcon.LB, "抽牌堆"),
                    new PromptEntry(XboxIcon.RB, "弃牌堆"),
                    new PromptEntry(XboxIcon.View, "地图")
                );
                return;
            }

            // Navigate hand left / right
            if (input.NavPulse.x != 0)
            {
                _handIndex = (_handIndex + input.NavPulse.x + hand.Count) % hand.Count;
            }
            _handIndex = Mathf.Clamp(_handIndex, 0, hand.Count - 1);

            CardBase focusedCard = hand[_handIndex];
            if (_lastVisualCard != focusedCard || _lastVisualHandCount != hand.Count)
            {
                _lastVisualCard = focusedCard;
                _lastVisualHandCount = hand.Count;
                ApplyHandCardFocusVisual(cs, hand, _handIndex);
            }

            // Show focus frame on focused card
            PromptHUD.Instance?.ShowFocusAtWorldPoint(focusedCard.transform.position, new Vector2(185f, 255f), XboxIcon.A);

            // Update bottom prompt bar
            bool canConvert = ManaConverter.Instance != null && ManaConverter.Instance.CanCardBeConvertedIntoMana(focusedCard, false).canBeConverted;
            if (canConvert)
            {
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.DPadLR, "选牌"),
                    new PromptEntry(XboxIcon.A, "出牌"),
                    new PromptEntry(XboxIcon.X, "转法力"),
                    new PromptEntry(XboxIcon.Y, "唯一骰子"),
                    new PromptEntry(XboxIcon.RT, "结束回合"),
                    new PromptEntry(XboxIcon.LB, "抽牌"),
                    new PromptEntry(XboxIcon.RB, "弃牌"),
                    new PromptEntry(XboxIcon.DPadUD, "遗物")
                );
            }
            else
            {
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.DPadLR, "选牌"),
                    new PromptEntry(XboxIcon.A, "出牌"),
                    new PromptEntry(XboxIcon.Y, "唯一骰子"),
                    new PromptEntry(XboxIcon.RT, "结束回合"),
                    new PromptEntry(XboxIcon.LB, "抽牌"),
                    new PromptEntry(XboxIcon.RB, "弃牌"),
                    new PromptEntry(XboxIcon.DPadUD, "遗物")
                );
            }

            // A: Play card (or enter target selection if targeted)
            if (input.ADown)
            {
                TryStartCastCard(focusedCard, cm, cs);
                return;
            }

            // X: Convert card to Mana immediately
            if (input.XDown)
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

                // Trigger native selection & Bezier aiming line
                cs.isMouseInHandArea = false;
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

            if (input.NavPulse.x != 0)
            {
                _enemyIndex = (_enemyIndex + input.NavPulse.x + enemies.Count) % enemies.Count;
            }
            _enemyIndex = Mathf.Clamp(_enemyIndex, 0, enemies.Count - 1);

            CharacterEnemy target = enemies[_enemyIndex];
            UpdateTargetingVisual(cs, target);

            PromptHUD.Instance?.ShowFocusAtWorldPoint(target.transform.position + new Vector3(0f, 0.3f, 0f), new Vector2(180f, 180f), XboxIcon.A);
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadLR, "切换目标"),
                new PromptEntry(XboxIcon.A, "确认打出"),
                new PromptEntry(XboxIcon.B, "取消")
            );

            if (input.ADown)
            {
                CardBase cardToCast = _targetingCard;
                cardToCast.SetCardTargetCharacter(target);
                cs.isMouseInHandArea = false;
                cs.TriggerOnCancelUsingCardWithTarget();
                cs.CleanSelectedEnemy();
                _targetingCard = null;
                _subMode = SubMode.Hand;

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
            }
            _lastVisualCard = null;
        }

        private void UpdateActiveRelicsMode(XboxInputState input)
        {
            var rm = RelicManager.Instance;
            if (rm == null || rm.activatedRelics.Count == 0)
            {
                _subMode = SubMode.Hand;
                return;
            }

            if (input.BDown || input.NavPulse.y < 0)
            {
                _subMode = SubMode.Hand;
                _lastVisualCard = null;
                return;
            }

            if (input.NavPulse.x != 0)
            {
                _relicIndex = (_relicIndex + input.NavPulse.x + rm.activatedRelics.Count) % rm.activatedRelics.Count;
            }
            _relicIndex = Mathf.Clamp(_relicIndex, 0, rm.activatedRelics.Count - 1);

            RelicHolder relic = rm.activatedRelics[_relicIndex];
            if (relic == null)
            {
                _subMode = SubMode.Hand;
                return;
            }

            PromptHUD.Instance?.ShowFocusAtWorldPoint(relic.transform.position, new Vector2(96f, 96f), XboxIcon.A);
            relic.GetTooltipTrigger()?.SendShowToolTipRequest();

            bool canUse = ReflectionHelpers.RelicCanBeActive(relic);
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadLR, "切换主动遗物"),
                new PromptEntry(XboxIcon.A, canUse ? "激活遗物" : "充能不足"),
                new PromptEntry(XboxIcon.B, "返回手牌")
            );

            if (input.ADown)
            {
                if (canUse)
                {
                    ReflectionHelpers.RelicTryActivate(relic);
                    _subMode = SubMode.Hand;
                }
                else
                {
                    AudioManager.Instance?.PlaySFXOnce("UIDeny");
                }
            }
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

        private bool HandleEndTurn(XboxInputState input, float dt)
        {
            var bm = BattleManager.Instance;
            if (bm == null) return false;

            if (!ModConfig.RequireHoldToEndTurn.Value)
            {
                if (input.RTDown)
                {
                    CardSelector.Instance?.ReleaseHighlightCard();
                    bm.SendEndTurnCommand();
                    return true;
                }
                return false;
            }

            if (input.RTHeld)
            {
                if (_endTurnTriggeredOnHold) return false;
                _endTurnHoldTimer += dt;
                float p = Mathf.Clamp01(_endTurnHoldTimer / 0.35f);
                PromptHUD.Instance?.ShowProgressToast("长按结束回合...", p);
                if (_endTurnHoldTimer >= 0.35f)
                {
                    _endTurnTriggeredOnHold = true;
                    PromptHUD.Instance?.HideProgressToast();
                    CardSelector.Instance?.ReleaseHighlightCard();
                    bm.SendEndTurnCommand();
                    return true;
                }
            }
            else if (_endTurnHoldTimer > 0f)
            {
                _endTurnHoldTimer = 0f;
                _endTurnTriggeredOnHold = false;
                PromptHUD.Instance?.HideProgressToast();
            }
            return false;
        }

        public static bool TryActivateTheOneDice()
        {
            if (RelicManager.Instance == null) return false;
            var (hasDice, holder) = RelicManager.Instance.HasCertainRelic("TheOneDice");
            if (!hasDice || holder == null) return false;

            if (ReflectionHelpers.RelicCanBeActive(holder))
            {
                CardSelector.Instance?.ReleaseHighlightCard();
                ReflectionHelpers.RelicTryActivate(holder);
                return true;
            }

            AudioManager.Instance?.PlaySFXOnce("UIDeny");
            PromptHUD.Instance?.ShowToast("唯一骰子充能不足", 1.2f);
            return false;
        }

        private void OpenDrawPile(CardManager cm, UIManager um)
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

        private void OpenDiscardPile(CardManager cm, UIManager um)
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
                // [RT] badge near End Turn button
                Button endTurnBtn = ReflectionHelpers.GetEndTurnButton(um);
                if (endTurnBtn != null && endTurnBtn.gameObject.activeInHierarchy && endTurnBtn.interactable)
                {
                    Vector3 pos = endTurnBtn.transform.position;
                    Camera cam = Camera.main;
                    if (endTurnBtn.GetComponentInParent<Canvas>()?.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        hud.PlaceInlineBadgeScreen(new Vector2(pos.x, pos.y), XboxIcon.RT, new Vector2(0f, 38f));
                    }
                    else
                    {
                        hud.PlaceInlineBadgeWorld(pos, XboxIcon.RT, new Vector2(0f, 38f), cam);
                    }
                }

                // [Y] badge near The One Dice if ready
                if (RelicManager.Instance != null)
                {
                    var (hasDice, holder) = RelicManager.Instance.HasCertainRelic("TheOneDice");
                    if (hasDice && holder != null && holder.gameObject.activeInHierarchy)
                    {
                        hud.PlaceInlineBadgeWorld(holder.transform.position, XboxIcon.Y, new Vector2(30f, -24f));
                    }
                }

                // [LB] / [RB] on Draw / Discard piles
                var drawPile = ReflectionHelpers.GetDrawPile(cm);
                if (drawPile != null && drawPile.gameObject.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeWorld(drawPile.transform.position, XboxIcon.LB, new Vector2(0f, 44f));
                }

                var discardPile = ReflectionHelpers.GetDiscardPile(cm);
                if (discardPile != null && discardPile.gameObject.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeWorld(discardPile.transform.position, XboxIcon.RB, new Vector2(0f, 44f));
                }
            }

            hud.EndInlineBadges();
        }
    }
}
