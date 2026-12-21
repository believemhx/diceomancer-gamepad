using System.Collections.Generic;
using Card;
using HarmonyLib;
using SmallGames;
using UI.Buttons;
using UnityEngine.UI;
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
        private static readonly System.Reflection.FieldInfo WorkshopConfirm = AccessTools.Field(typeof(SmallGamePickCard), "pickConfirmButton");
        private static readonly System.Reflection.FieldInfo WorkshopCancel = AccessTools.Field(typeof(SmallGamePickCard), "cancelButton");
        private static readonly System.Reflection.FieldInfo WorkshopCards = AccessTools.Field(typeof(SmallGamePickCard), "cardsScrollbar");
        private static readonly System.Reflection.FieldInfo WorkshopBar = AccessTools.Field(typeof(SmallGamePickCardScrollBar), "scrollbar");
        private static readonly System.Reflection.FieldInfo Compare = AccessTools.Field(typeof(SmallGameUpgradeCard), "compareCardButton");
        private CompareCardButton _comparing;
        private CardBase _focusedCard;

        public void StopCompare()
        {
            if (_comparing != null && _comparing.isActiveAndEnabled)
                _comparing.SendMessage("OnMouseUpAsButton");
            _comparing = null;
        }
        private bool _wasActive;

        public void Reset()
        {
            if (_wasActive || _focusedCard != null)
            {
                GamepadTooltipHelper.Clear();
            }
            StopCompare();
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

            var hud = PromptHUD.Instance;
            hud?.BeginInlineBadges();
            try { UpdatePicker(input, dt, pcm, hud); }
            finally { hud?.EndInlineBadges(); }
        }

        private void UpdatePicker(XboxInputState input, float dt, PickCardManager pcm, PromptHUD hud)
        {
            if (!_wasActive)
            {
                _wasActive = true;
                GamepadTooltipHelper.ClearAllUnlocked();
            }

            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;
            bool viewingBattlefield = ReflectionHelpers.IsPickCardViewingBattlefield(pcm);
            var workshop = PanelNavigator.ActiveGame as SmallGamePickCard;
            var confirm = workshop != null ? WorkshopConfirm?.GetValue(workshop) as Button : pcm.submitCardsButton;
            var cancel = workshop != null ? WorkshopCancel?.GetValue(workshop) as Button : null;
            var cards = workshop != null ? WorkshopCards?.GetValue(workshop) as SmallGamePickCardScrollBar : null;
            var bar = cards != null ? WorkshopBar?.GetValue(cards) as Scrollbar : null;
            var compare = workshop is SmallGameUpgradeCard ? Compare?.GetValue(workshop) as CompareCardButton : null;
            bool canSubmit = confirm != null && confirm.isActiveAndEnabled && confirm.IsInteractable();
            GameObject viewBtn = ReflectionHelpers.GetPickCardViewBattlefieldButton(pcm);

            // Place crisp inline badges tightly hugging BottomLeft corner of the actual vanilla buttons!
            hud?.HideModeHintBanner();
            hud?.HideCardTopPrompts();
            if (!viewingBattlefield && canSubmit)
            {
                hud?.PlaceInlineBadgeOnTransform(confirm.transform, XboxIcon.Y, BadgeAnchor.BottomLeft, 0f);
            }
            if (inBattle && viewBtn != null && viewBtn.activeInHierarchy)
            {
                hud?.PlaceInlineBadgeOnTransform(viewBtn.transform, viewingBattlefield ? XboxIcon.B : XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
            }
            if (cancel != null && cancel.isActiveAndEnabled && cancel.IsInteractable())
                hud?.PlaceInlineBadgeOnTransform(cancel.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
            bool canCompare = compare != null && compare.isActiveAndEnabled && compare.GetComponent<Collider2D>()?.enabled == true;
            if (canCompare)
                hud?.PlaceInlineBadgeOnTransform(compare.transform, XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
            if (_comparing != null && (!input.XHeld || !canCompare || input.BDown)) StopCompare();
            if (workshop != null && input.BDown)
            {
                GamepadTooltipHelper.Clear();
                PanelNavigator.Click(cancel);
                return;
            }
            if (canCompare && input.XDown)
            {
                _comparing = compare;
                compare.SendMessage("OnMouseDown");
            }
            if (_comparing != null) return;

            // X toggles viewing battlefield when in battle (Y is reserved for Confirm!)
            if (inBattle && input.XDown)
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                pcm.ToggleViewBattlefield();
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            if (viewingBattlefield)
            {
                GamepadTooltipHelper.Clear();
                hud?.HideFocusFrame();
                if (input.BDown)
                {
                    pcm.ToggleViewBattlefield();
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                }
                return;
            }

            // Scroll deck list smoothly with Right Stick Y or LT/RT
            if (bar != null && (input.LTHeld || input.RTHeld))
                bar.value = Mathf.Clamp01(bar.value + (input.RTHeld ? dt : -dt) * 0.65f);
            else if (CardManager.Instance != null && UIManager.Instance != null && UIManager.Instance.HasScrollBar())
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
                    if (bar != null)
                    {
                        if (!input.LTHeld && !input.RTHeld)
                        {
                            float y = sp.y / Screen.height;
                            if (y < 0.18f || y > 0.82f)
                                bar.value = Mathf.Clamp01(bar.value + Mathf.Clamp(0.5f - y, -1f, 1f) * dt);
                        }
                    }
                    else if (CardManager.Instance != null && UIManager.Instance != null && UIManager.Instance.HasScrollBar())
                    {
                        if (sp.y < Screen.height * 0.18f)
                            ReflectionHelpers.CardManagerScrollCards(CardManager.Instance, 0.35f);
                        else if (sp.y > Screen.height * 0.82f)
                            ReflectionHelpers.CardManagerScrollCards(CardManager.Instance, -0.35f);
                    }

                    hud?.ShowFocusAtWorldBounds(_focusedCard.GetTooltipOwnerBounds(), _focusedCard.transform.position, new Vector2(195f, 270f), XboxIcon.A);
                    if (input.RBHeld) input.ConsumeRBTap();
                    if (!input.ADown) CardUpgradePreview.Focus(_focusedCard, input.RBHeld);
                    hud?.PlaceInlineBadgeOnWorldBounds(_focusedCard.GetTooltipOwnerBounds(), XboxIcon.RB, BadgeAnchor.TopRight);
                }

                if (input.ADown && _focusedCard != null)
                {
                    CardUpgradePreview.Clear();
                    pcm.TryAddCardToPickedCards(_focusedCard);
                    var selected = pcm.GetPickedCards();
                    if (selected != null && workshop == null)
                    {
                        string message = selected.Contains(_focusedCard)
                            ? (confirm != null && confirm.IsInteractable() ? "已选中，按 Y 确认" : "已选中")
                            : "已取消选择";
                        hud?.ShowToast(message, 0.8f);
                    }
                    return;
                }
            }
            else
            {
                GamepadTooltipHelper.Clear();
                hud?.HideFocusFrame();
            }

            // Y (fixed global Confirm button) or Menu submits selected cards
            if (canSubmit && (input.YDown || input.MenuDown))
            {
                if (input.MenuDown) input.ConsumeMenuHold();
                GamepadTooltipHelper.ClearAllUnlocked();
                if (workshop != null) PanelNavigator.Click(confirm);
                else pcm.SubmitCards();
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }
        }
    }
}
