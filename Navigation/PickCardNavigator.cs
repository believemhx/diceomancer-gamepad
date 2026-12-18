using System.Collections.Generic;
using Card;
using Combat;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using UI;
using UnityEngine;
using Utilities.Audio;
using World;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Handles PickCardManager (selecting cards to discard, upgrade, remove, copy, tutor, etc.).
    /// </summary>
    public class PickCardNavigator
    {
        private CardBase _focusedCard;
        private bool _wasActive;

        public void Reset()
        {
            if (_wasActive || _focusedCard != null)
            {
                GamepadTooltipHelper.Clear();
            }
            _focusedCard = null;
            _wasActive = false;
        }

        public void Update(XboxInputState input, float dt)
        {
            var pcm = PickCardManager.Instance;
            if (pcm == null || !pcm.GetPickCardMode())
            {
                Reset();
                return;
            }

            if (!_wasActive)
            {
                _wasActive = true;
                GamepadTooltipHelper.ClearAllUnlocked();
            }

            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;
            bool viewingBattlefield = ReflectionHelpers.IsPickCardViewingBattlefield(pcm);

            // Y toggles viewing battlefield when in battle
            if (inBattle && input.YDown)
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                PromptHUD.Instance?.HideCardTopPrompts();
                pcm.ToggleViewBattlefield();
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            if (viewingBattlefield)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ShowModeHintBanner(
                    new PromptEntry(XboxIcon.Y, "返回选牌"),
                    new PromptEntry(XboxIcon.B, "返回选牌")
                );
                if (input.BDown)
                {
                    pcm.ToggleViewBattlefield();
                }
                return;
            }
            PromptHUD.Instance?.HideModeHintBanner();

            // Scroll deck list smoothly with Right Stick Y or LT/RT
            if (CardManager.Instance != null && UIManager.Instance != null && UIManager.Instance.HasScrollBar())
            {
                float scrollDelta = 0f;
                if (Mathf.Abs(input.RightStick.y) > 0.25f) scrollDelta = -input.RightStick.y * dt * 2.5f;
                else if (input.LTHeld) scrollDelta = -dt * 2.5f;
                else if (input.RTHeld) scrollDelta = dt * 2.5f;

                if (Mathf.Abs(scrollDelta) > 0.001f)
                {
                    ReflectionHelpers.CardManagerScrollCards(CardManager.Instance, scrollDelta);
                }
            }

            bool canSubmit = pcm.submitCardsButton != null && pcm.submitCardsButton.gameObject.activeInHierarchy && pcm.submitCardsButton.interactable;

            List<CardBase> pool = ReflectionHelpers.GetPickCardPool(pcm);
            var activeCards = new List<CardBase>();
            if (pool != null)
            {
                foreach (var c in pool)
                {
                    if (c != null && c.gameObject.activeInHierarchy)
                        activeCards.Add(c);
                }
            }

            if (activeCards.Count > 0)
            {
                if (_focusedCard == null || !activeCards.Contains(_focusedCard))
                {
                    _focusedCard = activeCards[0];
                }

                if (input.NavPulse != Vector2Int.zero)
                {
                    CardBase next = SpatialNavigator.FindNext(activeCards, _focusedCard, input.NavPulse, c => SpatialNavigator.WorldToScreen(c.transform.position));
                    if (next != null && next != _focusedCard)
                    {
                        _focusedCard = next;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                    }
                }

                if (_focusedCard != null)
                {
                    Vector2 sp = SpatialNavigator.WorldToScreen(_focusedCard.transform.position);
                    // Auto-scroll if focused card is near top/bottom edge
                    if (CardManager.Instance != null && UIManager.Instance != null && UIManager.Instance.HasScrollBar())
                    {
                        if (sp.y < Screen.height * 0.18f)
                            ReflectionHelpers.CardManagerScrollCards(CardManager.Instance, 0.35f);
                        else if (sp.y > Screen.height * 0.82f)
                            ReflectionHelpers.CardManagerScrollCards(CardManager.Instance, -0.35f);
                    }

                    Bounds b = _focusedCard.GetTooltipOwnerBounds();
                    Vector3 topWorld = b.size.sqrMagnitude > 0.001f
                        ? new Vector3(b.center.x, b.max.y, b.center.z)
                        : _focusedCard.transform.position + new Vector3(0f, 2.0f, 0f);

                    PromptHUD.Instance?.ShowFocusAtWorldPoint(_focusedCard.transform.position, new Vector2(180f, 250f), XboxIcon.A);
                    GamepadTooltipHelper.Focus(_focusedCard.GetTooltipTrigger());

                    var cardPrompts = new List<PromptEntry> { new PromptEntry(XboxIcon.A, "勾选/取消") };
                    if (canSubmit) cardPrompts.Add(new PromptEntry(XboxIcon.X, "确认"));
                    if (inBattle) cardPrompts.Add(new PromptEntry(XboxIcon.Y, "看战场"));
                    PromptHUD.Instance?.ShowCardTopPrompts(topWorld, 14f, cardPrompts.ToArray());
                }

                if (input.ADown && _focusedCard != null)
                {
                    pcm.TryAddCardToPickedCards(_focusedCard);
                }
            }
            else
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
            }

            if (canSubmit && (input.XDown || input.MenuDown))
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                PromptHUD.Instance?.HideCardTopPrompts();
                pcm.SubmitCards();
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }
        }
    }
}
