using System.Collections.Generic;
using Card;
using Combat;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using RollNumber;
using UI;
using Unity.Mathematics;
using UnityEngine;
using Utilities.Audio;
using World;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Native Xbox navigation for Diceomancer's signature "Roll / Alter Any Number" mode:
    /// - Direct D-Pad / Left Stick: smoothly jumps across all scene RNumbers AND steps down directly into hand cards!
    /// - Hand card browsing: Left/Right picks any hand card, A pulls it up to center to modify its numbers, Up returns to scene numbers.
    /// - Safe B button: tap B to return a pulled-up card ("重选"), hold B (with 360° radial ring) to abandon dice mode ("扣骰子") so you never waste a dice charge!
    /// - Clear upper-middle contextual hint banner explaining current actions.
    /// </summary>
    public class RollNumberNavigator
    {
        private RNumber _focusedNumber;
        private int _pulledHandIndex = -1;
        private CardBase _awaitingCardFocus;
        private bool _browsingHand;
        private int _handBrowseIdx;
        private CardBase _lastHandBrowseVisual;
        private float _cancelHoldTimer;
        private bool _cancelTriggered;
        private bool _waitForRelease;

        public void SuspendForSettings()
        {
            _waitForRelease = true;
            if (_cancelHoldTimer > 0f) PromptHUD.Instance?.HideRadialHold();
            _cancelHoldTimer = 0f;
            _cancelTriggered = false;
            PromptHUD.Instance?.HideModeHintBanner();
            PromptHUD.Instance?.HideCardTopPrompts();
        }

        private const float CancelHoldSeconds = 0.45f;

        public void Reset()
        {
            if (_cancelHoldTimer > 0f)
            {
                PromptHUD.Instance?.HideRadialHold();
            }
            _waitForRelease = false;
            _focusedNumber = null;
            _pulledHandIndex = -1;
            _awaitingCardFocus = null;
            _browsingHand = false;
            _lastHandBrowseVisual = null;
            _cancelHoldTimer = 0f;
            _cancelTriggered = false;
            PromptHUD.Instance?.HideModeHintBanner();
            PromptHUD.Instance?.HideCardTopPrompts();
        }

        public void PullHandCardStep(int step)
        {
            var rnm = RollNumberManager.Instance;
            if (rnm == null || !ReflectionHelpers.IsRnmReady(rnm) || ReflectionHelpers.IsRnmSettingMenuShowing(rnm) ||
                CardManager.Instance == null || CardManager.Instance.cardHand.Count == 0) return;

            if (_browsingHand) ExitHandBrowse(CardManager.Instance);
            _cancelHoldTimer = 0f;
            PromptHUD.Instance?.HideCardTopPrompts();

            // The raised card leaves cardHand. Its former slot now contains its successor.
            var hand = CardManager.Instance.cardHand;
            int next = _pulledHandIndex < 0 ? (step > 0 ? 0 : hand.Count - 1)
                : (step > 0 ? _pulledHandIndex % hand.Count : (_pulledHandIndex + hand.Count - 1) % hand.Count);
            CardBase card = hand[next];
            if (card != null)
            {
                _pulledHandIndex = next + (_pulledHandIndex >= 0 && next >= _pulledHandIndex ? 1 : 0);
                CardManager.Instance.PutCardUpToBeRolled(card);
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                _awaitingCardFocus = card;
                _focusedNumber = null;
            }
        }

        public void Update(XboxInputState input, float dt)
        {
            var rnm = RollNumberManager.Instance;
            if (rnm == null || !rnm.isInChoosingNumberMode)
            {
                Reset();
                return;
            }

            if (!ReflectionHelpers.IsRnmReady(rnm) || ReflectionHelpers.IsRnmSettingMenuShowing(rnm))
            {
                return;
            }

            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;
            var cm = CardManager.Instance;
            bool hasHandCards = inBattle && cm != null && cm.cardHand != null && cm.cardHand.Count > 0;

            // RB tap still serves as instant shortcut to cycle pulled-up hand cards
            if (hasHandCards && input.RBTap)
            {
                PullHandCardStep(1);
                return;
            }

            // Sub-mode A: Browsing Hand Cards directly with D-Pad/Stick to choose a card to pull up!
            if (_browsingHand)
            {
                if (!hasHandCards)
                {
                    ExitHandBrowse(cm);
                }
                else
                {
                    UpdateHandBrowseMode(input, dt, rnm, cm);
                    return;
                }
            }

            // Sub-mode B: Selecting an RNumber on screen (or on a pulled-up card)
            PromptHUD.Instance?.HideCardTopPrompts();
            List<RNumber> validNumbers = CollectValidRNumbers(rnm);

            if (_pulledHandIndex < 0 || input.NavPulse != Vector2Int.zero) _awaitingCardFocus = null;
            if (_awaitingCardFocus != null)
            {
                // Numbers can become visible a frame after the card enters Viewed.
                _focusedNumber = FindFirstValidNumberOnCard(validNumbers, _awaitingCardFocus);
                if (_focusedNumber != null) _awaitingCardFocus = null;
            }
            // A fast confirm during the raise animation must never pick a board number.
            // Explicit navigation still allows moving off a card that has no valid numbers.
            if (_awaitingCardFocus != null)
            {
                ReflectionHelpers.SetRnmHighlighted(rnm, null);
                PromptHUD.Instance?.HideFocusFrame();
            }
            else if (validNumbers.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                if (hasHandCards && _pulledHandIndex < 0 && input.NavPulse.y < 0)
                {
                    EnterHandBrowse(rnm, cm);
                    return;
                }
            }
            else
            {
                if (_focusedNumber == null || !validNumbers.Contains(_focusedNumber))
                {
                    _focusedNumber = SpatialNavigator.FindClosestToCenter(validNumbers, GetRNumberScreenPos);
                }

                if (input.NavPulse != Vector2Int.zero)
                {
                    // Check if pressing DOWN from the bottom-most scene number when no card is pulled up -> step straight into hand cards!
                    if (input.NavPulse.y < 0 && hasHandCards && _pulledHandIndex < 0 && !HasStrictCandidateBelow(validNumbers, _focusedNumber))
                    {
                        EnterHandBrowse(rnm, cm);
                        return;
                    }

                    RNumber next = SpatialNavigator.FindNext(validNumbers, _focusedNumber, input.NavPulse, GetRNumberScreenPos);
                    if (next != null && next != _focusedNumber)
                    {
                        _focusedNumber = next;
                        AudioManager.Instance?.PlaySFXOnce("RNumberHover");
                    }
                }

                if (_focusedNumber != null)
                {
                    ReflectionHelpers.SetRnmHighlighted(rnm, _focusedNumber);
                    Vector2 sp = GetRNumberScreenPos(_focusedNumber);
                    PromptHUD.Instance?.ShowFocusAtScreenPosCanvasSize(sp, new Vector2(82f, 70f), XboxIcon.A);
                }
            }

            // Clear contextual parchment hint ribbon positioned cleanly ABOVE the Mana bar (费用槽) in battle!
            if (_pulledHandIndex >= 0)
            {
                ShowHintAboveManaBar(inBattle,
                    new PromptEntry(XboxIcon.B, "收回手牌重选"),
                    new PromptEntry(XboxIcon.RB, "换下一张牌")
                );
            }
            else if (hasHandCards)
            {
                ShowHintAboveManaBar(inBattle,
                    new PromptEntry(XboxIcon.DPadUD, "下选手牌"),
                    new PromptEntry(XboxIcon.RB, "拉起手牌"),
                    new PromptEntry(XboxIcon.B, "长按放弃(扣骰子)")
                );
            }
            else
            {
                ShowHintAboveManaBar(inBattle,
                    new PromptEntry(XboxIcon.B, "长按放弃(扣骰子)")
                );
            }

            // A or Y: Confirm & alter focused RNumber
            if ((input.ADown || input.YDown) && _focusedNumber != null && validNumbers.Contains(_focusedNumber))
            {
                RNumber chosen = _focusedNumber;
                _focusedNumber = null;
                // A multi-number instruction keeps the card raised until its last pick.
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideModeHintBanner();
                ReflectionHelpers.SubmitRnmSelection(rnm, chosen);
                return;
            }

            // B: If a card is pulled up, tap B to put it back cleanly; otherwise HOLD B (with radial ring) to cancel (consumes dice!)
            if (_pulledHandIndex >= 0)
            {
                if (input.BDown && cm != null)
                {
                    _waitForRelease = true;
                    _cancelHoldTimer = 0f;
                    cm.PutCardUpToBeRolled(null);
                    _pulledHandIndex = -1;
                    _focusedNumber = null;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                }
            }
            else
            {
                HandleHoldCancelDice(input, dt, rnm);
            }
        }

        private void EnterHandBrowse(RollNumberManager rnm, CardManager cm)
        {
            _browsingHand = true;
            _lastHandBrowseVisual = null;
            _handBrowseIdx = Mathf.Clamp(_handBrowseIdx, 0, cm.cardHand.Count - 1);
            ReflectionHelpers.SetRnmHighlighted(rnm, null);
            PromptHUD.Instance?.HideFocusFrame();
            AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
        }

        private void ExitHandBrowse(CardManager cm)
        {
            _browsingHand = false;
            _lastHandBrowseVisual = null;
            PromptHUD.Instance?.HideCardTopPrompts();
            if (CardSelector.Instance != null)
            {
                CardSelector.Instance.ReleaseHighlightCard();
            }
            if (cm != null && cm.cardHand != null)
            {
                foreach (var c in cm.cardHand)
                {
                    if (c != null) c.ReturnToPermanentPos();
                }
            }
        }

        private void UpdateHandBrowseMode(XboxInputState input, float dt, RollNumberManager rnm, CardManager cm)
        {
            var hand = cm.cardHand;
            _handBrowseIdx = Mathf.Clamp(_handBrowseIdx, 0, hand.Count - 1);

            // D-Pad Up returns smoothly back to scene numbers!
            if (input.NavPulse.y > 0)
            {
                ExitHandBrowse(cm);
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                return;
            }

            if (input.NavPulse.x != 0)
            {
                _handBrowseIdx = (_handBrowseIdx + input.NavPulse.x + hand.Count) % hand.Count;
            }
            _handBrowseIdx = Mathf.Clamp(_handBrowseIdx, 0, hand.Count - 1);

            CardBase card = hand[_handBrowseIdx];
            if (card == null) return;
            if (_lastHandBrowseVisual != card)
            {
                _lastHandBrowseVisual = card;
                ApplyHandBrowseVisual(hand, _handBrowseIdx);
            }

            PromptHUD.Instance?.HideFocusFrame();
            Bounds b = card.GetTooltipOwnerBounds();
            Vector3 topWorld = b.size.sqrMagnitude > 0.001f
                ? new Vector3(b.center.x, b.max.y, b.center.z)
                : card.transform.position + new Vector3(0f, 2.3f, 0f);

            PromptHUD.Instance?.ShowCardTopPrompts(topWorld, 14f, new PromptEntry(XboxIcon.A, "拉起修改数字"));
            ShowHintAboveManaBar(true,
                new PromptEntry(XboxIcon.DPadUD, "按上回场上数字"),
                new PromptEntry(XboxIcon.B, "长按放弃(扣骰子)")
            );

            // A or Y pulls the selected hand card up to center and focuses its RNumbers!
            if (input.ADown || input.YDown)
            {
                int chosenIdx = _handBrowseIdx;
                ExitHandBrowse(cm);
                _pulledHandIndex = chosenIdx;
                cm.PutCardUpToBeRolled(card);
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                _awaitingCardFocus = card;
                _focusedNumber = null;
                return;
            }

            HandleHoldCancelDice(input, dt, rnm);
        }

        private void HandleHoldCancelDice(XboxInputState input, float dt, RollNumberManager rnm)
        {
            if (_waitForRelease)
            {
                if (input.BHeld && !input.BDown) return;
                _waitForRelease = false;
            }
            if (input.BHeld)
            {
                if (_cancelTriggered) return;
                _cancelHoldTimer += dt;
                float p = Mathf.Clamp01(_cancelHoldTimer / CancelHoldSeconds);
                PromptHUD.Instance?.ShowPromptHold(XboxIcon.B, "放弃改数(扣骰子)", p, card: false);
                if (_cancelHoldTimer >= CancelHoldSeconds)
                {
                    _cancelTriggered = true;
                    PromptHUD.Instance?.HideRadialHold();
                    ExitHandBrowse(CardManager.Instance);
                    rnm.LeaveChooseRNumberWithoutDoingAnything();
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    Reset();
                }
            }
            else if (_cancelHoldTimer > 0f || _cancelTriggered)
            {
                _cancelHoldTimer = 0f;
                _cancelTriggered = false;
                PromptHUD.Instance?.HideRadialHold();
            }
        }

        private void ApplyHandBrowseVisual(List<CardBase> hand, int selectedIndex)
        {
            var cs = CardSelector.Instance;
            if (cs == null || hand.Count == 0) return;

            cs.isMouseInHandArea = true;
            ReflectionHelpers.CardSelectorSetHighlight(cs, hand[selectedIndex]);

            var scaleCurve = ReflectionHelpers.GetHandScaleCurve(cs);
            var posYCurve = ReflectionHelpers.GetHandPosYCurve(cs);
            var xScaleCurve = ReflectionHelpers.GetHandXScaleCurve(cs);
            if (scaleCurve == null || posYCurve == null || xScaleCurve == null) return;

            for (int i = 0; i < hand.Count; i++)
            {
                CardBase c = hand[i];
                if (c == null) continue;
                float diff = i - selectedIndex;
                float absDiff = Mathf.Abs(diff);
                float t = Mathf.Clamp01(math.remap(0f, hand.Count, 0f, 1f, absDiff));
                float scale = scaleCurve.Evaluate(t);
                float yLift = posYCurve.Evaluate(t) + 1.2f;
                float xPush = xScaleCurve.Evaluate(t);

                Vector3 targetPos = c.GetPermanentPos() - new Vector3(
                    (diff == 0f ? 0f : xPush) * (i <= selectedIndex ? 1f : -1f),
                    -yLift,
                    diff == 0f ? 1f : 0f);
                c.CardDoMove(targetPos, scale, isRot: true, c.GetPermanentRot());
            }
        }

        private bool HasStrictCandidateBelow(List<RNumber> items, RNumber current)
        {
            if (current == null) return false;
            Vector2 origin = GetRNumberScreenPos(current);
            float minDrop = 22f * Mathf.Max(0.75f, Screen.height / 1080f);
            for (int i = 0; i < items.Count; i++)
            {
                var cand = items[i];
                if (cand == null || cand == current) continue;
                if (origin.y - GetRNumberScreenPos(cand).y > minDrop)
                    return true;
            }
            return false;
        }

        private List<RNumber> CollectValidRNumbers(RollNumberManager rnm)
        {
            var result = new List<RNumber>();
            var instruction = ReflectionHelpers.GetRnmInstruction(rnm);
            if (instruction == null || rnm.allRNumbers == null) return result;

            bool inBook = UIManager.Instance != null && UIManager.Instance.GetUIShowingMenuState() == UIShowingMenuState.Book;
            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;

            foreach (RNumber rn in rnm.allRNumbers)
            {
                if (rn == null || !rn.IsRNumberActive() || !rn.IsVisible()) continue;
                if (!rn.FitRNumberRequirement(instruction.SetterRNumberConfig)) continue;
                if (inBook && !(rn.Owner is Collection.Rules.RuleDetail)) continue;

                if (rn.Owner is CardBase cb)
                {
                    if (inBattle && cb.GetCardPlace() != CardPlace.Viewed) continue;
                }

                if (ReflectionHelpers.IsRNumberBlocked(rnm, rn)) continue;
                if (rnm.IsSelectedRNumberValidOption != null && !rnm.IsSelectedRNumberValidOption(rn)) continue;

                Vector2 sp = GetRNumberScreenPos(rn);
                if (sp.x < -10f || sp.x > Screen.width + 10f || sp.y < -10f || sp.y > Screen.height + 10f) continue;

                result.Add(rn);
            }

            return result;
        }

        private static RNumber FindFirstValidNumberOnCard(List<RNumber> valid, CardBase card)
        {
            if (card == null || card.rollableNumbers == null) return null;
            foreach (var rn in card.rollableNumbers)
            {
                if (valid.Contains(rn)) return rn;
            }
            return null;
        }

        private static void ShowHintAboveManaBar(bool inBattle, params PromptEntry[] entries)
        {
            if (inBattle && ManaManager.Instance != null)
            {
                Bounds manaBounds = ManaManager.Instance.GetTooltipOwnerBounds();
                if (manaBounds.size.sqrMagnitude > 0.001f)
                {
                    Vector3 topWorld = new Vector3(manaBounds.center.x, manaBounds.max.y, manaBounds.center.z);
                    PromptHUD.Instance?.ShowModeHintBannerAboveWorld(topWorld, 18f, entries);
                    return;
                }
            }
            PromptHUD.Instance?.ShowModeHintBanner(entries);
        }

        private static Vector2 GetRNumberScreenPos(RNumber rn)
        {
            if (rn == null) return Vector2.zero;
            Vector3 pos = rn.numberText != null ? rn.GetRNumberCenterPos() : rn.transform.position;
            return SpatialNavigator.WorldToScreen(pos);
        }
    }
}
